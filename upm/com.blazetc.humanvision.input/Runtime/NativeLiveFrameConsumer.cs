using System;
using System.Collections;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
namespace HumanVision.Input
{
    internal struct NativeLiveGeometry
    {
        internal ulong Generation;
        internal uint SourceWidth, SourceHeight, Width, Height, RotationDegrees, MirrorX;
    }
    internal struct NativeLiveTextureFrame
    {
        internal ulong Sequence, Generation, TargetGeneration, ClockId;
        internal uint Slot, Width, Height, SourceWidth, SourceHeight, RotationDegrees, MirrorX, RowOrigin, PtsValid, ColorSpace;
        internal long DecodedTimestampUs, PresentationTimestampUs;
    }
    internal interface INativeLiveConsumerApi
    {
        InputSourceState State { get; }
        string LastError { get; }
        bool TryGetGeometry(out NativeLiveGeometry geometry);
        int BindTargets(IntPtr[] textures, uint width, uint height, ulong targetGeneration);
        bool TryPoll(ulong after, out NativeLiveTextureFrame frame);
        int ReleaseSlot(uint slot, ulong targetGeneration, ulong sequence);
        int RetireTargets();
        bool TargetsRetired { get; }
        int Close();
        bool TryRelease();
        void PumpRenderEvent();
    }
    internal interface INativeLiveSamplingEvents
    {
        bool TryQueueSamplingEvent(int eventId);
    }

    internal enum LiveSamplingResult { Pending, Retry, Complete }
    internal interface ILiveSamplingFence : IDisposable
    {
        bool TrySubmit();
        LiveSamplingResult Poll();
    }

    // This consumer owns Unity targets only. The backend borrows the existing
    // decoder and cannot Open or claim an analysis publication through this API.
    internal sealed class NativeLiveFrameConsumer
    {
        internal static LiveSamplingResult SignalResult(long bytes,int errno,ulong value)
        {
            if (bytes == -1 && errno == 11) return LiveSamplingResult.Pending; // EAGAIN
            if (bytes == 8 && value == 1) return LiveSamplingResult.Retry;
            if (bytes == 8 && value == 2) return LiveSamplingResult.Complete;
            throw new InvalidOperationException("Live sampling notification failed. Resources retained. errno=" + errno);
        }
        private sealed class VulkanSamplingFence : ILiveSamplingFence
        {
            // The existing Unity plugin event carries a private eventfd number.
            // The native handle, exported functions and V1 tables are unchanged.
            private const int SamplingEvent = 0x48570000, MaxDescriptor = 0xffff;
            private const int NonBlocking = 0x800, CloseOnExec = 0x80000;
            [DllImport("libc.so")] private static extern int eventfd(uint value, int flags);
            [DllImport("libc.so", SetLastError = true)] private static extern IntPtr read(int fd, out ulong value, UIntPtr count);
            [DllImport("libc.so")] private static extern int close(int fd);

            private readonly INativeLiveSamplingEvents backend;
            private int descriptor = -1;

            internal VulkanSamplingFence(INativeLiveSamplingEvents backend) => this.backend = backend;

            public bool TrySubmit()
            {
                if (descriptor < 0)
                {
                    int next = eventfd(0, NonBlocking | CloseOnExec);
                    if (next < 0) throw new InvalidOperationException("Cannot allocate live sampling eventfd.");
                    if (next > MaxDescriptor) {
                        close(next);
                        throw new InvalidOperationException("Live sampling descriptor exceeds the event range.");
                    }
                    descriptor = next;
                }
                return backend.TryQueueSamplingEvent(SamplingEvent | descriptor);
            }

            public LiveSamplingResult Poll()
            {
                for (int attempt = 0; attempt < 4; ++attempt) {
                    long bytes = read(descriptor, out ulong value, new UIntPtr(8u)).ToInt64();
                    int errno = bytes < 0 ? Marshal.GetLastWin32Error() : 0;
                    if (bytes == -1 && errno == 4) continue; // EINTR
                    return SignalResult(bytes, errno, value);
                }
                return LiveSamplingResult.Pending;
            }

