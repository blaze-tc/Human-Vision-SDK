using System;
using HumanVision;
using HumanVisionAcceptance.Diagnostics;

namespace HumanVisionAcceptance
{
    // 帧循环只更新固定缓冲。分位数在窗口结束后、写盘线程上排序。
    internal sealed class PoseBenchmark
    {
        [Serializable]
        internal sealed class Metric
        {
            public string name;
            public int count, retained;
            public double current, mean, min, max, p50, p95, p99, recent30;
        }

        internal sealed class Series
        {
            private readonly double[] ring = new double[4096];
            private int n;
            private double sum, min, max;

            internal void Reset() { n = 0; sum = 0; }
            internal void Add(double x)
            {
                if (x < 0 || double.IsNaN(x) || double.IsInfinity(x)) return;
                ring[n % ring.Length] = x;
                if (n == 0 || x < min) min = x;
                if (n == 0 || x > max) max = x;
                sum += x;
                ++n;
            }
            internal Metric Summarize(string name)
            {
                var m = new Metric { name = name, count = n, retained = Math.Min(n, ring.Length),
                    mean = -1, current = -1, recent30 = -1, min = -1, max = -1, p50 = -1, p95 = -1, p99 = -1 };
                if (n == 0) return m;
                m.current = ring[(n - 1) % ring.Length]; m.mean = sum / n; m.min = min; m.max = max;
                int take = Math.Min(n, 30); double recent = 0;
                for (int i = 1; i <= take; i++) recent += ring[(n - i) % ring.Length];
                m.recent30 = recent / take;
                var values = new double[m.retained];
                Array.Copy(ring, values, values.Length);
                Array.Sort(values);
                m.p50 = values[(values.Length * 50 - 1) / 100];
                m.p95 = values[(values.Length * 95 - 1) / 100];
                m.p99 = values[(values.Length * 99 - 1) / 100];
                return m;
            }
        }

        [Serializable]
        internal sealed class Report
        {
            public string utc, sdk, unity, platform, device, backend, profile, source, inputPolicy, group, operatingSystem;
            public int run, flags, width, height, capacity, targetFps, warmupSeconds, frames, framesOver50Ms, framesOver100Ms;
            public string gpuScheduling;
            public int copyWidth, copyHeight, framesOver25Ms;
            public bool preview, skeleton;
            public long calls, publications, delivered, validSkeletons, dropped, submitted, firstFrameId, lastFrameId;
            public double seconds, inferenceFps, publishedFps, outputFps, validFps, gameFps;
            public string note = "Missing = -1. native* are interval means (us counters). Execution includes download on Vulkan. No sensor timestamps for RTSP. Percentiles cover latest 4096 samples.";
            public Metric[] metrics;
        }

