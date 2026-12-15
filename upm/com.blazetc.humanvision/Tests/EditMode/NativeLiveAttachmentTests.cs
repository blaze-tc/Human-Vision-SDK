using HumanVision.Demo;
using HumanVision.Input;
using HumanVision.Interop;
using NUnit.Framework;
using UnityEngine;
namespace HumanVision.Tests
{
    public sealed class NativeLiveAttachmentTests
    {
        [Test] public void OldSettingsKeepOriginalAndUnknownLimitsAreRejectedBeforeOpening()
        {
            var saved = JsonUtility.FromJson<HumanVisionSettingsData>("{\"Version\":1}");
            Assert.AreEqual(HumanVisionRtspPreviewSize.Original, saved.RtspPreviewSize);
            var options = new HumanVisionSdkOptions();
            Assert.AreEqual(HumanVisionRtspPreviewSize.Original, options.RtspPreviewSize);
            options.RtspPreviewSize = (HumanVisionRtspPreviewSize)99;
            Assert.Throws<System.ArgumentException>(() => options.Validate());
            var invalid = HumanVisionSettingsData.FromOptions(options);
            Assert.Throws<System.ArgumentException>(() => invalid.Validate());
        }
        [TestCase(HumanVisionRtspPreviewSize.Original, 0, 0)]
        [TestCase(HumanVisionRtspPreviewSize.Fit1080p, 1920, 1080)]
        [TestCase(HumanVisionRtspPreviewSize.Fit720p, 1280, 720)]
        public void OnlyLiveTargetsUseTheExplicitLimitAcrossRetryAndSettingsRoundTrip(
            HumanVisionRtspPreviewSize size, int width, int height)
        {
            var options = new HumanVisionSdkOptions { SourceKind = InputKind.Rtsp, RtspPreviewSize = size };
            options.Input.RtspUrl = "rtsp://localhost/main";
            options.Input.RequestedWidth = 640;
            options.Input.RequestedHeight = 360;
            var saved = HumanVisionSettingsData.FromOptions(options.Clone()).Clone();
            saved.Validate();
            var applied = saved.ToOptions();
            applied.ExecutionPolicy = HumanVisionExecutionPolicy.IndependentRequired;
            applied.Validate();
            Assert.AreEqual(size, applied.RtspPreviewSize);
            Assert.AreEqual(options.Input.RtspUrl, HumanVisionSdk.OriginalRtspStream(applied).Address.OriginalString);
            Assert.AreEqual(640, applied.Input.RequestedWidth);
            Assert.AreEqual(360, applied.Input.RequestedHeight);
            var go = new GameObject("live limits");
            var source = go.AddComponent<HumanVisionNativeFrameSource>();
            var provider = new Provider();
            try {
                source.ConfigureLive(provider, applied);
                applied.RtspPreviewSize = HumanVisionRtspPreviewSize.Original;
                source.Tick(); source.Tick();
                Assert.AreEqual(3, provider.Calls);
                Assert.AreEqual(width, provider.Width);
                Assert.AreEqual(height, provider.Height);
                StringAssert.Contains("limit=" + (width == 0 ? "original" : width + "x" + height),
                    source.AppendLiveDiagnostics("runtime"));
            } finally { source.Close(); source.Tick(); Object.DestroyImmediate(go); }
        }
        [Test] public void OnlyKnownCpuImageServiceMapsLegacyNoDataToUnsupported() {
            Assert.AreEqual(RuntimeControlBindings.Unsupported, HumanVisionRuntimeControl.DecoderStatus(RuntimeControlBindings.NoData, "native-cpu-rgba"));
            Assert.AreEqual(RuntimeControlBindings.NoData, HumanVisionRuntimeControl.DecoderStatus(RuntimeControlBindings.NoData, "native-vulkan"));
            Assert.AreEqual(RuntimeControlBindings.NoData, HumanVisionRuntimeControl.DecoderStatus(RuntimeControlBindings.NoData, null));
            Assert.AreEqual(RuntimeControlBindings.Busy, HumanVisionRuntimeControl.DecoderStatus(RuntimeControlBindings.Busy, "native-cpu-rgba"));
            Assert.AreEqual(RuntimeControlBindings.Ok, HumanVisionRuntimeControl.DecoderStatus(RuntimeControlBindings.Ok, "native-cpu-rgba"));
        }
        [Test] public void OnlyMissingDecoderApiCanUseRuntimeIdentityAlone() {
            var decoder = new HumanVisionSourceProgress { SourceId = 91, Generation = 9, ConfigEpoch = 2, Streaming = true };
            Assert.IsTrue(HumanVisionSdk.MatchesDecoder(RuntimeControlBindings.Unsupported, default, 91, 9, 2));
            Assert.IsTrue(HumanVisionSdk.MatchesDecoder(0, decoder, 91, 9, 2));
            Assert.IsFalse(HumanVisionSdk.MatchesDecoder(0, decoder, 91, 8, 2));
            Assert.IsFalse(HumanVisionSdk.MatchesDecoder(0, decoder, 91, 9, 1));
            Assert.IsFalse(HumanVisionSdk.MatchesDecoder(0, decoder, 92, 9, 2));
            Assert.IsFalse(HumanVisionSdk.MatchesDecoder(RuntimeControlBindings.NoData, decoder, 91, 9, 2));
            Assert.IsFalse(HumanVisionSdk.MatchesDecoder(RuntimeControlBindings.Busy, decoder, 91, 9, 2));
            decoder.Streaming = false;
            Assert.IsFalse(HumanVisionSdk.MatchesDecoder(0, decoder, 91, 9, 2));
        }
        [Test] public void StopTimeoutNeverFakesCompletion() {
            Assert.IsFalse(HumanVisionSdkLifetime.WaitExpired(true, false, 4.999));
            Assert.IsTrue(HumanVisionSdkLifetime.WaitExpired(true, false, 5));
            Assert.IsFalse(HumanVisionSdkLifetime.WaitExpired(true, true, 5));
            Assert.IsFalse(HumanVisionSdkLifetime.WaitExpired(false, false, 6));
        }
        private sealed class Provider : INativeLiveAttachmentProvider, INativeLiveConsumerApi {
            internal int Calls, BusyUntil = 2, Creates, Failure;
            internal uint Width, Height;
            public int Attach(ref RuntimeLiveConfigNative config, out RuntimeLiveBindingNative binding) {
                binding = new RuntimeLiveBindingNative { SourceId = 77 }; Width = config.MaxWidth; Height = config.MaxHeight;
                return ++Calls <= BusyUntil ? RuntimeControlBindings.Busy : Failure;
            }
            public INativeLiveConsumerApi CreateConsumer(RuntimeLiveBindingNative binding) { ++Creates; if(ThrowOnCreate)throw new System.InvalidOperationException("attach interrupted");return this; }
            public bool TryGetSourceProgress(out HumanVisionSourceProgress progress) { progress = new HumanVisionSourceProgress { SourceId = 77, Generation = 1, Streaming = true, State = 2, DecodedFrames = 100 }; return true; }
            internal bool WithImage, ThrowOnCreate;
            internal int Closes, Releases;
            internal ulong Target;
            public InputSourceState State { get; set; } = InputSourceState.Streaming;
            public string LastError => "";
            public bool TryGetGeometry(out NativeLiveGeometry geometry) {
                geometry = new NativeLiveGeometry { Generation = 1, SourceWidth = 1920, SourceHeight = 1080, Width = 4, Height = 2 };
                return WithImage;
            }
            public int BindTargets(System.IntPtr[] pointers,uint width,uint height,ulong generation) { Target = generation; return 0; }
            public bool TryPoll(ulong after,out NativeLiveTextureFrame frame) {
                frame = new NativeLiveTextureFrame { Generation = 1, TargetGeneration = Target, Sequence = 1, Slot = 0,
                    Width = 4, Height = 2, SourceWidth = 1920, SourceHeight = 1080, ClockId = 42, DecodedTimestampUs = 100 };
                return WithImage && after == 0;
            }
            public int ReleaseSlot(uint slot,ulong generation,ulong sequence) => 0;
            public int RetireTargets() => 0;
            public bool TargetsRetired => true;
            public int Close() {Closes++;return 0;}
            public bool TryRelease() {Releases++;return true;}
            public void PumpRenderEvent() { }
        }
        [Test] public void ReservedEventInterruptedBeforeRecordingDoesNotStrandTheHandle() {
            int reserves=0,issued=0;
            Assert.Throws<System.Exception>(()=>RuntimeLivePreviewConsumer.RecordThenReserve(
                ()=>throw new System.Exception("record"),()=>{reserves++;return true;},()=>issued++));
            Assert.AreEqual(0,reserves);
            Assert.False(RuntimeLivePreviewConsumer.RecordThenReserve(()=>{},()=>false,()=>issued++));
            Assert.AreEqual(0,issued);
            Assert.True(RuntimeLivePreviewConsumer.RecordThenReserve(()=>{},()=>true,()=>issued++));
            Assert.AreEqual(1,issued);
        }
        [Test] public void AttachThenThrowRetiresOwnedHandleOnce() {
            var go=new GameObject("interrupted attachment");go.SetActive(false);
            var source=go.AddComponent<HumanVisionNativeFrameSource>();
            var provider=new Provider{BusyUntil=0,ThrowOnCreate=true};
            try {
                Assert.DoesNotThrow(()=>source.ConfigureLive(provider,true,false,0,0));
                source.Tick();source.Close();source.Tick();
                Assert.That(source.PreviewError,Does.Contain("attach interrupted"));
                Assert.That(provider.Closes,Is.EqualTo(1));Assert.That(provider.Releases,Is.EqualTo(1));
            } finally {Object.DestroyImmediate(go);}
        }
        [Test] public void MetadataDoesNotBorrowWhenSdkReadsPublishedDimensions() {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var go = new GameObject("live metadata");
            go.SetActive(false);
            var sdk = go.AddComponent<HumanVisionSdk>();
            var source = go.AddComponent<HumanVisionNativeFrameSource>();
            var provider = new Provider { BusyUntil = 0, WithImage = true };
            try {
                typeof(HumanVisionSdk).GetField("source", flags).SetValue(sdk, source);
                source.ConfigureLive(provider, true, false, 0, 0);
                Assert.That(sdk.GetColorImageWidth(), Is.Zero);
                source.Tick();
                var live = typeof(HumanVisionNativeFrameSource).GetField("live", flags).GetValue(source);
                var slot = ((System.Array)live.GetType().GetField("slots", flags).GetValue(live)).GetValue(0);
                var borrow = slot.GetType().GetField("Borrow", flags);
                for (int i = 0; i < 4; ++i) {
                    Assert.That(sdk.GetColorImageWidth(), Is.EqualTo(4));
                    Assert.That(sdk.GetColorImageHeight(), Is.EqualTo(2));
                }
                Assert.That((ulong)borrow.GetValue(slot), Is.Zero);
                provider.State = InputSourceState.Reconnecting;
                Assert.That(sdk.GetColorImageWidth(), Is.Zero);
                Assert.That(sdk.GetColorImageHeight(), Is.Zero);
                provider.State = InputSourceState.Streaming;
                Assert.That(sdk.GetColorImageTex(), Is.Not.Null);
                Assert.That((ulong)borrow.GetValue(slot), Is.EqualTo(1UL));
                typeof(HumanVisionSdk).GetProperty("State").SetValue(sdk, HumanVisionSdkState.Running);
                Assert.That(sdk.TryGetInputFrame(-1, out var input), Is.True);
                Assert.That(input.FrameId, Is.EqualTo(1));
                Assert.That((ulong)borrow.GetValue(slot), Is.EqualTo(2UL));
            } finally { source.Close(); source.Tick(); Object.DestroyImmediate(go); }
        }
        [Test] public void PreviewDisabledDoesNotAttachTheAndroidLiveBridge() {
            var go = new GameObject("independent analysis without preview");
            var source = go.AddComponent<HumanVisionNativeFrameSource>();
            var provider = new Provider { BusyUntil = 0 };
            try {
                source.ConfigureLive(provider, false, false, 0, 0);
                source.Tick();
                Assert.That(provider.Calls, Is.Zero);
                Assert.That(provider.Creates, Is.Zero);
                Assert.That(source.State, Is.EqualTo(InputSourceState.Streaming));
                Assert.That(source.PreviewError, Is.Empty);
                Assert.That(source.CurrentTexture, Is.Null);
            } finally { source.Close(); source.Tick(); Object.DestroyImmediate(go); }
        }
        [Test] public void TransientAttachBusyRetriesWithoutOpeningAnotherSourceOrRecordingPermanentError() {
            var go = new GameObject("live attach retry"); var source = go.AddComponent<HumanVisionNativeFrameSource>(); var provider = new Provider();
            try {
                source.ConfigureLive(provider,true,false,1920,1080);source.Tick();source.Tick();source.Tick();
                Assert.That(provider.Calls,Is.EqualTo(3));Assert.That(provider.Creates,Is.EqualTo(1));
                Assert.That(source.PreviewError,Is.Empty);Assert.That(source.State,Is.EqualTo(InputSourceState.Streaming));
            } finally { source.Close();source.Tick();Object.DestroyImmediate(go); }
        }
        [Test] public void ASessionOpenedAfterTheStallCanReadLiveProgressWithoutBorrowing() {
            var go = new GameObject("late diagnostics");
            var source = go.AddComponent<HumanVisionNativeFrameSource>();
            var provider = new Provider {BusyUntil = 0, WithImage = true};
            try {
                Assert.AreEqual("runtime",source.AppendLiveDiagnostics("runtime"));
                source.ConfigureLive(provider,true,false,0,0);
                source.Tick();
                string text=source.AppendLiveDiagnostics("runtime");
                StringAssert.StartsWith("runtime\n[HVLive] source=77 generation=1 target=1 last=1 ",text);
                StringAssert.Contains("slots=1,0,0 ",text);
                StringAssert.Contains("pending=False",text);
                StringAssert.Contains("decoded=1920x1080 preview=4x2",text);
                StringAssert.Contains("limit=original",text);
                StringAssert.DoesNotContain("rtsp://",text);
                Assert.IsEmpty(source.PreviewError);
                Assert.AreEqual(1,provider.Creates);
            } finally { source.Close(); source.Tick(); Object.DestroyImmediate(go); }
        }
        [Test] public void OriginalLiveZeroBoundsReachTheExistingDecoderUnchanged() {
            var go = new GameObject("original live attach"); var source = go.AddComponent<HumanVisionNativeFrameSource>(); var provider = new Provider { BusyUntil = 0 };
            try {
                source.ConfigureLive(provider, true, false, 0, 0);
                Assert.That(provider.Width, Is.Zero); Assert.That(provider.Height, Is.Zero); Assert.That(provider.Creates, Is.EqualTo(1));
            } finally { source.Close(); source.Tick(); Object.DestroyImmediate(go); }
        }
        [Test] public void UnsupportedOriginalPreviewReportsErrorWithoutStoppingHealthyAnalysis() {
            var go = new GameObject("unsupported original preview"); var source = go.AddComponent<HumanVisionNativeFrameSource>();
            var provider = new Provider { BusyUntil = 0, Failure = RuntimeControlBindings.Unsupported };
            try {
                source.ConfigureLive(provider, true, false, 0, 0); source.Tick();
                Assert.That(source.PreviewError, Does.Contain("Original-resolution")); Assert.That(source.PreviewError, Does.Contain("analysis remain active"));
                Assert.That(source.State, Is.EqualTo(InputSourceState.Streaming)); Assert.That(provider.Calls, Is.EqualTo(1)); Assert.That(source.CurrentTexture, Is.Null);
            } finally { source.Close(); source.Tick(); Object.DestroyImmediate(go); }
        }
        [Test] public void CloseCancelsPendingAttachWithoutReopeningTheSource() {
            var go = new GameObject("live attach cancel"); var source = go.AddComponent<HumanVisionNativeFrameSource>(); var provider = new Provider { BusyUntil = int.MaxValue };
            try {
                source.ConfigureLive(provider,true,false,1920,1080);source.Tick();int calls=provider.Calls;source.Close();source.Tick();source.Tick();
                Assert.That(provider.Calls,Is.EqualTo(calls));Assert.That(provider.Creates,Is.Zero);Assert.That(source.State,Is.EqualTo(InputSourceState.Stopped));
            } finally { Object.DestroyImmediate(go); }
        }
    }
}
