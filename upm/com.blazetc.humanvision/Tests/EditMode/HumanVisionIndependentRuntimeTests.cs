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
        [TestCase("no-data")]
        [TestCase("busy")]
        [TestCase("copy-error")]
        [TestCase("stats-error")]
        [TestCase("stats-no-data")]
        [TestCase("stats-busy")]
        [TestCase("identity-busy")]
        [TestCase("interleave")]
        [TestCase("hand")]
        [TestCase("revision")]
        [Platform("Win")]
        public void RejectedPollKeepsAcceptedGraphAndRetriesFinalFrame(string mode)
        {
            string root = Environment.GetEnvironmentVariable("HV_TEST_RUNTIME_ROOT");
            if (string.IsNullOrEmpty(root)) Assert.Ignore("Set HV_TEST_RUNTIME_ROOT to run the CPU snapshot fixture.");
            var pixels = System.IO.File.ReadAllBytes(System.IO.Path.Combine(root, "tests/testdata/d0_1_human_pose.bgr"));
            var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            var session = new HumanVisionRuntimeSession(new HumanVisionConfig {
                RuntimeRoot = root, Profile = "cpu", MaxBodies = 1, ExecutionPolicy = HumanVisionExecutionPolicy.IndependentPreferred
            });
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var api = RuntimeControlBindings.Load();
            var rawCopy = api.Copy;
            var statsRead = api.GetStatsV3;
            var journal = api.ReadObservations;
            var journalField = typeof(RuntimeControlBindings).GetField("ReadObservations", flags);
            var copyField = typeof(RuntimeControlBindings).GetField("Copy", flags);
            var statsField = typeof(RuntimeControlBindings).GetField("GetStatsV3", flags);
            var pairField = typeof(RuntimeControlBindings).GetField("CopyPair", flags);
            var pair = pairField?.GetValue(api);
            void Restore() {
                copyField.SetValue(api, rawCopy); statsField.SetValue(api, statsRead);
                journalField.SetValue(api, journal);
                pairField?.SetValue(api, pair);
            }
            void Send(long id) {
                System.Threading.Thread.Sleep(100);
                Assert.True(session.SubmitFrame(pin.AddrOfPinnedObject(), 218, 346, 654, HumanVisionPixelFormat.Bgr24,
                    id, RuntimeBindings.HV_RuntimeClockUs(), pixels.Length));
            }
            bool injected = false;
            int Copy(IntPtr h, long time, IntPtr target, uint cap, out uint written, ref RuntimeStatsNative stats) {
                if (time == 0 || mode == "stats-error") return rawCopy(h, time, target, cap, out written, ref stats);
                injected = true; written = 0;
                if (mode == "no-data") return RuntimeControlBindings.NoData;
                if (mode == "busy") return RuntimeControlBindings.Busy;
                if (mode == "copy-error") throw new InvalidOperationException("copy-error");
                if (mode == "interleave") {
                    Send(44);
                    for (int i = 0; i < 1000; ++i) {
                        System.Threading.Thread.Sleep(5);
                        if (rawCopy(h, 0, target, cap, out written, ref stats) == 0 && stats.Frame == 44) break;
                    }
                    Assert.AreEqual(44, stats.Frame);
                }
                int result = rawCopy(h, time, target, cap, out written, ref stats);
                if (mode == "hand") ++stats.HandSequence;
                if (mode == "revision") ++stats.Revision;
                return result;
            }
            int FailStats(IntPtr h, ref RuntimeStatsV3Native value) {
                injected = true;
                if (mode == "stats-error") throw new InvalidOperationException("stats-error");
                return mode == "stats-busy" ? RuntimeControlBindings.Busy : RuntimeControlBindings.NoData;
            }
            int BusyJournal(IntPtr h, ulong after, IntPtr buffer, uint capacity, ref RuntimeObservationReadNative read) {
                injected = true;
                return RuntimeControlBindings.Busy;
            }
            try {
                for (int i = 0; !session.PollInitialization(out string error); ++i) {
                    Assert.That(error, Is.Empty); Assert.Less(i, 2000); System.Threading.Thread.Sleep(5);
                }
                Send(42);
                for (int i = 0; !session.PollLatestResult(); ++i) { Assert.Less(i, 2000); System.Threading.Thread.Sleep(5); }
                Assert.AreEqual(42, session.SourceFrameId); Assert.AreEqual(1, session.BodyCount);
                long before = session.ResultSequence, stamp = session.SourceTimestampUs;
                int sampled = session.SampledCount;
                Send(43);
                for (int i = 0; ; ++i) {
                    if (session.TryGetRuntimeProgress(out var p) && p.FrameId == 43) break;
                    Assert.Less(i, 2000); System.Threading.Thread.Sleep(5);
                }
                // 模拟仍在使用旧表的插件。所有正常返回均由真实原生插件产生。
                pairField?.SetValue(api, null);
                if (mode.StartsWith("stats-")) statsField.SetValue(api, new RuntimeControlBindings.StatsFn(FailStats));
                else if (mode == "identity-busy") journalField.SetValue(api, new RuntimeControlBindings.ObservationsFn(BusyJournal));
                else {
                    copyField.SetValue(api, new RuntimeControlBindings.CopyFn(Copy));
                }
                if (mode.EndsWith("error")) Assert.That(Assert.Throws<InvalidOperationException>(() => session.PollLatestResult()).Message, Is.EqualTo(mode));
                else Assert.False(session.PollLatestResult());
                Assert.True(injected);
                Assert.AreEqual(before, session.ResultSequence); Assert.AreEqual(42, session.SourceFrameId);
                Assert.AreEqual(stamp, session.SourceTimestampUs); Assert.AreEqual(stamp, session.Bodies[0].ObservationTimestampUs);
                Assert.AreEqual(sampled, session.SampledCount);
                Assert.True(session.CopyRegions(before, new int[8], out _));
                Restore();
                Assert.True(session.PollLatestResult());
                Assert.AreEqual(mode == "interleave" ? 44 : 43, session.SourceFrameId);
                Assert.AreEqual(session.SourceTimestampUs, session.Bodies[0].ObservationTimestampUs);
            } finally {
                Restore(); pin.Free(); session.RequestClose();
                for (int i = 0; !session.TryCompleteClose(); ++i) { Assert.Less(i, 2000); System.Threading.Thread.Sleep(5); }
            }
        }

        [Test]
        [Platform("Win")]
        public void CompletedStartIsNotQueriedAgainAndCloseStillWins()
        {
            var root = Environment.GetEnvironmentVariable("HV_TEST_RUNTIME_ROOT");
            if (string.IsNullOrEmpty(root)) Assert.Ignore("Set HV_TEST_RUNTIME_ROOT to run the CPU startup fixture.");
            var control = new HumanVisionRuntimeControl(new HumanVisionConfig { RuntimeRoot = root, Profile = "cpu", MaxBodies = 1 });
            try {
                for (int i = 0; !control.PollStarted(out string error); ++i) {
                    Assert.That(error, Is.Empty); Assert.Less(i, 2000); System.Threading.Thread.Sleep(5);
                }
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var api = (RuntimeControlBindings)typeof(HumanVisionRuntimeControl).GetField("api", flags).GetValue(control);
                var original = api.GetRequestStatus;
                var field = typeof(RuntimeControlBindings).GetField("GetRequestStatus", flags);
                int calls = 0;
                int Count(IntPtr handle, ulong request, ref RuntimeRequestStatusNative status) {
                    ++calls; return original(handle, request, ref status);
                }
                try {
                    field.SetValue(api, new RuntimeControlBindings.StatusFn(Count));
                    for (int i = 0; i < 4; ++i) Assert.True(control.PollStarted(out _));
                    Assert.Zero(calls);
                } finally { field.SetValue(api, original); }
                control.RequestClose();
                Assert.False(control.PollStarted(out _));
            } finally {
                control.RequestClose();
                for (int i = 0; i < 1000 && !control.PollRetired(); ++i) System.Threading.Thread.Sleep(5);
                Assert.True(control.Released);
            }
        }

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
                Assert.True(session.RefreshForManager(10), "First read of this frame.");
                for (int i = 0; i < 3; ++i) Assert.False(session.RefreshForManager(10));
                Assert.False(session.PollForManager(11), "No new body.");
                Assert.False(session.RefreshForManager(11), "A successful poll already refreshed statistics.");
                Assert.True(session.RefreshForManager(12), "Never reuse across frames.");
                session.SetRegions(new[] { new Rect(0, 0, 1, 1) }, 1);
                Assert.True(session.RefreshForManager(12), "Region changes invalidate even the current frame.");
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
                Assert.False(session.PollForManager(13));
                Assert.False(session.RefreshForManager(13));
                session.RequestClose();
                Assert.False(session.PollForManager(13));
                Assert.False(session.HasManagerStats(13), "Closing cannot reuse a prior poll.");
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
        public void AdmittedFrameRequiresMatchingStreamingSourceAndResultIdentity()
        {
            var source = new HumanVisionSourceProgress { SourceId = 9, Generation = 2, ConfigEpoch = 3, Streaming = true };
            var identity = new RuntimeObservationHeaderNative { Size = 12952, FrameId = 41, SourceId = 9, Generation = 2, ConfigEpoch = 3 };
            var stats = new RuntimeStatsV3Native { State = 2, SourceId = 9, Generation = 2, ConfigEpoch = 3,
                FrameId = 55, NativeInputFrames = 42, Runtime = new RuntimeStatsV2Native { SourceFrameId = 41 } };
            bool Matches() => HumanVisionRuntimeSession.CanReuseAdmission(stats, source, identity);
            Assert.True(Matches());
            Assert.True(HumanVisionRuntimeSession.CanReuseAdmission(stats, default, identity),
                "A runtime without decoder progress can use its own validated admission.");
            stats.State = 3; Assert.False(Matches()); stats.State = 2;
            source.Streaming = false; Assert.False(Matches()); source.Streaming = true;
            source.Generation++; Assert.False(Matches()); source.Generation--;
            source.ConfigEpoch++; Assert.False(Matches()); source.ConfigEpoch--;
            source.SourceId++; Assert.False(Matches()); source.SourceId--;
            identity.FrameId++; Assert.False(Matches()); identity.FrameId--;
            stats.Generation++; Assert.False(HumanVisionRuntimeSession.CanReuseAdmission(stats, default, identity));
            stats.Generation--;
            identity.Generation++; Assert.False(Matches()); identity.Generation--;
            identity.ConfigEpoch++; Assert.False(Matches()); identity.ConfigEpoch--;
            identity = default; Assert.False(Matches());
            stats.Runtime.SourceFrameId = 0; Assert.True(Matches(), "First input may precede the first body.");
            stats.NativeInputFrames = 0; Assert.False(Matches());
        }

        [Test]
        public unsafe void CapabilityTextComparisonHonorsFieldBoundaries()
        {
            RuntimeCapabilitiesNative a = default, b = default;
            b.Source[1] = 1;
            Assert.True(a.HasSameText(ref b), "Ignore bytes after NUL.");
            b.Source[0] = 1;
            Assert.False(a.HasSameText(ref b));
            b = a; b.ImageService[0] = 1;
            Assert.False(a.HasSameText(ref b));
            b = a; b.Backend[0] = 1;
            Assert.False(a.HasSameText(ref b));
            for (int i = 0; i < 512; ++i) a.FallbackReason[i] = 1;
            b = a;
            Assert.True(a.HasSameText(ref b));
            b.FallbackReason[511] = 2;
            Assert.False(a.HasSameText(ref b), "Compare the last byte of a full buffer.");
        }

        [Test]
        [Platform("Win")]
        public unsafe void CapabilityRefreshReusesStableTextAndPublishesChanges()
        {
            var root = Environment.GetEnvironmentVariable("HV_TEST_RUNTIME_ROOT");
            if (string.IsNullOrEmpty(root)) Assert.Ignore("Set HV_TEST_RUNTIME_ROOT to run the CPU capability fixture.");
            var control = new HumanVisionRuntimeControl(new HumanVisionConfig { RuntimeRoot = root, Profile = "cpu", MaxBodies = 1 });
            try {
                for (int i = 0; !control.PollStarted(out string error); ++i) {
                    Assert.That(error, Is.Empty); Assert.Less(i, 2000); System.Threading.Thread.Sleep(5);
                }
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var api = (RuntimeControlBindings)typeof(HumanVisionRuntimeControl).GetField("api", flags).GetValue(control);
                var field = typeof(RuntimeControlBindings).GetField("GetCapabilities", flags);
                var deadline = typeof(HumanVisionRuntimeControl).GetField("nextCapabilitiesAt", flags);
                var original = api.GetCapabilities;
                int calls = 0;
                int Read(IntPtr handle, ref RuntimeCapabilitiesNative caps) {
                    int status = original(handle, ref caps);
                    if (status != RuntimeControlBindings.Ok) return status;
                    ++calls;
                    // 单独改变数字标志，再改变等长的 UTF-8 文本，最后恢复真实能力。
                    if (calls <= 3) {
                        caps.UsesGpuImageService = calls == 1 ? 0u : 1u;
                        fixed (byte* p = caps.FallbackReason) {
                            p[0] = 0xe4; p[1] = 0xb8; p[2] = calls == 3 ? (byte)0x89 : (byte)0x80; p[3] = 0;
                        }
                    }
                    return status;
                }
                HumanVisionRuntimeProgress Refresh() {
                    deadline.SetValue(control, 0L);
                    Assert.True(control.TryGetProgress(out var result));
                    return result;
                }
                try {
                    var baseline = Refresh();
                    field.SetValue(api, new RuntimeControlBindings.CapsFn(Read));
                    var first = Refresh();
                    var next = Refresh();
                    Assert.False(first.UsesGpuImageService);
                    Assert.True(next.UsesGpuImageService);
                    Assert.AreEqual("一", next.FallbackReason);
                    Assert.AreSame(first.FallbackReason, next.FallbackReason, "Stable capabilities must reuse decoded strings.");
                    Assert.AreEqual("三", Refresh().FallbackReason);
                    Assert.AreEqual(baseline.FallbackReason, Refresh().FallbackReason);
                    Assert.AreEqual(4, calls);
                } finally { field.SetValue(api, original); }
            } finally {
                control.RequestClose();
                for (int i = 0; i < 1000 && !control.PollRetired(); ++i) System.Threading.Thread.Sleep(5);
                Assert.True(control.Released);
            }
        }
        [Test]
        public void BatchedIdentityKeepsUnconsumedHeadersAndBothCursors()
        {
            const int stride = 12952;
            var buffer = Marshal.AllocHGlobal(stride * 4);
            var copy = new ObservationIdentityReader();
            var progress = new ObservationIdentityReader();
            int calls = 0, transferred = 0;
            int Read(IntPtr handle, ulong after, IntPtr target, uint capacity, ref RuntimeObservationReadNative read)
            {
                ++calls;
                Assert.That(capacity, Is.InRange(1u, 4u));
                for (uint i = 0; i < capacity && after < 64; ++i)
                {
                    ulong seq = ++after;
                    var entry = new RuntimeObservationHeaderNative { Size = stride, Version = 1, Sequence = seq,
                        SourceId = 7, Generation = seq < 4 ? 1UL : 2UL, ConfigEpoch = 1, RegionRevision = 1,
                        Kind = seq == 2 ? 1u : 0u, FrameId = (long)seq, BodySequence = (long)seq };
                    Marshal.StructureToPtr(entry, IntPtr.Add(target, (int)i * stride), false);
                    ++read.Written; read.NextCursor = seq;
                    transferred += stride;
                }
                return RuntimeControlBindings.Ok;
            }
            int Find(ObservationIdentityReader reader, long id) =>
                reader.Find(Read, IntPtr.Zero, buffer, 1, id, id, 0, 0, 0, out _);
            try {
                Assert.AreEqual(0, Find(copy, 1));
                Assert.AreEqual(0, Find(progress, 64));
                Assert.AreEqual(0, Find(copy, 3), "Retain the body after an interleaved hand and before a generation change.");
                Assert.AreEqual(0, Find(copy, 64));
                Assert.AreEqual(32, calls, "Two independent readers, 16 calls each.");
                Assert.AreEqual(128 * stride, transferred);
                Assert.AreEqual(RuntimeControlBindings.NoData, Find(copy, 2));
                Assert.AreEqual(RuntimeControlBindings.NoData, Find(copy, 3));
                Assert.AreEqual(0, Find(progress, 64));
            } finally { Marshal.FreeHGlobal(buffer); }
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
        [TestCase(true, true, 3840, 2160, 0, 640, 384, 640, 360)]
        [TestCase(true, true, 3840, 2160, 0, 960, 576, 960, 540)]
        [TestCase(true, true, 1920, 1080, 0, 640, 384, 640, 360)]
        [TestCase(true, true, 1920, 1080, 0, 960, 576, 960, 540)]
        [TestCase(true, false, 1280, 720, 0, 960, 576, 1280, 720)]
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