            public void Dispose()
            {
                if (descriptor < 0) return;
                close(descriptor);
                descriptor = -1;
            }
        }

        private sealed class Slot
        {
            internal RenderTexture Texture;
            internal HumanVisionTextureFrame Frame;
            internal ulong Sequence, Token, TargetGeneration, Borrow;
            internal bool Destroy, SamplingComplete, ReturnBusy;
            internal SamplingTicket Submitted, Deferred;
            internal int DeferredFrame, DeferredRender, DeferredTail;
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
            internal int Index;
#endif
        }

        private readonly struct SamplingTicket
        {
            // Tickets never leave their slot or consumer. The decoder generation
            // and target binding can change independently during a reconnect.
            private readonly ulong sequence, generation, target, borrow;
            internal SamplingTicket(Slot slot)
            { sequence = slot.Sequence; generation = slot.Frame.Generation; target = slot.TargetGeneration; borrow = slot.Borrow; }
            internal bool Matches(Slot slot) => sequence != 0 && sequence == slot.Sequence &&
                generation == slot.Frame.Generation && target == slot.TargetGeneration && borrow == slot.Borrow;
        }

        private readonly INativeLiveConsumerApi api;
        private readonly ulong sourceId;
        private readonly bool enabled;
        private readonly SourceRetirement retirement = new SourceRetirement();
        private readonly Slot[] slots = new Slot[3];
        private readonly IntPtr[] pointers = new IntPtr[3];
        private readonly InputRetirementRegistration registration;
        private readonly ILiveSamplingFence samplingFence;
        private readonly bool submitsOnRender;
        private readonly Func<(int frame, int rendered)> renderClock;
        private bool samplingPending, samplingFailed, geometryReady, closeSent, retireSent;
        private long samplingSince;
        private bool deferredPending;
        private bool previousQuickRecovery, recoveryCompleted;
        private int sparePumps;
        private int lastAttemptFrame, lastAttemptRender;
        private int tailCalls, missedTails, deferredAttempts, recovered, submitBusy, samplingRetries, releaseBusy;
        private long polls, publications;
        private int retriesAtPublish, refusedAtPublish;
        private int lastFrame, lastRender, reportedAttempts;
        private long lastRenderUs, nextWarningUs;
        private int bindRetries;
        private bool bindPending;
        private long publicationUs, liveTimeoutUs = 5000000;
        private Func<long> clock;
        private long NowUs => clock == null ? InputMonotonicClock.NowUs : clock();
        internal void SetLiveTimeout(long timeoutUs, Func<long> getTime = null) {
            liveTimeoutUs = Math.Max(1L,timeoutUs); clock = getTime;
        }
        private bool Stale => latest >= 0 && NowUs - publicationUs >= liveTimeoutUs;
        private int candidate = -1;
        private long candidateSince, candidateRevision;
        // 仅在同帧彩色图请求窗口中暂留一张已有的 RT。真实采样仍要等帧尾围栏。
        internal void UpdateMatchWindow(bool enabledWindow, long observed, long revision) {
            if (!enabledWindow || protectedSlot >= 0 || VisibleSlot == null) { candidate = -1; return; }
            if (candidate >= 0 && (candidateRevision != revision || observed > slots[candidate].Frame.FrameId ||
                NowUs - candidateSince >= liveTimeoutUs)) candidate = -1;
            if (candidate < 0 && slots[latest].Frame.FrameId > observed) {
                candidate = latest; candidateRevision = revision; candidateSince = NowUs;
            }
        }
        private NativeLiveGeometry geometry;
        private ulong targetGeneration, after;
        private int latest = -1, protectedSlot = -1;
        private bool retiringTargets, closing, stopping, released, failed;
        private string error = "";
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
        [DllImport("humanvision_input", EntryPoint = "HV_Stage0Mark")]
        private static extern long InputMark(int code, int unity, long begin, ulong source, ulong generation,
            long frame, long body, long hand, long slot, ulong version, long value, long aux);
        private static bool traceDisabled;
        private static long Trace(int code, Slot slot = null, long begin = 0)
        {
            if (traceDisabled) return 0;
            try
            {
                return InputMark(code, Time.frameCount, begin, slot?.Frame.SourceId ?? 0, slot?.Frame.Generation ?? 0,
                    slot?.Frame.FrameId ?? 0, 0, 0, slot?.Index ?? -1, slot?.Borrow ?? 0,
                    unchecked((long)(slot?.TargetGeneration ?? 0)), 0);
            }
            catch (Exception e)
            {
                traceDisabled = true;
                Debug.LogError("HV stage 0 input trace unavailable. " + e.Message);
                return 0;
            }
        }
#endif
        internal NativeLiveFrameConsumer(INativeLiveConsumerApi backend, ulong sdkSourceId, bool previewEnabled,
            Func<ILiveSamplingFence> fenceFactory = null, Func<(int frame, int rendered)> renderClock = null) {
            api = backend ?? throw new ArgumentNullException(nameof(backend));
            if (sdkSourceId == 0) throw new ArgumentOutOfRangeException(nameof(sdkSourceId));
            sourceId = sdkSourceId; enabled = previewEnabled;
            for (int i = 0; i < slots.Length; i++) slots[i] = new Slot();
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
            for (int i = 0; i < slots.Length; i++) slots[i].Index = i;
#endif
            registration = new InputRetirementRegistration(retirement, Progress, () => Pending);
            if (!enabled) return;
            if (fenceFactory != null) {
                samplingFence = fenceFactory();
                this.renderClock = renderClock;
                submitsOnRender = renderClock != null;
            }
            else if (backend is INativeLiveSamplingEvents rendering && Application.platform == RuntimePlatform.Android &&
                SystemInfo.graphicsDeviceType == GraphicsDeviceType.Vulkan)
            {
                samplingFence = new VulkanSamplingFence(rendering);
                submitsOnRender = true;
                InputRetirementPump.RunAfterRendering(AfterRendering());
            }
        }
        internal bool Pending => !released || retirement.PendingResourceCount != 0;
        internal InputSourceState State => stopping ? (Pending ? InputSourceState.Closing : InputSourceState.Stopped) : api.State;
        internal string LastError => error.Length > 0 ? error : Stale ? "Live preview stopped advancing." : api.LastError;
        private Slot VisibleSlot => stopping || failed || retiringTargets || !geometryReady ||
            latest < 0 || Stale || api.State != InputSourceState.Streaming ? null : slots[latest];