        // 次序和原生 PoseTotals 一致。通过已有的诊断快照低频取数，不扩展 C ABI。
        private static readonly string[] Names = {
            "nativePrepareMs","nativeExecuteMs","nativeCopyMs","nativeTransferMs","nativeDecodeMs","nativeNmsMs",
            "nativeTrackMs","nativeFilterMs","nativeQueueMs","nativeCaptureToReadyMs",
            "unityFrameMs","pipelineMs","resultAgeMs","backendWallMs","postprocessMs","people","inputFps","previewFps",
            "cpuPercent","processPssMB","processRssMB","gpuPercent","npuPercent","batteryC","cpuC","gpuC","npuC",
            "decodeFps","acquiredFps","sourceAnalysisFps","modelInputFps","inferenceFps","outputFps","validFps","gameFps",
            "sourceDropDelta","missingJointFraction","cameraFps","gpuMHz","npuMHz","resultGapMs","inputDropDelta"
        };
        private readonly Series[] series = new Series[Names.Length];
        private readonly long[] previous = new long[20], counters = new long[20];
        private readonly ulong[] source = new ulong[4];
        private double start, lastAt, previousResult, sourceTime;
        private long firstCalls, lastCalls, lastOutput, lastValid, lastPublished, lastDropped, sequence;
        private ulong sourceId, generation, epoch;
        private HardwareSample hardware;
        private HumanVisionStats basis;
        private Report current;
        internal double RecentFps { get; private set; }
        internal double RecentExecute { get; private set; }
        internal double RecentAge { get; private set; }
        internal PoseBenchmark()
        {
            for (int i = 0; i < series.Length; ++i) series[i] = new Series();
        }
        private static bool Read(string text, int expected, long[] items, out long calls)
        {
            calls = -1;
            int p = text.IndexOf("PoseLab=", StringComparison.Ordinal);
            int q = text.IndexOf("PoseCalls=", StringComparison.Ordinal);
            if (p < 0 || q < 0) return false;
            p += 8; q += 10;
            bool Number(ref int at, out long value)
            {
                int begin = at; value = 0;
                while (at < text.Length && text[at] >= '0' && text[at] <= '9') {
                    if (value > (long.MaxValue - 9) / 10) return false;
                    value = value * 10 + text[at++] - '0';
                }
                return begin != at;
            }
            if (!Number(ref p, out var mode) || mode != expected || !Number(ref q, out calls)) return false;
            for (int i = 0; i < items.Length; ++i)
                if (p >= text.Length || text[p++] != ',' || !Number(ref p, out items[i])) return false;
            return true;
        }
        internal bool Begin(Report report, HumanVisionSdk sdk, double now, long output, long valid)
        {
            if (!Read(sdk.RuntimeDiagnostics, report.flags, previous, out firstCalls)) return false;
            foreach (var data in series) data.Reset();
            current = report; firstCalls = lastCalls = Math.Max(firstCalls, 0);
            windowFrames = 0; start = lastAt = now; previousResult = sourceTime = 0;
            sequence = sdk.ResultSequence; basis = sdk.Stats; current.firstFrameId = sdk.SourceFrameId;
            current.delivered = lastOutput = output; current.validSkeletons = lastValid = valid;
            lastPublished = basis.ProcessedFrames; lastDropped = basis.DroppedFrames;
            RecentAge = RecentExecute = RecentFps = -1;
            hardware = null;
            return true;
        }
        internal void Frame(HumanVisionSdk sdk, double now, double deltaMs)
        {
            if (deltaMs > 0) {
                series[10].Add(deltaMs);
                ++current.frames;
                if (deltaMs > 25) ++current.framesOver25Ms;
                if (deltaMs > 50) ++current.framesOver50Ms;
                if (deltaMs > 100) ++current.framesOver100Ms;
            }
            if (!sdk.HasFreshResult || sdk.ResultSequence <= sequence) return;
            sequence = sdk.ResultSequence;
            if (previousResult > 0) series[40].Add((now - previousResult) * 1000);
            previousResult = now;
            var stats = sdk.Stats;
            series[11].Add(stats.TotalMs); series[12].Add(RecentAge = sdk.ResultAgeMilliseconds);
            series[13].Add(stats.PoseMs); series[14].Add(stats.TrackingMs);
            int people = sdk.GetUsersCount();
            series[15].Add(people);
            if (people == 0) return;
            int present = 0, possible = 0;
            for (int i = 0; i < current.capacity; ++i) {
                if (!sdk.IsUserDetected(i)) continue;
                foreach (var joint in LimbJoints) {
                    ++possible;
                    if (sdk.IsJointTracked(i, (HumanVisionCanonicalJointId)joint)) ++present;
                }
            }
            if (possible > 0) series[36].Add(1.0 - (double)present / possible);
        }
        private static readonly int[] LimbJoints = { 5,6,7,12,13,14,18,19,20,22,23,24 };

