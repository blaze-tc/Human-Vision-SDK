using System;
using System.Reflection;
using System.Runtime.InteropServices;
using HumanVision.Input;
using HumanVision.Interop;
using NUnit.Framework;
using UnityEngine;

namespace HumanVision.Tests
{
    public sealed class HumanVisionIndependentRuntimeTests
    {
        [Test]
        [Platform("Win")]
        public void ResetLookupKeepsFirstNewBody()
        {
            var root = Environment.GetEnvironmentVariable("HV_TEST_RUNTIME_ROOT");
            if (string.IsNullOrEmpty(root)) Assert.Ignore("Set HV_TEST_RUNTIME_ROOT to run the CPU identity fixture.");
            var bytes = System.IO.File.ReadAllBytes(System.IO.Path.Combine(root, "tests/testdata/d0_1_human_pose.bgr"));
            IntPtr pixels = Marshal.AllocHGlobal(bytes.Length);
            IntPtr bodies = Marshal.AllocHGlobal(8 * (72 + 32 * 48));
            HumanVisionRuntimeControl control = null;
            try
            {
                Marshal.Copy(bytes, 0, pixels, bytes.Length);
                control = new HumanVisionRuntimeControl(new HumanVisionConfig { RuntimeRoot = root, Profile = "cpu", MaxBodies = 1 });
                for (int i = 0; !control.PollStarted(out string error); ++i)
                {
                    Assert.That(error, Is.Empty);
                    Assert.Less(i, 2000, "CPU runtime did not start.");
                    System.Threading.Thread.Sleep(5);
                }
                RuntimeStatsNative CopyRaw()
                {
                    var stats = new RuntimeStatsNative { Size = (uint)Marshal.SizeOf<RuntimeStatsNative>(), Version = RuntimeBindings.Version };
                    Assert.AreEqual(0, control.Copy(0, bodies, 8, out _, ref stats));
                    return stats;
                }
                RuntimeStatsNative Publish(long id)
                {
                    System.Threading.Thread.Sleep(110);
                    var frame = new HVVideoFrameNative {
                        StructSize = Marshal.SizeOf<HVVideoFrameNative>(), Width = 218, Height = 346, StrideBytes = 654,
                        PixelFormat = HVPixelFormat.Bgr24, FrameId = id, TimestampUs = RuntimeBindings.HV_RuntimeClockUs(),
                        Data = pixels, DataBytes = bytes.Length
                    };
                    control.Submit(ref frame);
                    for (int i = 0; i < 1000; ++i)
                    {
                        System.Threading.Thread.Sleep(5);
                        var stats = CopyRaw();
                        if (stats.Frame == id) return stats;
                    }
                    throw new TimeoutException("CPU runtime did not publish frame " + id);
                }

                var initial = Publish(42);
                Assert.True(control.TryGetCanonicalIdentity(initial.Frame, initial.BodySequence, out _));
                Assert.True(control.TryGetProgress(out var before));
                Assert.AreEqual(42, before.FrameId);
                var full = new[] { new HVRectNative { Width = 1, Height = 1 } };
                control.SetRegions(full, 1);
                var reset = CopyRaw();
                Assert.AreEqual(0, reset.Frame);
                var next = Publish(43);
                // 先查旧快照，期间已发布的下一条有效身份必须能重试，不能依赖第 44 帧。
                Assert.False(control.TryGetCanonicalIdentity(reset.Frame, reset.BodySequence, out _));
                Assert.True(control.TryGetCanonicalIdentity(next.Frame, next.BodySequence, out var first),
                    "The stale lookup consumed frame 43.");
                Assert.AreEqual(1, first.RegionRevision);
                Assert.True(control.TryGetProgress(out var progress));
                Assert.AreEqual(43, progress.FrameId);
                Assert.AreEqual(1, progress.RegionRevision);
                Assert.True(control.TryGetCanonicalIdentity(next.Frame, next.BodySequence, out var again));
                Assert.AreEqual(first.Sequence, again.Sequence);
                control.SetRegions(full, 2);
                reset = CopyRaw();
                Assert.False(control.TryGetCanonicalIdentity(reset.Frame, reset.BodySequence, out _));
                var last = Publish(45);
                Assert.True(control.TryGetCanonicalIdentity(last.Frame, last.BodySequence, out var after));
                Assert.AreEqual(2, after.RegionRevision);
            }
            finally
            {
                Marshal.FreeHGlobal(bodies);
                Marshal.FreeHGlobal(pixels);
                if (control != null)
                {
                    control.RequestClose();
                    for (int i = 0; i < 1000 && !control.PollRetired(); ++i) System.Threading.Thread.Sleep(5);
                    Assert.True(control.Released);
                }
            }
        }