        internal bool TryGetLiveMetadata(out int width, out int height, out ulong sequence)
        {
            // 只读已发布帧的尺寸与序号，不能把查询当成渲染器取图。
            var slot = VisibleSlot;
            if (slot == null) { width = height = 0; sequence = 0; return false; }
            width = slot.Frame.Width;
            height = slot.Frame.Height;
            sequence = slot.Sequence;
            return true;
        }
        internal Texture CurrentTexture
        {
            get
            {
                var slot = VisibleSlot;
                if (slot == null) return null;
                Borrow(slot);
                return slot.Texture;
            }
        }
        internal uint SourceWidth => geometry.SourceWidth;
        internal uint SourceHeight => geometry.SourceHeight;
        internal void Tick() {
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
            long traceStart = Trace(0);
#endif
            retirement.Poll();
            try {
                if (closing) { Progress(); return; }
                if (!enabled || failed) return;
                if (candidate >= 0 && NowUs - candidateSince >= liveTimeoutUs) candidate = -1;
                geometryReady = api.TryGetGeometry(out var next);
                if (!geometryReady) {
                    // 断流不能继续发布旧帧，但必须允许采样、复制和旧代资源退役。
                    if (geometry.Generation != 0) {
                        BeginTargetRetirement();
                        ReleaseUnusedSlots();
                        if (api.TargetsRetired && retirement.PendingResourceCount == 0) {
                            DestroyRetiredTextures(); retiringTargets = retireSent = false; geometry = default; after = 0;
                        } else PumpNativeFrames();
                    }
                    return;
                }
                if (geometry.Generation != 0 && (next.Generation != geometry.Generation || next.Width != geometry.Width || next.Height != geometry.Height)) BeginTargetRetirement();
                ReleaseUnusedSlots();
                if (retiringTargets) {
                    PumpNativeFrames();
                    if (!api.TargetsRetired || retirement.PendingResourceCount != 0) return;
                    DestroyRetiredTextures(); retiringTargets = retireSent = false; geometry = default; after = 0;
                    if (!api.TryGetGeometry(out next)) return;
                }
                if (geometry.Generation == 0) Allocate(next);
                if (bindPending && !TryBind()) return;
                ++polls;
                if (api.TryPoll(after, out var frame)) Publish(frame);
                ReleaseUnusedSlots();
                PumpNativeFrames();
            } catch (Exception exception) {
                // A broken optional preview never closes a healthy analysis source.
                error = exception.Message; failed = true; BeginClose();
            }
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
            finally { Trace(9, begin: traceStart); }
#endif
        }
        private void Allocate(NativeLiveGeometry next) {
            if (next.Generation == 0 || next.Width == 0 || next.Height == 0 || next.Width > 4096 || next.Height > 4096)
                throw new InvalidOperationException("Realtime preview geometry is invalid.");
            geometry = next; ++targetGeneration;
            previousQuickRecovery = recoveryCompleted = false;
            for (int i = 0; i < 3; i++) {
                int index = i;
                var descriptor = new RenderTextureDescriptor((int)next.Width, (int)next.Height) {
                    graphicsFormat = QualitySettings.activeColorSpace == ColorSpace.Linear ? GraphicsFormat.R8G8B8A8_SRGB : GraphicsFormat.R8G8B8A8_UNorm,
                    depthBufferBits = 0, msaaSamples = 1,
                    useMipMap = false, autoGenerateMips = false
                };
                var texture = new RenderTexture(descriptor) { name = "HumanVision independent live slot " + i,
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                slots[i].Texture = texture;
                slots[i].Token = retirement.Register(next.Generation, texture, () => slots[index].Destroy = true);
                if (!texture.Create()) throw new InvalidOperationException("Realtime RGBA8 target allocation failed.");
                var previous = RenderTexture.active;
                try { RenderTexture.active = texture; GL.Clear(false, true, Color.clear); }
                finally { RenderTexture.active = previous; }
                pointers[i] = texture.GetNativeTexturePtr();
                if (pointers[i] == IntPtr.Zero) throw new InvalidOperationException("Realtime preview target has no native image.");
            }
            bindPending = true;
        }
        private bool TryBind() {
            // 暂时忙时保留本次已创建的纹理。下一次 Tick 先验证解码代次和尺寸再重绑。
            int result = api.BindTargets(pointers, geometry.Width, geometry.Height, targetGeneration);
            if (result == 2 && ++bindRetries <= 3) return false;
            Check(result, "bind realtime targets");
            bindPending = false; bindRetries = 0;
            return true;
        }
        private void Publish(NativeLiveTextureFrame frame) {
            if (frame.Slot >= 3 || frame.TargetGeneration != targetGeneration)
                throw new InvalidOperationException("Realtime preview target lifetime is invalid.");
            var slot = slots[frame.Slot];
            if (slot.Sequence != 0) throw new InvalidOperationException("Realtime preview overwrote a held Unity texture.");
            // Poll already granted a completed target lease. Keep its ownership
            // even if the remaining metadata is rejected, so Close can retire it.
            slot.Sequence = frame.Sequence; slot.TargetGeneration = frame.TargetGeneration;
            slot.Borrow = 0; slot.SamplingComplete = slot.ReturnBusy = false;
            slot.Submitted = slot.Deferred = default;
            if (frame.Generation != geometry.Generation ||
                frame.Sequence <= after || frame.Sequence > long.MaxValue || frame.Width != geometry.Width || frame.Height != geometry.Height ||
                frame.ClockId == 0 || frame.DecodedTimestampUs < 0)
                throw new InvalidOperationException("Realtime preview publication identity is invalid.");
            slot.Frame = new HumanVisionTextureFrame(sourceId, frame.Generation, (long)frame.Sequence, slot.Texture,
                InputMonotonicClock.NowUs, frame.PtsValid != 0 ? frame.PresentationTimestampUs : -1,
                (int)frame.RotationDegrees, frame.MirrorX != 0,
                frame.RowOrigin == 1 ? FrameRowOrigin.NativeTopLeft : FrameRowOrigin.UnityBottomLeft,
                frame.ColorSpace == 1 ? FrameColorSpace.Srgb : FrameColorSpace.Unknown, FrameTimestampKind.LocalDecode, slot.Token,
                frame.DecodedTimestampUs, FrameClockDomain.SourceLocalMonotonic, frame.ClockId);
            latest = (int)frame.Slot; after = frame.Sequence; publicationUs = NowUs;
            ++publications;
            retriesAtPublish = samplingRetries;
            refusedAtPublish = submitBusy;
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
            Trace(10, slot);
#endif
        }
        private bool CanRetire(int index)
        {
            return slots[index].Sequence != 0 && (retiringTargets || closing || index != latest && index != protectedSlot && index != candidate);
        }

        private bool NeedsSamplingSubmission(int index)
        {
            var slot = slots[index];
            return CanRetire(index) && slot.Borrow != 0 && !slot.SamplingComplete;
        }

        private IEnumerator AfterRendering()
        {
            var afterFrame = new WaitForEndOfFrame();
            while (!released)
            {
                yield return afterFrame;
                if (OnDemandRendering.willCurrentFrameRender) SubmitSamplingFences();
            }
        }

        internal void SubmitSamplingFences()
        {
            ++tailCalls;
            ReserveSampling(false, 0, 0);
        }

        // Return true while the tail or its retry needs the single render callback.
        // A pending native fence still needs the ordinary pump for completion.
        private bool ReserveSampling(bool deferred, int frame, int rendered)
        {
            if (released || samplingPending || samplingFailed || samplingFence == null) return false;
            // A refused request and a fast Retry both consume this opportunity.
            // Tick and the retirement pump can run repeatedly in one frame.
            bool canRetry = deferredAttempts == 0 || (frame != lastAttemptFrame && rendered != lastAttemptRender);
            bool reserved = false, submit = false, missedTail = false, newlyDeferred = false;
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                slot.Submitted = default;
                if (!NeedsSamplingSubmission(i)) { slot.Deferred = default; continue; }
                reserved = true;
                if (deferred) {
                    // Start at retirement, not at the last borrow. A RawImage may
                    // still use the previous texture until this frame draws.
                    if (!slot.Deferred.Matches(slot)) {
                        newlyDeferred = true;
                        slot.Deferred = new SamplingTicket(slot);
                        slot.DeferredFrame = frame;
                        slot.DeferredRender = rendered;
                        slot.DeferredTail = tailCalls;
                        continue;
                    }
                    if (!canRetry || frame == slot.DeferredFrame || rendered == slot.DeferredRender) continue;
                    missedTail |= slot.DeferredTail == tailCalls;
                    slot.DeferredTail = tailCalls;
                }
                slot.Submitted = new SamplingTicket(slot);
                submit = true;
            }
            // Only use the spare after two matching completions observed on
            // the immediately following render. A slower queue needs the slack.
            // Frame counters bound producer work, never certify a borrow.
            if (deferred && recoveryCompleted) {
                recoveryCompleted = false;
                bool quick = frame == unchecked(lastAttemptFrame + 1) && rendered == unchecked(lastAttemptRender + 1);
                bool canFill = previousQuickRecovery && quick;
                previousQuickRecovery = quick;
                if (canFill && newlyDeferred && !submit && CanFillSpareTarget()) {
                    ++sparePumps;
                    return false;
                }
            }
            if (submit) {
                if (deferred) {
                    lastAttemptFrame = frame; lastAttemptRender = rendered;
                    ++deferredAttempts;
                    if (missedTail) ++missedTails;
                }
                try {
                    samplingPending = samplingFence.TrySubmit();
                    if (samplingPending) {
                        samplingSince = NowUs;
                        deferredPending = deferred;
                    } else ++submitBusy;
                } catch (Exception exception) {
                    // 投递状态未知，保留 fd 与纹理，不能当作已完成而复用。
                    samplingFailed = failed = true; error = exception.Message; BeginClose();
                }
            }
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
            if (samplingPending)
                foreach (var slot in slots)
                    if (slot.Submitted.Matches(slot)) Trace(14, slot);
#endif
            return reserved;
        }

