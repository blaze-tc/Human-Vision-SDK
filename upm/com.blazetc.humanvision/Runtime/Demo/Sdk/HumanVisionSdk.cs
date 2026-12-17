using System;
using System.Collections;
using System.Threading.Tasks;
using HumanVision.Demo;
using HumanVision.Input;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Scripting;

namespace HumanVision
{
    /// <summary>
    /// 直接挂载即可使用的 SDK 总控。所有 API 在 Unity 主线程调用。
    /// 人员 index 为可能有空位的稳定槽位；世界坐标是配置平面的映射，不是测量深度。
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu("Human Vision/Human Vision SDK")]
    public sealed class HumanVisionSdk : MonoBehaviour
    {
        /// <summary>托管 SDK 版本，便于区分实机日志对应的发布包。</summary>
        public const string Version = "0.4.5";
        [SerializeField, Tooltip("场景配置资产。留空使用项目默认资产，没有项目默认资产时使用内嵌参数。")]
        private HumanVisionSdkPreset configurationAsset;
        private bool configurationLoaded;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        private WindowsVideoNative windowsVideo;
        private string windowsFallback;
        public string WindowsVideoDiagnostics => source is HumanVisionNativeFrameSource video
            ? video.WindowsStatus() : windowsVideo?.Status ?? windowsFallback ?? "";

        /// <summary>安全切换 Windows 视频设备。新输入失败时恢复上次运行配置，保留失败诊断。</summary>
        public IEnumerator SwitchWindowsVideo(WindowsVideoSettings requested)
        {
            if (Busy || !IsRunning || requested == null || !(source is HumanVisionNativeFrameSource)) yield break;
            var previous = ActiveConfiguration;
            var next = previous.Clone();
            next.WindowsVideo = requested.Clone();
            yield return Initialize(next);
            if (State != HumanVisionSdkState.Error || !isActiveAndEnabled) yield break;
            Debug.LogWarning("Windows 视频切换失败，恢复原配置。" + LastError);
            yield return Initialize(previous);
        }
#endif
        private HumanVisionSdkOptions ConfiguredOptions {
            get {
                if (!configurationLoaded) {
                    var preset = configurationAsset != null ? configurationAsset : HumanVisionSdkPreset.LoadProjectDefault();
                    if (preset != null) options = preset.CreateOptions();
                    configurationLoaded = true;
                }
                return options;
            }
        }
        /// <summary>显式绑定的场景配置资产。空值使用项目默认资产。只能在未初始化且不忙时替换。</summary>
        public HumanVisionSdkPreset ConfigurationAsset {
            get => configurationAsset;
            set {
                if (Busy || IsInitialized) throw new InvalidOperationException("请先停止 SDK 再替换配置资产。");
                configurationAsset = value; configurationLoaded = false; active = null;
            }
        }
        /// <summary>当前 RGB 模型不输出可测量的三维人体深度；World 查询是二维关节到 Unity 平面的映射。</summary>
        public bool SupportsMetric3D => false;
        [Header("启动与输入"), SerializeField] private HumanVisionSdkOptions options = new HumanVisionSdkOptions();
        [SerializeField, Tooltip("进入 Play Mode 后自动准备 Runtime 并打开配置输入。")] private bool initializeOnStart = true;
        [Header("屏幕与世界坐标"), SerializeField, Tooltip("可选实际视频 RawImage 的 RectTransform；留空为整个屏幕。")] private RectTransform screenTarget;
        [SerializeField, Tooltip("世界平面中心与朝向；留空使用总控自身 Transform。")] private Transform worldPlane;
        [SerializeField, Tooltip("世界平面的宽高，单位为 Unity 世界单位。")] private Vector2 worldPlaneSize = Vector2.one;

        private HumanVisionManager manager;
        private VideoPlayerFrameSource bridge;
        private IHumanVisionFrameSource source;
        private readonly HumanVisionObservedRate publicationRate = new HumanVisionObservedRate();
        private readonly HumanVisionObservedRate analysisPublicationRate = new HumanVisionObservedRate();
        private readonly HumanVisionObservedRate resultRate = new HumanVisionObservedRate();
        private HumanVisionSdkLifetime host, retirement;
        private HumanVisionSdkOptions active;
        private HumanVisionSkeletonQueries raw, sampled;
        private long revision, minimumSequence, pendingResult;
        private int pendingFrame, sampleFrame = -1;
        private int operation;
        private bool acceptResults, sourceFresh, stopAfterRetirement;
        private ulong sourceId, sourceGeneration;
        private readonly long[] previousIds = new long[8];
        private readonly HumanVisionRegionOccupancy[] previousOccupancy = new HumanVisionRegionOccupancy[8];
        private readonly HumanVisionCanonicalJoint[] copyScratch = new HumanVisionCanonicalJoint[32];
        private readonly Vector3[] corners = new Vector3[4];
        private string preparedRoot;
        private AnalysisContract activeContract;
        private RtspStreamSelector.Selection selectedRtspStream;
        private HumanVisionSdkQualityCapabilities qualityCapabilities;
        private string qualityRoot;
        private int qualityCapacity;
        private HumanVisionStagedInitialization<HumanVisionRuntimeSession> initialization;

        /// <summary>
        /// 本次初始化成功且配置已经提交后通知，回调内可读取 Configuration / ActiveConfiguration。
        /// 只准备 Runtime 时状态为 Ready；要求自动开启输入时等待实际 Streaming 后通知。
        /// 初始化或输入启动失败不触发此成功事件，错误见 LastError / ErrorOccurred。
        /// </summary>
        public event Action Initialized;
        /// <summary>新原始识别结果通知，包括明确无人结果；不因插值/轮询重复触发。</summary>
        public event Action<long> ResultUpdated;
        /// <summary>有效参与者进入槽位，参数为 index、稳定 ID。</summary>
        public event Action<int, long> UserEntered;
        /// <summary>参与者离开或结果过期，参数为原 index、稳定 ID。</summary>
        public event Action<int, long> UserExited;
        /// <summary>区域的未知/无人/有人状态变化。</summary>
        public event Action<int, HumanVisionRegionOccupancy> RegionOccupancyChanged;
        /// <summary>输入和 Runtime 已安全释放后通知。</summary>
        public event Action Stopped;
        /// <summary>可处理的错误文本；调用 Try 方法失败时也可读取 LastError。</summary>
        public event Action<string> ErrorOccurred;
        /// <summary>当前生命周期状态。</summary>
        public HumanVisionSdkState State { get; private set; } = HumanVisionSdkState.Stopped;
        /// <summary>正在初始化、打开输入或安全停止；此时不能重复提交应用。</summary>
        public bool Busy => State == HumanVisionSdkState.Preparing || State == HumanVisionSdkState.Opening || State == HumanVisionSdkState.Stopping;
        /// <summary>Runtime 会话存在。</summary>
        public bool IsInitialized => manager != null && manager.IsInitialized;
        /// <summary>输入实际处于 Streaming，不表示本帧一定识别到人。</summary>
        public bool IsRunning => (State == HumanVisionSdkState.Running || State == HumanVisionSdkState.Preparing) && source != null && source.State == InputSourceState.Streaming;
        /// <summary>当前输入来源匹配且原始结果仍在时效范围内。</summary>
        public bool HasFreshResult => acceptResults && sourceFresh && raw != null && raw.HasFreshResult(NowUs);
        /// <summary>最近错误；成功应用后清除。</summary>
        public string LastError { get; private set; } = "";
        /// <summary>当前可编辑配置的副本。</summary>
        public HumanVisionSdkOptions Configuration => (active ?? ConfiguredOptions).Clone();
        /// <summary>已经成功应用的配置副本；尚未应用时为 null。</summary>
        public HumanVisionSdkOptions ActiveConfiguration => active?.Clone();
        /// <summary>输入当前状态。</summary>
        public InputSourceState InputState => source?.State ?? InputSourceState.Stopped;
        /// <summary>最近统计信息；统计与输入/渲染 FPS 不等价。</summary>
        public HumanVisionStats Stats => manager != null ? manager.Stats : default;
        /// <summary>最近约一秒主线程观测到的不同输入发布帧/秒；停止、换源时清零。</summary>
        public double InputPublicationFps => publicationRate.Rate;
        /// <summary>最近约一秒的识别输入发布帧率。支持解码分路时独立于预览。</summary>
        public double AnalysisInputPublicationFps => SeparateAnalysisSource != null ? analysisPublicationRate.Rate : publicationRate.Rate;
        /// <summary>最近约一秒被 SDK 接受的新来源帧结果/秒，含明确无人结果；不是逐人骨骼或渲染帧率。</summary>
        public double FreshResultFps => resultRate.Rate;
        /// <summary>当前实际 Runtime 配置和诊断字符串，用于实机日志；尚未初始化时为空。</summary>
        public string RuntimeProfile => manager != null && manager.IsInitialized ? manager.ActiveRuntimeProfile : "";
        public string RuntimeDiagnostics {
            get {
                if (manager == null || !manager.IsInitialized) return retirement?.RetirementDiagnostics ?? "";
                string runtime = manager.RuntimeDiagnostics;
                return source is HumanVisionNativeFrameSource native ? native.AppendLiveDiagnostics(runtime) : runtime;
            }
        }
        /// <summary>Read native counters immediately; this does not submit, infer, or publish a result.</summary>
        [Preserve]
        public bool TryGetRuntimeProgress(out HumanVisionRuntimeProgress progress) {
            progress = default; return manager != null && manager.TryGetRuntimeProgress(out progress);
        }
        public bool TryGetSourceProgress(out HumanVisionSourceProgress progress) {
            progress = default; bool available = manager != null && manager.TryGetSourceProgress(out progress);
            if (available && !string.IsNullOrEmpty(PreviewError)) progress.LiveAvailable = false;
            return available;
        }
        /// <summary>Optional preview-channel error; does not imply analysis/source failure.</summary>
        public string PreviewError {
            get {
                string error = source is HumanVisionNativeFrameSource native ? native.PreviewError :
                    source is RtspFrameSource rtsp && rtsp.State == InputSourceState.Error ? rtsp.LastError : "";
                return string.IsNullOrEmpty(error) ? "" : "Original-resolution RTSP preview is unavailable: " + error;
            }
        }
        /// <summary>Actual native analysis transport size, or zero before its first valid input.</summary>
        public Vector2Int IndependentInputSize => manager != null ? manager.IndependentInputSize : Vector2Int.zero;
        /// <summary>当前 RTSP 码流的公开标签。标准路径分为主、辅、第三流，标签不包含登录信息。</summary>
        public string SelectedRtspStreamLabel => RtspStreamSelector.StreamLabel(selectedRtspStream.Address);
        /// <summary>连接前探测到的编码尺寸；尚未探测或未返回尺寸时为零。预览尺寸以已发布的输入帧为准。</summary>
        public Vector2Int SelectedRtspStreamSize => selectedRtspStream.Size;
        /// <summary>Android RTSP 硬解报告的输入尺寸，尚未建立或不可用时为零。</summary>
        public Vector2Int RtspDecodedInputSize => manager != null && manager.UsesIndependentInput ? manager.IndependentDecodedSize :
            source is RtspFrameSource rtsp ? rtsp.DecodedInputSize : Vector2Int.zero;
        /// <summary>实际成功应用的语义加速器；请求失败时保持旧值。</summary>
        public HumanVisionAccelerationMode ActiveAccelerationMode => IsInitialized
            ? HumanVisionAndroidAccelerationSelection.IsNeuralProfile(RuntimeProfile) ? HumanVisionAccelerationMode.Neural
                : HumanVisionAndroidAccelerationSelection.IsCpuProfile(RuntimeProfile) || SharedRecognitionSettings.IsDesktopCpu(RuntimeProfile) ? HumanVisionAccelerationMode.Cpu : HumanVisionAccelerationMode.Graphics
            : active?.AccelerationMode ?? HumanVisionAccelerationMode.Graphics;
        /// <summary>当前使用的资源目录与实际模型包；输入采集尺寸与模型尺寸分别记录。</summary>
        public string RuntimeRootPath => preparedRoot ?? "";
        public string ActiveModelPack => IsInitialized ? activeContract?.ModelPackId ?? "" : "";
        public Vector2Int AnalysisInputSize => IsInitialized && activeContract != null ? new Vector2Int(activeContract.PoseWidth, activeContract.PoseHeight) : Vector2Int.zero;
        /// <summary>Actual dimensions of the latest successfully submitted recognition frame, or zero while unavailable.</summary>
        public Vector2Int SubmittedAnalysisInputSize => IsRunning && manager != null && manager.UsesIndependentInput ? manager.IndependentInputSize :
            IsRunning && bridge != null ? bridge.SubmittedAnalysisInputSize : Vector2Int.zero;
        /// <summary>原始结果序号。</summary>
        public long ResultSequence => raw?.Sequence ?? 0;
        /// <summary>来源帧 ID；未初始化为 -1。</summary>
        public long SourceFrameId => raw?.FrameId ?? -1;
        /// <summary>来源观测时间，单位微秒；CPU 使用 Runtime 单调时钟，GPU 使用 Unity 单调时钟。请用 ResultAgeMilliseconds 获取年龄。</summary>
        public long SourceTimestampUs => raw?.Timestamp ?? 0;
        /// <summary>当前结果年龄，毫秒；没有有效当前结果时为正无穷。</summary>
        public double ResultAgeMilliseconds => HasFreshResult ? (NowUs - SourceTimestampUs) / 1000d : double.PositiveInfinity;
        /// <summary>修改屏幕坐标使用的实际图像矩形。</summary>
        public RectTransform ScreenTarget { get => screenTarget; set => screenTarget = value; }
        /// <summary>修改世界映射中心与朝向。</summary>
        public Transform WorldPlane { get => worldPlane; set => worldPlane = value; }
        /// <summary>修改世界映射宽高；无效尺寸使世界位置查询失败。</summary>
        public Vector2 WorldPlaneSize { get => worldPlaneSize; set => worldPlaneSize = value; }
        /// <summary>是否在 Start 自动启动；自行调用 Initialize 时可关闭。</summary>
        public bool InitializeOnStart { get => initializeOnStart; set => initializeOnStart = value; }
        internal HumanVisionManager RuntimeManager => manager;
        internal VideoPlayerFrameSource FrameBridge => bridge;
        internal bool CaptureRuntimeViewFrames { get; set; }
        private bool runtimeViewCaptureEnabled = true;
        internal bool RuntimeViewCaptureEnabled {
            get => runtimeViewCaptureEnabled;
            set {
                runtimeViewCaptureEnabled = value;
                if (bridge != null) bridge.RuntimeViewCaptureEnabled = value;
            }
        }
        private bool captureAnalysisRuntimeViewFrames;
        internal bool CaptureAnalysisRuntimeViewFrames {
            get => captureAnalysisRuntimeViewFrames;
            set {
                captureAnalysisRuntimeViewFrames = value;
                if (bridge != null) bridge.CaptureAnalysisRuntimeViewFrames = value;
            }
        }
        internal long RecognitionRevision => revision;
        internal bool HasNewEmptySplitPreviewResult(long sequence) =>
            ResultSequence > sequence && !CaptureAnalysisRuntimeViewFrames && (SeparateAnalysisSource != null || source is HumanVisionNativeFrameSource) &&
            manager != null && ResultSequence == manager.ResultSequence && manager.BodyCount == 0 && HasFreshResult;
        private bool matchedColorWindow;
        internal void UpdateMatchWindow(bool enabled)
        {
            matchedColorWindow = enabled && acceptResults && !CaptureAnalysisRuntimeViewFrames;
            if (source is HumanVisionNativeFrameSource native)
                native.UpdateMatchWindow(matchedColorWindow, manager != null ? manager.SourceFrameId : 0, revision);
        }
        internal bool TryGetRuntimeViewResult(out HumanVisionTextureFrame input, out Texture color, out long inputFrameId)
        {
            color = null; inputFrameId = -1;
            if (source is HumanVisionNativeFrameSource native) {
                if (CaptureAnalysisRuntimeViewFrames || !HasFreshResult || manager == null || ResultSequence != manager.ResultSequence ||
                    !native.TryGetMatchedFrame(manager.SourceFrameId, manager.ResultSourceId, manager.ResultGeneration, out var matched)) {
                    // 叠加模式需要确认保留帧的来源。仅配对彩色时，缺帧无需借用最新纹理。
                    input = default;
                    if (!matchedColorWindow) TryGetInputFrame(-1, out input);
                    return false;
                }
                input = matched; color = matched.Texture; inputFrameId = matched.FrameId; return true;
            }
            return TryGetInputFrame(-1, out input) && HasFreshResult &&
                input.SourceId == sourceId && input.Generation == sourceGeneration &&
                ResultSequence == manager.ResultSequence &&
                bridge.TryPresentRuntimeViewFrame(in input, manager.SourceFrameId, out color, out inputFrameId);
        }
        internal bool ProtectRuntimeViewColor(in HumanVisionTextureFrame frame) =>
            !(source is HumanVisionNativeFrameSource native) || native.ProtectMatchedFrame(in frame);
        internal void ReleaseRuntimeViewColor(in HumanVisionTextureFrame frame)
        {
            if (source is HumanVisionNativeFrameSource native) native.ReleaseMatchedFrame(in frame);
        }
        // 必须与当前会话返回的身体/关节观测时间使用同一时钟域。
        private long NowUs => manager != null && manager.UsesRuntimeProfile && !manager.UsesAndroidGpuFrames
            ? HumanVision.Interop.RuntimeBindings.HV_RuntimeClockUs()
            : (long)(Time.realtimeSinceStartupAsDouble * 1000000);

        private void Start() { if (initializeOnStart) StartCoroutine(Initialize()); }
        private void OnDisable() { StopAllCoroutines(); BeginStop(); }
        private void OnDestroy() { BeginStop(); }
        /// <summary>以当前配置启动。首次启动优先读取场景资产，其次项目默认资产，最后使用内嵌参数。</summary>
        public IEnumerator Initialize() => Initialize(Configuration);
        /// <summary>用配置资产和代码提供的输入源启动。地址含义见 CreateOptionsForInput；完成后检查 IsRunning/LastError。</summary>
        public IEnumerator InitializeFromPreset(HumanVisionSdkPreset preset, InputKind kind, string address)
        {
            HumanVisionSdkOptions requested = null;
            try {
                if (preset == null) throw new ArgumentNullException(nameof(preset));
                requested = preset.CreateOptionsForInput(kind, address);
            } catch (Exception e) { Error(e.Message); }
            if (requested != null) yield return Initialize(requested);
        }
        /// <summary>按当前配置打开输入；只准备过 Runtime 时也会打开输入。已运行时不重复启动，完成后检查 IsRunning/LastError。</summary>
        public IEnumerator StartSdk()
        {
            if (IsRunning) yield break;
            var requested = Configuration;
            requested.OpenInputOnInitialize = true;
            yield return Initialize(requested);
        }
        /// <summary>以当前配置重新创建输入和会话；先预检再安全释放旧资源。忙碌时拒绝，失败原因见 LastError。</summary>
        public IEnumerator RestartSdk() => Initialize(Configuration);
        /// <summary>等待指定配置启动；预检失败保留当前运行输入。完成后检查 IsRunning/LastError。</summary>
        public IEnumerator Initialize(HumanVisionSdkOptions requested)
        {
            if (Busy) { Error("SDK 正忙，请等待当前操作结束。"); yield break; }
            HumanVisionSdkOptions candidate = null;
            try { if (requested == null) throw new ArgumentNullException(nameof(requested)); requested.Validate(); candidate = requested.Clone(); }
            catch (Exception e) { Error(e.Message); }
            if (candidate == null) yield break;
            var previousState = State; State = HumanVisionSdkState.Preparing; int token = ++operation;
            string root = string.IsNullOrWhiteSpace(candidate.RuntimeRoot) ? preparedRoot : candidate.RuntimeRoot;
            string preparationError = null;
            if (string.IsNullOrEmpty(root))
                yield return HumanVisionRuntimeData.Prepare(value => root = value, value => preparationError = value);
            if (token != operation || !isActiveAndEnabled) yield break;
            AnalysisContract contract = null;
            HumanVisionModelInputQualities verified = null;
            string baseProfile = null;
            SharedRecognitionSettings shared = null;
            try {
                if (string.IsNullOrEmpty(root)) throw new InvalidOperationException(preparationError ?? "运行资源准备失败。");
                shared = new SharedRecognitionSettings {
                    MaxBodies = candidate.Recognition.MaxBodies, UseRegions = candidate.Recognition.UseRegions,
                    Regions = candidate.Recognition.Regions, InputQuality = candidate.InputQuality, UseWindowsCpu = candidate.UseWindowsCpu,
                    AccelerationMode = candidate.AccelerationMode
                };
                baseProfile = Application.platform == RuntimePlatform.Android
                    ? HumanVisionAndroidAccelerationSelection.ResolveInstalled(candidate.AccelerationMode, candidate.InputQuality) : shared.RuntimeProfileFor(Application.platform);
                if (Application.platform != RuntimePlatform.Android && candidate.AccelerationMode == HumanVisionAccelerationMode.Neural)
                    throw new InvalidOperationException("Neural acceleration requires the admitted Android build and device.");
            } catch (Exception e) { Error(e.Message); State = previousState; yield break; }
            if (baseProfile == HumanVisionModelInputQualities.AdmittedRuntimeMode) {
                // 文件身份未命中时会重新散列模型。保留完整校验，在停旧会话前异步完成。
                var scan = Task.Run(() => HumanVisionModelInputQualities.Load(root));
                while (!scan.IsCompleted && token == operation && isActiveAndEnabled) yield return null;
                if (token != operation || !isActiveAndEnabled) {
                    _ = scan.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    yield break;
                }
                if (scan.IsFaulted) { State = previousState; Error(scan.Exception.GetBaseException().Message); yield break; }
                verified = scan.Result;
            }
            try {
                contract = shared.ResolveContract(root, baseProfile, verified);
            } catch (Exception e) { Error(e.Message); State = previousState; }
            if (contract == null) yield break;
            RtspStreamSelector.Selection stream = default;
            if (candidate.OpenInputOnInitialize && candidate.SourceKind == InputKind.Rtsp) {
                stream = OriginalRtspStream(candidate);
            }
            var nativeConfig = new HumanVisionConfig { RuntimeRoot = root, Profile = contract.ProfileId, MaxBodies = candidate.Recognition.MaxBodies,
                EvaluationFlags = (int)candidate.EvaluationMode };
            bool independent = candidate.ExecutionPolicy != HumanVisionExecutionPolicy.CompatibleUnityInput &&
                candidate.SourceKind == InputKind.Rtsp && candidate.OpenInputOnInitialize;
            if (independent) {
                try {
                    var analysis = IndependentSourceSize(Application.platform == RuntimePlatform.Android,
                        candidate.UseModelSizedAnalysisInput, new Vector2Int(candidate.Input.RequestedWidth, candidate.Input.RequestedHeight),
                        contract.DetectorWidth, contract.PoseWidth, contract.PoseHeight);
                    nativeConfig.ExecutionPolicy = candidate.ExecutionPolicy;
                    nativeConfig.NativeSource = new HumanVisionNativeSourceConfiguration {
                        Library = NativeInputRuntimeLibrary.ResolvePath(), Url = stream.Address?.AbsoluteUri ?? candidate.Input.RtspUrl,
                        HardwareCodec = HardwareVideoDecoderSelection.SelectAvcCodec(), Width = (uint)analysis.x, Height = (uint)analysis.y,
                        Tcp = candidate.RtspTcp, Mirror = candidate.Input.Mirror, Preview = candidate.PreviewEnabled,
                        TimeoutMs = (uint)Math.Min(60000, Math.Max(1000, candidate.InputOpenTimeoutSeconds * 1000))
                    };
                } catch (Exception e) { Error(e.Message); State = previousState; yield break; }
            }
            bool compatibleGpu = !independent && Application.platform == RuntimePlatform.Android &&
                HumanVisionAndroidFrameRoute.UsesGpu(contract.ProfileId);
            if (compatibleGpu) {
                // Android 元数据和后端准入检查必须在主线程运行。旧会话在校验失败时继续服务。
                try { nativeConfig.Profile = HumanVisionAndroidRuntimeSelection.ResolveProfile(contract.ProfileId); }
                catch (Exception e) { Error(e.Message); State = previousState; yield break; }
            }
            HumanVisionStagedInitialization<HumanVisionRuntimeSession> pending = null;
            long preparedRevision = 0;
            if (!independent && (SharedRecognitionSettings.IsDesktopYolo(contract.ProfileId) || candidate.AccelerationMode == HumanVisionAccelerationMode.Neural ||
                (Application.platform == RuntimePlatform.Android && candidate.AccelerationMode == HumanVisionAccelerationMode.Cpu))) {
                // Resolve Android metadata on the main thread above. Only pure managed/native CPU creation runs here.
                var requestedRegions = candidate.Recognition.UseRegions ? candidate.Recognition.Regions : Array.Empty<Rect>();
                preparedRevision = revision + 1;
                pending = new HumanVisionStagedInitialization<HumanVisionRuntimeSession>(() => {
                    var prepared = new HumanVisionRuntimeSession(nativeConfig, contract.ProfileId);
                    try { prepared.SetRegions(requestedRegions, preparedRevision); return prepared; }
                    catch { prepared.Dispose(); throw; }
                });
                initialization = pending;
                while (!pending.Complete && token == operation && isActiveAndEnabled) yield return null;
                if (token != operation || !isActiveAndEnabled) { pending.Abandon(); if (ReferenceEquals(initialization, pending)) initialization = null; yield break; }
                if (!string.IsNullOrEmpty(pending.Error)) {
                    string failure = pending.Error; pending.Abandon(); initialization = null;
                    State = previousState; Error("Requested " + candidate.AccelerationMode + " profile '" + contract.ProfileId + "' failed: " + failure + ". Current session retained."); yield break;
                }
            }
            // 资源与配置验证结束后才能退役当前输入。取消旧操作后重新领取 token。
            BeginStop(false); token = ++operation;
            while (retirement != null && !retirement.Complete && token == operation) {
                if (retirement.TimedOut) {
                    pending?.Abandon();
                    if (ReferenceEquals(initialization, pending)) initialization = null;
                    ReportRetirementTimeout();
                    yield break;
                }
                yield return null;
            }
            if (token != operation || !isActiveAndEnabled) { pending?.Abandon(); if (ReferenceEquals(initialization, pending)) initialization = null; yield break; }
            State = HumanVisionSdkState.Preparing; preparedRoot = root;
            // 全局 GPU 源只允许一个持有者，必须在旧会话彻底退出后再准备新实例。
            if (compatibleGpu) {
                pending = new HumanVisionStagedInitialization<HumanVisionRuntimeSession>(() =>
                    new HumanVisionRuntimeSession(nativeConfig, nativeConfig.Profile, deferGpuBridge: true));
                initialization = pending;
                while (!pending.Complete && token == operation && isActiveAndEnabled) yield return null;
                if (token != operation || !isActiveAndEnabled) {
                    pending.Abandon();
                    if (ReferenceEquals(initialization, pending)) initialization = null;
                    yield break;
                }
                if (!string.IsNullOrEmpty(pending.Error)) {
                    string failure = pending.Error;
                    pending.Abandon(); initialization = null;
                    State = HumanVisionSdkState.Error; Error("GPU initialization failed: " + failure); yield break;
                }
            }
            var go = new GameObject(name + " Runtime Host");
            DontDestroyOnLoad(go); host = go.AddComponent<HumanVisionSdkLifetime>();
            manager = go.AddComponent<HumanVisionManager>();
            bridge = go.AddComponent<VideoPlayerFrameSource>(); bridge.Configure(manager, null, null);
            bridge.CaptureRuntimeViewFrames = CaptureRuntimeViewFrames;
            bridge.RuntimeViewCaptureEnabled = RuntimeViewCaptureEnabled;
            bridge.CaptureAnalysisRuntimeViewFrames = CaptureAnalysisRuntimeViewFrames;
            bool initialized;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            if (independent && Application.platform != RuntimePlatform.Android)
            {
                var video = candidate.WindowsVideo;
                windowsFallback = null;
                if (video.Mode != WindowsVideoAccelerationMode.LegacyCpu && video.Mode != WindowsVideoAccelerationMode.Cpu)
                {
                    string strictFailure = null;
                    try { windowsVideo = new WindowsVideoNative(nativeConfig.NativeSource, video); }
                    catch (Exception e)
                    {
                        if (video.AllowHardwareFallback)
                        {
                            windowsFallback = "[HVWin] decoder=cpu transfer=legacy reason=" + e.Message;
                            Debug.LogWarning(windowsFallback);
                        }
                        else strictFailure = e.Message;
                    }
                    if (strictFailure != null)
                    {
                        yield return StopSdk();
                        State = HumanVisionSdkState.Error;
                        Error(strictFailure);
                        yield break;
                    }
                }
                else windowsFallback = $"[HVWin] origin={video.Origin} mode={video.Mode} decoder=cpu transfer=legacy";
            }
#endif
            if (pending != null) {
                var prepared = pending.Take(); if (ReferenceEquals(initialization, pending)) initialization = null;
                string attachError = null;
                try { manager.AdoptPreparedSession(nativeConfig, prepared); }
                catch (Exception e) { attachError = e.Message; }
                if (attachError != null) {
                    // 注册失败时没有可提交的图形桥，原生句柄仍属于本次准备任务。
                    var cleanup = Task.Run(() => prepared?.Dispose());
                    while (!cleanup.IsCompleted) yield return null;
                    if (cleanup.IsFaulted) Debug.LogException(cleanup.Exception.GetBaseException());
                    if (token != operation || !isActiveAndEnabled) yield break;
                    yield return StopSdk(); State = HumanVisionSdkState.Error; Error(attachError); yield break;
                }
                initialized = true;
            } else initialized = manager.TryInitialize(nativeConfig);
            if (!initialized) {
                string error = manager.LastError;
                if (independent && Application.platform != RuntimePlatform.Android) error = "Original-resolution RTSP input is unavailable: " + error;
                yield return StopSdk(); State = HumanVisionSdkState.Error; Error(error); yield break;
            }
            double runtimeDeadline = Time.realtimeSinceStartupAsDouble + 120;
            string runtimeFailure = "";
            while (token == operation && !manager.PollRuntimeInitialization(out runtimeFailure) &&
                string.IsNullOrEmpty(runtimeFailure) && Time.realtimeSinceStartupAsDouble < runtimeDeadline) yield return null;
            if (token != operation || !isActiveAndEnabled) yield break;
            if (!manager.PollRuntimeInitialization(out runtimeFailure)) {
                string error = string.IsNullOrEmpty(runtimeFailure) ? "Native runtime did not finish initialization within its observation deadline; retirement remains owned." : runtimeFailure;
                if (independent && Application.platform != RuntimePlatform.Android) error = "Original-resolution RTSP input is unavailable: " + error;
                yield return StopSdk(); State = HumanVisionSdkState.Error; Error(error); yield break;
            }
            activeContract = contract;
            if (!ApplyRecognition(candidate.Recognition, preparedRevision)) {
                string error = LastError; yield return StopSdk(); State = HumanVisionSdkState.Error; Error(error); yield break;
            }
            LastError = ""; State = HumanVisionSdkState.Ready;
            manager.ResultUpdated += OnResult;
            if (token != operation || !isActiveAndEnabled) yield break;
            if (!candidate.OpenInputOnInitialize) {
                // 先提交成功配置，再通知调用方；回调可能立即查询配置或启动/停止 SDK。
                active = candidate.Clone(); options = candidate.Clone(); configurationLoaded = true;
                Initialized?.Invoke();
                yield break;
            }
            try {
                if (manager.UsesIndependentInput) {
                    var nativeSource = go.AddComponent<HumanVisionNativeFrameSource>();
                    nativeSource.LiveTimeoutUs = (long)Math.Min(60000, Math.Max(1000, candidate.InputOpenTimeoutSeconds * 1000)) * 1000L;
                    nativeSource.Configure(manager, candidate); source = nativeSource;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                    nativeSource.ConfigureWindows(windowsVideo, candidate.WindowsVideo, windowsFallback);
#endif
                } else switch (candidate.SourceKind) {
                    case InputKind.WebCamera: source = go.AddComponent<WebCameraFrameSource>(); break;
                    case InputKind.Video: source = go.AddComponent<VideoFrameSource>(); break;
                    case InputKind.Rtsp: source = go.AddComponent<RtspFrameSource>(); break;
                }
                Vector2Int splitSize = Vector2Int.zero;
                bool ultraLow = candidate.InputQuality == ModelInputQuality.UltraLow &&
                    AnalysisInputSize == new Vector2Int(384, 224);
                bool useSplit = candidate.AccelerationMode != HumanVisionAccelerationMode.Cpu || ultraLow;
                if (candidate.UseModelSizedAnalysisInput && Application.platform == RuntimePlatform.Android &&
                    useSplit && source is RtspFrameSource rtsp &&
                    (AnalysisInputSize == new Vector2Int(512, 288) || ultraLow)) {
                    // The Android split transport is 512×288; the experimental model letterboxes that frame internally.
                    splitSize = new Vector2Int(512, 288);
                    rtsp.ConfigureAnalysisOutput(splitSize);
                }
                var sourceSettings = candidate.ToSourceSettings();
                if (sourceSettings is RtspSourceSettings rtspSettings && stream.Address != null &&
                    !string.Equals(stream.Address.OriginalString, candidate.Input.RtspUrl, StringComparison.Ordinal))
                    rtspSettings.Location = stream.Address.AbsoluteUri;
                source.Open(sourceSettings);
                if (!manager.UsesIndependentInput) {
                    int width = compatibleGpu && contract.DetectorWidth == 0
                        ? GpuRenderPacing.CopyWidth(contract.PoseWidth, contract.PoseHeight) : 0;
                    // 只限制识别副本，源纹理、配对原图和拍照继续走原分辨率。
                    var limit = width > 0 && candidate.UseModelSizedAnalysisInput
                        ? new Vector2Int(width, width * 9 / 16) : splitSize;
                    bridge.BindUnifiedSource(source, limit, width > 0 ? candidate.GpuScheduling : HumanVisionGpuScheduling.Unrestricted);
                }
                selectedRtspStream = stream;
                if (candidate.AutoSelectRtspStream && stream.Address != null)
                    Debug.Log($"HumanVision RTSP stream: {SelectedRtspStreamLabel} probed={stream.Size.x}x{stream.Size.y} reason={stream.Reason}");
                acceptResults = true; State = HumanVisionSdkState.Opening;
            } catch (Exception e) { Error(e.Message); }
            if (State != HumanVisionSdkState.Opening) {
                string error = LastError; yield return StopSdk(); State = HumanVisionSdkState.Error; Error(error); yield break;
            }
            double deadline = Time.realtimeSinceStartupAsDouble + candidate.InputOpenTimeoutSeconds;
            double archiveDeadline=Time.realtimeSinceStartupAsDouble+90;
            while (token == operation && source != null && source.State != InputSourceState.Streaming &&
                source.State != InputSourceState.Error) {
                double now=Time.realtimeSinceStartupAsDouble;
                // A 100 MB APK video may take longer than the decoder-open timeout
                // to extract on slow storage. Extraction has its own bounded deadline.
                if(source is VideoFrameSource video && video.IsPreparingLocalAsset && now<archiveDeadline)
                    deadline=now+candidate.InputOpenTimeoutSeconds;
                if(now>=deadline)break;
                yield return null;
            }
            if (token != operation || !isActiveAndEnabled) yield break;
            if (source != null && source.State == InputSourceState.Streaming) {
                // 自动开启输入属于本次初始化事务；只有完整成功后才提交并通知。
                active = candidate.Clone(); options = candidate.Clone(); configurationLoaded = true;
                State = HumanVisionSdkState.Running; LastError = "";
                Initialized?.Invoke();
            }
            else { string error = string.IsNullOrEmpty(source?.LastError) ? "输入未在规定时间内进入流送状态。" : source.LastError;
                if (candidate.SourceKind == InputKind.Rtsp) error = "Original-resolution RTSP input is unavailable: " + error;
                yield return StopSdk(); State = HumanVisionSdkState.Error; Error(error); }
        }
        // Public RTSP color uses the current user-selected stream at its visible
        // source size. Requested capture/model bounds must not pick a smaller URL.
        internal static RtspStreamSelector.Selection OriginalRtspStream(HumanVisionSdkOptions candidate) =>
            new RtspStreamSelector.Selection(new Uri(candidate.Input.RtspUrl), default, "requested_source_original");

        internal static Vector2Int IndependentSourceSize(bool android, bool modelSized, Vector2Int requested,
            int detectorWidth, int poseWidth, int poseHeight)
        {
            if (!android) return Vector2Int.zero; // Native source-original mode, not a 1920 cap.
            var analysis = requested;
            if (modelSized && detectorWidth == 0)
                analysis = AnalysisRenderTextureGeometry.CalculateTargetSize(requested.x, requested.y, poseWidth, poseHeight);
            // Preserve the reviewed Android ultra-low transport; live is separate.
            if (modelSized && poseWidth == 384 && poseHeight == 224) analysis = new Vector2Int(512, 288);
            return analysis;
        }

        /// <summary>异步提交完整配置；true 表示请求已接受，不表示输入已成功启动。等待 Busy=false 后检查 IsRunning。</summary>
        public bool TryApplyConfiguration(HumanVisionSdkOptions requested)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || Busy) { Error("完整输入配置需要在启用的 Play Mode 总控上应用，且 SDK 不能处于忙碌状态。"); return false; }
            try { if (requested == null) throw new ArgumentNullException(nameof(requested)); requested.Validate(); }
            catch (Exception e) { Error(e.Message); return false; }
            StartCoroutine(Initialize(requested)); return true;
        }
        /// <summary>应用共享识别设置；初始化前只更新草稿。成功后等待新区域版本的原始结果。</summary>
        public bool TryApplyConfiguration(HumanVisionSdkConfiguration requested)
        {
            if (Busy) { Error("SDK 正忙，不能应用识别设置。"); return false; }
            try {
                if (requested == null) throw new ArgumentNullException(nameof(requested)); requested.Validate();
                var candidate = requested.Clone();
                if (IsInitialized && HumanVisionAndroidAccelerationSelection.IsNeuralProfile(RuntimeProfile) && manager.MaxBodies != candidate.MaxBodies) {
                    Error("Neural capacity changes require asynchronous initialization. Use HumanVisionSdk.Initialize with the updated full HumanVisionSdkOptions; the current session and input are retained.");
                    return false;
                }
                AnalysisContract capacityContract = null;
                if (IsInitialized && manager.MaxBodies != candidate.MaxBodies &&
                    (HumanVisionAndroidAccelerationSelection.IsCpuProfile(RuntimeProfile) || SharedRecognitionSettings.IsDesktopCpu(RuntimeProfile))) {
                    capacityContract = new SharedRecognitionSettings { MaxBodies = candidate.MaxBodies }.ResolveContract(preparedRoot, RuntimeProfile);
                }
                if (IsInitialized && !ApplyRecognition(candidate)) return false;
                if (capacityContract != null) activeContract = capacityContract;
                ConfiguredOptions.Recognition = candidate;
                if (active != null) active.Recognition = candidate.Clone();
                LastError = ""; return true;
            } catch (Exception e) { Error(e.Message); return false; }
        }
        private bool ApplyRecognition(HumanVisionSdkConfiguration candidate, long preparedRevision = 0)
        {
            long nextRevision = revision + 1;
            if (preparedRevision != 0 && (preparedRevision != nextRevision || manager.MaxBodies != candidate.MaxBodies)) {
                Error("Prepared recognition configuration no longer matches this initialization."); BeginStop(); return false;
            }
            if (preparedRevision == 0 && ((manager.MaxBodies != candidate.MaxBodies && !manager.TrySetMaxBodies(candidate.MaxBodies)) ||
                !manager.TrySetRegions(candidate.UseRegions ? candidate.Regions : Array.Empty<Rect>(), nextRevision))) {
                // 底层两个调用不是事务；失败后拒绝查询并停止，避免报告部分应用为成功。
                Error(manager.LastError); BeginStop(); return false;
            }
            revision = nextRevision; minimumSequence = manager.ResultSequence; pendingResult = 0;
            raw = new HumanVisionSkeletonQueries(candidate); sampled = new HumanVisionSkeletonQueries(candidate);
            regionIndices = new int[candidate.MaxBodies];
            bridge?.ResetSplitRuntimeViewBinding();
            sourceFresh = false; RefreshIdentityEvents(); return true;
        }
        /// <summary>安全关闭；可重复调用。场景切换前 yield return sdk.StopSdk();</summary>
        public IEnumerator StopSdk()
        {
            BeginStop();
            var owner = retirement;
            while (owner != null && !owner.Complete && owner == retirement) {
                if (owner.TimedOut) { ReportRetirementTimeout(); yield break; }
                yield return null;
            }
        }
        private void ReportRetirementTimeout()
        {
            stopAfterRetirement = true;
            if (State == HumanVisionSdkState.Error) return;
            State = HumanVisionSdkState.Error;
            Error("SDK 停止超过 5 秒，后台仍在等待资源安全退役。请等待 Stopped 后再启动。" + retirement.RetirementDiagnostics);
        }
        /// <summary>销毁 Runtime 资源的可等待入口，与 StopSdk 相同；不会销毁用户的总控物体。</summary>
        public IEnumerator Shutdown() => StopSdk();
        private void BeginStop(bool discardCandidate = true)
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            windowsVideo?.Dispose();
            windowsVideo = null;
            windowsFallback = null;
