using System;
using System.Diagnostics;
using HumanVision;
using UnityEngine;
using UnityEngine.Profiling;

namespace HumanVisionAcceptance
{
    internal sealed class RuntimeAcceptanceTelemetry
    {
        private readonly RuntimeCounterRateWindow sourceRates = new RuntimeCounterRateWindow();
        private readonly RuntimeCounterRateWindow processingRates = new RuntimeCounterRateWindow();
        private double windowStart;
        private int over25, updates, pairedUpdates, poseUpdates, newPairs, newSkeletonPairs;
        private long lastSequence, lastNative;
        private ulong lastSource, lastGeneration;
        private double updateTicks, maxFrameSeconds, lastPairAt, maxPairInterval;
        public string PerformanceLine { get; private set; } = "正在测量游戏、识别和 Update 耗时…";
        public string ReadLine { get; private set; } = "正在测量 Update 取数…";
        public string StageLine { get; private set; } = "等待 SDK 阶段耗时…";

        internal void Reset()
        {
            sourceRates.Reset(); processingRates.Reset();
            windowStart = Time.realtimeSinceStartupAsDouble;
            over25 = updates = pairedUpdates = poseUpdates = newPairs = newSkeletonPairs = 0;
            updateTicks = maxFrameSeconds = lastPairAt = maxPairInterval = 0;
            lastSequence = lastNative = -1;
            lastSource = lastGeneration = 0;
        }

        internal void ObservePresented(in HumanVisionPresentedFrame frame, bool validSkeleton)
        {
            bool sameSource = frame.SourceId == lastSource && frame.SourceGeneration == lastGeneration;
            if (sameSource && frame.ResultSequence == lastSequence && frame.SourceFrameId == lastNative) return;
            double now = Time.realtimeSinceStartupAsDouble;
            ++newPairs;
            if (validSkeleton) ++newSkeletonPairs;
            if (lastPairAt > 0 && sameSource) maxPairInterval = Math.Max(maxPairInterval, now - lastPairAt);
            lastPairAt = now;
            lastSource = frame.SourceId;
            lastGeneration = frame.SourceGeneration;
            lastSequence = frame.ResultSequence;
            lastNative = frame.SourceFrameId;
        }

        internal void Observe(long startTicks, HumanVisionSdk sdk, string backend, bool paired, HumanVisionPresentedFrame frame,
            int joints, int bones, double validSkeletonFps, double livePreviewFps = -1)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (sdk != null && sdk.TryGetSourceProgress(out var sourceProgress) && sourceProgress.Streaming) {
                sourceRates.Observe(sourceProgress.SourceId, sourceProgress.Generation, 0, sourceProgress.TimestampUs,
                    sourceProgress.DecodedFrames, sourceProgress.AcquiredFrames, sourceProgress.LivePublishedFrames, sourceProgress.AnalysisPublishedFrames);
            } else sourceRates.Reset();
            if (sdk != null && sdk.TryGetRuntimeProgress(out var nativeProgress) && nativeProgress.Streaming) {
                processingRates.Observe(nativeProgress.SourceId, nativeProgress.Generation, nativeProgress.ConfigEpoch,
                    (long)(now * 1000000d), nativeProgress.NativeInputFrames, nativeProgress.NativeFreshFrames, 0, 0);
            } else processingRates.Reset();
            ++updates;
            if (Time.unscaledDeltaTime > .025f) ++over25;
            updateTicks += Stopwatch.GetTimestamp() - startTicks;
            maxFrameSeconds = Math.Max(maxFrameSeconds, Time.unscaledDeltaTime);
            bool validTextures = paired && frame.ColorTexture != null && frame.OverlayTexture != null;
            if (validTextures) {
                ++pairedUpdates;
                if (joints > 0) ++poseUpdates;
            }
            if (sdk == null || !sdk.IsRunning) {
                lastPairAt = 0;
                maxPairInterval = 0;
            } else if (lastPairAt > 0) {
                maxPairInterval = Math.Max(maxPairInterval, now - lastPairAt);
            }
            double seconds = now - windowStart;
            if (seconds < 1) return;

