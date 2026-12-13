#include "host/gpu_runtime_host.h"
#include <chrono>
#include <cstring>
#include <exception>
#include <thread>
#if defined(__ANDROID__)
#include <poll.h>
#endif

namespace humanvision::runtime {
namespace {
bool WaitProducer(void*, gpu::SyncFd& fd) noexcept {
    if (!fd.HasPayload()) return false;
    if (fd.State() == gpu::SyncPayloadState::AlreadySignaled) return true;
#if defined(__ANDROID__)
    pollfd descriptor{fd.Get(), POLLIN, 0};
    return poll(&descriptor, 1, 5000) == 1 && (descriptor.revents & POLLIN) != 0;
#else
    return false;
#endif
}
std::string Message(const char* text, const char* fallback) {
    return text && *text ? text : fallback;
}
}

gpu::SlotResult BridgeGpuConsumerSource::Claim(gpu::ConsumerFrame& frame) noexcept {
    return bridge_ && lease_active_.load(std::memory_order_acquire)
        ? bridge_->ClaimConsumer(frame,concurrency_.load()) : gpu::SlotResult::NoReady;
}
gpu::SlotResult BridgeGpuConsumerSource::ClaimDropped(gpu::ConsumerFrame& frame) noexcept {
    return bridge_ && lease_active_.load(std::memory_order_acquire)
        ? bridge_->ClaimDropped(frame) : gpu::SlotResult::NoReady;
}
gpu::SlotResult BridgeGpuConsumerSource::Retire(gpu::ConsumerFrame& frame) noexcept {
    return bridge_ ? bridge_->RetireConsumer(frame, gpu::CompletionProof::GpuQuiescent) : gpu::SlotResult::Closed;
}
void BridgeGpuConsumerSource::Quarantine(gpu::ConsumerFrame& frame) noexcept {
    if (bridge_) bridge_->QuarantineConsumer(frame);
}
bool BridgeGpuConsumerSource::DrainUnsubmitted(gpu::ConsumerFrame& frame) noexcept {
    return bridge_ && gpu::RetireUnsubmittedConsumer(*bridge_, frame, WaitProducer, nullptr) == gpu::SlotResult::Ok;
}
uint64_t BridgeGpuConsumerSource::Generation() const noexcept { return bridge_ ? bridge_->Generation() : 0; }

bool GpuRuntimeHost::Start(std::shared_ptr<const GpuPluginModuleV3> module,
                           const HV_HostServicesV3& services, const HV_PipelineConfigV1& config,
                           std::string& error) {
    return StartPool(std::move(module),services,config,1,error);
}
bool GpuRuntimeHost::StartPool(std::shared_ptr<const GpuPluginModuleV3> module,
                           const HV_HostServicesV3& services, const HV_PipelineConfigV1& config,
                           uint32_t count, std::string& error) {
    if (!count || count>2 || !module || module->api.v1.type != HV_PLUGIN_PIPELINE || !module->api.gpu_pipeline ||
        module->api.gpu_pipeline->struct_size < sizeof(HV_GpuPipelineApiV2) ||
        module->api.gpu_pipeline->api_version != HV_GPU_PIPELINE_API_V2 ||
        !module->api.gpu_pipeline->create || !module->api.gpu_pipeline->destroy ||
        !module->api.gpu_pipeline->process_gpu || config.struct_size < sizeof(config) ||
        config.api_version != HV_PLUGIN_API_V1 || config.max_bodies < 1 ||
        config.max_bodies > static_cast<int>(module->api.v1.max_people)) {
        error = "Invalid V3 GPU pipeline configuration"; return false;
    }
    const auto destroy=[module](void* p){if(p){try{module->api.gpu_pipeline->destroy(p);}catch(...){}}};
    std::vector<std::unique_ptr<void,decltype(destroy)>> candidates;
    candidates.reserve(count);
    for(uint32_t i=0;i<count;++i){
        char text[1024]{};HV_ErrorBufferV1 buffer{sizeof(buffer),HV_PLUGIN_API_V1,text,sizeof(text)};
        void* created=nullptr;HV_Result status=HV_ERR_INTERNAL;
        try {status=module->api.gpu_pipeline->create(&config,&services,&created,&buffer);}
        catch(...){destroy(created);error="V3 GPU pipeline creation threw across C ABI";return false;}
        text[sizeof(text)-1]=0;
        if(status!=HV_OK||!created){destroy(created);error=Message(text,"V3 GPU pipeline creation failed");return false;}
        candidates.emplace_back(created,destroy);
    }
    // Build every independent context before replacing a running pool. Partial
    // creation failure destroys candidates and preserves the previous host.
    Stop();module_=std::move(module);capacity_=config.max_bodies;
    for(uint32_t i=0;i<count;++i)instances_[i]=candidates[i].release();
    superseded_ready_drops_=0;pose_job_drops_=0;import_errors_=0;active_workers_=0;errors_=0;
    {std::lock_guard<std::mutex> lock(result_mutex_);
     latest_={};result_revision_=0;sequence_=0;latest_generation_=0;has_result_=false;error_.clear();}
    source_.SetConcurrency(count);worker_count_=count;running_=true;completions_.Start();
    try{for(uint32_t i=0;i<count;++i)workers_[i]=std::thread(&GpuRuntimeHost::Run,this,i);}
    catch(...){Stop();error="Cannot start V3 GPU worker pool";return false;}
    error.clear(); return true;
}

bool GpuRuntimeHost::CopyLatest(HV_ObservationFrameV1& out, int64_t& revision) const {
    std::lock_guard<std::mutex> lock(result_mutex_);
    if (!has_result_) return false;
    out = latest_.v1; out.struct_size=sizeof(out); revision = result_revision_; return true;
}
bool GpuRuntimeHost::CopyLatest(HV_GpuObservationFrameV3& out, int64_t& revision) const {
    std::lock_guard<std::mutex> lock(result_mutex_);
    if (!has_result_) return false;
    out = latest_; revision = result_revision_; return true;
}
bool GpuRuntimeHost::CopyLatest(HV_GpuObservationFrameV3& out, int64_t& revision,
                                int64_t& capture_steady_us) const {
    std::lock_guard<std::mutex> lock(result_mutex_);
    if (!has_result_) return false;
    out = latest_; revision = result_revision_; capture_steady_us = capture_steady_us_;
    return true;
}
std::string GpuRuntimeHost::LastError() const {
    std::lock_guard<std::mutex> lock(result_mutex_); return error_;
}
PipelineDiagnostics GpuRuntimeHost::Diagnostics() const {
    PipelineDiagnostics result{};
    // Counters accumulate across contexts; stage times refer to one most recently
    // captured diagnostics record and must not be summed into fictitious latency.
    uint64_t executions=0,attempted=0,failures=0;
    for(uint32_t i=0;i<worker_count_;++i){PipelineDiagnostics item{};if(!instances_[i])continue;
      CopyPipelineDiagnostics(instances_[i],item);executions+=item.detector_execution_count;
      attempted+=item.detector_attempted;failures+=item.pose_validation_failures;result=item;}
    result.detector_execution_count=executions;result.detector_attempted=attempted;result.pose_validation_failures=failures;
    return result;
}
void GpuRuntimeHost::Stop() {
    running_ = false;
    completions_.Stop();
    for(auto& worker:workers_)if(worker.joinable())worker.join();
    for(auto& instance:instances_)if(instance){try{module_->api.gpu_pipeline->destroy(instance);}catch(...){}instance=nullptr;}
    worker_count_=0;active_workers_=0;source_.SetConcurrency(1);
    module_.reset();
    std::lock_guard<std::mutex> lock(result_mutex_); has_result_ = false;
}

void GpuRuntimeHost::Run(uint32_t index) {
    auto* instance=instances_[index];
    while (running_) {
        if(!completions_.Reserve())break;
        bool completion_published=false;
        struct CreditReset{CompletionMailbox<Completion>& queue;bool& published;
            ~CreditReset(){if(!published)queue.Cancel();}} credit{completions_,completion_published};
        gpu::ConsumerFrame frame;
        // Source admission is short and serialized; the expensive per-instance
        // pipeline calls remain independent. A source need not have multi-consumer
        // publication bookkeeping of its own.
        std::unique_lock<std::mutex> admission(source_claim_mutex_);
        if (!AcceptingFrames()) break;
        const auto dropped = source_.ClaimDropped(frame);
        if (dropped == gpu::SlotResult::Ok) {
            ++superseded_ready_drops_;
            if (!source_.DrainUnsubmitted(frame) && frame.claimed) source_.Quarantine(frame);
            continue;
        }
        const auto claimed = source_.Claim(frame);
        admission.unlock();
        // A blocking claim can return a leased frame after Stop closes admission.
        if (!AcceptingFrames()) {
            if (frame.claimed && !source_.DrainUnsubmitted(frame) && frame.claimed)
                source_.Quarantine(frame);
            break;
        }
        if (claimed != gpu::SlotResult::Ok) {
            std::this_thread::sleep_for(std::chrono::milliseconds(2));
            continue;
        }
        const auto revision = revision_.load();
        const auto generation = frame.metadata.generation;
        const auto source_id=frame.metadata.source_id,config_epoch=frame.metadata.config_epoch;
        const auto source_envelope=frame.producer?frame.source_envelope:FrameEnvelope{};
        const auto admitted_us=std::chrono::duration_cast<std::chrono::microseconds>(
            std::chrono::steady_clock::now().time_since_epoch()).count();
        if (!frame.claimed || !frame.ahb_buffer || !generation ||
            frame.token.generation != generation ||
            frame.token.frame_id != frame.metadata.frame_id ||
            generation != source_.Generation() || frame.metadata.timestamp_us < 0) {
            if(generation==source_.Generation())++errors_;
            if (frame.claimed && !source_.DrainUnsubmitted(frame) && frame.claimed) source_.Quarantine(frame);
            std::lock_guard<std::mutex> lock(result_mutex_);
            error_ = "GPU bridge claimed an invalid or stale frame lease";
            continue;
        }
        HV_GpuObservationFrameV3 next{};
        next.v1.struct_size = sizeof(next); next.v1.api_version = HV_PLUGIN_API_V1;
        HV_GpuFrameRefRegionV1 input{{sizeof(input), HV_GPU_FRAME_API_V1, &frame,
            static_cast<int32_t>(source_.Width()), static_cast<int32_t>(source_.Height()),
            static_cast<int64_t>(frame.metadata.frame_id), frame.metadata.timestamp_us,
            generation, HV_GPU_IMAGE_RGBA8_UNORM, 0},revision,frame.metadata.capture_steady_us};
        char text[1024]{}; HV_ErrorBufferV1 buffer{sizeof(buffer), HV_PLUGIN_API_V1, text, sizeof(text)};
        HV_Result status = HV_ERR_INTERNAL;
        ++active_workers_;
        struct ActiveReset{std::atomic<uint32_t>& n;~ActiveReset(){--n;}} active_reset{active_workers_};
        try { status = module_->api.gpu_pipeline->process_gpu(instance, &input.v1, &next.v1, &buffer); }
        catch (...) { std::strncpy(text, "V3 GPU process threw across C ABI", sizeof(text)-1); }
        text[sizeof(text)-1] = 0;
        bool retired = !frame.claimed;
        if (frame.claimed) {
            if (status == HV_OK && !frame.role_owner && !frame.producer_fd.HasPayload() && frame.ncnn_role_complete)
                retired = source_.Retire(frame) == gpu::SlotResult::Ok;
            else if (status != HV_OK) retired = source_.DrainUnsubmitted(frame);
            if (!retired && frame.claimed) source_.Quarantine(frame);
        }
        if (status != HV_OK || !retired || next.v1.body_count > static_cast<uint32_t>(capacity_) ||
            next.v1.hand_count > HV_MAX_PEOPLE*2 || generation != source_.Generation() ||
            next.v1.struct_size < sizeof(HV_ObservationFrameV1) ||
            next.v1.struct_size > sizeof(next) ||
            next.v1.api_version != HV_PLUGIN_API_V1) {
            ++pose_job_drops_;
            if(status!=HV_OK||!retired||generation==source_.Generation())++errors_;
            if(status!=HV_OK && std::strstr(text,"import"))++import_errors_;
            std::lock_guard<std::mutex> lock(result_mutex_);
            error_ = !retired ? "V3 GPU completion unproven; source generation quarantined" :
                status != HV_OK ? Message(text, "V3 GPU processing failed") :
                "V3 GPU output count or source generation invalid";
            continue;
        }
        // Serialize publication only. Model calls run concurrently on independent
        // instances; a late older completion cannot roll tracking/preview backward.
        std::unique_lock<std::mutex> publish(publication_mutex_);
        if(worker_count_>1 && (revision!=revision_.load()||generation<latest_generation_||
           (generation==latest_generation_&&has_result_&&input.v1.frame_id<=latest_.v1.source_frame_id))){++pose_job_drops_;continue;}
        next.v1.sequence = ++sequence_;
        next.v1.source_frame_id = input.v1.frame_id; next.v1.source_timestamp_us = input.v1.timestamp_us;
        next.v1.width = input.v1.width; next.v1.height = input.v1.height;
        if (sink_ && !sink_(sink_context_,next,revision,input.capture_steady_us)) {
            ++pose_job_drops_;
            std::lock_guard<std::mutex> lock(result_mutex_);
            error_="GPU observation rejected by composition; inspect runtime error for provenance/revision";
            continue;
        }
        {
            std::lock_guard<std::mutex> lock(result_mutex_);
            latest_ = next; latest_generation_=generation; result_revision_ = revision;
            capture_steady_us_ = input.capture_steady_us;
            has_result_ = true; error_.clear();
        }
        Completion completion;
        completion.frame=next;
        completion.timing=detail::pose_slice;
        completion.capture_steady_us=input.capture_steady_us;
        completion.envelope=source_envelope;
        auto& envelope=completion.envelope;
        envelope.source_id=source_id;envelope.config_epoch=config_epoch;
        envelope.generation=generation;envelope.frame_id=input.v1.frame_id;
        envelope.region_revision=revision;
        if(envelope.width<=0)envelope.width=input.v1.width;
        if(envelope.height<=0)envelope.height=input.v1.height;
        if(!envelope.crop.IsSpecified())envelope.crop={0,0,envelope.width,envelope.height};
        if(!envelope.format)envelope.format=HV_PIXEL_RGBA32;
        envelope.completion=FrameCompletion::kReady;
        if(!envelope.source_timestamp.valid)
            envelope.source_timestamp={input.v1.timestamp_us,0,FrameClockDomain::kUnspecified,FrameTimeSource::kCaller,true};
        if(!envelope.submitted.valid)
            envelope.submitted={admitted_us,1,FrameClockDomain::kRuntimeMonotonic,FrameTimeSource::kSubmitted,true};
        CopyPipelineDiagnostics(instance,completion.diagnostics);
        publish.unlock();
        completions_.Publish(completion);
        completion_published=true;
    }
}

GpuSourceLeaseCoordinator& GpuSourceLeaseCoordinator::Instance() noexcept {
    static GpuSourceLeaseCoordinator coordinator;
    return coordinator;
}
bool GpuSourceLeaseCoordinator::Begin(void* owner,void* texture,BeginFn begin,EndFn end,
                                      ActiveFn active,std::string& error) {
    if (!owner || !texture || !begin || !end || !active) {
        error="Invalid Android GPU source lease request";return false;
    }
    std::lock_guard<std::mutex> lock(mutex_);
    if (owner_) {error="Android GPU producer source lease is already owned by a runtime";return false;}
    if (!begin(texture)) {error="Android Vulkan source lease unavailable";return false;}
    owner_=owner;end_=end;active_=active;
    retirement_generation_=0;
    active_(owner_,true);
    error.clear();return true;
}
bool GpuSourceLeaseCoordinator::End(void* owner,std::string& error) {
    std::lock_guard<std::mutex> lock(mutex_);
    if (!owner_ || owner_!=owner) {
        error="Runtime does not own the Android GPU source lease";return false;
    }
    active_(owner_,false);
    end_();
    owner_=nullptr;end_=nullptr;active_=nullptr;
    retirement_generation_=0;
    error.clear();return true;
}
bool GpuSourceLeaseCoordinator::Owns(void* owner) const noexcept {
    std::lock_guard<std::mutex> lock(mutex_);return owner && owner_==owner;
}
gpu::BridgeResult GpuSourceLeaseCoordinator::Retire(void* owner,
    HV_AndroidGpuSourceRetirementV2& token, RetireFn retire) noexcept {
    std::unique_lock<std::mutex> lock(mutex_, std::try_to_lock);
    if (!lock.owns_lock()) return gpu::BridgeResult::Busy;
    if (!owner || owner_ != owner || !retire) return gpu::BridgeResult::Invalid;
    const auto result = retire(0, token);
    if (result == gpu::BridgeResult::Ok) {
        active_(owner_, false);
        retirement_generation_ = token.generation;
    }
    return result;
}
bool GpuSourceLeaseCoordinator::CompleteRetirement(const HV_AndroidGpuSourceRetirementV2& token) noexcept {
    std::unique_lock<std::mutex> lock(mutex_,std::try_to_lock);
    if (!lock.owns_lock()) return false;
    if (retirement_generation_ && retirement_generation_ == token.generation) {
        owner_=nullptr; end_=nullptr; active_=nullptr; retirement_generation_=0;
    }
    return true;
}
gpu::BridgeResult GpuSourceLeaseCoordinator::Prepare(void* owner,
    const HV_AndroidGpuSubmissionV1& submission,void** out,PrepareFn prepare,
    DimensionsFn dimensions) noexcept {
    std::unique_lock<std::mutex> lock(mutex_,std::try_to_lock);
    if (!lock.owns_lock()) return gpu::BridgeResult::Busy;
    if (!owner || owner_!=owner || retirement_generation_ || !prepare || !dimensions) return gpu::BridgeResult::Closed;
    const auto result=prepare(submission,out);
    if (result==gpu::BridgeResult::Ok)
        dimensions(owner,static_cast<uint32_t>(submission.width),static_cast<uint32_t>(submission.height));
    return result;
}
gpu::BridgeResult GpuSourceLeaseCoordinator::PrepareCopy(void* owner,
    const HV_AndroidGpuSubmissionV1& submission, uint64_t source_id, uint64_t generation,
    void** event, HV_AndroidGpuFrameCopyTicketV2& ticket, PrepareCopyFn prepare, DimensionsFn dimensions) noexcept {
    std::unique_lock<std::mutex> lock(mutex_, std::try_to_lock);
    if (!lock.owns_lock()) return gpu::BridgeResult::Busy;
    if (!owner || owner_ != owner || retirement_generation_ || !prepare || !dimensions) return gpu::BridgeResult::Closed;
    const auto result = prepare(submission, source_id, generation, event, ticket);
    if (result == gpu::BridgeResult::Ok) dimensions(owner, submission.width, submission.height);
    return result;
}

}