#endif
            stopAfterRetirement = discardCandidate;
            if (discardCandidate) { initialization?.Abandon(); initialization = null; }
            ++operation; pendingResult = 0; matchedColorWindow = acceptResults = sourceFresh = false; sourceId = sourceGeneration = 0;
            selectedRtspStream = default;
            ResetFrameRates(Time.realtimeSinceStartupAsDouble);
            raw?.Clear(); sampled?.Clear(); RefreshIdentityEvents();
            if (manager != null) manager.ResultUpdated -= OnResult;
            if (host != null) {
                State = HumanVisionSdkState.Stopping;
                retirement = host; var owner = host; var ownedManager = manager; var ownedBridge = bridge; var ownedSource = source;
                host = null; manager = null; bridge = null; source = null;
                owner.Retire(ownedManager, ownedBridge, ownedSource, () => {
                    if (this != null && host == null) {
                        State = stopAfterRetirement ? HumanVisionSdkState.Stopped : HumanVisionSdkState.Preparing;
                        if (stopAfterRetirement) Stopped?.Invoke();
                    }
                });
            } else if (retirement == null || retirement.Complete) State = discardCandidate ? HumanVisionSdkState.Stopped : HumanVisionSdkState.Preparing;
        }
        // 只有明确缺少独立解码接口时，才允许沿用 Runtime 自身的身份检查。
        internal static bool MatchesDecoder(int status, in HumanVisionSourceProgress decoder, ulong id, ulong generation, ulong epoch) =>
            status == Interop.RuntimeControlBindings.Unsupported ||
            (status == Interop.RuntimeControlBindings.Ok && decoder.Streaming && decoder.SourceId == id &&
             decoder.Generation == generation && decoder.ConfigEpoch == epoch);
        private bool ObserveIndependentInput(double now)
        {
            if (!acceptResults || manager == null || !manager.UsesIndependentInput) return false;
            int status = manager.ReadSourceProgress(out var decoder);
            bool streaming = status == Interop.RuntimeControlBindings.Ok && decoder.Streaming;
            if (!streaming && status != Interop.RuntimeControlBindings.Unsupported) return false;
            bool admitted = manager.TryGetAdmittedFrame(in decoder, out ulong id, out ulong generation, out ulong frame);
            if (!streaming && !admitted) return false;
            // 解码流可先于首个分析结果就绪，切源判断优先使用解码端的身份。
            if (streaming) { id = decoder.SourceId; generation = decoder.Generation; }
            if (sourceId != 0 && (sourceId != id || sourceGeneration != generation)) {
                minimumSequence = ResultSequence; raw?.Clear(); sampled?.Clear(); ResetFrameRates(now);
            }
            sourceId = id; sourceGeneration = generation;
            if (admitted) {
                publicationRate.Observe(checked((long)frame));
                analysisPublicationRate.Observe(checked((long)frame));
            }
            return true;
        }
        private void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            bool freshInput = ObserveIndependentInput(now);
            var separate = SeparateAnalysisSource;
            if (!freshInput && acceptResults && (manager == null || !manager.UsesIndependentInput) && source != null && source.State == InputSourceState.Streaming &&
                TryGetRecognitionSourceFrame(-1, out var frame)) {
                long inputNowUs = InputMonotonicClock.NowUs;
                double validAgeUs = (active?.Recognition.MaximumResultAgeMilliseconds ?? 1000) * 1000d;
                freshInput = IsFreshPublication(in frame, inputNowUs, validAgeUs);
                if (sourceId != 0 && (sourceId != frame.SourceId || sourceGeneration != frame.Generation)) {
                    minimumSequence = ResultSequence; raw?.Clear(); sampled?.Clear();
                    ResetFrameRates(now);
                }
                sourceId = frame.SourceId; sourceGeneration = frame.Generation;
                if (separate == null) {
                    if (freshInput) publicationRate.Observe(frame.FrameId);
                } else {
                    if (freshInput) analysisPublicationRate.Observe(frame.FrameId);
                    if (source.TryGetLatestFrame(-1, out var preview) && preview.SourceId == sourceId &&
                        preview.Generation == sourceGeneration && IsFreshPublication(in preview, inputNowUs, validAgeUs))
                        publicationRate.Observe(preview.FrameId);
                }
            }
            publicationRate.Tick(now); analysisPublicationRate.Tick(now); resultRate.Tick(now);
            sourceFresh = freshInput;
            // 临时无进度时保留最后一个候选，下一帧重查。停流后也无需再等一份身体。
            if (pendingResult != 0 && pendingFrame != Time.frameCount && sourceFresh && manager != null &&
                pendingResult == manager.ResultSequence) OnResult(pendingResult);
            if (HasFreshResult && manager != null && manager.ResultSequence == ResultSequence &&
                manager.SourceFrameId == SourceFrameId && manager.SourceTimestampUs == SourceTimestampUs) {
                // OnResult 可能已在本次更新中同步过采样数据。
                if (sampleFrame != Time.frameCount || sampled.Sequence != ResultSequence) RefreshSample();
            } else sampled?.Clear();
            RefreshIdentityEvents();
            if (State == HumanVisionSdkState.Running && source?.State == InputSourceState.Error) {
                string message = source.LastError;
                if (source is HumanVisionNativeFrameSource) message = "原生输入或推理会话已停止。" + message;
                else if (source is RtspFrameSource) message = "Original-resolution RTSP input is unavailable: " + message;
                BeginStop(); State = HumanVisionSdkState.Error; Error(message);
            }
        }
        private static bool IsFreshPublication(in HumanVisionTextureFrame frame, long nowUs, double maxAgeUs)
        {
            long age = nowUs - frame.PublishedTimestampUs;
            return age >= 0 && age <= maxAgeUs;
        }
        private void ResetFrameRates(double now)
        {
            publicationRate.Reset(now);
            analysisPublicationRate.Reset(now);
            resultRate.Reset(now);
        }
        private RtspFrameSource SeparateAnalysisSource =>
            source is RtspFrameSource rtsp && rtsp.HasSeparateAnalysis ? rtsp : null;
        private bool TryGetRecognitionSourceFrame(long afterFrameId, out HumanVisionTextureFrame frame)
        {
            frame = default;
            var separate = SeparateAnalysisSource;
            return separate != null ? separate.TryGetLatestAnalysisFrame(afterFrameId, out frame) :
                source != null && source.TryGetLatestFrame(afterFrameId, out frame);
        }
        private void RefreshSample()
        {
            sampled.Clear();
            sampled.Observe(manager.SampledBodies, manager.SampledBodyCount, ResultSequence,
                SourceFrameId, SourceTimestampUs, true);
            sampleFrame = Time.frameCount;
        }
        private void OnResult(long sequence)
        {
            pendingResult = 0;
            if (!acceptResults || manager == null || sequence <= minimumSequence || sequence != manager.ResultSequence) return;
            if (!manager.TryCopyRegionAssignments(regionIndices, out long currentRevision) || currentRevision != revision) return;
            if (manager.UsesIndependentInput) {
                int status = manager.ReadSourceProgress(out var decoder);
                if (status == Interop.RuntimeControlBindings.Busy || status == Interop.RuntimeControlBindings.NoData ||
                    !manager.TryGetRuntimeProgress(out var progress)) {
                    pendingResult = sequence; pendingFrame = Time.frameCount; return;
                }
                if (!MatchesDecoder(status, in decoder, manager.ResultSourceId, manager.ResultGeneration, manager.ResultConfigEpoch)) {
                    sourceFresh = false;
                    return;
                }
                if (!progress.Streaming || manager.ResultSourceId != progress.SourceId ||
                    manager.ResultGeneration != progress.Generation || manager.ResultConfigEpoch != progress.ConfigEpoch) return;
                if (sourceId != 0 && (sourceId != manager.ResultSourceId || sourceGeneration != manager.ResultGeneration)) {
                    raw.Clear(); sampled.Clear(); ResetFrameRates(Time.realtimeSinceStartupAsDouble);
                }
                sourceId = manager.ResultSourceId; sourceGeneration = manager.ResultGeneration; sourceFresh = true;
            } else {
                if (!sourceFresh || !bridge.CanPresentResult(manager.SourceFrameId)) return;
                if (!TryGetRecognitionSourceFrame(-1, out var input) || input.SourceId != sourceId || input.Generation != sourceGeneration) {
                    raw.Clear(); sampled.Clear(); sourceFresh = false; minimumSequence = sequence; RefreshIdentityEvents(); return;
                }
            }
            if (sequence == ResultSequence) {
                if (raw.RefreshCurrent(manager.Bodies, manager.BodyCount, sequence, manager.SourceFrameId, manager.SourceTimestampUs))
                    RefreshSample();
                return;
            }
            if (!raw.Observe(manager.Bodies, manager.BodyCount, sequence, manager.SourceFrameId, manager.SourceTimestampUs, true)) return;
            RefreshSample();
            resultRate.Observe(SourceFrameId);
            RefreshIdentityEvents(); ResultUpdated?.Invoke(sequence);
        }
        private int[] regionIndices = Array.Empty<int>();
        private void RefreshIdentityEvents()
        {
            for (int i = 0; i < 8; i++) {
                long current = GetUserIdByIndex(i);
                if (previousIds[i] != current) {
                    long old = previousIds[i]; previousIds[i] = current;
                    if (old != 0) UserExited?.Invoke(i, old);
                    if (current != 0) UserEntered?.Invoke(i, current);
                }
                var value = TryGetRegionOccupancy(i, out bool occupied)
                    ? occupied ? HumanVisionRegionOccupancy.Occupied : HumanVisionRegionOccupancy.Empty : HumanVisionRegionOccupancy.Unknown;
                if (value != previousOccupancy[i]) { previousOccupancy[i] = value; RegionOccupancyChanged?.Invoke(i, value); }
            }
        }
        private void Error(string message) { LastError = message ?? "未知 SDK 错误。"; ErrorOccurred?.Invoke(LastError); }

        /// <summary>获取人数上限，不是当前实际人数。</summary>
        public int GetMaxBodies() => (active ?? ConfiguredOptions).Recognition.MaxBodies;
        /// <summary>设置人数上限；区域开启且长度不匹配时失败，请用组合配置一起提交。</summary>
        public bool TrySetMaxBodies(int count) { var value = Configuration.Recognition; value.MaxBodies = count; return TryApplyConfiguration(value); }
        /// <summary>获取实际有效人数；遍历槽位时仍应遍历 GetMaxBodies。</summary>
        public int GetUsersCount() => HasFreshResult ? raw.GetUsersCount(NowUs) : 0;
        /// <summary>槽位是否有当前有效参与者。</summary>
        public bool IsUserDetected(int index) => TryGetBodyByIndex(index, out _);
        /// <summary>稳定 ID 是否仍被跟踪。</summary>
        public bool IsUserTracked(long id) => GetUserIndexById(id) >= 0;
        /// <summary>获取稳定 ID；未检测到为 0。</summary>
        public long GetUserIdByIndex(int index) => TryGetBodyByIndex(index, out var body) ? body.StableTrackId : 0;
        /// <summary>通过稳定 ID 获取槽位；不存在为 -1。</summary>
        public int GetUserIndexById(long id) => HasFreshResult ? raw.GetUserIndexById(id, NowUs) : -1;
        /// <summary>借用当前身体结果；跨帧保存请使用 CopySkeletonByIndex。</summary>
        public bool TryGetBodyByIndex(int index, out HumanVisionBody body) { body = null; return HasFreshResult && raw.TryGetBody(index, NowUs, out body); }
        /// <summary>通过稳定 ID 借用当前身体结果。</summary>
        public bool TryGetBodyById(long id, out HumanVisionBody body) => TryGetBodyByIndex(GetUserIndexById(id), out body);
        /// <summary>显式借用渲染采样结果；不代表新的推理观测。</summary>
        public bool TryGetSampledBodyByIndex(int index, out HumanVisionBody body) { body = null; return HasFreshResult && sampled.TryGetBody(index, NowUs, out body); }
        /// <summary>读取 32 点语义关节数量，保持旧 17 点 API 的常量不变。</summary>
        public int GetJointCount() => 32;
        /// <summary>获取有效关节及其置信度、派生标志和独立时间戳。</summary>
        public bool TryGetJointByIndex(int index, HumanVisionCanonicalJointId joint, out HumanVisionCanonicalJoint value) { value = default; return HasFreshResult && raw.TryGetJoint(index, joint, NowUs, out value); }
        /// <summary>通过稳定 ID 获取有效语义关节。</summary>
        public bool TryGetJointById(long id, HumanVisionCanonicalJointId joint, out HumanVisionCanonicalJoint value) => TryGetJointByIndex(GetUserIndexById(id), joint, out value);
        /// <summary>检查关节是否满足时效/置信度要求。</summary>
        public bool IsJointTracked(int index, HumanVisionCanonicalJointId joint) => TryGetJointByIndex(index, joint, out _);
        /// <summary>源图像像素坐标，左上角原点。</summary>
        public bool TryGetJointImagePosition(int index, HumanVisionCanonicalJointId joint, out Vector2 position) { position = default; if (!TryGetJointByIndex(index, joint, out var value)) return false; position = value.Position.Pixel; return true; }
        /// <summary>源图像归一化坐标，左上角原点；输入显示变换已应用。</summary>
        public bool TryGetJointNormalizedPosition(int index, HumanVisionCanonicalJointId joint, out Vector2 position) { position = default; if (!TryGetJointByIndex(index, joint, out var value)) return false; position = value.Position.Normalized; return true; }
        /// <summary>Unity 屏幕像素坐标，左下角原点；使用 ScreenTarget 实际图像矩形。</summary>
        public bool TryGetJointScreenPosition(int index, HumanVisionCanonicalJointId joint, out Vector2 position) { position = default; return HasFreshResult && raw.TryGetScreenPosition(index, joint, NowUs, ScreenRect(), out position); }
        /// <summary>Unity 世界平面坐标，不包含人体真实距离。</summary>
        public bool TryGetJointWorldPosition(int index, HumanVisionCanonicalJointId joint, out Vector3 position) { position = default; return HasFreshResult && raw.TryGetWorldPosition(index, joint, NowUs, worldPlane != null ? worldPlane : transform, worldPlaneSize, out position); }
        /// <summary>参与者骨盆的世界平面位置；骨盆无效时失败。</summary>
        public bool TryGetUserWorldPosition(int index, out Vector3 position) => TryGetJointWorldPosition(index, HumanVisionCanonicalJointId.Pelvis, out position);
        /// <summary>两个关节在配置世界平面上的单位方向；重合或无效关节返回 false。</summary>
        public bool TryGetDirectionBetweenJoints(int index, HumanVisionCanonicalJointId first, HumanVisionCanonicalJointId second, out Vector3 direction) {
            direction = default; if (!TryGetJointWorldPosition(index, first, out var a) || !TryGetJointWorldPosition(index, second, out var b) || (b-a).sqrMagnitude < 1e-12f) return false;
            direction = (b-a).normalized; return true;
        }
        /// <summary>三个有效关节在配置世界平面上的夹角，单位度。</summary>
        public bool TryGetAngleAtJoint(int index, HumanVisionCanonicalJointId first, HumanVisionCanonicalJointId center, HumanVisionCanonicalJointId last, out float degrees) {
            degrees = 0; if (!TryGetJointWorldPosition(index, first, out var a) || !TryGetJointWorldPosition(index, center, out var b) || !TryGetJointWorldPosition(index, last, out var c) ||
                (a-b).sqrMagnitude < 1e-12f || (c-b).sqrMagnitude < 1e-12f) return false; degrees = Vector3.Angle(a-b, c-b); return true;
        }
        /// <summary>将 32 个关节及来源信息复制至用户缓冲区；无效点写 default。</summary>
        public bool CopySkeletonByIndex(int index, HumanVisionCanonicalJoint[] buffer, out HumanVisionSkeletonMetadata metadata) { metadata = default; return HasFreshResult && raw.CopySkeleton(index, NowUs, buffer, out metadata); }
        /// <summary>
        /// 复制图像像素坐标（左上原点）和逐点有效标志。两个数组至少 32 项；返回值表示身体有效，
        /// 不保证全部关节有效。失败清空可容纳的前 32 项，metadata 关联实际推理来源帧。
        /// </summary>
        public bool CopySkeleton2DByIndex(int index, Vector2[] positions, bool[] valid, out HumanVisionSkeletonMetadata metadata)
        {
            metadata = default;
            if (positions != null) Array.Clear(positions, 0, Math.Min(32, positions.Length));
            if (valid != null) Array.Clear(valid, 0, Math.Min(32, valid.Length));
            if (positions == null || positions.Length < 32 || valid == null || valid.Length < 32 || !CopySkeletonByIndex(index, copyScratch, out metadata)) return false;
            for (int i = 0; i < 32; i++) valid[i] = TryGetJointImagePosition(index, (HumanVisionCanonicalJointId)i, out positions[i]);
            return true;
        }
        /// <summary>复制映射到 WorldPlane 的 Unity Vector3 和有效标志；不是实测三维深度。数组/返回值合同同 CopySkeleton2DByIndex。</summary>
        public bool CopySkeletonWorldByIndex(int index, Vector3[] positions, bool[] valid, out HumanVisionSkeletonMetadata metadata)
        {
            metadata = default;
            if (positions != null) Array.Clear(positions, 0, Math.Min(32, positions.Length));
            if (valid != null) Array.Clear(valid, 0, Math.Min(32, valid.Length));
            if (positions == null || positions.Length < 32 || valid == null || valid.Length < 32 || !CopySkeletonByIndex(index, copyScratch, out metadata)) return false;
            for (int i = 0; i < 32; i++) valid[i] = TryGetJointWorldPosition(index, (HumanVisionCanonicalJointId)i, out positions[i]);
            return true;
        }
        /// <summary>是否开启区域绑定。</summary>
        public bool RegionsEnabled => (active ?? ConfiguredOptions).Recognition.UseRegions;
        /// <summary>设置区域开关；启用前必须配置与人数匹配的有效区域。</summary>
        public bool TrySetRegionsEnabled(bool enabled) { var value = Configuration.Recognition; value.UseRegions = enabled; return TryApplyConfiguration(value); }
        /// <summary>设置区域草稿/运行区域，不隐式启用区域；复制输入数组。</summary>
        public bool TrySetRegions(Rect[] regions) { var value = Configuration.Recognition; value.Regions = regions == null ? null : (Rect[])regions.Clone(); return TryApplyConfiguration(value); }
        /// <summary>配置的区域数量。</summary>
        public int GetRegionCount() => (active ?? ConfiguredOptions).Recognition.Regions?.Length ?? 0;
        /// <summary>获取一个配置区域，返回值为 Rect 值类型。</summary>
        public bool TryGetRegion(int index, out Rect region) { region = default; var regions = (active ?? ConfiguredOptions).Recognition.Regions; if (regions == null || index < 0 || index >= regions.Length) return false; region = regions[index]; return true; }
        /// <summary>复制区域到用户缓冲；不足返回 0，成功返回复制数量。</summary>
        public int CopyRegions(Rect[] buffer) { var regions = (active ?? ConfiguredOptions).Recognition.Regions; if (regions == null || buffer == null || buffer.Length < regions.Length) return 0; Array.Copy(regions, buffer, regions.Length); return regions.Length; }
        /// <summary>占用状态是否已知；无当前结果返回 false，而不是确认无人。</summary>
        public bool TryGetRegionOccupancy(int index, out bool occupied) { occupied = false; return HasFreshResult && raw.TryGetOccupancy(index, NowUs, out occupied); }
        /// <summary>是否可确认区域有人；未知时返回 false，可用 TryGetRegionOccupancy 区分未知。</summary>
        public bool IsRegionOccupied(int index) => TryGetRegionOccupancy(index, out var occupied) && occupied;
        /// <summary>当前输入预览纹理，借用至输入切换/关闭；SDK 负责纹理生命周期。</summary>
        public Texture GetColorImageTex() => source?.CurrentTexture;
        /// <summary>
        /// 借用 camera/RTSP/video 当前新发布的预览帧；afterFrameId=-1 读取最新帧。
        /// 帧携带来源身份、尺寸和时间。纹理会复用，不得释放或当成永久像素快照；跨帧保留图像须自行复制。
        /// 预览帧可比异步骨骼结果更新，请用来源帧 ID 区分，不能将显示帧率视作识别帧率。
        /// </summary>
        public bool TryGetInputFrame(long afterFrameId, out HumanVisionTextureFrame frame)
        {
            frame = default;
            return IsRunning && source.TryGetLatestFrame(afterFrameId, out frame);
        }
        /// <summary>Actual decoder size and generation for the current Android RTSP preview frame.</summary>
        public bool TryGetInputDecodedGeometry(in HumanVisionTextureFrame frame, out Vector2Int decodedSize, out ulong nativeGeneration)
        {
            decodedSize = default;
            nativeGeneration = 0;
            if (IsRunning && manager != null && manager.UsesIndependentInput) {
                int status = manager.ReadSourceProgress(out var sourceProgress);
                if (status == Interop.RuntimeControlBindings.Unsupported) {
                    if (frame.SourceId != manager.ResultSourceId || frame.Generation != manager.ResultGeneration) return false;
                    decodedSize = manager.IndependentDecodedSize;
                } else {
                    if (status != Interop.RuntimeControlBindings.Ok || !sourceProgress.Streaming ||
                        frame.SourceId != sourceProgress.SourceId || frame.Generation != sourceProgress.Generation) return false;
                    decodedSize = new Vector2Int((int)sourceProgress.SourceWidth, (int)sourceProgress.SourceHeight);
                }
                nativeGeneration = frame.Generation; return decodedSize.x > 0 && decodedSize.y > 0;
            }
            return IsRunning && source is RtspFrameSource rtsp && rtsp.TryGetDecodedGeometry(in frame, out decodedSize, out nativeGeneration);
        }
        /// <summary>借用最新识别输入。支持解码分路时，无需等同帧预览发布。</summary>
        public bool TryGetAnalysisInputFrame(long afterFrameId, out HumanVisionTextureFrame frame)
        {
            frame = default;
            // Native analysis is owned by the native pipeline, not this HD preview consumer.
            if (source is HumanVisionNativeFrameSource) return false;
            return IsRunning && TryGetRecognitionSourceFrame(afterFrameId, out frame);
        }
        /// <summary>Copies recent RTSP analysis texture and readback timings on the Unity thread.</summary>
        public int CopyAnalysisSlotTimings(RtspAnalysisSlotTiming[] destination) =>
            source is RtspFrameSource rtsp ? rtsp.CopyAnalysisSlotTimings(destination) : 0;
        /// <summary>Elapsed time since native RTSP decode for this exact Runtime frame, in milliseconds.</summary>
        public bool TryGetResultDecodeAgeMs(long resultFrameId, out long inputFrameId, out double ageMs)
        {
            inputFrameId = -1; ageMs = -1;
            if (IsRunning && manager != null && manager.UsesIndependentInput && manager.SourceFrameId == resultFrameId &&
                manager.TryGetRuntimeProgress(out var progress) && progress.FrameId == resultFrameId && progress.ResultAgeMicroseconds >= 0) {
                inputFrameId = resultFrameId; ageMs = progress.ResultAgeMicroseconds / 1000d; return true;
            }
            return IsRunning && bridge != null && bridge.TryGetResultDecodeAgeMs(resultFrameId, out inputFrameId, out ageMs);
        }
        /// <summary>同一解码帧的识别发布、SDK 接受和预览发布时间，使用 InputMonotonic 微秒。</summary>
        /// <remarks>SDK 接受表示已预留复制或回读，并不代表模型已完成推理。</remarks>
        public bool TryGetMatchedAnalysisInputTiming(out long inputFrameId, out long analysisPublishedUs,
            out long analysisAcceptedUs, out long previewPublishedUs)
        {
            inputFrameId = analysisPublishedUs = analysisAcceptedUs = previewPublishedUs = -1;
            return IsRunning && bridge != null && bridge.TryGetMatchedAnalysisInputTiming(out inputFrameId,
                out analysisPublishedUs, out analysisAcceptedUs, out previewPublishedUs);
        }
        private Vector2Int GetColorImageSize()
        {
            if (source is HumanVisionNativeFrameSource native) return native.CurrentImageSize;
            var texture = GetColorImageTex();
            return texture == null ? default : new Vector2Int(texture.width, texture.height);
        }
        /// <summary>当前实际图像宽度，尚无纹理为 0。</summary>
        public int GetColorImageWidth() => GetColorImageSize().x;
        /// <summary>当前实际图像高度，尚无纹理为 0。</summary>
        public int GetColorImageHeight() => GetColorImageSize().y;
        /// <summary>在识别启动前准备模型等级目录，不创建 Native 会话或打开输入。</summary>
        public IEnumerator PrepareInputQualities(string runtimeRoot = "")
        {
            string profile = null;
            try { profile = QualityProfile(ConfiguredOptions); }
            catch (Exception e) { qualityCapabilities = HumanVisionSdkQualityCapabilities.Failed("", e.Message); }
            if (profile == null) yield break;
            if (!SupportsQualityPreparation(profile)) yield break;
            string root = string.IsNullOrWhiteSpace(runtimeRoot) ? preparedRoot : runtimeRoot;
            string failure = "";
            if (string.IsNullOrEmpty(root)) yield return HumanVisionRuntimeData.Prepare(value => root = value, value => failure = value);
            qualityRoot = root; qualityCapacity = ConfiguredOptions.Recognition.MaxBodies; qualityCapabilities = HumanVisionSdkQualityCapabilities.Load(root, profile, qualityCapacity);
            if (string.IsNullOrEmpty(root) && !string.IsNullOrEmpty(failure))
                qualityCapabilities = HumanVisionSdkQualityCapabilities.Failed(profile, failure);
            // 只有当前安装资源校验成功，初始化才能复用该目录；错误不会覆盖正在运行的会话。
            if (!string.IsNullOrEmpty(root) && string.IsNullOrEmpty(qualityCapabilities.Error)) preparedRoot = root;
        }
        private static string QualityProfile(HumanVisionSdkOptions candidate) => Application.platform == RuntimePlatform.Android
            ? HumanVisionAndroidAccelerationSelection.ResolveInstalled(candidate.AccelerationMode, ModelInputQuality.Low, false)
            : new SharedRecognitionSettings { UseWindowsCpu = candidate.UseWindowsCpu, AccelerationMode = candidate.AccelerationMode,
                InputQuality = candidate.InputQuality }.RuntimeProfileFor(Application.platform);
        private static bool SupportsQualityPreparation(string profile) => SharedRecognitionSettings.IsDesktopYolo(profile) ||
            profile == HumanVisionModelInputQualities.AdmittedRuntimeMode || HumanVisionAndroidAccelerationSelection.IsNeuralProfile(profile) ||
            profile == HumanVisionAndroidAccelerationSelection.CpuProfile;
        /// <summary>读取当前或草稿平台的能力说明；结果区分固定模型、准备中与校验失败。</summary>
        public HumanVisionSdkQualityCapabilities GetInputQualityCapabilities(HumanVisionSdkOptions requested = null)
        {
            HumanVisionSdkOptions candidate; string profile;
            try { candidate = requested ?? Configuration; profile = QualityProfile(candidate); }
            catch (Exception e) { return HumanVisionSdkQualityCapabilities.Failed("", e.Message); }
            string root = string.IsNullOrWhiteSpace(candidate.RuntimeRoot) ? preparedRoot : candidate.RuntimeRoot;
            if (!SupportsQualityPreparation(profile)) return HumanVisionSdkQualityCapabilities.Load(root, profile);
            if (qualityCapabilities == null || qualityRoot != root || qualityCapabilities.RuntimeProfile != profile || qualityCapacity != candidate.Recognition.MaxBodies) {
                qualityRoot = root; qualityCapacity = candidate.Recognition.MaxBodies; qualityCapabilities = HumanVisionSdkQualityCapabilities.Load(root, profile, qualityCapacity);
            }
            return qualityCapabilities;
        }
        /// <summary>当前平台/构建真实可用的质量档位；未准备时先等待 PrepareInputQualities。</summary>
        public ModelInputQualityChoice[] GetAvailableInputQualities() => GetInputQualityCapabilities().Choices;
        private Rect ScreenRect()
        {
            if (screenTarget == null) return new Rect(0, 0, Screen.width, Screen.height);
            screenTarget.GetWorldCorners(corners);
            var canvas = screenTarget.GetComponentInParent<Canvas>();
            var camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            var a = RectTransformUtility.WorldToScreenPoint(camera, corners[0]); var b = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x,b.x), Mathf.Min(a.y,b.y), Mathf.Max(a.x,b.x), Mathf.Max(a.y,b.y));
        }
    }
}