        internal bool Tick(HumanVisionSdk sdk, double now, double preview, long output, long valid, HardwareSample sample)
        {
            double seconds = now - lastAt;
            if (seconds <= 0 || !Read(sdk.RuntimeDiagnostics, current.flags, counters, out long calls) ||
                calls < lastCalls || output < lastOutput || valid < lastValid) return false;
            for (int i = 0; i < 10; ++i) {
                int p = i * 2;
                long count = counters[p + 1] - previous[p + 1], sum = counters[p] - previous[p];
                if (count < 0 || sum < 0) return false;
                if (count == 0) continue;
                double value = sum * .001 / count;
                series[i].Add(value);
                if (i == 1) RecentExecute = value;
            }
            Array.Copy(counters, previous, counters.Length);
            series[16].Add(sdk.InputPublicationFps); series[17].Add(preview);
            if (sample != null && !ReferenceEquals(sample, hardware)) {
                hardware = sample;
                series[18].Add(sample.appCpuPercent); series[19].Add(sample.processPssMB);
                series[20].Add(sample.processRssMB); series[21].Add(sample.gpuPercent);
                series[22].Add(sample.npuPercent); series[23].Add(sample.batteryTemperatureC);
                series[24].Add(sample.cpuTemperatureC); series[25].Add(sample.gpuTemperatureC);
                series[26].Add(sample.npuTemperatureC); series[38].Add(sample.gpuFrequencyMHz);
                series[39].Add(sample.npuFrequencyMHz);
            }
            if (sdk.TryGetSourceProgress(out var s) && s.Streaming) {
                if (sourceTime > 0 && (sourceId != s.SourceId || generation != s.Generation || epoch != s.ConfigEpoch)) return false;
                double elapsed = s.TimestampUs * 1e-6 - sourceTime;
                if (sourceTime > 0 && elapsed > 0 && s.DecodedFrames >= source[0] && s.AcquiredFrames >= source[1] &&
                    s.AnalysisPublishedFrames >= source[2] && s.LiveDroppedFrames >= source[3]) {
                    series[27].Add((s.DecodedFrames - source[0]) / elapsed);
                    series[28].Add((s.AcquiredFrames - source[1]) / elapsed);
                    series[29].Add((s.AnalysisPublishedFrames - source[2]) / elapsed);
                    series[35].Add(s.LiveDroppedFrames - source[3]);
                    if (current.source == "WebCamera") series[37].Add((s.AcquiredFrames - source[1]) / elapsed);
                }
                sourceTime = s.TimestampUs * 1e-6; sourceId = s.SourceId; generation = s.Generation; epoch = s.ConfigEpoch;
                source[0] = s.DecodedFrames; source[1] = s.AcquiredFrames; source[2] = s.AnalysisPublishedFrames; source[3] = s.LiveDroppedFrames;
            }
            series[30].Add(sdk.AnalysisInputPublicationFps);
            series[31].Add(RecentFps = (calls - lastCalls) / seconds);
            series[32].Add((output - lastOutput) / seconds); series[33].Add((valid - lastValid) / seconds);
            series[34].Add((current.frames - windowFrames) / seconds);
            var stats = sdk.Stats;
            if (stats.ProcessedFrames < lastPublished || stats.DroppedFrames < lastDropped) return false;
            series[41].Add(stats.DroppedFrames - lastDropped);
            lastAt = now; windowFrames = current.frames;
            lastPublished = stats.ProcessedFrames; lastDropped = stats.DroppedFrames;
            lastCalls = calls; lastOutput = output; lastValid = valid;
            return true;
        }
        private int windowFrames;
        internal Report End(HumanVisionSdk sdk)
        {
            var stats = sdk.Stats;
            current.seconds = lastAt - start;
            current.calls = lastCalls - firstCalls; current.delivered = lastOutput - current.delivered;
            current.validSkeletons = lastValid - current.validSkeletons;
            current.publications = stats.ProcessedFrames - basis.ProcessedFrames;
            current.submitted = stats.SubmittedFrames - basis.SubmittedFrames;
            current.dropped = stats.DroppedFrames - basis.DroppedFrames;
            current.lastFrameId = sdk.SourceFrameId;
            current.inferenceFps = current.calls / current.seconds; current.outputFps = current.delivered / current.seconds;
            current.validFps = current.validSkeletons / current.seconds; current.gameFps = current.frames / current.seconds;
            current.publishedFps = current.publications / current.seconds;
            windowFrames = 0;
            return current;
        }
        internal void Complete(Report finished)
        {
            finished.metrics = new Metric[series.Length];
            for (int i = 0; i < series.Length; ++i) finished.metrics[i] = series[i].Summarize(Names[i]);
        }
    }
}