        private bool CanFillSpareTarget()
        {
            if (closing || retiringTargets || latest < 0 || protectedSlot >= 0 || candidate >= 0) return false;
            bool spare = false;
            foreach (var slot in slots) {
                if (slot.Sequence == 0) spare = true;
                else if (slot.ReturnBusy || retirement.HasPendingCopies(slot.Texture)) return false;
            }
            // The native slot ledger makes the final decision, including any
            // writes that Unity has not yet acquired.
            return spare;
        }

        private void PollSamplingFence()
        {
            if (!samplingPending) return;
            LiveSamplingResult result;
            try { result = samplingFence.Poll(); }
            catch (Exception exception) {
                samplingFailed = failed = true; error = exception.Message; samplingPending = false;
                BeginClose(); return;
            }
            if (result == LiveSamplingResult.Pending) {
                if (NowUs - samplingSince >= 5000000 && !failed) {
                    failed = true; error = "Live sampling has no completion proof after 5s. Targets retained.";
                    BeginClose();
                }
                return;
            }
            samplingPending = false;
            if (result != LiveSamplingResult.Complete) { ++samplingRetries; return; }
            bool matched = false;
            foreach (var slot in slots)
                if (slot.Submitted.Matches(slot))
                {
                    slot.SamplingComplete = true;
                    slot.Deferred = default;
                    matched = true;
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
                    Trace(8, slot);
#endif
                }
            recoveryCompleted = matched && deferredPending;
            if (recoveryCompleted) ++recovered;
            else previousQuickRecovery = false;
        }

