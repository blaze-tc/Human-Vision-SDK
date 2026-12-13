using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using HumanVision.Interop;

namespace HumanVision
{
    // 每个读者只保存最近 64 个日志位置的身份头。扫描过的后续记录仍可重试。
    internal sealed class ObservationIdentityReader
    {
        private const int Capacity = 64;
        internal const int BatchSize = 4;
        internal const int ObservationBytes = 88 + 8 * (72 + 32 * 48);
        // 两个读者在 gate 内共用原生工作区，各自保留尚未消费的少量身份头。
        private readonly RuntimeObservationHeaderNative[] pending = new RuntimeObservationHeaderNative[BatchSize];
        private int pendingIndex, pendingCount;
        private readonly RuntimeObservationHeaderNative[] headers = new RuntimeObservationHeaderNative[Capacity];
        private ulong cursor;
        private int count;
        internal ulong Lost { get; private set; }

        internal void Invalidate()
        {
            // 日志在同一控制器内单调递增，切区只使已有身份失效。
            count = 0;
            if (pendingCount > pendingIndex) cursor = pending[pendingCount - 1].Sequence;
            pendingIndex = pendingCount = 0;
        }

        private static bool Matches(in RuntimeObservationHeaderNative entry, long revision, long frame, long body,
            ulong source, ulong generation, ulong epoch)
        {
            return entry.Kind == 0 && entry.RegionRevision == revision && entry.FrameId == frame &&
                (body == 0 || entry.BodySequence == body) &&
                (source == 0 || (entry.SourceId == source && entry.Generation == generation && entry.ConfigEpoch == epoch));
        }

        internal int Find(RuntimeControlBindings.ObservationsFn readBatch, IntPtr controller, IntPtr buffer,
            long revision, long frame, long body, ulong source, ulong generation, ulong epoch,
            out RuntimeObservationHeaderNative identity)
        {
            identity = default;
            for (int i = 0; i < count; ++i)
            {
                ref readonly var cached = ref headers[(int)((cursor - (ulong)i) % Capacity)];
                if (!Matches(cached, revision, frame, body, source, generation, epoch)) continue;
                identity = cached;
                return RuntimeControlBindings.Ok;
            }
            for (int i = 0; i < Capacity; ++i)
            {
                if (pendingIndex == pendingCount)
                {
                    var read = new RuntimeObservationReadNative { Size = (uint)Marshal.SizeOf<RuntimeObservationReadNative>(), Version = 1 };
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
                    long started = Stage0Diagnostics.Mark(0);
#endif
                    int status = readBatch(controller, cursor, buffer, BatchSize, ref read);
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
                    Stage0Diagnostics.Mark(body == 0 ? 6 : 5, started, frame: frame, body: body,
                        value: unchecked((long)read.LostCount), aux: read.Written);
#endif
                    if (status != RuntimeControlBindings.Ok) return status;
                    if (read.Written == 0) break;
                    if (read.Written > BatchSize || read.NextCursor <= cursor || read.NextCursor - cursor < read.Written)
                        throw new InvalidOperationException("Invalid HumanVision observation cursor.");
                    for (int j = 0; j < read.Written; ++j)
                    {
                        var header = Marshal.PtrToStructure<RuntimeObservationHeaderNative>(IntPtr.Add(buffer, j * ObservationBytes));
                        if (header.Sequence != read.NextCursor - read.Written + 1 + (ulong)j)
                            throw new InvalidOperationException("HumanVision observation sequence differs from its cursor.");
                        pending[j] = header;
                    }
                    Lost += read.LostCount;
                    pendingCount = (int)read.Written;
                    pendingIndex = 0;
                }
                var entry = pending[pendingIndex++];
                if (count != 0)
                {
                    ref readonly var last = ref headers[(int)(cursor % Capacity)];
                    if (entry.Sequence != cursor + 1 || last.SourceId != entry.SourceId ||
                        last.Generation != entry.Generation || last.ConfigEpoch != entry.ConfigEpoch ||
                        last.RegionRevision != entry.RegionRevision) count = 0;
                }
                cursor = entry.Sequence;
                headers[(int)(cursor % Capacity)] = entry;
                if (count < Capacity) ++count;
                if (!Matches(entry, revision, frame, body, source, generation, epoch)) continue;
                identity = entry;
                return RuntimeControlBindings.Ok;
            }
            return RuntimeControlBindings.NoData;
        }
    }

