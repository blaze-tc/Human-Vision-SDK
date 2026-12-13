#pragma once
#include "common/pose_lab.h"
#include "host/plugin_registry.h"
#include "core/latest_frame_slot.h"
#include "common/frame_envelope.h"
#include "common/pipeline_diagnostics.h"
#include "common/completion_mailbox.h"
#include "common/cpu_image_service.h"
#include <thread>
#include <array>
#include <atomic>
#include <vector>

namespace humanvision::runtime {
/* Start/Stop belong to one control thread; Submit and CopyLatest are thread-safe.
 * Stop joins inference and therefore is not a per-frame operation. */
class RuntimeHost {
public:
    struct Completion {
        HV_ObservationFrameV1 frame{};
        FrameEnvelope envelope;
        PipelineDiagnostics diagnostics{};
        detail::PoseSlice timing{};
    };
    void SetCompletionNotifier(void* context, void (*notify)(void*)) { completions_.Configure(context,notify); }
    bool TryTakeCompletion(Completion& completion) { return completions_.TryTake(completion); }
    ~RuntimeHost() { Stop(); }
    // Advertising an extension does not select it. Compatibility starts keep
    // the original process path unless the control owner explicitly opts in.
    bool Start(std::shared_ptr<const PluginModule>, const HV_PipelineConfigV1&, const HV_HostServicesV1&, std::string& error,
               const HV_ImageServiceApiV1* image_service=nullptr,bool enable_prepared_images=false);
    // Explicit opt-in for independent/stateless pipeline instances. Config strings
    // are borrowed only during creation. One pending latest frame serves all workers.
    bool StartPool(std::shared_ptr<const PluginModule>, const std::vector<HV_PipelineConfigV1>&,
                   const HV_HostServicesV1&, std::string& error,const HV_ImageServiceApiV1* image_service=nullptr,
                   bool enable_prepared_images=false);
    bool Submit(const HV_VideoFrame&, std::string& error);
    bool Submit(const HV_VideoFrame&, const HV_RegionOfInterestV1*, uint32_t count, int64_t revision, std::string& error);
    // The submitted frame supplies the copied image layout and frame ID.
    // Source clock provenance, identity, epochs and transforms come from the producer.
    bool Submit(const HV_VideoFrame&, const FrameEnvelope&, const HV_RegionOfInterestV1*,
                uint32_t count, std::string& error);
    bool SubmitOwned(FrameBuffer&, const FrameEnvelope&, std::string& error);
    bool Busy() const { const auto n=worker_count_.load();return n&&active_workers_.load()>=n; }
    uint32_t ActiveWorkers() const { return active_workers_.load(); }
    uint32_t WorkerCount() const { return worker_count_.load(); }
    bool CopyLatest(HV_ObservationFrameV1&) const;
    bool CopyLatest(HV_ObservationFrameV1&,int64_t& revision) const;
    bool CopyLatest(HV_ObservationFrameV1&, FrameEnvelope&) const;
    int64_t DroppedFrames() const;
    uint64_t ErrorCount() const noexcept { return errors_.load(std::memory_order_relaxed); }
    struct PipelineHealth {
        int64_t attempt=0,success=0;
        uint64_t consecutive=0;
        int code=HV_OK;
        uint32_t workers=0;
    };
    PipelineHealth Health() const {std::lock_guard<std::mutex> lock(result_mutex_);return health_;}
    std::string LastError() const;
    PipelineDiagnostics Diagnostics() const;
    void Stop();
private:
    bool SubmitImpl(const HV_VideoFrame&,const FrameEnvelope&,const HV_RegionOfInterestV1*,
                    uint32_t count,std::string& error,FrameBuffer* owned);
    struct FrameJobMetadata {
        FrameEnvelope envelope;
        std::array<HV_RegionOfInterestV1, 16> rois{};
        uint32_t roi_count = 0;
    };
    using FrameJobSlot = LatestFrameSlotWithMetadata<FrameJobMetadata>;

    void Run(uint32_t index);
    CompletionMailbox<Completion> completions_;
    mutable std::mutex lifecycle_mutex_, result_mutex_;
    std::shared_ptr<const PluginModule> module_;
    std::unique_ptr<CpuImageService> cpu_images_;
    HV_ImageServiceApiV1 image_service_{}; // optional external context must outlive Stop
    std::array<void*,3> instances_{};
    std::unique_ptr<FrameJobSlot> slot_;
    std::array<std::thread,3> workers_;
    bool running_ = false, has_result_ = false;
    bool prepared_images_enabled_ = false;
    int max_bodies_ = 0;
    HV_ObservationFrameV1 result_{};
    FrameEnvelope result_envelope_;
    PipelineDiagnostics diagnostics_{};
    PipelineHealth health_{};
    std::string error_;
    std::atomic<uint32_t> active_workers_{0},worker_count_{0};
    std::atomic<int64_t> late_drops_{0};
    std::atomic<uint64_t> errors_{0};
    int64_t last_submitted_frame_=-1,last_submitted_time_=-1,sequence_=0;
};
}