        private void PumpNativeFrames()
        {
            if (submitsOnRender) {
                var (frame, rendered) = renderClock == null ? (Time.frameCount, Time.renderedFrameCount) : renderClock();
                ReportPreviewPressure(frame, rendered);
                // Give the tail first use. Frame counters permit another submission
                // only. Even on close, only a matching Complete retires a borrow.
                if (ReserveSampling(true, frame, rendered)) return;
            }
            api.PumpRenderEvent();
        }

        private void ReportPreviewPressure(int frame, int rendered)
        {
            long now = NowUs;
            lastFrame = frame;
            if (lastRender != rendered || lastRenderUs == 0) { lastRender = rendered; lastRenderUs = now; }
            if (after == 0 || now < nextWarningUs ||
                (now - publicationUs < 2000000 && deferredAttempts - reportedAttempts < 3)) return;
            nextWarningUs = now + 15000000;
            reportedAttempts = deferredAttempts;
            Debug.LogWarning(GetLiveDiagnostics());
        }

        // The host can start logging after a stall. Sample the existing counters
        // on demand without borrowing a texture or driving the producer.
        // Describe observed back pressure only. Never advance sampling or change slot ownership here.
        private string DiagnosticWait(long now, int copies, int returning)
        {
            if (samplingPending && now - samplingSince >= 2000000) return "completion";
            if (failed) return "failed";
            if (retiringTargets || closing) return "retire";
            if (!geometryReady) return "geometry";
            if (bindPending) return "bind";
            if (after == 0) return "firstFrame";
            if (now - publicationUs < 2000000) return "none";
            if (submitsOnRender && lastRenderUs != 0 && now - lastRenderUs >= 2000000) return "render";
            if (returning != 0) return "return";
            if (copies != 0) return "copy";
            if (samplingRetries != retriesAtPublish) return "retry";
            if (submitBusy != refusedAtPublish) return "submit";
            return samplingPending ? "completion" : "poll";
        }
        internal string GetLiveDiagnostics()
        {
            long now = NowUs;
            int copies = 0, returning = 0, held = 0;
            foreach (var slot in slots) {
                if (slot.Sequence == 0) continue;
                ++held;
                if (retirement.HasPendingCopies(slot.Texture)) ++copies;
                if (slot.ReturnBusy) ++returning;
            }
            // Numeric identities only. Never include a source URL or backend error.
            return $"[HVLive] source={sourceId} generation={geometry.Generation} target={targetGeneration} last={after} " +
                $"ageMs={(after == 0 ? -1 : (now - publicationUs) / 1000)} frame={lastFrame} rendered={lastRender} renderIdleMs={(lastRenderUs == 0 ? -1 : (now - lastRenderUs) / 1000)} tail={tailCalls} " +
                $"missedTail={missedTails} submitBusy={submitBusy} retry={samplingRetries} pending={samplingPending} " +
                $"pendingMs={(samplingPending ? (now - samplingSince) / 1000 : 0)} releaseBusy={releaseBusy} returning={returning} " +
                $"copyHeld={copies} held={held} slots={slots[0].Sequence},{slots[1].Sequence},{slots[2].Sequence} " +
                $"deferred={deferredAttempts} recovered={recovered} sparePumps={sparePumps} retiring={retiringTargets} " +
                $"decoded={geometry.SourceWidth}x{geometry.SourceHeight} preview={geometry.Width}x{geometry.Height} " +
                $"polls={polls} published={publications} wait={DiagnosticWait(now, copies, returning)}";
        }