    // This handle is owned only by the new control table. Never pass it to HV_Runtime*.
    internal sealed class HumanVisionRuntimeControl
    {
        private readonly object gate = new object();
        private readonly RuntimeControlBindings api;
        private IntPtr controller;
        private ulong startRequest;
        private bool startSucceeded;
        private ulong pendingSnapshot;
        private bool closeRequested, released;
        private readonly int retirementSlot;
        private long nextCapabilitiesAt;
        private RuntimeCapabilitiesNative lastCapabilities;
        private string actualSource, actualImageService, actualBackend, fallbackReason;
        private bool usesGpuImageService;
        private IntPtr observationBuffer;
        private readonly ObservationIdentityReader copyReader = new ObservationIdentityReader();
        private readonly ObservationIdentityReader progressReader = new ObservationIdentityReader();
        private long activeRevision;
        internal RuntimeStatsV3Native LastStats { get; private set; }
        internal bool Released { get { lock (gate) return released; } }
        internal string LastError { get; private set; } = "";
        internal HumanVisionRuntimeControl(HumanVisionConfig config)
        {
            api = RuntimeControlBindings.Load();
            retirementSlot = NativeControllerRetirement.Reserve(this);
            IntPtr root = IntPtr.Zero, profile = IntPtr.Zero, library = IntPtr.Zero, url = IntPtr.Zero, codec = IntPtr.Zero;
            try {
                root = Utf8(config.RuntimeRoot); profile = Utf8(config.NativeProfile);
                var value = new RuntimeControllerConfigNative {
                    Size = (uint)Marshal.SizeOf<RuntimeControllerConfigNative>(), Version = 1,
                    Runtime = new RuntimeConfigNative { Size = (uint)Marshal.SizeOf<RuntimeConfigNative>(), Version = RuntimeBindings.Version,
                        Root = root, Profile = profile, People = config.MaxBodies },
                    ExecutionPolicy = (uint)config.ExecutionPolicy, RetirementTimeoutMs = 5000
                };
                var error = new StringBuilder(2048);
                int result = api.CreateDeferred(ref value, out controller, error, 2048);
                if (result != 0 || controller == IntPtr.Zero) throw new HumanVisionException("deferred runtime creation", result, error.ToString());
                if (config.NativeSource != null) {
                    var source = config.NativeSource;
                    library = Utf8(source.Library); url = Utf8(source.Url); codec = Utf8(source.HardwareCodec);
                    var native = new RuntimeSourceNative {
                        Size = (uint)Marshal.SizeOf<RuntimeSourceNative>(), Version = 1, Kind = 1,
                        Flags = source.Preview ? 1u : 0u, Library = library, Url = url, HardwareCodec = codec,
                        SourceId = source.SourceId, Width = source.Width, Height = source.Height,
                        TimeoutMs = source.TimeoutMs, ReconnectDelayMs = source.ReconnectDelayMs,
                        TransportTcp = source.Tcp ? 1u : 0u, RotationDegrees = source.RotationDegrees, MirrorX = source.Mirror ? 1u : 0u
                    };
                    Check(api.RequestSource(controller, ref native, out _), "native input binding");
                }
                Check(api.RequestStart(controller, out startRequest), "runtime start request");
                observationBuffer = Marshal.AllocHGlobal(ObservationIdentityReader.BatchSize * ObservationIdentityReader.ObservationBytes);
            }
            catch {
                if (controller != IntPtr.Zero) RequestClose();
                else { released = true; NativeControllerRetirement.Remove(retirementSlot, this); }
                throw;
            }
            finally {
                Free(root); Free(profile); Free(library); Free(url); Free(codec);
            }
        }
        private static IntPtr Utf8(string value)
        {
            if (string.IsNullOrEmpty(value)) return IntPtr.Zero;
            var bytes = Encoding.UTF8.GetBytes(value + "\0"); var pointer = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, pointer, bytes.Length); return pointer;
        }
        private static void Free(IntPtr value) { if (value != IntPtr.Zero) Marshal.FreeHGlobal(value); }
        private void Check(int result, string operation)
        {
            if (result == RuntimeControlBindings.Ok) return;
            var error = new StringBuilder(2048);
            if (controller != IntPtr.Zero && !released) api.GetDiagnostics(controller, error, 2048);
            LastError = error.Length == 0 ? "Invalid or unavailable native runtime control state." : error.ToString();
            throw new HumanVisionException(operation, result, LastError);
        }
        internal bool PollStarted(out string error)
        {
            lock (gate) {
                error = LastError;
                if (released || closeRequested) return false;
                // 每个控制器只提交一次启动请求。成功是该请求的终态，运行状态仍由 Copy 和统计提供。
                if (startSucceeded) { error = ""; return true; }
                var status = new RuntimeRequestStatusNative { Size = (uint)Marshal.SizeOf<RuntimeRequestStatusNative>(), Version = 1 };
                Check(api.GetRequestStatus(controller, startRequest, ref status), "runtime start status");
                if (status.Status == 2) { startSucceeded = true; error = ""; return true; }
                if (status.Status >= 3) error = LastError = status.Error;
                return false;
            }
        }
        internal bool SupportsPairedCopy => api.CopyPair != null;
        internal bool TryCopyPair(long sampleTime, IntPtr raw, IntPtr sampled, out RuntimePairNative pair)
        {
            lock (gate) {
                pair = new RuntimePairNative { Size = (uint)Marshal.SizeOf<RuntimePairNative>(), Version = 1 };
                if (released || closeRequested || api.CopyPair == null) return false;
                int result = api.CopyPair(controller, sampleTime, raw, sampled, 8, ref pair);
                if (result < 0) Check(result, "paired snapshot");
                if (result != RuntimeControlBindings.Ok || pair.Version != 1 ||
                    pair.Size != Marshal.SizeOf<RuntimePairNative>() || pair.RawCount > 8 || pair.SampledCount > 8 ||
                    pair.Progress.Version != 3 || pair.Progress.Size != Marshal.SizeOf<RuntimeStatsV3Native>()) return false;
                LastStats = pair.Progress;
                return true;
            }
        }
        internal int Copy(long sampleTime, IntPtr bodies, uint capacity, out uint written, ref RuntimeStatsNative stats)
        {
            lock (gate) {
                written = 0; if (released || closeRequested) return RuntimeControlBindings.NoData;
                int result = api.Copy(controller, sampleTime, bodies, capacity, out written, ref stats);
                if (result < 0) Check(result, "controller snapshot"); return result;
            }
        }
        internal void Submit(ref HVVideoFrameNative frame)
        { lock (gate) { if (released || closeRequested) throw new ObjectDisposedException(nameof(HumanVisionRuntimeControl)); Check(api.Submit(controller, ref frame), "controller input submission"); } }
        internal void SetRegions(HVRectNative[] regions, long revision)
        {
            lock (gate) {
                Check(api.SetRegions(controller, regions, (uint)regions.Length, revision), "controller regions");
                activeRevision = revision;
                copyReader.Invalidate();
                progressReader.Invalidate();
            }
        }
        internal bool TryGetStats(out RuntimeStatsV3Native stats)
        {
            lock (gate) {
                stats = new RuntimeStatsV3Native { Size = (uint)Marshal.SizeOf<RuntimeStatsV3Native>(), Version = 3 };
                if (released || closeRequested) return false;
                int status = api.GetStatsV3(controller, ref stats);
                if (status == RuntimeControlBindings.Busy || status == RuntimeControlBindings.NoData) return false;
                Check(status, "native progress"); LastStats = stats; return true;
            }
        }
        private int RefreshCapabilities(long now)
        {
            if (now < nextCapabilitiesAt && actualSource != null) return RuntimeControlBindings.Ok;
            var caps = new RuntimeCapabilitiesNative { Size = (uint)Marshal.SizeOf<RuntimeCapabilitiesNative>(), Version = 1 };
            int status = api.GetCapabilities(controller, ref caps);
            if (status != RuntimeControlBindings.Ok) return status;
            // 仍按原周期查询驱动能力。内容不变时复用字符串，避免 Unity 主线程周期性分配。
            if (actualSource == null || !lastCapabilities.HasSameText(ref caps)) {
                actualSource = caps.SourceText; actualImageService = caps.ImageServiceText;
                actualBackend = SemanticBackend(caps.BackendText); fallbackReason = caps.FallbackText;
                lastCapabilities = caps;
            }
            usesGpuImageService = caps.UsesGpuImageService != 0; nextCapabilitiesAt = now + 250000;
            return status;
        }
        internal bool TryGetProgress(out HumanVisionRuntimeProgress progress)
        {
            lock (gate) {
                progress = default;
                if (!TryGetStats(out var stats)) return false;
                long now = RuntimeBindings.HV_RuntimeClockUs();
                Check(RefreshCapabilities(now), "native capabilities");
                long capture = stats.Runtime.CaptureTimestampUs;
                RuntimeObservationHeaderNative identity = default;
                bool published = stats.Runtime.PublicationTimestampUs > 0 || stats.Runtime.SourceFrameId > 0;
                bool found = published && FindIdentity(progressReader, stats.Runtime.SourceFrameId, 0,
                    stats.SourceId, stats.Generation, stats.ConfigEpoch, out identity);
                if (!found && published) return false;
                progress = new HumanVisionRuntimeProgress {
                    SourceId = found ? identity.SourceId : stats.SourceId,
                    Generation = found ? identity.Generation : stats.Generation,
                    ConfigEpoch = found && stats.SourceId != 0 ? identity.ConfigEpoch : stats.ConfigEpoch,
                    FrameId = stats.Runtime.SourceFrameId, InputFrameId = stats.FrameId,
                    NativeInputFrames = stats.NativeInputFrames, NativeFreshFrames = stats.Runtime.FreshObservationFrames,
                    InputErrors = stats.InputErrors, RuntimeErrors = stats.RuntimeErrors, ResultOverruns = stats.JournalOverruns,
                    ResultAgeMicroseconds = stats.Runtime.FreshObservationFrames > 0 && capture > 0 && now >= capture ? now - capture : -1,
                    ActualSource = actualSource, ActualImageService = actualImageService, ActualBackend = actualBackend,
                    FallbackReason = fallbackReason, UsesGpuImageService = usesGpuImageService, State = stats.State,
                    Streaming = stats.State == 2 && stats.NativeInputFrames > 0,
                    ExecutionMode = stats.CapabilityLevel >= 3 ? "native" : "compatible",
                    CapabilityLevel = stats.CapabilityLevel >= 3 ? "IndependentPipeline" : stats.CapabilityLevel == 2 ? "IndependentInput" : "AsyncProcessing",
                    RegionRevision = identity.RegionRevision
                };
                return true;
            }
        }
        internal bool TryGetSourceProgress(out HumanVisionSourceProgress progress)
        {
            int status = ReadSourceProgress(out progress);
            if (status < 0) Check(status, "native source progress");
            return status == RuntimeControlBindings.Ok;
        }
        // 旧版 Windows CPU 图像服务用 NoData 表示缺少独立解码进度。Vulkan 上仍严格区分忙和缺帧。
        internal static int DecoderStatus(int status, string imageService) =>
            status == RuntimeControlBindings.NoData && imageService == "native-cpu-rgba" ? RuntimeControlBindings.Unsupported : status;
        internal int ReadSourceProgress(out HumanVisionSourceProgress progress)
        {
            lock (gate) {
                progress = default;
                if (released || closeRequested) return RuntimeControlBindings.NoData;
                if (api.GetSourceProgress == null) return RuntimeControlBindings.Unsupported;
                var value = new RuntimeSourceProgressNative { Size = (uint)Marshal.SizeOf<RuntimeSourceProgressNative>(), Version = 1 };
                int result = api.GetSourceProgress(controller, ref value);
                if (result == RuntimeControlBindings.NoData && RefreshCapabilities(RuntimeBindings.HV_RuntimeClockUs()) == RuntimeControlBindings.Ok)
                    return DecoderStatus(result, actualImageService);
                if (result == RuntimeControlBindings.Ok) progress = value.Managed;
                return result;
            }
        }
        internal int AttachLivePreview(ref RuntimeLiveConfigNative config, out RuntimeLiveBindingNative binding)
        {
            lock (gate) {
                binding = new RuntimeLiveBindingNative { Size = (uint)Marshal.SizeOf<RuntimeLiveBindingNative>(), Version = 1 };
                return released || closeRequested || api.AttachLivePreview == null ? RuntimeControlBindings.Unsupported
                    : api.AttachLivePreview(controller, ref config, ref binding);
            }
        }
        internal bool TryGetCanonicalIdentity(long frameId, long sequence, out RuntimeObservationHeaderNative identity)
        {
            lock (gate) {
                identity = default;
                return !released && !closeRequested &&
                    FindIdentity(copyReader, frameId, sequence, 0, 0, 0, out identity);
            }
        }
        private bool FindIdentity(ObservationIdentityReader reader, long frame, long body,
            ulong source, ulong generation, ulong epoch, out RuntimeObservationHeaderNative identity)
        {
            int status = reader.Find(api.ReadObservations, controller, observationBuffer, activeRevision,
                frame, body, source, generation, epoch, out identity);
            if (status == RuntimeControlBindings.NoData || status == RuntimeControlBindings.Busy) return false;
            Check(status, "canonical identity journal");
            return true;
        }
        private static string SemanticBackend(string backend)
        {
            if (string.IsNullOrEmpty(backend) || backend == "uninitialized") return null;
            if (backend.IndexOf("rknn", StringComparison.OrdinalIgnoreCase) >= 0) return "npu";
            if (backend.IndexOf("ncnn", StringComparison.OrdinalIgnoreCase) >= 0 || backend.IndexOf("directml", StringComparison.OrdinalIgnoreCase) >= 0 || backend.IndexOf("dml", StringComparison.OrdinalIgnoreCase) >= 0) return "gpu";
            if (backend.IndexOf("cpu", StringComparison.OrdinalIgnoreCase) >= 0 || backend.IndexOf("xnnpack", StringComparison.OrdinalIgnoreCase) >= 0) return "cpu";
            return null;
        }
        internal string Diagnostics
        {
            get { lock (gate) { if (released) return LastError; var text = new StringBuilder(4096); Check(api.GetDiagnostics(controller, text, 4096), "controller diagnostics"); return text.ToString(); } }
        }
        internal int CopyPreview(ulong after, IntPtr buffer, uint capacity, ref RuntimePreviewNative info)
        { lock (gate) { return released || closeRequested ? RuntimeControlBindings.NoData : api.CopyPreview(controller, after, buffer, capacity, ref info); } }
        internal int RequestSnapshot(out ulong request)
        {
            lock (gate) {
                request = 0; if (released || closeRequested) return RuntimeControlBindings.NoData;
                int result = api.RequestSnapshot(controller, out request);
                if (result == RuntimeControlBindings.Ok) pendingSnapshot = request;
                return result;
            }
        }
        internal int CopySnapshot(ulong request, IntPtr buffer, uint capacity, ref RuntimePreviewNative info)
        {
            lock (gate) {
                if (released || closeRequested) return RuntimeControlBindings.NoData;
                int result = api.CopySnapshot(controller, request, buffer, capacity, ref info);
                if (result == RuntimeControlBindings.Ok && pendingSnapshot == request) pendingSnapshot = 0;
                return result;
            }
        }
        internal int CancelSnapshot(ulong request)
        {
            lock (gate) {
                if (released || closeRequested) return RuntimeControlBindings.NoData;
                if (api.CancelSnapshot == null) return RuntimeControlBindings.Unsupported;
                int result = api.CancelSnapshot(controller, request);
                if ((result == RuntimeControlBindings.Ok || result == RuntimeControlBindings.NoData) && pendingSnapshot == request) pendingSnapshot = 0;
                return result;
            }
        }
        internal void RequestClose()
        {
            lock (gate) {
                if (released || closeRequested) return;
                if (pendingSnapshot != 0 && api.CancelSnapshot != null) {
                    // Cancellation only abandons the logical request. Native
                    // owners still retire its real image operation on close.
                    api.CancelSnapshot(controller, pendingSnapshot);
                }
                Check(api.RequestClose(controller, out _), "runtime close request"); closeRequested = true;
                pendingSnapshot = 0;
            }
        }
        internal bool PollRetired()
        {
            lock (gate) {
                if (released) return true;
                if (!closeRequested) return false;
                int result = api.TryRelease(controller);
                if (result == RuntimeControlBindings.Busy) return false;
                Check(result, "runtime retirement"); controller = IntPtr.Zero; released = true;
                if (observationBuffer != IntPtr.Zero) { Marshal.FreeHGlobal(observationBuffer); observationBuffer = IntPtr.Zero; }
                return true;
            }
        }
    }

    // Emergency disposal also progresses outside the Unity frame loop. The bounded
    // registry keeps native owners alive through main-thread stalls and scene unload.
    // Domain teardown may retain an unretired native owner until process exit; it
    // never forces a driver fence, unloads its library, or frees an uncertain handle.
    internal static class NativeControllerRetirement
    {
        private static readonly object gate = new object();
        private static readonly HumanVisionRuntimeControl[] owners = new HumanVisionRuntimeControl[64];
        private static readonly Timer timer = new Timer(Poll, null, 50, 50);
        internal static void RequestCloseAll()
        {
            lock (gate) foreach (var owner in owners) if (owner != null) {
                try { owner.RequestClose(); } catch { /* Keep ownership when a close request cannot be confirmed. */ }
            }
        }
        internal static int Reserve(HumanVisionRuntimeControl owner)
        {
            lock (gate) {
                for (int i = 0; i < owners.Length; i++) if (owners[i] == null) { owners[i] = owner; return i; }
                throw new InvalidOperationException("Native runtime retirement capacity is exhausted; wait for prior owners or restart after a terminal driver fault.");
            }
        }
        internal static void Remove(int index, HumanVisionRuntimeControl owner)
        { lock (gate) { if (owners[index] == owner) owners[index] = null; } }
        private static void Poll(object state)
        {
            lock (gate) for (int i = 0; i < owners.Length; i++) {
                var owner = owners[i]; if (owner == null) continue;
                try { if (owner.PollRetired()) owners[i] = null; }
                catch { /* Retain ownership. A failed query is never proof of retirement. */ }
            }
        }
    }
}
