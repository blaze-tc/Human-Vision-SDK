using System;
using HumanVision.Demo;
using HumanVision.Input;
using UnityEngine;

namespace HumanVision
{
    /// <summary>本地验收模式，互斥的精度和核心选项各选一项。默认关闭，后端不匹配时启动失败。</summary>
    [Flags]
    public enum HumanVisionEvaluationMode
    {
        Off = 0, Measure = 1, HalfStorage = 2, HalfArithmetic = 4, DirectPlanar = 8,
        BoundedOrder = 16, AutoCore = 32, Core0 = 64, Core1 = 96, Core2 = 128, MultiCore = 160
    }

    /// <summary>Android 兼容 GPU 中高档调度策略。不会改变游戏帧率、模型档位或预览分辨率。</summary>
    public enum HumanVisionGpuScheduling
    {
        Adaptive = 0, Unrestricted = 1, RenderPriority = 2
    }

    /// <summary>Android 独立 RTSP 预览的输出上限。保持宽高比，不放大，不影响解码和识别。</summary>
    public enum HumanVisionRtspPreviewSize
    {
        Original = 0, Fit1080p = 1, Fit720p = 2
    }

    /// <summary>总控启动配置。配置是草稿；Configuration 和 ActiveConfiguration 均返回独立副本。</summary>
    [Serializable]
    public sealed class HumanVisionSdkOptions
    {
        /// <summary>共享识别人数、区域与有效性设置。</summary>
        public HumanVisionSdkConfiguration Recognition = new HumanVisionSdkConfiguration();
        /// <summary>选择摄像头、视频或 RTSP。</summary>
        public InputKind SourceKind = InputKind.WebCamera;
        /// <summary>当前输入的采集请求和地址；RTSP 普通彩色预览使用所填码流原始可见尺寸，模型输入另行处理。</summary>
        public DemoModeSettings Input = new DemoModeSettings();
        /// <summary>RTSP 使用 TCP；关闭后使用 UDP。</summary>
        public bool RtspTcp = true;
        /// <summary>Native RTSP can run independently; Unity video/camera inputs retain their compatibility drivers.</summary>
        public HumanVisionExecutionPolicy ExecutionPolicy = HumanVisionExecutionPolicy.CompatibleUnityInput;
        /// <summary>Best-effort native preview is optional and never owns the analysis input.</summary>
        public bool PreviewEnabled = true;
        /// <summary>仅 Android 独立 RTSP 生效。彩色取图和同帧拍照都使用该预览尺寸。</summary>
        [Tooltip("Android 独立 RTSP 彩色纹理上限，含同帧拍照。Original 保留原画。")]
        public HumanVisionRtspPreviewSize RtspPreviewSize;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        [Header("Windows 独立 RTSP 视频")]
        public WindowsVideoSettings WindowsVideo = new WindowsVideoSettings();
#endif
        /// <summary>保留的选流偏好。SDK 普通 RTSP 原图预览始终使用显式填写的码流地址，不静默替换为较小子码流。</summary>
        public bool AutoSelectRtspStream;
        /// <summary>Windows 默认 CPU；关闭时使用已有 GPU 配置。</summary>
        public bool UseWindowsCpu = true;
        /// <summary>平台已声明的输入质量档位；不支持的平台保持真实固定合同。</summary>
        public ModelInputQuality InputQuality = ModelInputQuality.Medium;
        /// <summary>加速器偏好，与模型等级独立保存；专用加速器不可用时应用失败并保留当前会话。</summary>
        public HumanVisionAccelerationMode AccelerationMode = HumanVisionAccelerationMode.Graphics;
        /// <summary>可选运行资源根目录；留空时自动从已安装 RuntimeData 准备。</summary>
        [Tooltip("留空自动准备运行资源；开发时可指定已经验证的 Runtime 根目录。")]
        public string RuntimeRoot = "";
        /// <summary>仅供本地对照。每次初始化显式传入，不写入预设或玩家存档。</summary>
        [NonSerialized] public HumanVisionEvaluationMode EvaluationMode;
        /// <summary>默认初始化后打开输入；关闭可只准备 Runtime，然后手动配置输入。</summary>
        public bool OpenInputOnInitialize = true;
        /// <summary>Limit supported internal recognition transports to model size independently of the preview.</summary>
        public bool UseModelSizedAnalysisInput;
        /// <summary>仅控制 GPU 分析副本提交节奏。默认自适应，可显式选择不限速或渲染优先。</summary>
        public HumanVisionGpuScheduling GpuScheduling;
        /// <summary>等待输入进入 Streaming 的最长时间，单位秒。</summary>
        [Min(1)] public float InputOpenTimeoutSeconds = 15;
        /// <summary>深复制可修改设置；调用方修改副本不会改变运行中的 SDK。</summary>
        public HumanVisionSdkOptions Clone()
        {
            var copy = (HumanVisionSdkOptions)MemberwiseClone();
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            copy.WindowsVideo = WindowsVideo?.Clone() ?? new WindowsVideoSettings();
#endif
            copy.Recognition = Recognition?.Clone();
            copy.Input = Input == null ? null : JsonUtility.FromJson<DemoModeSettings>(JsonUtility.ToJson(Input));
            return copy;
        }
        /// <summary>验证配置；失败不会停止当前输入。</summary>
        public void Validate()
        {
            if (Recognition == null || Input == null || !Enum.IsDefined(typeof(InputKind), SourceKind) ||
                !Enum.IsDefined(typeof(ModelInputQuality), InputQuality) || !Enum.IsDefined(typeof(HumanVisionAccelerationMode), AccelerationMode) ||
                !Enum.IsDefined(typeof(HumanVisionGpuScheduling), GpuScheduling) ||
                !Enum.IsDefined(typeof(HumanVisionRtspPreviewSize), RtspPreviewSize) ||
                !Enum.IsDefined(typeof(HumanVisionExecutionPolicy), ExecutionPolicy))
                throw new ArgumentException("识别配置、输入配置或输入类型无效。");
            Recognition.Validate(); Input.Validate();
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            WindowsVideo?.Validate();
#endif
            if (ExecutionPolicy == HumanVisionExecutionPolicy.IndependentRequired &&
                (SourceKind != InputKind.Rtsp || !OpenInputOnInitialize))
                throw new ArgumentException("IndependentRequired currently requires native RTSP with input startup enabled. Unity video and camera drivers provide asynchronous processing only.");
            if (float.IsNaN(InputOpenTimeoutSeconds) || float.IsInfinity(InputOpenTimeoutSeconds) || InputOpenTimeoutSeconds < 1)
                throw new ArgumentException("输入启动超时必须是至少一秒的有限值。");
            if (OpenInputOnInitialize && SourceKind == InputKind.Video && string.IsNullOrWhiteSpace(Input.VideoPath))
                throw new ArgumentException("视频输入需要有效的视频路径。");
            if (OpenInputOnInitialize && SourceKind == InputKind.Rtsp &&
                (!Uri.TryCreate(Input.RtspUrl, UriKind.Absolute, out var uri) || uri.Scheme != "rtsp"))
                throw new ArgumentException("RTSP 输入需要 rtsp:// 地址。");
        }
        internal HumanVisionSourceSettings ToSourceSettings()
        {
            var value = Input.ToSourceSettings(SourceKind);
            if (value is RtspSourceSettings rtsp) {
                rtsp.Transport = RtspTcp ? RtspTransport.Tcp : RtspTransport.Udp;
                // SDK public color/live textures preserve this stream's original
                // visible size. Positive custom Input-package caps remain available.
                rtsp.RequestedWidth = rtsp.RequestedHeight = 0;
            }
            return value;
        }
    }

    /// <summary>生命周期状态；Ready 表示 Runtime 已就绪，Running 才表示输入正在流送。</summary>
    public enum HumanVisionSdkState { Stopped, Preparing, Ready, Opening, Running, Stopping, Error }
    /// <summary>区域观测状态；Unknown 包括尚无结果、停止和过期结果。</summary>
    public enum HumanVisionRegionOccupancy { Unknown, Empty, Occupied }
}
