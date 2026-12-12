using System;
using System.Runtime.InteropServices;
using System.Text;
using HumanVision.Interop;
using UnityEngine;
namespace HumanVision
{
    // All managed copies run on Unity's main thread. Native input, body and hand
    // workers are independent; no inference wait occurs in Submit/Poll.
    internal sealed class HumanVisionRuntimeSession : IHumanVisionSession
    {
        private static readonly int[] LegacyMap = {27,28,30,29,31,5,12,6,13,7,14,18,22,19,23,20,24};
        private static readonly int[] HandMap = {8,9,10,15,16,17};
        private HumanVisionConfig _config;
        private IntPtr _handle, _buffer;
        private HumanVisionRuntimeControl _control;
        private bool _closeRequested;
        private RuntimeObservationHeaderNative _identity;
        private int? _refreshedFrame;
        private HumanVisionAndroidGpuFrameBridge _gpuBridge;
        private RenderTexture _gpuSourceTexture;
        private RuntimeStatsNative _native;
        private RuntimeStatsV2Native _nativeV2;
        private readonly int[] _regions = new int[8];
        private long _lastHand, _submitted;
        private static readonly int HeaderBytes = Marshal.SizeOf<CanonicalHeaderNative>();
        private static readonly int JointBytes = Marshal.SizeOf<CanonicalJointNative>();
        private static readonly int BodyBytes = HeaderBytes + 32 * JointBytes;
        public int MaxBodies => _config.MaxBodies;
        public HumanVisionBody[] Bodies { get; } = AllocateBodies();
        internal HumanVisionBody[] SampledBodies { get; } = AllocateBodies();
        internal int SampledCount { get; private set; }
        public int BodyCount { get; private set; }
        public long ResultSequence => _native.BodySequence;
        public long SourceFrameId => _native.Frame;
        public long SourceTimestampUs => _native.Timestamp;
        public HumanVisionStats Stats { get; private set; }
        internal float HandFps => _native.HandFps;
        internal string ProfileId => _config.Profile;
        internal RuntimeStatsV2Native StatsV2 => _nativeV2;
        internal bool UsesIndependentInput => _control != null && _config.NativeSource != null;
        internal bool TryGetSourceProgress(out HumanVisionSourceProgress progress) {
            progress = default; return _control != null && _control.TryGetSourceProgress(out progress);
        }
        internal int AttachLivePreview(ref RuntimeLiveConfigNative config, out RuntimeLiveBindingNative binding) {
            binding = default; return _control != null ? _control.AttachLivePreview(ref config, out binding) : RuntimeControlBindings.Unsupported;
        }
        internal Vector2Int IndependentInputSize => _control != null && _control.TryGetStats(out var stats) && stats.NativeInputFrames > 0
            ? new Vector2Int((int)stats.AnalysisWidth, (int)stats.AnalysisHeight) : Vector2Int.zero;
        internal Vector2Int IndependentDecodedSize => TryGetSourceProgress(out var source)
            ? new Vector2Int((int)source.SourceWidth, (int)source.SourceHeight) : _control != null && _control.TryGetStats(out var stats)
                ? new Vector2Int((int)stats.SourceWidth, (int)stats.SourceHeight) : Vector2Int.zero;
        internal bool TryGetNativeInputState(out uint state, out ulong frames) {
            state = 0; frames = 0; if (_control == null || !_control.TryGetStats(out var stats)) return false;
            state = stats.State; frames = stats.NativeInputFrames; return true;
        }
        internal bool PollInitialization(out string error) { error = ""; return _control == null || _control.PollStarted(out error); }
        internal bool TryGetRuntimeProgress(out HumanVisionRuntimeProgress progress) {
            progress = default; if (_control == null || !_control.TryGetProgress(out progress)) return false;
            return true;
        }
        // 仅供 SDK 内部输入计数使用，公开进度、结果年龄和身份查询仍即时读取。
        internal static bool CanReuseAdmission(in RuntimeStatsV3Native stats, in HumanVisionSourceProgress source,
            in RuntimeObservationHeaderNative result)
        {
            if (stats.State != 2 || stats.NativeInputFrames == 0 || stats.SourceId == 0) return false;
            // Windows 等未提供解码进度的输入仍可使用本次轮询的已接收帧号。
            if (source.SourceId != 0 && (!source.Streaming || stats.SourceId != source.SourceId ||
                stats.Generation != source.Generation || stats.ConfigEpoch != source.ConfigEpoch)) return false;
            if (stats.Runtime.SourceFrameId == 0 && stats.Runtime.FreshObservationFrames == 0) return true;
            return result.Size != 0 && result.FrameId == stats.Runtime.SourceFrameId &&
                result.SourceId == stats.SourceId && result.Generation == stats.Generation && result.ConfigEpoch == stats.ConfigEpoch;
        }
        internal bool TryGetAdmittedFrame(int frame, in HumanVisionSourceProgress source,
            out ulong sourceId, out ulong generation, out ulong frameId)
        {
            sourceId = generation = frameId = 0;
            if (_control == null || _closeRequested) return false;
            var stats = _control.LastStats;
            if (HasManagerStats(frame) && CanReuseAdmission(in stats, in source, in _identity)) {
                sourceId = stats.SourceId; generation = stats.Generation; frameId = stats.FrameId;
                return true;
            }
            if (!TryGetRuntimeProgress(out var progress) || !progress.Streaming) return false;
            if (source.Streaming && (progress.SourceId != source.SourceId ||
                progress.Generation != source.Generation || progress.ConfigEpoch != source.ConfigEpoch)) return false;
            sourceId = progress.SourceId; generation = progress.Generation; frameId = progress.InputFrameId;
            return true;
        }
        internal ulong ResultSourceId => _identity.SourceId;
        internal ulong ResultGeneration => _identity.Generation;
        internal ulong ResultConfigEpoch => _identity.ConfigEpoch;
        internal int CopyNativePreview(ulong after, IntPtr pixels, uint capacity, ref RuntimePreviewNative info) =>
            _control == null ? RuntimeControlBindings.Unsupported : _control.CopyPreview(after, pixels, capacity, ref info);
        internal int RequestNativeSnapshot(out ulong request) {
            request = 0; return _control == null ? RuntimeControlBindings.Unsupported : _control.RequestSnapshot(out request);
        }
        internal int CopyNativeSnapshot(ulong request, IntPtr pixels, uint capacity, ref RuntimePreviewNative info) =>
            _control == null ? RuntimeControlBindings.Unsupported : _control.CopySnapshot(request, pixels, capacity, ref info);
        internal int CancelNativeSnapshot(ulong request) =>
            _control == null ? RuntimeControlBindings.Unsupported : _control.CancelSnapshot(request);
        internal void RecordSourceArrival(bool rateLimited)
        {
            if (_control != null) return;
            _refreshedFrame = null;
            Check(RuntimeBindings.HV_RuntimeRecordSourceFrameV2(_handle, rateLimited ? 1u : 0u), "source diagnostics");
        }
        internal void SetCaptureProvenance(uint provenance)
        {
            if (_control != null) return;
            _refreshedFrame = null;
            Check(RuntimeBindings.HV_RuntimeSetCaptureProvenanceV2(_handle, provenance), "capture provenance");
        }
        internal bool UsesGpuFrames => _control == null && HumanVisionAndroidFrameRoute.UsesGpu(_config.Profile);
        internal string Diagnostics {
            get { if (_control != null) return _control.Diagnostics; var text = new StringBuilder(4096); Check(RuntimeBindings.HV_RuntimeGetDiagnostics(_handle, text, 4096), "diagnostics"); return "Android mode: " + _config.Profile + "; input: " + (UsesGpuFrames ? "GPU" : "CPU") + "\n" + (_gpuBridge == null ? "" : _gpuBridge.Diagnostics + "\n") + text; }
        }
        internal HumanVisionRuntimeSession(HumanVisionConfig config) : this(config, config == null ? null : config.Profile)
        {
        }
        internal HumanVisionRuntimeSession(HumanVisionConfig config, string profileId)
        {
            _config = config.Clone(); _config.Profile = profileId; _config.Validate();
            if (HeaderBytes != 72 || JointBytes != 48) throw new InvalidOperationException("Unsupported canonical ABI layout.");
            _buffer = Marshal.AllocHGlobal(BodyBytes * 8);
            try {
                if (_config.ExecutionPolicy != HumanVisionExecutionPolicy.CompatibleUnityInput) _control = new HumanVisionRuntimeControl(_config);
                else { _handle = Create(_config); if (UsesGpuFrames) _gpuBridge = new HumanVisionAndroidGpuFrameBridge(_handle); }
            } catch { Dispose(); throw; }
        }
        private static HumanVisionBody[] AllocateBodies()
        { var bodies = new HumanVisionBody[8]; for (int i = 0; i < 8; i++) bodies[i] = new HumanVisionBody(); return bodies; }
        private static IntPtr Utf8(string text)
        { byte[] bytes = Encoding.UTF8.GetBytes(text + "\0"); var ptr = Marshal.AllocHGlobal(bytes.Length); Marshal.Copy(bytes, 0, ptr, bytes.Length); return ptr; }
        private static IntPtr Create(HumanVisionConfig config)
        {
            IntPtr root = Utf8(config.RuntimeRoot), profile = IntPtr.Zero;
            try {
                profile = Utf8(config.Profile);
                var native = new RuntimeConfigNative { Size = (uint)Marshal.SizeOf<RuntimeConfigNative>(), Version = RuntimeBindings.Version, Root = root, Profile = profile, People = config.MaxBodies };
                var error = new StringBuilder(2048);
                int result = RuntimeBindings.HV_RuntimeCreate(ref native, out var handle, error, 2048);
                if (result != 0) throw new HumanVisionException("runtime initialization", result, error.ToString());
                return handle;
            } finally { Marshal.FreeHGlobal(root); if (profile != IntPtr.Zero) Marshal.FreeHGlobal(profile); }
        }
        private void Check(int result, string operation)
        {
            if (result == 0) return;
            var error = new StringBuilder(2048); RuntimeBindings.HV_RuntimeGetError(_handle, error, 2048);
            throw new HumanVisionException(operation, result, error.Length > 0 ? error.ToString() : "Invalid runtime argument or state.");
        }
        public bool SubmitFrame(IntPtr data, int width, int height, int strideBytes, HumanVisionPixelFormat format, long frameId, long timestampUs, int bytes)
        {
            if (UsesIndependentInput) throw new InvalidOperationException("The native input already owns this session. Unity frame submission would create a second producer.");
            if (UsesGpuFrames) throw new InvalidOperationException("android-ncnn-vulkan accepts GPU textures only; CPU frame submission is disabled.");
            var frame = new HVVideoFrameNative { StructSize = NativeBindings.VideoFrameSize, Data = data, Width = width, Height = height,
                StrideBytes = strideBytes, PixelFormat = (HVPixelFormat)format, FrameId = frameId, TimestampUs = timestampUs, DataBytes = bytes };
            _refreshedFrame = null;
            if (_control != null) _control.Submit(ref frame); else Check(RuntimeBindings.HV_RuntimeSubmit(_handle, ref frame), "frame submission"); _submitted++; return true;
        }
        internal void BeginGpuSourceLease(RenderTexture texture)
        {
            _gpuBridge?.Begin(texture);
            if (_gpuBridge != null) _gpuSourceTexture = texture;
        }
        internal void EndGpuSourceLease()
        {
            _gpuBridge?.End();
            _gpuSourceTexture = null;
        }
        internal bool TryRetireGpuSourceCopies(out HumanVisionAndroidSourceRetirement retirement)
        {
            retirement = null;
            if (_gpuBridge == null) return true;
            if (!_gpuBridge.TryRetireSourceCopies(out retirement)) return false;
            _gpuSourceTexture = null;
            return true;
        }
        internal bool SubmitGpuFrame(RenderTexture texture, int rotationDegrees, bool mirrored, long frameId, long timestampUs)
        {
            if (_gpuBridge == null) throw new InvalidOperationException("The selected Android runtime mode does not accept GPU frames.");
            bool accepted = _gpuBridge.Submit(texture, rotationDegrees, mirrored, frameId, timestampUs);
            if (accepted) { ++_submitted; _refreshedFrame = null; }
            return accepted;
        }
        public bool PollLatestResult() => PollCore(null);
        internal bool PollForManager(int frame) => PollCore(frame);
        private bool PollCore(int? frame)
        {
            _refreshedFrame = null;
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
            using var tracePoll = new Stage0Diagnostics.Scope(2);
#endif
            if (_closeRequested) return false;
            if (_control != null && !_control.PollStarted(out var initializationError)) {
                if (!string.IsNullOrEmpty(initializationError)) throw new InvalidOperationException(initializationError);
                return false;
            }
            long previous = _native.BodySequence;
            var previousStats = _native;
            _native.Size = (uint)Marshal.SizeOf<RuntimeStatsNative>(); _native.Version = RuntimeBindings.Version;
            uint count;
            if (_control != null) { if (_control.Copy(0, _buffer, 8, out count, ref _native) != 0) return false; }
            else Check(RuntimeBindings.HV_RuntimeCopy(_handle, 0, _buffer, 8, out count, ref _native), "raw snapshot");
            if (_control != null && _native.BodySequence > 0) {
                // 切区会保留旧序号。新修订还未发布时，不为已失效的快照追读日志。
                if (_identity.Size == 0 && _native.BodySequence == previous) { _native = previousStats; return false; }
                if (!_control.TryGetCanonicalIdentity(_native.Frame, _native.BodySequence, out var identity)) { _native = previousStats; return false; }
                _identity = identity;
            }
            bool changed = previous != _native.BodySequence || _lastHand != _native.HandSequence;
            BodyCount = (int)count; CopyBodies(Bodies, BodyCount, true); _lastHand = _native.HandSequence;
            var sampledStats = _native;
            // CPU observations use native steady-clock microseconds. GPU keeps its existing sampling route.
            long sampleTimeUs = UsesGpuFrames ? (long)(Time.realtimeSinceStartupAsDouble * 1000000) : RuntimeBindings.HV_RuntimeClockUs();
            if (!UsesGpuFrames && sampleTimeUs < 0) throw new InvalidOperationException("Invalid runtime monotonic sample clock.");
            if (_control != null) _control.Copy(sampleTimeUs, _buffer, 8, out count, ref sampledStats);
            else Check(RuntimeBindings.HV_RuntimeCopy(_handle, sampleTimeUs, _buffer, 8, out count, ref sampledStats), "sampled snapshot");
            SampledCount = (int)count; CopyBodies(SampledBodies, SampledCount, false);
            RefreshStatsCore(frame);
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
            if (_control != null && _identity.BodySequence > 0)
                Stage0Diagnostics.Mark(12, 0, _identity.SourceId, _identity.Generation, _identity.FrameId,
                    _identity.BodySequence, _native.HandSequence, unchecked((long)_identity.ConfigEpoch), _identity.RegionRevision);
#endif
            return changed;
        }
        private unsafe void CopyBodies(HumanVisionBody[] target, int count, bool assignments)
        {
            for (int i = 0; i < count; i++) {
                byte* address = (byte*)_buffer + i * BodyBytes;
                var header = *(CanonicalHeaderNative*)address; var body = target[i];
                body.StableTrackId = header.TrackId; body.TrackId = checked((int)header.TrackId);
                body.ObservationTimestampUs = header.Timestamp; body.RegionIndex = header.Region;
                body.BoundingBoxPixels = new Rect(header.Box.X, header.Box.Y, header.Box.Width, header.Box.Height); body.DetectionConfidence = header.Confidence;
                if (assignments) _regions[i] = header.Region;
                for (int j = 0; j < 32; j++) {
                    var point = *(CanonicalJointNative*)(address + HeaderBytes + j * JointBytes);
                    var position = new HumanVisionJoint(new Vector2(point.X, point.Y), new Vector2(point.NX, point.NY), point.Confidence, point.Valid != 0, point.Derived != 0);
                    body.CanonicalJoints[j] = new HumanVisionCanonicalJoint(position, point.Timestamp, point.PredictionMs);
                }
                for (int j = 0; j < LegacyMap.Length; j++) body.Joints[j] = body.CanonicalJoints[LegacyMap[j]].Position;
                for (int j = 0; j < HandMap.Length; j++) body.HandJoints[j] = body.CanonicalJoints[HandMap[j]].Position;
            }
        }
        public void SetRegions(Rect[] regions, long revision)
        {
            var native = new HVRectNative[regions.Length];
            for (int i = 0; i < regions.Length; i++) native[i] = new HVRectNative { X=regions[i].x,Y=regions[i].y,Width=regions[i].width,Height=regions[i].height };
            _refreshedFrame = null;
            if (_control != null) _control.SetRegions(native, revision);
            else Check(RuntimeBindings.HV_RuntimeSetRegions(_handle, native, (uint)native.Length, revision), "region configuration");
            BodyCount = SampledCount = 0; _native.Revision = revision;
            _identity = default;
            _native.Frame = _native.Timestamp = 0;
        }
        public bool CopyRegions(long sequence, int[] indices, out long revision)
        { revision = _native.Revision; if (sequence != ResultSequence || indices.Length < BodyCount) return false; Array.Copy(_regions, indices, BodyCount); return true; }
        internal bool SubmitUnifiedGpuFrame(Texture preview,RenderTexture target,in HumanVision.Input.HumanVisionTextureFrame frame,
            long timestampUs,HumanVisionAndroidFrameCopyFence fence) {
            if(_gpuBridge==null)throw new InvalidOperationException("The selected runtime does not accept GPU input.");
            bool accepted=_gpuBridge.SubmitCopy(preview,target,in frame,timestampUs,fence);
            if (accepted) { ++_submitted; _refreshedFrame = null; }
            return accepted;
        }
        public void RefreshStats() => RefreshStatsCore(null);
        internal bool HasManagerStats(int frame) => !_closeRequested && _refreshedFrame == frame &&
            (_control == null || _control.LastStats.State == 2);
        internal bool RefreshForManager(int frame) => !HasManagerStats(frame) && RefreshStatsCore(frame);
        private bool RefreshStatsCore(int? frame)
        {
            _refreshedFrame = null;
            if (_closeRequested) return false;
#if HV_STAGE0_TRACE && UNITY_ANDROID && !UNITY_EDITOR
            using var traceRefresh = new Stage0Diagnostics.Scope(3);
#endif
            long submitted = _submitted;
            if (_control != null) {
                if (!_control.TryGetStats(out var stats)) return false;
                _nativeV2 = stats.Runtime;
                if (UsesIndependentInput) submitted = stats.NativeInputFrames > (ulong)long.MaxValue ? long.MaxValue : (long)stats.NativeInputFrames;
            } else
            {
                _nativeV2.Size = (uint)Marshal.SizeOf<RuntimeStatsV2Native>(); _nativeV2.Version = 2;
                Check(RuntimeBindings.HV_RuntimeGetStatsV2(_handle, ref _nativeV2), "V2 runtime stats");
            }
            Stats = new HumanVisionStats(0, _native.BodyFps, _native.PreprocessMs, _native.InferenceMs, _native.PostprocessMs,
                _native.PreprocessMs + _native.InferenceMs + _native.PostprocessMs, submitted, _native.BodySequence, _native.Dropped);
            if (_control == null || _control.LastStats.State == 2) _refreshedFrame = frame;
            return true;
        }
        public void ReconfigureMaxBodies(int maxBodies)
        {
            if (maxBodies == MaxBodies) return;
            if (_control != null) throw new InvalidOperationException("Native capacity changes require asynchronous full SDK initialization. The active session is retained.");
            if (HumanVisionAndroidAccelerationSelection.IsNeuralProfile(ProfileId))
                throw new InvalidOperationException("Neural capacity changes require asynchronous initialization. Use HumanVisionSdk.Initialize with updated full options; the current session is retained.");
            var updated = _config.Clone(); updated.MaxBodies = maxBodies; updated.Validate();
            RenderTexture activeGpuSource = _gpuSourceTexture;
            IntPtr replacement = Create(updated);
            HumanVisionAndroidGpuFrameBridge replacementBridge;
            try { replacementBridge = UsesGpuFrames ? new HumanVisionAndroidGpuFrameBridge(replacement) : null; }
            catch { RuntimeBindings.HV_RuntimeDestroy(replacement); throw; }
            try { _gpuBridge?.Dispose(); }
            catch { replacementBridge?.Dispose(); RuntimeBindings.HV_RuntimeDestroy(replacement); throw; }
            _refreshedFrame = null;
            RuntimeBindings.HV_RuntimeDestroy(_handle); _handle = replacement; _config = updated;
            _gpuBridge = replacementBridge;
            _gpuSourceTexture = null;
            if (_gpuBridge != null && activeGpuSource != null) BeginGpuSourceLease(activeGpuSource);
            BodyCount = SampledCount = 0; _native = default; _lastHand = 0;
        }
        public void Dispose()
        { RequestClose();
          if (_handle != IntPtr.Zero) { _gpuBridge?.Dispose(); RuntimeBindings.HV_RuntimeDestroy(_handle); _handle = IntPtr.Zero; _gpuBridge = null; _gpuSourceTexture = null; }
          _control = null;
          if (_buffer != IntPtr.Zero) { Marshal.FreeHGlobal(_buffer); _buffer = IntPtr.Zero; } }
        internal bool UsesDeferredControl => _control != null;
        internal void RequestClose() { _closeRequested = true; _control?.RequestClose(); }
        internal bool TryCompleteClose() { if (_control != null && !_control.PollRetired()) return false; Dispose(); return true; }
    }
}