        private void ReleaseUnusedSlots()
        {
            PollSamplingFence();
            for (int i = 0; i < slots.Length; i++)
            {
                if (!CanRetire(i)) continue;
                var slot = slots[i];
                // Native Poll leased the slot only after observing the producer fence.
                if ((slot.Borrow != 0 && !slot.SamplingComplete) || retirement.HasPendingCopies(slot.Texture)) continue;
                int result = api.ReleaseSlot((uint)i, slot.TargetGeneration, slot.Sequence);
                slot.ReturnBusy = result == 2;
                if (slot.ReturnBusy) { ++releaseBusy; continue; }
                Check(result, "release realtime target");
                slot.Sequence = 0;
            }
        }

        private static void Borrow(Slot slot)
        {
            ++slot.Borrow;
            slot.SamplingComplete = slot.ReturnBusy = false;
            slot.Deferred = default;
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
            Trace(7, slot);
#endif
        }
        internal bool TryGetLatestFrame(long afterFrameId, out HumanVisionTextureFrame frame) {
            frame = default;
            var slot = VisibleSlot;
            if (slot == null || slot.Frame.FrameId <= afterFrameId) return false;
            Borrow(slot); frame = slot.Frame; return true;
        }
        internal bool TryGetMatchedFrame(long frameId, ulong id, ulong generation, out HumanVisionTextureFrame frame) {
            frame = default;
            if (stopping || failed || retiringTargets || !geometryReady || Stale || api.State != InputSourceState.Streaming || id != sourceId || generation != geometry.Generation) return false;
            for (int i = 0; i < 3; i++) if (slots[i].Sequence != 0 && slots[i].Frame.FrameId == frameId && slots[i].Frame.Generation == generation) { Borrow(slots[i]); frame = slots[i].Frame; return true; }
            return false;
        }
        internal bool ProtectMatchedFrame(in HumanVisionTextureFrame frame) {
            if (stopping || failed || retiringTargets || !geometryReady || Stale || api.State != InputSourceState.Streaming) return false;
            for (int i = 0; i < 3; i++) if (slots[i].Sequence != 0 && frame.SourceId == sourceId &&
                slots[i].Frame.FrameId == frame.FrameId && slots[i].Frame.Generation == frame.Generation &&
                slots[i].Frame.ResourceToken == frame.ResourceToken && slots[i].Frame.Texture == frame.Texture) {
                Borrow(slots[i]);
                candidate = -1; protectedSlot = i; return true;
            }
            return false;
        }
        internal void ReleaseMatchedFrame(in HumanVisionTextureFrame frame) {
            if (protectedSlot < 0 || frame.SourceId != sourceId) return;
            var slot = slots[protectedSlot];
            if (slot.Sequence == 0 || slot.Frame.FrameId != frame.FrameId || slot.Frame.Generation != frame.Generation ||
                slot.Frame.ResourceToken != frame.ResourceToken || slot.Texture != frame.Texture) return;
            // Dropping presentation retention is not GPU completion. The normal
            // release path must observe a new sampling fence and all copy leases.
            protectedSlot = -1;
        }
        internal bool TryAcquireSourceCopyLease(in HumanVisionTextureFrame frame, out SourceCopyLease lease) {
            lease = default;
            if (stopping || failed || retiringTargets || !geometryReady || Stale || frame.SourceId != sourceId ||
                frame.Generation != geometry.Generation || api.State != InputSourceState.Streaming) return false;
            for (int i = 0; i < 3; i++) if (slots[i].Sequence != 0 && slots[i].Frame.ResourceToken == frame.ResourceToken && slots[i].Frame.FrameId == frame.FrameId)
                return retirement.TryAcquire(in frame, out lease);
            return false;
        }
        private void BeginTargetRetirement() {
            if (retiringTargets) return;
            bindPending = false; retiringTargets = true; latest = protectedSlot = candidate = -1;
            if (geometry.Generation != 0) retirement.RetireGeneration(geometry.Generation);
            Check(api.RetireTargets(), "retire realtime targets"); retireSent = true;
        }
        internal void Close() { stopping = true; BeginClose(); }
        private void BeginClose() {
            if (closing || released) return;
            closing = true;
            try { SendClose(); }
            catch (Exception exception) { error = exception.Message; }
            finally { InputRetirementPump.Watch(registration); }
        }
        private void SendClose() {
            if (!retiringTargets) BeginTargetRetirement();
            else if (!retireSent) { Check(api.RetireTargets(), "retry target retirement"); retireSent = true; }
            if (!closeSent) { Check(api.Close(), "close realtime consumer"); closeSent = true; }
        }
        private void Progress() {
            if (!closing || released) return;
            try { ProgressClose(); }
            catch (Exception exception) { error = exception.Message; }
        }
        private void ProgressClose() {
            if (!closeSent) SendClose();
            ReleaseUnusedSlots();
            if (api.TargetsRetired && retirement.PendingResourceCount == 0) {
                DestroyRetiredTextures();
                if (api.TryRelease()) {
                    released = true;
                    samplingFence?.Dispose();
                }
                // A final callback may already be queued. Do not create a new
                // callback reference before each release attempt and starve it.
                return;
            }
            PumpNativeFrames();
        }
        private void DestroyRetiredTextures() {
            for (int i = 0; i < 3; i++) if (slots[i].Destroy) {
                FrameTextureNormalizer.Destroy(slots[i].Texture); slots[i].Texture = null;
                slots[i].Token = 0; slots[i].Sequence = 0; slots[i].Destroy = false; pointers[i] = IntPtr.Zero;
            }
        }
        private static void Check(int status, string operation) {
            if (status != 0) throw new InvalidOperationException(operation + " failed (" + status + "); native resources remain owned until completion.");
        }
    }
}
