#include "core/stats_collector.h"

#include <gtest/gtest.h>

#include <algorithm>
#include <chrono>
#include <cmath>
#include <thread>
#include <vector>

namespace {

TEST(StatsCollector, ReportsCountsFpsAndLatestStageTimings) {
    humanvision::StatsCollector collector;
    collector.RecordSubmitted(false);
    collector.RecordSubmitted(true);
    collector.RecordProcessed(humanvision::StageTimings{10.0F, 20.0F, 1.0F, 31.0F});
    std::this_thread::sleep_for(std::chrono::milliseconds(2));

    const HV_Stats stats = collector.Snapshot(1);
    EXPECT_EQ(stats.struct_size, sizeof(HV_Stats));
    EXPECT_EQ(stats.submitted_frames, 2);
    EXPECT_EQ(stats.processed_frames, 1);
    EXPECT_EQ(stats.dropped_frames, 1);
    EXPECT_GT(stats.input_fps, 0.0F);
    EXPECT_GT(stats.inference_fps, 0.0F);
    EXPECT_FLOAT_EQ(stats.detection_ms, 10.0F);
    EXPECT_FLOAT_EQ(stats.pose_ms, 20.0F);
    EXPECT_FLOAT_EQ(stats.tracking_ms, 1.0F);
    EXPECT_FLOAT_EQ(stats.total_ms, 31.0F);
}

TEST(StatsV2, CountsCompleteFramesNotBodiesOrSamples) {
    humanvision::StatsCollectorV2 stats;
    EXPECT_TRUE(stats.Publish(1, 1, 1000, 6000));
    EXPECT_TRUE(stats.Publish(2, 4, 2000, 7000));
    EXPECT_TRUE(stats.Publish(3, 8, 3000, 8000));
    stats.Sample(3, 8000);
    stats.Sample(3, 9000);
    EXPECT_FALSE(stats.Publish(3, 8, 3000, 9000));
    EXPECT_EQ(stats.Snapshot().fresh_observation_frames, 3u);
    EXPECT_EQ(stats.Snapshot().output_samples, 2u);
}

TEST(StatsV2, RejectsStaleCloneAndIncompatibleCaptureClock) {
    humanvision::StatsCollectorV2 stats;
    EXPECT_FALSE(stats.Publish(1, 1, 0, 1000));
    EXPECT_FALSE(stats.Publish(1, 1, 2000, 1000));
    EXPECT_FALSE(stats.Publish(1, 1, 1000, 11001000));
    EXPECT_TRUE(stats.Publish(1, 1, 1000, 6000));
    EXPECT_FALSE(stats.Publish(2, 1, 2000, 7000, 1));
    EXPECT_FALSE(stats.Publish(0, 1, 3000, 8000));
    EXPECT_EQ(stats.Snapshot().fresh_observation_frames, 1u);
}

TEST(StatsV2, QuantilesAreBoundedAndDeterministic) {
    humanvision::StatsCollectorV2 stats;
    for (int i = 1; i <= 100; ++i)
        EXPECT_TRUE(stats.Publish(i, 1, 1000000LL * i, 1000000LL * i + i * 1000));
    auto snapshot = stats.Snapshot();
    EXPECT_FLOAT_EQ(snapshot.age_p50_ms, 50.0f);
    EXPECT_FLOAT_EQ(snapshot.age_p95_ms, 95.0f);
}

TEST(StatsV2, SeparatesPoseOnlyAndDetectorKeyframeAgeAndPerPersonTiming) {
    humanvision::StatsCollectorV2 stats;
    EXPECT_TRUE(stats.Publish(1, 4, 1000, 11000, 1, 20.f, false, 4));
    EXPECT_TRUE(stats.Publish(2, 1, 2000, 22000, 2, 8.f, true, 2));
    const auto snapshot=stats.Snapshot();
    EXPECT_EQ(snapshot.fresh_observation_frames,2u);
    EXPECT_FLOAT_EQ(snapshot.pose_age_p50_ms,10.f);
    EXPECT_FLOAT_EQ(snapshot.scheduled_detector_frame_age_p50_ms,20.f);
    EXPECT_FLOAT_EQ(snapshot.pose_per_body_p50_ms,4.f);
    EXPECT_FLOAT_EQ(snapshot.pose_per_body_p95_ms,5.f);
}

TEST(StatsV2, FreshAndSampleRatesDecayDuringStalls) {
    humanvision::StatsCollectorV2 stats;
    for(int i=1;i<=30;++i){
        const auto time=1'000'000LL+i*33'333;
        ASSERT_TRUE(stats.Publish(i,1,time-1000,time));
        stats.Sample(i,time);
    }
    EXPECT_GT(stats.Snapshot(2'000'000).fresh_observation_fps,28.f);
    EXPECT_GT(stats.Snapshot(2'000'000).output_sampling_fps,28.f);
    EXPECT_EQ(stats.Snapshot(12'000'000).fresh_observation_fps,0.f);
    EXPECT_EQ(stats.Snapshot(12'000'000).output_sampling_fps,0.f);
    stats.Sample(30,-1);
    stats.Sample(30,2'000'010);
    stats.Sample(30,2'000'000);
    EXPECT_EQ(stats.Snapshot(2'000'000).output_samples,31u);
}

TEST(StatsV2, EmptyFrameDoesNotAddPerBodyPoseTiming) {
    humanvision::StatsCollectorV2 stats;
    ASSERT_TRUE(stats.Publish(1,1,1000,6000,1,5.f));
    ASSERT_TRUE(stats.Publish(2,0,2000,7000,2,200.f));
    EXPECT_FLOAT_EQ(stats.Snapshot().pose_per_body_p95_ms,5.f);
}

TEST(StatsV2, ProgressWithoutRepeatedSortPreservesRollingPercentilesAndRates) {
    humanvision::StatsCollectorV2 stats;
    std::vector<float> all, pose, detector, per_person;
    auto reference = [](const std::vector<float>& samples, float fraction) {
        if (samples.empty()) return 0.0F;
        auto size = std::min<std::size_t>(512, samples.size());
        std::vector<float> sorted(samples.end() - size, samples.end());
        std::sort(sorted.begin(), sorted.end());
        return sorted[static_cast<std::size_t>(std::ceil(fraction * size)) - 1];
    };
    std::int64_t now = 1000;
    for (int i = 0; i <= 1750; ++i) {
        if (i > 0) {
            if (i == 901) stats.BeginSourceEpoch();
            const auto frame = i > 900 ? i - 900 : i;
            const std::int64_t capture = i * 33000;
            const int lag = (i * 131 % 73) * 200;
            now = capture + lag;
            const bool key = i % 3 == 0;
            const unsigned bodies = i % 4;
            const float cost = static_cast<float>(i * 13 % 83);
            ASSERT_TRUE(stats.Publish(frame, bodies, capture, now, frame, cost, key));
            stats.Sample(frame, now);
            ASSERT_FALSE(stats.Publish(frame, bodies, capture, now, frame, cost, key));
            all.push_back(lag / 1000.0F);
            (key ? detector : pose).push_back(all.back());
            if (bodies) per_person.push_back(cost / bodies);
        }
        const auto s = stats.Snapshot(now);
        EXPECT_EQ(s.age_p50_ms, reference(all, .5F));
        EXPECT_EQ(s.age_p95_ms, reference(all, .95F));
        EXPECT_EQ(s.pose_age_p50_ms, reference(pose, .5F));
        EXPECT_EQ(s.pose_age_p95_ms, reference(pose, .95F));
        EXPECT_EQ(s.scheduled_detector_frame_age_p50_ms, reference(detector, .5F));
        EXPECT_EQ(s.scheduled_detector_frame_age_p95_ms, reference(detector, .95F));
        EXPECT_EQ(s.pose_per_body_p50_ms, reference(per_person, .5F));
        EXPECT_EQ(s.pose_per_body_p95_ms, reference(per_person, .95F));
        if (i == 0 || i == 32 || i == 512) {
            for (int j = 0; j < 20000; ++j) {
                const auto repeat = stats.Snapshot(now + j, HV_CAPTURE_PROVENANCE_SENSOR_VERIFIED);
                ASSERT_EQ(repeat.age_p50_ms, s.age_p50_ms);
                ASSERT_EQ(repeat.age_p95_ms, s.age_p95_ms);
                if (i) ASSERT_EQ(repeat.sensor_capture_age_p95_ms, s.age_p95_ms);
            }
        }
    }
    EXPECT_GT(stats.Snapshot(now).fresh_observation_fps, 0);
    EXPECT_GT(stats.Snapshot(now).output_sampling_fps, 0);
    auto expired = stats.Snapshot(now + 10'000'001);
    EXPECT_EQ(expired.fresh_observation_fps, 0);
    EXPECT_EQ(expired.output_sampling_fps, 0);
    EXPECT_EQ(expired.fresh_observation_frames, 1750);
}

TEST(StatsV2, CaptureProvenanceKeepsSensorAgeUnavailableUnlessVerified) {
    humanvision::StatsCollectorV2 stats;
    ASSERT_TRUE(stats.Publish(1, 1, 1000, 6000));
    ASSERT_TRUE(stats.Publish(2, 1, 2000, 12000));
    const auto unknown=stats.Snapshot(12000, HV_CAPTURE_PROVENANCE_UNKNOWN);
    EXPECT_TRUE(std::isnan(unknown.sensor_capture_age_p50_ms));
    EXPECT_TRUE(std::isnan(unknown.sensor_capture_age_p95_ms));
    const auto observed=stats.Snapshot(12000, HV_CAPTURE_PROVENANCE_UNITY_OBSERVED);
    EXPECT_FLOAT_EQ(observed.age_p50_ms, 5.f);
    EXPECT_FLOAT_EQ(observed.age_p95_ms, 10.f);
    EXPECT_TRUE(std::isnan(observed.sensor_capture_age_p50_ms));
    EXPECT_TRUE(std::isnan(observed.sensor_capture_age_p95_ms));
    const auto verified=stats.Snapshot(12000, HV_CAPTURE_PROVENANCE_SENSOR_VERIFIED);
    EXPECT_FLOAT_EQ(verified.sensor_capture_age_p50_ms, 5.f);
    EXPECT_FLOAT_EQ(verified.sensor_capture_age_p95_ms, 10.f);
}

}  // namespace
