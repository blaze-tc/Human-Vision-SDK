using System;
using System.Runtime.InteropServices;
using System.Text;

namespace HumanVision.Interop
{
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct RuntimeControllerConfigNative
    { internal uint Size, Version; internal RuntimeConfigNative Runtime; internal uint ExecutionPolicy, RetirementTimeoutMs; }
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct RuntimeSourceNative
    {
        internal uint Size, Version, Kind, Flags;
        internal IntPtr Library, Url, HardwareCodec;
        internal ulong SourceId;
        internal uint Width, Height, TimeoutMs, ReconnectDelayMs, TransportTcp, RotationDegrees, MirrorX, Reserved;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal unsafe struct RuntimeRequestStatusNative
    {
        internal uint Size, Version; internal ulong RequestId;
        internal uint Status, State; internal int Result; internal uint Reserved;
        internal fixed byte Message[512];
        internal string Error { get { fixed (byte* text = Message) return RuntimeControlBindings.Text(text, 512); } }
    }
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal unsafe struct RuntimeCapabilitiesNative
    {
        internal uint Size, Version, Level, UsesGpuImageService;
        internal fixed byte Source[128], ImageService[128], Backend[128], FallbackReason[512];
        internal string SourceText { get { fixed (byte* text = Source) return RuntimeControlBindings.Text(text, 128); } }
        internal string ImageServiceText { get { fixed (byte* text = ImageService) return RuntimeControlBindings.Text(text, 128); } }
        internal string BackendText { get { fixed (byte* text = Backend) return RuntimeControlBindings.Text(text, 128); } }
        internal string FallbackText { get { fixed (byte* text = FallbackReason) return RuntimeControlBindings.Text(text, 512); } }

        internal bool HasSameText(ref RuntimeCapabilitiesNative other)
        {
            fixed (byte* a = Source, b = other.Source) if (!SameText(a, b, 128)) return false;
            fixed (byte* a = ImageService, b = other.ImageService) if (!SameText(a, b, 128)) return false;
            fixed (byte* a = Backend, b = other.Backend) if (!SameText(a, b, 128)) return false;
            fixed (byte* a = FallbackReason, b = other.FallbackReason) return SameText(a, b, 512);
        }

        // 沿用 Text 的 UTF-8 截止规则，忽略终止符之后的字节。
        private static bool SameText(byte* a, byte* b, int capacity)
        {
            for (int i = 0; i < capacity; ++i) {
                if (a[i] != b[i]) return false;
                if (a[i] == 0) break;
            }
            return true;
        }
    }
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct RuntimeStatsV3Native
    {
        internal uint Size, Version, State, CapabilityLevel;
        internal ulong ConfigEpoch, SourceId, Generation, FrameId, NativeInputFrames, InputErrors, RuntimeErrors, JournalOverruns;
        internal long ClockOffsetUs, ClockUncertaintyUs;
        internal RuntimeStatsV2Native Runtime;
        internal uint SourceWidth, SourceHeight, AnalysisWidth, AnalysisHeight;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct RuntimePreviewNative
    {
        internal uint Size, Version, Width, Height, StrideBytes, RgbaBytes;
        internal ulong SourceId, Generation, FrameId, ConfigEpoch;
        internal long TimestampUs;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct RuntimeObservationHeaderNative
    {
        internal uint Size, Version, Kind, BodyCount;
        internal ulong Sequence, SourceId, Generation, ConfigEpoch;
        internal long FrameId, RegionRevision, BodySequence, HandSequence, PublicationTimestampUs;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct RuntimeObservationReadNative
    {
        internal uint Size, Version, Written, Reserved;
        internal ulong NextCursor, LostCount;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct RuntimeControlTableNative
    {
        internal uint Size, Version;
        internal IntPtr CreateDeferred, RequestStart, RequestSource, RequestPause, RequestResume, RequestStop,
            RequestReconfigure, RequestClose, TryRelease, Copy, GetRequestStatus, GetCapabilities, GetStatsV3,
            ReadObservations, Submit, SetRegions, GetDiagnostics, CopyPreview, RequestSnapshot, CopySnapshot, CancelSnapshot;
        internal IntPtr GetSourceProgressV1, AttachLivePreviewV1;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct RuntimePairNative
    {
        internal uint Size, Version, RawCount, SampledCount;
        internal ulong SourceId, Generation, ConfigEpoch;
        internal RuntimeStatsNative Stats;
        internal RuntimeStatsV3Native Progress;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct RuntimePairTableNative
    {
        internal RuntimeControlTableNative Prefix;
        internal IntPtr CopyPair;
    }
    internal sealed class RuntimeControlBindings
    {
        internal const int Ok = 0, Busy = 1, NoData = 2, Unsupported = 3, Timeout = 4, BufferTooSmall = 5;
        [DllImport("humanvision", CallingConvention = CallingConvention.Cdecl)]
        private static extern int HV_QueryRuntimeControlApiV1(uint version, ref RuntimePairTableNative table);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int CreateFn(ref RuntimeControllerConfigNative config, out IntPtr handle, StringBuilder error, uint capacity);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int RequestFn(IntPtr handle, out ulong request);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int SourceFn(IntPtr handle, ref RuntimeSourceNative source, out ulong request);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int ReleaseFn(IntPtr handle);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int CopyFn(IntPtr handle, long sampleTime, IntPtr bodies, uint capacity, out uint written, ref RuntimeStatsNative stats);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int StatusFn(IntPtr handle, ulong request, ref RuntimeRequestStatusNative status);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int CapsFn(IntPtr handle, ref RuntimeCapabilitiesNative capabilities);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int StatsFn(IntPtr handle, ref RuntimeStatsV3Native stats);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int SubmitFn(IntPtr handle, ref HVVideoFrameNative frame);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int RegionsFn(IntPtr handle, [In] HVRectNative[] regions, uint count, long revision);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int DiagnosticsFn(IntPtr handle, StringBuilder text, uint capacity);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int PreviewFn(IntPtr handle, ulong after, IntPtr rgba, uint capacity, ref RuntimePreviewNative info);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int ObservationsFn(IntPtr handle, ulong after, IntPtr entries, uint capacity, ref RuntimeObservationReadNative read);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int CancelSnapshotFn(IntPtr handle, ulong request);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int SourceProgressFn(IntPtr handle, ref RuntimeSourceProgressNative progress);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int AttachLiveFn(IntPtr handle, ref RuntimeLiveConfigNative config, ref RuntimeLiveBindingNative binding);
        internal readonly CreateFn CreateDeferred;
        internal readonly RequestFn RequestStart, RequestClose, RequestSnapshot;
        internal readonly SourceFn RequestSource;
        internal readonly ReleaseFn TryRelease;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int CopyPairFn(IntPtr handle, long sampleTime, IntPtr raw, IntPtr sampled, uint capacity, ref RuntimePairNative pair);
        internal readonly CopyFn Copy;
        internal readonly CopyPairFn CopyPair;
        internal readonly StatusFn GetRequestStatus;
        internal readonly CapsFn GetCapabilities;
        internal readonly StatsFn GetStatsV3;
        internal readonly SubmitFn Submit;
        internal readonly RegionsFn SetRegions;
        internal readonly DiagnosticsFn GetDiagnostics;
        internal readonly PreviewFn CopyPreview, CopySnapshot;
        internal readonly ObservationsFn ReadObservations;
        internal readonly CancelSnapshotFn CancelSnapshot;
        internal readonly SourceProgressFn GetSourceProgress;
        internal readonly AttachLiveFn AttachLivePreview;
        private static RuntimeControlBindings instance;
        internal static RuntimeControlBindings Load()
        {
            if (instance != null) return instance;
            var extended = new RuntimePairTableNative();
            extended.Prefix.Size = (uint)Marshal.SizeOf<RuntimePairTableNative>();
            extended.Prefix.Version = 1;
            int result;
            try { result = HV_QueryRuntimeControlApiV1(1, ref extended); }
            catch (EntryPointNotFoundException e) { throw new NotSupportedException("The installed native SDK has no independent runtime API. Install the matching SDK/Input candidate together.", e); }
            // The unreleased 20-function table can still run while its matching
            // native candidate is being replaced. Cancellation is explicitly absent.
            uint requiredBytes = (uint)(8 + 20 * IntPtr.Size);
            var table = extended.Prefix;
            if (result != 0 || table.Version != 1 || table.Size < requiredBytes)
                throw new NotSupportedException("The native SDK independent runtime contract is incompatible (" + result + ").");
            return instance = new RuntimeControlBindings(table, extended.CopyPair);
        }
        private RuntimeControlBindings(RuntimeControlTableNative t, IntPtr pair)
        {
            CreateDeferred = Function<CreateFn>(t.CreateDeferred); RequestStart = Function<RequestFn>(t.RequestStart);
            RequestSource = Function<SourceFn>(t.RequestSource); RequestClose = Function<RequestFn>(t.RequestClose);
            TryRelease = Function<ReleaseFn>(t.TryRelease); Copy = Function<CopyFn>(t.Copy);
            CopyPair = t.Size >= Marshal.SizeOf<RuntimePairTableNative>() && pair != IntPtr.Zero
                ? Function<CopyPairFn>(pair) : null;
            GetRequestStatus = Function<StatusFn>(t.GetRequestStatus); GetCapabilities = Function<CapsFn>(t.GetCapabilities);
            GetStatsV3 = Function<StatsFn>(t.GetStatsV3); Submit = Function<SubmitFn>(t.Submit);
            SetRegions = Function<RegionsFn>(t.SetRegions); GetDiagnostics = Function<DiagnosticsFn>(t.GetDiagnostics);
            CopyPreview = Function<PreviewFn>(t.CopyPreview); RequestSnapshot = Function<RequestFn>(t.RequestSnapshot);
            CopySnapshot = Function<PreviewFn>(t.CopySnapshot);
            ReadObservations = Function<ObservationsFn>(t.ReadObservations);
            CancelSnapshot = t.Size >= 8 + 21 * IntPtr.Size && t.CancelSnapshot != IntPtr.Zero
                ? Function<CancelSnapshotFn>(t.CancelSnapshot) : null;
            GetSourceProgress = t.Size >= 8 + 22 * IntPtr.Size && t.GetSourceProgressV1 != IntPtr.Zero ? Function<SourceProgressFn>(t.GetSourceProgressV1) : null;
            AttachLivePreview = t.Size >= 8 + 23 * IntPtr.Size && t.AttachLivePreviewV1 != IntPtr.Zero ? Function<AttachLiveFn>(t.AttachLivePreviewV1) : null;
        }
        private static T Function<T>(IntPtr address) where T : Delegate
        {
            if (address == IntPtr.Zero) throw new NotSupportedException("Native runtime control function is missing.");
            return Marshal.GetDelegateForFunctionPointer<T>(address);
        }
        internal static unsafe string Text(byte* text, int capacity)
        { int length = 0; while (length < capacity && text[length] != 0) length++; return Encoding.UTF8.GetString(text, length); }
    }
}
