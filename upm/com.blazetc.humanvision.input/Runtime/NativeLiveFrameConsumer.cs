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
            internal bool Destroy, SamplingComplete;
            internal SamplingTicket Submitted;
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
            internal int Index;
#endif
        }

        private readonly struct SamplingTicket
        {
            private readonly ulong sequence, target, borrow;
            internal SamplingTicket(Slot slot)
            { sequence = slot.Sequence; target = slot.TargetGeneration; borrow = slot.Borrow; }
            internal bool Matches(Slot slot) => sequence != 0 && sequence == slot.Sequence &&
                target == slot.TargetGeneration && borrow == slot.Borrow;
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
        private bool samplingPending, samplingFailed, geometryReady, closeSent, retireSent;
        private long samplingSince;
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
        internal NativeLiveFrameConsumer(INativeLiveConsumerApi backend, ulong sdkSourceId, bool previewEnabled, Func<ILiveSamplingFence> fenceFactory = null) {
            api = backend ?? throw new ArgumentNullException(nameof(backend));
            if (sdkSourceId == 0) throw new ArgumentOutOfRangeException(nameof(sdkSourceId));
            sourceId = sdkSourceId; enabled = previewEnabled;
            for (int i = 0; i < slots.Length; i++) slots[i] = new Slot();
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
            for (int i = 0; i < slots.Length; i++) slots[i].Index = i;
#endif
            registration = new InputRetirementRegistration(retirement, Progress, () => Pending);
            if (!enabled) return;
            if (fenceFactory != null) samplingFence = fenceFactory();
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
            slot.Borrow = 0; slot.SamplingComplete = false;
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
            if (released || samplingPending || samplingFailed || samplingFence == null) return;
            bool needed = false;
            for (int i = 0; i < slots.Length; i++)
            {
                bool submit = NeedsSamplingSubmission(i);
                slots[i].Submitted = submit ? new SamplingTicket(slots[i]) : default;
                needed |= submit;
            }
            if (needed) {
                try {
                    samplingPending = samplingFence.TrySubmit();
                    if (samplingPending) samplingSince = InputMonotonicClock.NowUs;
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
                if (InputMonotonicClock.NowUs - samplingSince >= 5000000 && !failed) {
                    failed = true; error = "Live sampling has no completion proof after 5s. Targets retained.";
                    BeginClose();
                }
                return;
            }
            samplingPending = false;
            if (result != LiveSamplingResult.Complete) return;
            foreach (var slot in slots)
                if (slot.Submitted.Matches(slot))
                {
                    slot.SamplingComplete = true;
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
                    Trace(8, slot);
#endif
                }
        }

        private void PumpNativeFrames()
        {
            // Both commands reserve the existing single native render callback.
            // Let the frame-tail callback take it when a sample needs proof.
            if (submitsOnRender && !samplingPending && !samplingFailed)
                for (int i = 0; i < slots.Length; i++)
                    if (NeedsSamplingSubmission(i)) return;
            api.PumpRenderEvent();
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
                if (result == 2) continue; // Busy 仍属于当前读者，下一帧重试。
                Check(result, "release realtime target");
                slot.Sequence = 0;
            }
        }

        private static void Borrow(Slot slot)
        {
            ++slot.Borrow;
            slot.SamplingComplete = false;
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