            double fps = updates / seconds, averageFrame = 1000 / fps;
            double updateMs = updateTicks * 1000 / (Stopwatch.Frequency * (double)updates);
            var stats = sdk != null ? sdk.Stats : default;
            double inputFps = sdk?.InputPublicationFps ?? 0, freshFps = sdk?.FreshResultFps ?? 0;
            double ageMs = sdk != null && sdk.HasFreshResult ? sdk.ResultAgeMilliseconds : -1;
            long memoryMiB = Profiler.GetTotalAllocatedMemoryLong() / 1048576;
            double fpsGap = inputFps - freshFps;
            double pairedFps = newPairs / seconds, skeletonFps = newSkeletonPairs / seconds;
            string pairInterval = maxPairInterval > 0 ? $"{maxPairInterval * 1000:F0} ms" : "—";
            string validRate = validSkeletonFps >= 0 ? $"  |  骨骼交付 {validSkeletonFps:F1} FPS" : "";
            string sourceRate = sourceRates.First >= 0 ? sourceRates.First.ToString("F1") : "未知";
            string previewRate = livePreviewFps >= 0 ? livePreviewFps.ToString("F1") : "未知";
            string claimRate = processingRates.First >= 0 ? processingRates.First.ToString("F1") : "未知";
            string completeRate = processingRates.Second >= 0 ? processingRates.Second.ToString("F1") : "未知";
            var copy = sdk?.SubmittedAnalysisInputSize ?? Vector2Int.zero;
            string late = Application.targetFrameRate == 60 ? $"  |  >25ms {over25}/{updates}" : "";
            PerformanceLine = $"游戏 {fps:F1} FPS{late}  |  源解码 {sourceRate}  |  Texture {previewRate}  |  送入识别 {claimRate}  |  识别完成 {completeRate}{validRate}";
            ReadLine = $"SDK观察 {inputFps:F1} / 结果交付 {freshFps:F1} FPS · Update 取帧 {pairedUpdates}/{updates} · 取点 {poseUpdates}/{updates} · 新配对 {newPairs}  |  最长配对间隔 {pairInterval}  |  取数 + 提交绘制 {updateMs:F2} ms";
            StageLine = sdk != null && sdk.IsInitialized && sdk.ResultSequence > 0
                ? $"SDK 预处理 {stats.DetectionMs:F1} ms  ·  推理 {stats.PoseMs:F1} ms  ·  后处理 {stats.TrackingMs:F1} ms  ·  结果年龄 {(ageMs >= 0 ? ageMs.ToString("F1") + " ms" : "未知")} · {sdk.RuntimeProfile}"
                : "SDK尚无有效结果，阶段耗时和结果年龄未知";
            if (Application.platform == RuntimePlatform.Android) {
                var device = SystemInfo.graphicsDeviceType;
                string profile = sdk != null && sdk.IsRunning ? sdk.RuntimeProfile : "-";
                string state = sdk?.State.ToString() ?? "-";
                var analysis = sdk?.AnalysisInputSize ?? Vector2Int.zero;
                long input = paired ? frame.InputFrameId : -1, native = paired ? frame.SourceFrameId : -1;
                long seq = paired ? frame.ResultSequence : -1;
                int width = validTextures ? frame.ColorTexture.width : 0, height = validTextures ? frame.ColorTexture.height : 0;
                int pairedBodies = paired ? frame.BodyCount : 0;
                int bodies = sdk != null && sdk.IsRunning ? sdk.GetUsersCount() : 0;
                UnityEngine.Debug.Log(FormattableString.Invariant($"HV_RT_SAMPLE state={state} profile={profile} backend={backend} model_size={analysis.x}x{analysis.y} copy_size={copy.x}x{copy.y} color_size={sdk?.GetColorImageWidth() ?? 0}x{sdk?.GetColorImageHeight() ?? 0} over25={over25} gfx={device} game_fps={fps:F2} frame_ms={averageFrame:F2} max_frame_ms={maxFrameSeconds*1000:F2} input_fps={inputFps:F2} input_observed_fps={inputFps:F2} source_decode_fps={sourceRates.First:F2} source_acquired_fps={sourceRates.Second:F2} source_live_pub_fps={sourceRates.Third:F2} source_analysis_pub_fps={sourceRates.Fourth:F2} texture_fps={livePreviewFps:F2} native_claim_fps={processingRates.First:F2} native_completed_fps={processingRates.Second:F2} fresh_fps={freshFps:F2} skeleton_fps={validSkeletonFps:F2} paired_skeleton_fps={skeletonFps:F2} fps_gap={fpsGap:F2} paired_fps={pairedFps:F2} max_pair_gap_ms={maxPairInterval*1000:F2} sdk_ms={stats.TotalMs:F2} age_ms={ageMs:F2} update_ms={updateMs:F3} mem_mib={memoryMiB} updates={updates} paired_updates={pairedUpdates} joint_updates={poseUpdates} new_pairs={newPairs} bodies={bodies} paired_bodies={pairedBodies} live_seq={sdk?.ResultSequence ?? 0} joints={joints} bones={bones} size={width}x{height} input={input} native={native} seq={seq} dropped={stats.DroppedFrames}"));
            }

            over25 = updates = pairedUpdates = poseUpdates = newPairs = newSkeletonPairs = 0;
            updateTicks = maxFrameSeconds = maxPairInterval = 0;
            windowStart = now;
        }
    }
}
