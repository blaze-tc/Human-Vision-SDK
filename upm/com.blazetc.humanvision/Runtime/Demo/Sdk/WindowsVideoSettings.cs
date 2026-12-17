#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace HumanVision
{
    public enum WindowsVideoAccelerationMode
    {
        [InspectorName("旧版兼容")] LegacyCpu = 0,
        [InspectorName("自动选择")] Auto = 1,
        [InspectorName("优先独立显卡")] PreferDiscreteGpu = 2,
        [InspectorName("优先集成显卡")] PreferIntegratedGpu = 3,
        [InspectorName("手动指定显卡")] Manual = 4,
        [InspectorName("强制 CPU 软件解码")] Cpu = 5
    }

    /// <summary>Windows 独立 RTSP 视频输入。缺失选择字段时零值始终表示旧版兼容。</summary>
    [Serializable]
    public sealed class WindowsVideoSettings
    {
        [Tooltip("仅影响 Windows 独立 RTSP 输入，不改变识别设备或模型。")]
        public WindowsVideoAccelerationMode Mode = WindowsVideoAccelerationMode.LegacyCpu;
        public string PreferredAdapterId = "";
        public bool AllowHardwareFallback = true;
        public bool EnableGpuTextureSharing = true;
        public HumanVisionRtspPreviewSize PreviewSize = HumanVisionRtspPreviewSize.Original;
        [NonSerialized] internal string Origin = "code";

        public WindowsVideoSettings Clone() => (WindowsVideoSettings)MemberwiseClone();

        internal void Validate()
        {
            if (!Enum.IsDefined(typeof(WindowsVideoAccelerationMode), Mode) ||
                !Enum.IsDefined(typeof(HumanVisionRtspPreviewSize), PreviewSize))
                throw new ArgumentException("Windows 视频模式或预览档位无效。");
            if (Mode == WindowsVideoAccelerationMode.Manual && !AllowHardwareFallback && string.IsNullOrWhiteSpace(PreferredAdapterId))
                throw new ArgumentException("严格手动模式需要指定显卡。");
        }

        /// <summary>重新枚举本机设备。保存设备标识，不能持久化下标或本次启动的 LUID。</summary>
        public static WindowsVideoAdapter[] EnumerateAdapters()
        {
            byte[] data = new byte[32768];
            if (WindowsVideoNative.HVW_EnumerateV1(data, (uint)data.Length) != 0)
                throw new InvalidOperationException("Windows 视频设备枚举失败。");
            string[] rows = WindowsVideoNative.Decode(data).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return Array.ConvertAll(rows, row => new WindowsVideoAdapter(row.Split('\t')));
        }
    }

    public sealed class WindowsVideoAdapter
    {
        public string Id { get; }
        public string Name { get; }
        public string DeviceType { get; }
        public string Driver { get; }
        public string SessionLuid { get; }
        public string RendererMatch { get; }
        public int DedicatedMiB { get; }
        public int SharedMiB { get; }
        public bool H264At4K { get; }
        public bool H265At4K { get; }
        public bool Main10At4K { get; }
        internal WindowsVideoAdapter(string[] fields)
        {
            Id = fields[0];
            Name = fields[1];
            DeviceType = new[] { "未知", "独立", "集成", "软件" }[int.Parse(fields[2])];
            DedicatedMiB = int.Parse(fields[3]);
            SharedMiB = int.Parse(fields[4]);
            RendererMatch = fields[5];
            SessionLuid = fields[6];
            H264At4K = fields[7] == "1";
            H265At4K = fields[8] == "1";
            Main10At4K = fields[9] == "1";
            Driver = fields[10];
        }
    }

    internal sealed class WindowsVideoNative : IDisposable
    {
        private const string Library = "humanvision_winvideo";
        [StructLayout(LayoutKind.Sequential)]
        private struct Config
        {
            internal uint Size, Version, Mode, Fallback, Sharing, Preview, MaxWidth, MaxHeight;
            internal ulong Session;
            [MarshalAs(UnmanagedType.LPUTF8Str)] internal string Adapter;
            [MarshalAs(UnmanagedType.LPUTF8Str)] internal string Url;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Frame
        {
            internal uint Size, Version, Width, Height;
            internal ulong Session, Generation, Sequence;
            internal long DecodedUs, PtsUs, AgeUs;
            internal IntPtr View;
            internal int Lease;
            internal uint CpuBytes;
        }
        [DllImport(Library)] internal static extern int HVW_EnumerateV1([Out] byte[] text, uint capacity);
        [DllImport(Library, CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern int HVW_ModuleV1(StringBuilder path, uint length);
        [DllImport(Library)] private static extern int HVW_CreateUnityV1(ref Config config, uint layout);
        [DllImport(Library)] private static extern void HVW_CloseV1(ulong key);
        [DllImport(Library)] private static extern uint HVW_CapabilitiesV1();
#if UNITY_6000_0_OR_NEWER
        private const string ReadEntry = "HVW_ReadUnityV1";
        private const uint LinearLayout = 0;
#else
        // Unity 2021.3 会通过纹理接口查询尺寸，不能把着色器视图传给该路径。
        private const string ReadEntry = "HVW_ReadUnityTextureV1";
        private const uint LinearLayout = 2;
#endif
        [DllImport(Library, EntryPoint = ReadEntry)] private static extern int ReadUnity(ulong key, ulong after, ref Frame frame, IntPtr data, uint bytes);
        [DllImport(Library)] private static extern void HVW_ReportImportFailureV1(ulong key);
        [DllImport(Library)] private static extern int HVW_StatusV1(ulong key, [Out] byte[] data, uint count);
        [DllImport(Library)] private static extern void HVW_MatchV1(ulong key, int enabled);
        [DllImport(Library)] private static extern IntPtr HVW_RetireEventV1();

        private readonly byte[] status = new byte[4096];
        private readonly IntPtr retire;
        private readonly string request;
        private bool matched;
        private ulong key;
        internal ulong Key => key;

        internal static string Decode(byte[] data) => Encoding.UTF8.GetString(data, 0, Array.IndexOf(data, (byte)0));

        internal WindowsVideoNative(HumanVisionNativeSourceConfiguration source, WindowsVideoSettings options)
        {
            var path = new StringBuilder(32768);
            if ((HVW_CapabilitiesV1() & 31u) != 31u || HVW_ModuleV1(path, 32768) != 0 ||
                (retire = HVW_RetireEventV1()) == IntPtr.Zero)
                throw new NotSupportedException("Windows video V1 extension unavailable.");
            var config = new Config
            {
                Size = (uint)Marshal.SizeOf<Config>(), Version = 1, Mode = (uint)options.Mode,
                Fallback = options.AllowHardwareFallback ? 1u : 0u, Sharing = options.EnableGpuTextureSharing ? 1u : 0u,
                Adapter = options.Mode == WindowsVideoAccelerationMode.Manual ? options.PreferredAdapterId ?? "" : "",
                Session = BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0) & long.MaxValue,
                Url = source.Url, Preview = source.Preview ? 1u : 0u,
                MaxWidth = options.PreviewSize == HumanVisionRtspPreviewSize.Fit1080p ? 1920u :
                    options.PreviewSize == HumanVisionRtspPreviewSize.Fit720p ? 1280u : 0u
            };
            config.MaxHeight = config.MaxWidth * 9 / 16;
            request = $"origin={options.Origin} api={SystemInfo.graphicsDeviceType} render=\"{SystemInfo.graphicsDeviceName}\" inference_device=unknown";
            uint layout = QualitySettings.activeColorSpace == ColorSpace.Linear ? LinearLayout : 1u;
            int rc = HVW_CreateUnityV1(ref config, layout);
            if (rc != 0) throw new InvalidOperationException($"Windows video V1 registration failed ({rc}).");
            key = config.Session;
            source.SourceId = key;
            source.Url = "rtsp://hv-input.invalid/" + key.ToString(System.Globalization.CultureInfo.InvariantCulture);
            source.Library = path.ToString();
            // 原生控制器仍独占输入和分析。仅本扩展接管预览并避开旧的 CPU 邮箱。
            source.Preview = false;
        }

        internal int Read(ulong after, out Frame frame, IntPtr data, uint capacity)
        {
            frame = new Frame { Size = (uint)Marshal.SizeOf<Frame>(), Version = 1 };
            return ReadUnity(key, after, ref frame, data, capacity);
        }

        internal void ReportImportFailure() => HVW_ReportImportFailureV1(key);

        internal void Match(bool enabled)
        {
            if (matched == enabled || key == 0) return;
            matched = enabled;
            HVW_MatchV1(key, enabled ? 1 : 0);
        }

        internal string Status => key != 0 && HVW_StatusV1(key, status, (uint)status.Length) == 0
            ? Decode(status) + " " + request : "[HVWin] state=closed";

        internal void Release(int lease)
        {
            if (lease != 0) GL.IssuePluginEvent(retire, lease);
        }

        internal void PollRetired()
        {
            GL.IssuePluginEvent(retire, 0);
        }

        public void Dispose()
        {
            if (key != 0) HVW_CloseV1(key);
            key = 0;
        }
    }
}
#endif
