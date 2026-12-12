#include "core/latest_frame_slot.h"
#include "test_support.h"

#include <gtest/gtest.h>

#include <algorithm>
#include <chrono>
#include <condition_variable>
#include <cstdint>
#include <mutex>
#include <thread>
#include <vector>

namespace {

using humanvision::FrameBuffer;
using humanvision::FrameSubmitStatus;
using humanvision::LatestFrameSlot;

TEST(LatestFrameSlot, LatestReplacesPendingOnly) {
    humanvision::LatestFrameSlotWithMetadata<int> slot;
    FrameBuffer writer, slow;
    std::string error;
    FrameSubmitStatus status{};
    for (int width : {640, 960}) {
        int height = width * 9 / 16;
        for (int i = 1; i <= 32; ++i) {
            writer.width=width; writer.height=height; writer.stride_bytes=width*4;
            writer.pixel_format=HV_PIXEL_RGBA32; writer.frame_id=i; writer.timestamp_us=1000*i;
            writer.bytes.assign(width*height*4, static_cast<uint8_t>(i));
            const auto pixels = writer.bytes.data();
            int displaced = 0;
            ASSERT_TRUE(slot.SubmitOwned(writer,i,status,error,&displaced)) << error;
            EXPECT_NE(writer.bytes.data(),pixels);
            if (i == 1 || i == 32) {
                int id = 0;
                if (i==32) {
                    EXPECT_EQ(slow.frame_id,1);
                    EXPECT_TRUE(std::all_of(slow.bytes.begin(),slow.bytes.end(),[](uint8_t p){return p==1;}));
                }
                ASSERT_TRUE(slot.TryTake(slow,id));
                EXPECT_EQ(slow.bytes.data(),pixels);
                EXPECT_EQ(id,i); EXPECT_EQ(slow.frame_id,id);
            }
            if (i>2) {
                EXPECT_EQ(status,FrameSubmitStatus::kReplacedPending);
                EXPECT_EQ(displaced,i-1);
            }
        }
    }
    EXPECT_EQ(slot.dropped_frames(),60);
    const auto retained=writer.bytes.data();
    slot.Stop();
    EXPECT_FALSE(slot.SubmitOwned(writer,33,status,error));
    EXPECT_EQ(retained,writer.bytes.data());
}

TEST(LatestFrameSlot, CopiesCallerBufferBeforeReturning) {
    LatestFrameSlot slot;
    std::vector<std::uint8_t> pixels(12, 17);
    const HV_VideoFrame frame = humanvision::test::MakeBgrFrame(pixels, 2, 2, 7);
    std::string error;
    FrameSubmitStatus status{};

    ASSERT_TRUE(slot.Submit(frame, status, error)) << error;
    std::fill(pixels.begin(), pixels.end(), 99);

    FrameBuffer taken;
    ASSERT_TRUE(slot.WaitTake(taken));
    EXPECT_EQ(taken.frame_id, 7);
    ASSERT_EQ(taken.bytes.size(), 12U);
    EXPECT_EQ(taken.bytes.front(), 17);
    EXPECT_EQ(status, FrameSubmitStatus::kAccepted);
}

TEST(LatestFrameSlot, FakeSlowWorkerConsumesNewestFrameAndCountsDrops) {
    LatestFrameSlot slot;
    std::vector<std::int64_t> processed_ids;
    std::mutex mutex;
    std::condition_variable first_taken_cv;
    bool first_taken = false;

    std::vector<std::uint8_t> pixels(12, 1);
    std::string error;
    FrameSubmitStatus status{};
    ASSERT_TRUE(slot.Submit(
        humanvision::test::MakeBgrFrame(pixels, 2, 2, 1), status, error));

    std::thread worker([&] {
        FrameBuffer frame;
        ASSERT_TRUE(slot.WaitTake(frame));
        processed_ids.push_back(frame.frame_id);
        {
            std::lock_guard<std::mutex> lock(mutex);
            first_taken = true;
        }
        first_taken_cv.notify_one();
        std::this_thread::sleep_for(std::chrono::milliseconds(100));
        ASSERT_TRUE(slot.WaitTake(frame));
        processed_ids.push_back(frame.frame_id);
    });

    {
        std::unique_lock<std::mutex> lock(mutex);
        ASSERT_TRUE(first_taken_cv.wait_for(
            lock, std::chrono::seconds(2), [&] { return first_taken; }));
    }

    EXPECT_TRUE(slot.Submit(
        humanvision::test::MakeBgrFrame(pixels, 2, 2, 2), status, error));
    EXPECT_EQ(status, FrameSubmitStatus::kAccepted);
    EXPECT_TRUE(slot.Submit(
        humanvision::test::MakeBgrFrame(pixels, 2, 2, 3), status, error));
    EXPECT_EQ(status, FrameSubmitStatus::kReplacedPending);
    EXPECT_TRUE(slot.Submit(
        humanvision::test::MakeBgrFrame(pixels, 2, 2, 4), status, error));
    EXPECT_EQ(status, FrameSubmitStatus::kReplacedPending);

    worker.join();
    ASSERT_EQ(processed_ids.size(), 2U);
    EXPECT_EQ(processed_ids[0], 1);
    EXPECT_EQ(processed_ids[1], 4);
    EXPECT_EQ(slot.dropped_frames(), 2);
}

}  // namespace
