using System;
using HumanVision.Input;
using UnityEngine;

namespace HumanVision.Demo
{
    /// <summary>设置场景独立持久化合同：三种输入分别保存，共享人数和区域。与旧 Demo 配置互不覆盖。</summary>
    [Serializable]
    public sealed class HumanVisionSettingsData
    {
        public int Version = 1;
        public HumanVisionSdkConfiguration Recognition = new HumanVisionSdkConfiguration();
        public DemoModeSettings Camera = new DemoModeSettings(), Video = new DemoModeSettings(), Rtsp = new DemoModeSettings();
        public InputKind SourceKind = InputKind.WebCamera;
        public ModelInputQuality InputQuality = ModelInputQuality.Medium;
        public HumanVisionAccelerationMode AccelerationMode = HumanVisionAccelerationMode.Graphics;
        public ModelInputQuality GraphicsInputQuality = ModelInputQuality.Medium;
        public bool UseWindowsCpu = true, RtspTcp = true, AutoStart;
        public bool AutoSelectRtspStream, UseModelSizedAnalysisInput;
        public HumanVisionRtspPreviewSize RtspPreviewSize;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        public WindowsVideoSettings WindowsVideo = new WindowsVideoSettings();
#endif
        /// <summary>输入启动等待上限（秒），默认读取配置资产；设置界面始终打开输入。</summary>
        public float InputOpenTimeoutSeconds = 15;
        /// <summary>默认 Runtime 目录，留空自动准备；Controller 显式目录优先。</summary>
        public string RuntimeRoot = "";
        public bool DetailedLogs;
        public float StatisticsInterval = 2, SkeletonLogInterval = 2;
        public int LogFileMegabytes = 8, RetainedLogSessions = 3;
        /// <summary>设置操作时深复制，不在识别热路径使用 JSON。</summary>
        public HumanVisionSettingsData Clone() => JsonUtility.FromJson<HumanVisionSettingsData>(JsonUtility.ToJson(this));
        /// <summary>当前模式草稿，切换模式不会覆盖其它模式。</summary>
        public DemoModeSettings Mode => SourceKind == InputKind.Video ? Video : SourceKind == InputKind.Rtsp ? Rtsp : Camera;
        /// <summary>无保存文件时从场景总控 Inspector 生成初始草稿；当前模式独立复制。</summary>
        public static HumanVisionSettingsData FromOptions(HumanVisionSdkOptions options, bool autoStart = false)
        {
            var value = new HumanVisionSettingsData { Recognition = options.Recognition.Clone(), SourceKind = options.SourceKind,
                InputQuality = options.InputQuality, AccelerationMode = options.AccelerationMode, GraphicsInputQuality = options.InputQuality,
                UseWindowsCpu = options.UseWindowsCpu, RtspTcp = options.RtspTcp, AutoStart = autoStart,
                AutoSelectRtspStream = options.AutoSelectRtspStream, UseModelSizedAnalysisInput = options.UseModelSizedAnalysisInput,
                RtspPreviewSize = options.RtspPreviewSize,
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                WindowsVideo = options.WindowsVideo?.Clone() ?? new WindowsVideoSettings(),
#endif
                InputOpenTimeoutSeconds = options.InputOpenTimeoutSeconds, RuntimeRoot = options.RuntimeRoot };
            // 三种输入继承相同的图像/镜像默认值，各自持有副本，切换页签互不改写。
            string inputJson = JsonUtility.ToJson(options.Input);
            value.Camera = JsonUtility.FromJson<DemoModeSettings>(inputJson);
            value.Video = JsonUtility.FromJson<DemoModeSettings>(inputJson);
            value.Rtsp = JsonUtility.FromJson<DemoModeSettings>(inputJson);
            return value;
        }
        /// <summary>转成总控启动配置；只有提交时才要求输入地址。</summary>
        public HumanVisionSdkOptions ToOptions(string runtimeRoot = "") => new HumanVisionSdkOptions {
            Recognition = Recognition.Clone(), SourceKind = SourceKind, Input = JsonUtility.FromJson<DemoModeSettings>(JsonUtility.ToJson(Mode)),
            InputQuality = InputQuality, AccelerationMode = AccelerationMode, UseWindowsCpu = UseWindowsCpu, RtspTcp = RtspTcp, RuntimeRoot = string.IsNullOrWhiteSpace(runtimeRoot) ? RuntimeRoot : runtimeRoot,
            InputOpenTimeoutSeconds = InputOpenTimeoutSeconds,
            AutoSelectRtspStream = AutoSelectRtspStream, UseModelSizedAnalysisInput = UseModelSizedAnalysisInput,
            RtspPreviewSize = RtspPreviewSize,
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            WindowsVideo = ReadVideo()
#endif
        };
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        private WindowsVideoSettings ReadVideo()
        {
            var value = WindowsVideo?.Clone() ?? new WindowsVideoSettings();
            value.Origin = "settings";
            return value;
        }
#endif
        /// <summary>验证所有保存模式；未使用模式允许暂时没有地址。</summary>
        public void Validate()
        {
            if (Version != 1 || Recognition == null || Camera == null || Video == null || Rtsp == null ||
                !Enum.IsDefined(typeof(HumanVisionRtspPreviewSize), RtspPreviewSize) ||
                !Enum.IsDefined(typeof(InputKind), SourceKind) || !Enum.IsDefined(typeof(ModelInputQuality), InputQuality) ||
                !Enum.IsDefined(typeof(HumanVisionAccelerationMode), AccelerationMode) || !Enum.IsDefined(typeof(ModelInputQuality), GraphicsInputQuality))
                throw new ArgumentException("设置版本或输入模式无效。");
            Recognition.Validate(); Camera.Validate(); Video.Validate(); Rtsp.Validate();
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            WindowsVideo?.Validate();
#endif
            if (!Finite(InputOpenTimeoutSeconds) || InputOpenTimeoutSeconds < 1)
                throw new ArgumentException("输入启动超时须为至少一秒的有限值。");
            if (!Finite(StatisticsInterval) || StatisticsInterval < .2f || StatisticsInterval > 60 ||
                !Finite(SkeletonLogInterval) || SkeletonLogInterval < .2f || SkeletonLogInterval > 60 ||
                LogFileMegabytes < 1 || LogFileMegabytes > 64 || RetainedLogSessions < 1 || RetainedLogSessions > 20)
                throw new ArgumentException("日志间隔须为 0.2–60 秒，单文件 1–64 MB，保留会话 1–20。");
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        /// <summary>切换草稿加速器时保留图形后端的独立等级；不会改变已应用或已保存设置。</summary>
        public void SelectAcceleration(HumanVisionAccelerationMode value)
        {
            if (!Enum.IsDefined(typeof(HumanVisionAccelerationMode), value)) throw new ArgumentException("Invalid acceleration mode.");
            if (value == AccelerationMode) return;
            if (AccelerationMode == HumanVisionAccelerationMode.Graphics) GraphicsInputQuality = InputQuality;
            AccelerationMode = value;
            InputQuality = value == HumanVisionAccelerationMode.Neural ? ModelInputQuality.Low : GraphicsInputQuality;
        }
    }
}