        [TestCase(HumanVisionExecutionPolicy.CompatibleUnityInput)]
        [TestCase(HumanVisionExecutionPolicy.IndependentPreferred)]
        [Platform("Win")]
        public void RegionResetHidesPreviousFrameAndDoesNotRepeatBody(HumanVisionExecutionPolicy policy)
        {
            var root = Environment.GetEnvironmentVariable("HV_TEST_RUNTIME_ROOT");
            if (string.IsNullOrEmpty(root)) Assert.Ignore("Set HV_TEST_RUNTIME_ROOT to run the CPU identity fixture.");
            var bytes = System.IO.File.ReadAllBytes(System.IO.Path.Combine(root, "tests/testdata/d0_1_human_pose.bgr"));
            var session = new HumanVisionRuntimeSession(new HumanVisionConfig {
                RuntimeRoot = root, Profile = "cpu", MaxBodies = 1, ExecutionPolicy = policy
            });
            IntPtr pixels = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, pixels, bytes.Length);
                for (int i = 0; !session.PollInitialization(out string error); ++i)
                {
                    Assert.That(error, Is.Empty);
                    Assert.Less(i, 2000);
                    System.Threading.Thread.Sleep(5);
                }
                void Accept(long frame)
                {
                    System.Threading.Thread.Sleep(110);
                    Assert.True(session.SubmitFrame(pixels, 218, 346, 654, HumanVisionPixelFormat.Bgr24,
                        frame, RuntimeBindings.HV_RuntimeClockUs(), bytes.Length));
                    for (int i = 0; i < 1000; ++i)
                    {
                        System.Threading.Thread.Sleep(5);
                        if (session.PollLatestResult() && session.SourceFrameId == frame) return;
                    }
                    Assert.Fail("No accepted CPU result for frame " + frame);
                }
                Accept(42);
                long first = session.ResultSequence;
                Assert.Greater(first, 0);
                session.SetRegions(new[] { new Rect(0, 0, 1, 1) }, 1);
                Assert.Zero(session.BodyCount);
                Assert.Zero(session.SampledCount);
                Assert.Zero(session.SourceFrameId);
                Assert.Zero(session.SourceTimestampUs);
                Assert.Zero(session.ResultConfigEpoch);
                Assert.False(session.PollLatestResult());
                Accept(43);
                Assert.Greater(session.ResultSequence, first);
                Assert.False(session.PollLatestResult(), "Retry must not publish the same body again.");
                Assert.AreEqual(43, session.SourceFrameId);
            }
            finally
            {
                session.RequestClose();
                for (int i = 0; !session.TryCompleteClose(); ++i)
                {
                    Assert.Less(i, 1000);
                    System.Threading.Thread.Sleep(5);
                }
                Marshal.FreeHGlobal(pixels);
            }
        }

        [Test]
        public void IdentityReaderPreservesBothCursorsAndSeparatesEpochs()
        {
            var copy = new ObservationIdentityReader();
            var progress = new ObservationIdentityReader();
            var buffer = Marshal.AllocHGlobal(Marshal.SizeOf<RuntimeObservationHeaderNative>());
            ulong published = 3;
            int Read(IntPtr handle, ulong after, IntPtr target, uint capacity, ref RuntimeObservationReadNative read)
            {
                if (after >= published) return RuntimeControlBindings.NoData;
                ulong id = Math.Max(after + 1, published > 64 ? published - 63 : 1UL);
                read.LostCount = id - after - 1;
                read.NextCursor = id;
                read.Written = 1;
                var header = new RuntimeObservationHeaderNative {
                    Size = 12952, Version = 1, Kind = id == 2 ? 1u : 0u, Sequence = id, BodyCount = 0,
                    SourceId = 9, Generation = id < 4 ? 1UL : 2UL, ConfigEpoch = id < 5 ? 1UL : 2UL,
                    RegionRevision = 1, FrameId = id == 1 ? 0 : id <= 5 ? 42 : (long)id, BodySequence = (long)id
                };
                Marshal.StructureToPtr(header, target, false);
                return 0;
            }
            int Lookup(ObservationIdentityReader reader, long frame, long body, ulong generation = 0, ulong epoch = 0)
                => reader.Find(Read, IntPtr.Zero, buffer, 1, frame, body, generation == 0 ? 0UL : 9UL,
                    generation, epoch, out _);
            try
            {
                Assert.AreEqual(0, Lookup(copy, 0, 1), "A published empty frame zero is valid.");
                Assert.AreEqual(2, Lookup(copy, 42, 2), "Hands cannot satisfy a body query.");
                Assert.AreEqual(0, Lookup(copy, 42, 3), "Keep identities passed by a failed lookup.");
                Assert.AreEqual(0, Lookup(progress, 42, 0, 1, 1));
                published = 4;
                Assert.AreEqual(0, Lookup(progress, 42, 0, 2, 1), "Same frame in a new generation.");
                Assert.AreEqual(2, Lookup(progress, 42, 0, 1, 1));
                published = 5;
                Assert.AreEqual(0, Lookup(progress, 42, 0, 2, 2), "Same frame in a new epoch.");
                Assert.AreEqual(2, Lookup(progress, 42, 0, 2, 1));
                published = 80;
                Assert.AreEqual(0, Lookup(copy, 80, 80));
                Assert.AreEqual(2, Lookup(copy, 42, 3));
                Assert.AreEqual(13UL, copy.Lost);
                Assert.AreEqual(0UL, progress.Lost);
                Assert.AreEqual(0, Lookup(progress, 80, 0, 2, 2));
                Assert.AreEqual(11UL, progress.Lost);
                Assert.AreEqual(0, Lookup(copy, 17, 17), "Oldest retained body in a full window.");
                published = 81;
                Assert.AreEqual(0, Lookup(copy, 81, 81));
                Assert.AreEqual(2, Lookup(copy, 17, 17), "Evict the oldest header on wrap.");
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        [Test]
        public void IdentityReaderReturnsNativeErrorsEvenWhenNothingWasWritten()
        {
            int Fail(IntPtr h, ulong cursor, IntPtr target, uint cap, ref RuntimeObservationReadNative r) => -1;
            var reader = new ObservationIdentityReader();
            Assert.AreEqual(-1, reader.Find(Fail, IntPtr.Zero, IntPtr.Zero, 0, 7, 1, 0, 0, 0, out _));
        }

        private static FieldInfo PolicyField()
        {
            var field = typeof(HumanVisionSdkOptions).GetField("ExecutionPolicy");
            Assert.That(field, Is.Not.Null, "The SDK does not expose its execution policy yet.");
            return field;
        }
        private static void Policy(HumanVisionSdkOptions options, string value)
        {
            var field = PolicyField(); field.SetValue(options, Enum.Parse(field.FieldType, value));
        }
        [Test] public void CompatibleInputRemainsTheDefault()
        {
            var options = new HumanVisionSdkOptions();
            Assert.That(PolicyField().GetValue(options).ToString(), Is.EqualTo("CompatibleUnityInput"));
        }
        [TestCase(InputKind.Video)]
        [TestCase(InputKind.WebCamera)]
        public void IndependentRequiredRejectsUnsupportedDriverBeforeStarting(InputKind kind)
        {
            var options = new HumanVisionSdkOptions { SourceKind = kind, OpenInputOnInitialize = true };
            options.Input.VideoPath = "existing-Unity-owned-video.mp4";
            Policy(options, "IndependentRequired");
            var error = Assert.Throws<ArgumentException>(options.Validate);
            Assert.That(error.Message, Does.Contain("RTSP"));
        }
        [Test] public void IndependentRtspSettingsSurviveCloningWithoutMutatingTheCaller()
        {
            var options = new HumanVisionSdkOptions { SourceKind = InputKind.Rtsp };
            options.Input.RtspUrl = "rtsp://127.0.0.1:18569/Exercise-11.mp4";
            Policy(options, "IndependentRequired");
            var copy = options.Clone();
            Assert.That(PolicyField().GetValue(copy).ToString(), Is.EqualTo("IndependentRequired"));
            copy.Input.RtspUrl = "rtsp://127.0.0.1:18569/changed";
            Assert.That(options.Input.RtspUrl, Does.EndWith("Exercise-11.mp4"));
            Assert.DoesNotThrow(options.Validate);
        }
        [Test] public void IndependentProgressIsQueriedThroughTheController()
        {
            var method = typeof(HumanVisionManager).GetMethod("TryGetRuntimeProgress", BindingFlags.Public | BindingFlags.Instance);
            Assert.That(method, Is.Not.Null, "Native progress must be queryable without a Unity Update.");
            var owner = new GameObject("independent progress without a session");
            try {
                var manager = owner.AddComponent<HumanVisionManager>();
                var args = new object[] { null };
                Assert.False((bool)method.Invoke(manager, args), "An absent native counter must not be reported as a measured zero.");
            } finally { UnityEngine.Object.DestroyImmediate(owner); }
        }
        [TestCase(false, true, 1920, 1080, 0, 512, 288, 0, 0)]
        [TestCase(false, true, 3840, 2160, 0, 960, 544, 0, 0)]
        [TestCase(false, false, 640, 480, 0, 512, 288, 0, 0)]
        [TestCase(true, true, 1920, 1080, 0, 512, 288, 512, 288)]
        [TestCase(true, true, 3840, 2160, 0, 384, 224, 512, 288)]
        [TestCase(true, false, 1920, 1080, 0, 512, 288, 1920, 1080)]
        [TestCase(true, true, 1280, 720, 640, 256, 192, 1280, 720)]
        public void IndependentSourceOriginalDoesNotChangeAndroidAnalysisTransport(bool android, bool modelSized,
            int width, int height, int detectorWidth, int poseWidth, int poseHeight, int expectedWidth, int expectedHeight)
        {
            Assert.That(HumanVisionSdk.IndependentSourceSize(android, modelSized, new Vector2Int(width, height),
                detectorWidth, poseWidth, poseHeight), Is.EqualTo(new Vector2Int(expectedWidth, expectedHeight)));
        }
        [Test] public void SdkRtspColorUsesOriginalSourceWithoutMutatingRequestedAnalysisSettings()
        {
            var options = new HumanVisionSdkOptions { SourceKind = InputKind.Rtsp, AutoSelectRtspStream = true, RtspTcp = false };
            options.Input.RequestedWidth = 640; options.Input.RequestedHeight = 360;
            options.Input.RtspUrl = "rtsp://127.0.0.1:554/camera/substream";
            var source = (RtspSourceSettings)options.ToSourceSettings();
            Assert.That(source.RequestedWidth, Is.Zero); Assert.That(source.RequestedHeight, Is.Zero);
            Assert.That(options.Input.RequestedWidth, Is.EqualTo(640)); Assert.That(options.Input.RequestedHeight, Is.EqualTo(360));
            Assert.That(source.Transport, Is.EqualTo(RtspTransport.Udp));
            var stream = HumanVisionSdk.OriginalRtspStream(options);
            Assert.That(stream.Address.OriginalString, Is.EqualTo(options.Input.RtspUrl), "The explicit source URL is not replaced by a lower-load substream.");
        }
        [TestCase(InputKind.WebCamera)] [TestCase(InputKind.Video)]
        public void NonRtspCaptureRequestsRemainUnchanged(InputKind kind)
        {
            var options = new HumanVisionSdkOptions { SourceKind = kind };
            options.Input.RequestedWidth = 640; options.Input.RequestedHeight = 480;
            var source = options.ToSourceSettings();
            Assert.That(source.RequestedWidth, Is.EqualTo(640)); Assert.That(source.RequestedHeight, Is.EqualTo(480));
        }
        [Test] public void DeferredControlLayoutsMatchTheSeparateNativeHandleProtocol()
        {
            var assembly = typeof(HumanVisionManager).Assembly;
            foreach (var pair in new[] {
                new object[] { "RuntimeControllerConfigNative", 48 },
                new object[] { "RuntimeSourceNative", 80 },
                new object[] { "RuntimeRequestStatusNative", 544 },
                new object[] { "RuntimeCapabilitiesNative", 912 },
                new object[] { "RuntimePreviewNative", 64 },
                new object[] { "RuntimeControlTableNative", 192 },
                new object[] { "RuntimeSourceProgressNative", 120 },
                new object[] { "RuntimeLiveBindingNative", 56 },
                new object[] { "RuntimeLiveTableNative", 104 },
                new object[] { "RuntimeLiveConfigNative", 32 },
                new object[] { "RuntimeLiveFrameNative", 152 }
            }) {
                var type = assembly.GetType("HumanVision.Interop." + pair[0]);
                Assert.That(type, Is.Not.Null, "Missing additive controller binding: " + pair[0]);
                Assert.That(Marshal.SizeOf(type), Is.EqualTo(pair[1]), type.Name);
            }
        }
        [Test] public void SourceProgressStreamingDoesNotDependOnClaimsOrCanonicalResults()
        {
            var value = new HumanVision.Interop.RuntimeSourceProgressNative {
                SourceId = 77, Generation = 3, ConfigEpoch = 9, State = 2, DecodedFrames = 100,
                AcquiredFrames = 99, LivePublishedFrames = 98, AnalysisPublishedFrames = 97, AnalysisClaimedFrames = 0
            }.Managed;
            Assert.That(value.Streaming, Is.True);
            Assert.That(value.SourceId, Is.EqualTo(77)); Assert.That(value.Generation, Is.EqualTo(3));
            Assert.That(value.AnalysisClaimedFrames, Is.Zero); Assert.That(value.LivePublishedFrames, Is.EqualTo(98));
        }
    }
}
