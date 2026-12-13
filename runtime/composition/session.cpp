#include "composition/session.h"
#include "../../native/diagnostics/stage0_trace.h"
#include "composition/region_assignment.h"
#include "services/region_mask.h"
#include "plugins/pipeline/rtmo/rtmo_pipeline.h"
#include "plugins/pipeline/simcc/simcc_pipeline.h"
#include "plugins/pipeline/simcc/topdown_gpu_pipeline.h"
#include "plugins/pipeline/yolo/yolo_gpu_pipeline.h"
#include "plugins/pipeline/yolo/yolo_tensor_pipeline.h"
#include "plugins/legacy/legacy_pipeline.h"
#include "plugins/backend/ort/ort_plugin.h"
#include "plugins/backend/ncnn/ncnn_vulkan_backend.h"
#include "plugins/backend/rknn/rknn_backend.h"
#include "gpu/android/unity_vulkan_plugin.h"
#include <algorithm>
#include <cmath>
#include <chrono>
#include <iomanip>
#include <sstream>
#include <cstdlib>
#include <cstring>
#include "json/json.hpp"

namespace humanvision::runtime {
namespace detail {
HV_PipelineConfigV1 BuildPipelineConfig(const PipelineSelection& selection,int capacity,
                                      const char* asset_root,const char* options){
 // Full-frame models already evaluate everyone. Keep their bounded candidates
 // until common tracking selects public slots; do not rank-truncate at inference.
 int candidates=capacity;
 if(selection.pack->pipeline_id=="pipeline.yolo.tensor"||selection.pack->pipeline_id=="pipeline.yolo.cpu"||
    selection.pack->pipeline_id=="pipeline.yolo.desktop"||selection.pack->pipeline_id=="pipeline.rtmo")
  candidates=std::min({int(HV_MAX_PEOPLE),selection.pack->max_people,int(selection.plugin->api.max_people)});
 return {sizeof(HV_PipelineConfigV1),HV_PLUGIN_API_V1,candidates,0,
         selection.pack->manifest_json.c_str(),asset_root,options};
}
HV_PipelineConfigV1 BuildGpuPipelineConfig(const RuntimeProfile& profile,const char* asset_root){
 int candidate_capacity=profile.max_people;
 // Full-frame YOLO candidates reach Region assignment before public truncation.
 // TopDown's capacity still bounds its actual pose ROI work.
 if(profile.gpu_pack->pipeline_id=="pipeline.yolo.pose")
  candidate_capacity=std::min({int(HV_MAX_PEOPLE),profile.gpu_pack->max_people,
                             int(profile.gpu_body->api.v1.max_people)});
 return {sizeof(HV_PipelineConfigV1),HV_PLUGIN_API_V1,candidate_capacity,0,
     profile.gpu_pack->manifest_json.c_str(),asset_root,profile.json.c_str()};
}
}
RuntimeSession::~RuntimeSession(){Stop();}
void RuntimeSession::Stop(){
 if(closing_.exchange(true))return;
 input_.Stop();Notify();
 // Keep the coordinator alive while producers retire. Completion credits are
 // independent of Unity, and no publication lock is held across these joins.
 if(gpu_)gpu_->Stop();hand_.Stop();body_.Stop();
 coordinator_stopped_=true;Notify();if(worker_.joinable())worker_.join();
 std::string ignored;
 if(GpuSourceLeaseCoordinator::Instance().Owns(this))GpuSourceLeaseCoordinator::Instance().End(this,ignored);
}
bool RuntimeSession::Start(const std::filesystem::path& root,const std::string& requested,int capacity,std::string& error,
                           HV_QueryPluginV3Fn gpu_pipeline_query,GpuConsumerSource* gpu_test_source){
 if(!lab_.Parse(requested)){error="Invalid benchmark selector";return false;}
 const auto& profile=lab_.profile;
 auto options=[&](std::string_view pipeline,std::string& text){
  if(!lab_.Allowed(pipeline)){error="Benchmark incompatible with pipeline";return false;}
  if(lab_.mode){
   auto value=nlohmann::json::parse(profile_->json);
   value["pose_benchmark_flags"]=lab_.mode;text=value.dump();
  }
  return true;
 };
 if(detail::IsAndroidGpuProfile(profile)){
  if (!gpu_pipeline_query) gpu_pipeline_query=HV_QueryTopDownGpuPipelineV3;
  factory_=std::make_unique<BackendFactory>(std::vector<std::shared_ptr<const PluginModule>>{},false);
  if(!factory_->RegisterV3(HV_QueryNcnnVulkanPluginV3,error))return false;
  if(gpu_pipeline_query&&!factory_->RegisterV3(gpu_pipeline_query,error))return false;
  if(!factory_->RegisterV3(HV_QueryYoloGpuPipelineV3,error))return false;
  profile_=ProfileManager(root/"profiles").Resolve(profile,capacity,registry_,ModelPackManager(root/"modelpacks"),error,factory_.get());
  if(!profile_)return false;
  GpuConsumerSource* source=gpu_test_source;
  if(!source){bridge_source_=std::make_unique<BridgeGpuConsumerSource>(gpu::UnityVulkanProducerBridge());source=bridge_source_.get();}
  if(!source||(!gpu_test_source&&!gpu::UnityVulkanProducerBridge())){error="Android Vulkan producer bridge unavailable";return false;}
  const auto asset_root=profile_->gpu_pack->root.u8string();
  auto config=detail::BuildGpuPipelineConfig(*profile_,asset_root.c_str());
  std::string opt;
  if(!options(profile_->gpu_pack->pipeline_id,opt))return false;
  if(!opt.empty())config.options_utf8=opt.c_str();
  gpu_=std::make_unique<GpuRuntimeHost>(*source);
  services_.Configure(capacity,nullptr,0,0);
  stats_.struct_size=sizeof(stats_);stats_.api_version=HV_API_VERSION_040;
  gpu_->SetCompletionNotifier(this,CompletionReady);
  // OnePlus A/B/A device evidence rejected concurrent Vulkan contexts: longer
  // GPU ownership/submit waits and lower fresh-result throughput even when hot
  // single/dual phases are compared. Keep one context and latest-frame input.
  if(!gpu_->Start(profile_->gpu_body,factory_->ServicesV3(),config,error))return false;
  worker_=std::thread(&RuntimeSession::Run,this);
  return true;
 }
 for(auto query:{HV_QueryOrtCpuPlugin,HV_QueryRtmoPipeline,HV_QueryTopDownPipeline,HV_QueryHandPipeline,
                 HV_QueryRknnPluginV1,HV_QueryYoloTensorPipelineV1,HV_QueryYoloCpuPipelineV1})
  if(!registry_.Register(query,error))return false;
#if defined(_WIN32)
 if(!registry_.Register(HV_QueryYoloDesktopPipelineV1,error))return false;
#endif
 if(!registry_.RegisterImageExtension("pipeline.yolo.tensor",HV_QueryYoloTensorImageExtensionV1,error)||
    !registry_.RegisterImageExtension("pipeline.yolo.cpu",HV_QueryYoloCpuImageExtensionV1,error))return false;
#if defined(_WIN32)
 if(!registry_.RegisterImageExtension("pipeline.yolo.desktop",HV_QueryYoloDesktopImageExtensionV1,error))return false;
#endif
 // Optional compiled providers may be absent; profile resolution records fallback.
 std::string optional;registry_.Register(HV_QueryOrtAcceleratedPlugin,optional);registry_.Register(HV_QueryOrtXnnpackPlugin,optional);registry_.Register(HV_QueryOrtQnnPlugin,optional);
 profile_=ProfileManager(root/"profiles").Resolve(profile,capacity,registry_,ModelPackManager(root/"modelpacks"),error);
 if(!profile_)return false;
 factory_=std::make_unique<BackendFactory>(profile_->backends,profile_->allow_backend_fallback);
 auto start=[&](RuntimeHost& host,const PipelineSelection& selection){
  const auto asset_root=selection.pack->root.u8string();
  auto config=detail::BuildPipelineConfig(selection,capacity,asset_root.c_str(),profile_->json.c_str());
#if defined(HV_RKNN_INPUT_MEMORY_EXPERIMENT)
  std::string private_options;
  auto private_profile=nlohmann::json::parse(profile_->json);
  const char* graph=std::getenv("HV_RKNN_MODEL_CANDIDATE");
  if(selection.pack->pipeline_id=="pipeline.yolo.tensor"&&graph&&*graph&&std::strcmp(graph,"baseline")!=0){
   // The pipeline rejects any unrecognized candidate and validates all pinned
   // artifact hashes before creating a backend. Failure is visible to the suite.
   private_profile["private_graph_candidate"]=graph;private_options=private_profile.dump();
   config.options_utf8=private_options.c_str();
  }
  // The device follow-up retired multi-instance routing for both GPU and NPU.
  // Keep a single RKNN context with the established three-core mask; private
  // input-memory and graph candidates remain independent of instance count.
#endif
  std::string opt;
  if(!options(selection.pack->pipeline_id,opt))return false;
  if(!opt.empty())config.options_utf8=opt.c_str();
  return host.Start(selection.plugin,config,factory_->Services(),error,nullptr,prepared_images_enabled_);
 };
 body_.SetCompletionNotifier(this,CompletionReady);
 hand_.SetCompletionNotifier(this,CompletionReady);
 if(!start(body_,profile_->body))return false;
 if(profile_->hands_enabled&&!start(hand_,profile_->hands))return false;
 services_.Configure(capacity,nullptr,0,0);
 stats_.struct_size=sizeof(stats_);stats_.api_version=HV_API_VERSION_040;
 worker_=std::thread(&RuntimeSession::Run,this);return true;
}
bool RuntimeSession::Submit(const HV_VideoFrame& frame,std::string& error){
 FrameEnvelope envelope;
 return Submit(frame,envelope,error);
}
bool RuntimeSession::Submit(const HV_VideoFrame& frame,const FrameEnvelope& producer,std::string& error){
 std::lock_guard<std::mutex> writer(submit_mutex_);
 const auto version=InputVersion();
 if(profile_&&profile_->gpu_route){error="GPU profile accepts only Android Vulkan render events";return false;}
 if(!profile_||closing_){error="Runtime Session is not accepting frames";return false;}
 if(ValidateVideoFrame(&frame,error)!=HV_OK)return false;
 latest_frame_slot_detail::CopyValidatedFrame(frame,staging_);
 return SubmitOwned(staging_,producer,version,error);
}
bool RuntimeSession::SubmitOwned(FrameBuffer& owned,const FrameEnvelope& producer,uint64_t version,std::string& error){
 if(RequiresRebuild()){error="Inference session requires safe retirement and reconstruction";return false;}
 const auto frame=owned.View();
 if(profile_&&profile_->gpu_route){error="GPU profile accepts only Android Vulkan render events";return false;}
 if(!profile_||closing_){error="Runtime Session is not accepting frames";return false;}
 if(ValidateVideoFrame(&frame,error)!=HV_OK)return false;
 if(producer.source_timestamp.valid&&producer.source_timestamp.microseconds!=frame.timestamp_us){
  error="Frame envelope source timestamp does not match the submitted frame";return false;
 }
 if(producer.crop.IsSpecified()&&!producer.crop.FitsWithin(frame.width,frame.height)){
  error="Frame envelope crop must be a positive rectangle within the submitted frame";return false;
 }
 auto envelope=producer;envelope.BindCopiedFrame(frame);
 {
  HV0_LOCK(lock,mutex_,"lock.session_submit");
  if(closing_||version!=InputVersion()){error="Frame source or region changed during submission";return false;}
  if(envelope.source_id==active_envelope_.source_id&&
     (envelope.generation<active_envelope_.generation||envelope.config_epoch<active_envelope_.config_epoch)){
   error="Frame envelope belongs to an expired source generation or configuration epoch";return false;
  }
  envelope.region_revision=revision_;
  FrameSubmitStatus status;
#if defined(HV_STAGE0_TRACE)
  FrameEnvelope displaced{};
  if(!input_.SubmitOwned(owned,envelope,status,error,&displaced))return false;
#else
  if(!input_.SubmitOwned(owned,envelope,status,error))return false;
#endif
  HV0_EVENT("input_submit",hvstage0::Identity(envelope),frame.timestamp_us,frame.stride_bytes);
  if(status==FrameSubmitStatus::kReplacedPending)HV0_EVENT("input_replaced",hvstage0::Identity(displaced));
  if(envelope.source_id!=active_envelope_.source_id||envelope.generation!=active_envelope_.generation||
     envelope.config_epoch!=active_envelope_.config_epoch){
   active_envelope_=envelope;regions_pending_=true;
   ++input_version_;
   stats_v2_.BeginSourceEpoch();
   stats_.source_frame_id=stats_.source_timestamp_us=0;
  }
 }
 Notify();return true;
}
void RuntimeSession::RecordGpuDimensions(uint32_t width,uint32_t height) noexcept {
 if(bridge_source_)bridge_source_->SetDimensions(width,height);
}
void RuntimeSession::SetGpuSourceLeaseActive(bool active) noexcept {
 if(bridge_source_)bridge_source_->SetLeaseActive(active);
}
bool RuntimeSession::SetRegions(const HV_Rect* regions,uint32_t count,int64_t revision,std::string& error){
 if(count>uint32_t(profile_->max_people)||(count&&!regions)){error="Region count must not exceed MaxPeople";return false;}
 for(uint32_t i=0;i<count;++i){auto r=regions[i];if(!std::isfinite(r.x)||!std::isfinite(r.y)||!std::isfinite(r.width)||!std::isfinite(r.height)||r.x<0||r.y<0||r.width<=0||r.height<=0||r.x+r.width>1.00001F||r.y+r.height>1.00001F){error="Regions must be positive normalized rectangles within the image";return false;}}
 std::lock_guard<std::mutex> lock(mutex_);
 if(revision<=revision_){error="Region revision must increase";return false;}
 region_count_=count;for(uint32_t i=0;i<count;++i)regions_[i]=regions[i];revision_=revision;
 if(gpu_)gpu_->SetRevision(revision);
 regions_pending_=true;stats_.region_revision=revision;stats_v2_.InvalidateCurrent();
 ++input_version_;
 stats_.source_frame_id=stats_.source_timestamp_us=0;Notify();return true;
}
bool RuntimeSession::AcceptGpuObservation(const GpuRuntimeHost::Completion& completion){
 const auto& gpu_frame=completion.frame;
 const auto& envelope=completion.envelope;
 const auto revision=envelope.region_revision,capture_steady_us=completion.capture_steady_us;
 if(revision!=revision_){error_="GPU observation rejected: stale Region revision";return false;}
 if(envelope.source_id!=active_envelope_.source_id||envelope.generation!=active_envelope_.generation||
    envelope.config_epoch!=active_envelope_.config_epoch){
  // GPU source identity is discovered at the completed native lease boundary.
  // Generations are monotonic for a source; old results cannot reset tracking.
  if(envelope.source_id==active_envelope_.source_id&&
     (envelope.generation<active_envelope_.generation||envelope.config_epoch<active_envelope_.config_epoch))return false;
  active_envelope_=envelope;services_.Configure(profile_->max_people,regions_.data(),region_count_,revision_);
  stats_v2_.BeginSourceEpoch();stats_.source_frame_id=stats_.source_timestamp_us=0;
 }
 if(gpu_frame.v1.sequence<=body_sequence_)return false;
 auto frame=gpu_frame.v1;frame.struct_size=sizeof(frame);
 RegionSet regions{regions_,region_count_};
 auto assigned=AssignRegions(frame,regions,revision,services_.Anchors(),
                             gpu_frame.detector_scores,gpu_frame.crop_track_ids);
 if(!CanPublish(assigned,revision_)){++runtime_errors_;error_="GPU observation rejected: Region assignment contract";return false;}
 const auto publish_check_us=std::chrono::duration_cast<std::chrono::microseconds>(
     std::chrono::steady_clock::now().time_since_epoch()).count();
 if(!stats_v2_.CanPublish(frame.source_frame_id,assigned.frame.body_count,
                         capture_steady_us,publish_check_us,frame.source_frame_id,frame.inference_ms) ||
    frame.source_timestamp_us<=stats_.source_timestamp_us){
  ++runtime_errors_;error_="GPU observation rejected: duplicate source frame or incompatible native clock";return false;}
 for(uint32_t i=0;i<frame.body_count;++i)
  for(const auto& joint:frame.bodies[i].joints)
   if(joint.valid&&(joint.observation_timestamp_us!=frame.source_timestamp_us||joint.prediction_ms!=0)){
    ++runtime_errors_;error_="GPU observation rejected: stale or predicted joint provenance";return false;}
 const auto published_us=std::chrono::duration_cast<std::chrono::microseconds>(
     std::chrono::steady_clock::now().time_since_epoch()).count();
 // The source capture clock accompanies the host observation separately from
 // Unity's display clock; the host stores the pair atomically with this result.
 const auto& pipeline=completion.diagnostics;
 if(!stats_v2_.Publish(frame.source_frame_id,assigned.frame.body_count,capture_steady_us,
                   published_us,frame.source_frame_id,frame.inference_ms,
                   pipeline.detector_keyframe,pipeline.pose_person_count,true)){
  ++runtime_errors_;error_="GPU observation rejected during publication validation";return false;}
 const auto tracking=completion.timing.Mark();
 detail::pose_slice.begin=tracking;
 services_.Observe(assigned.frame,revision,false,assigned.region_indices.data(),
                   assigned.crop_track_ids.data());
 pose_totals_.Observe(completion.timing,tracking,capture_steady_us,
    envelope.submitted.domain==FrameClockDomain::kRuntimeMonotonic?envelope.submitted.microseconds:0);
 body_sequence_=frame.sequence;
 ++stats_.body_sequence;
 stats_.source_frame_id=frame.source_frame_id;stats_.source_timestamp_us=frame.source_timestamp_us;
 stats_.preprocess_ms=frame.preprocess_ms;stats_.inference_ms=frame.inference_ms;
 stats_.postprocess_ms=frame.postprocess_ms;
 error_.clear();
 PublishObservation(ObservationKind::Body,envelope);
 return true;
}
void RuntimeSession::AcceptBodyObservation(const RuntimeHost::Completion& completion){
 const auto& frame=completion.frame;const auto& envelope=completion.envelope;
 const auto revision=envelope.region_revision;
 // Worker sequence numbers may have gaps. Only accepted observations advance the public sequence.
 if(frame.sequence<=body_sequence_)return;
 body_sequence_=frame.sequence;
 if(revision!=revision_||envelope.source_id!=active_envelope_.source_id||
    envelope.generation!=active_envelope_.generation||envelope.config_epoch!=active_envelope_.config_epoch)return;
 const auto& clock=envelope.source_timestamp;
 if(frame.source_frame_id!=envelope.frame_id||!clock.valid||frame.source_timestamp_us!=clock.microseconds||
    frame.width<=0||frame.height<=0||frame.body_count>HV_MAX_PEOPLE||
    !std::isfinite(frame.preprocess_ms)||frame.preprocess_ms<0||
    !std::isfinite(frame.postprocess_ms)||frame.postprocess_ms<0){
  ++runtime_errors_;error_="CPU observation rejected: invalid source metadata";return;
 }
 const auto assigned=AssignRegions(frame,RegionSet{regions_,region_count_},revision,services_.Anchors());
 const auto published=std::chrono::duration_cast<std::chrono::microseconds>(
     std::chrono::steady_clock::now().time_since_epoch()).count();
 // Legacy submissions can use a media timeline. Preserve the source timestamp in V1,
 // but never subtract a known external timestamp from the local monotonic clock.
 const bool external=clock.domain==FrameClockDomain::kMediaPresentation||
     clock.domain==FrameClockDomain::kInputMonotonic||
     (clock.domain==FrameClockDomain::kUnspecified&&
       (clock.microseconds>published||clock.microseconds<published-10'000'000));
 const auto& diagnostics=completion.diagnostics;
 // No other writer or reader can observe a partial commit under the session mutex.
 if(!CanPublish(assigned,revision_)||!stats_v2_.Publish(frame.source_frame_id,assigned.frame.body_count,
    frame.source_timestamp_us,published,frame.source_frame_id,frame.inference_ms,
    diagnostics.detector_keyframe,diagnostics.pose_person_count,false,external)){
  ++runtime_errors_;error_="CPU observation rejected: duplicate frame, incompatible clock or invalid timing";return;
 }
 const auto elapsed=frame.source_timestamp_us-stats_.source_timestamp_us;
 if(stats_.source_timestamp_us&&elapsed>0){float fps=1e6F/float(elapsed);stats_.body_fps=stats_.body_fps?stats_.body_fps*.8F+fps*.2F:fps;}
 const auto tracking=completion.timing.Mark();
 detail::pose_slice.begin=tracking;
 services_.Observe(assigned.frame,revision,true,assigned.region_indices.data());
 pose_totals_.Observe(completion.timing,tracking,clock.domain==FrameClockDomain::kRuntimeMonotonic?frame.source_timestamp_us:0,
    envelope.submitted.domain==FrameClockDomain::kRuntimeMonotonic?envelope.submitted.microseconds:0);
 ++stats_.body_sequence;
 stats_.source_frame_id=frame.source_frame_id;stats_.source_timestamp_us=frame.source_timestamp_us;
 stats_.preprocess_ms=frame.preprocess_ms;stats_.inference_ms=frame.inference_ms;stats_.postprocess_ms=frame.postprocess_ms;
 external_clock_=external;
 error_.clear();
 PublishObservation(ObservationKind::Body,envelope);
}
void RuntimeSession::AcceptHandObservation(const RuntimeHost::Completion& completion){
 const auto& frame=completion.frame;const auto& envelope=completion.envelope;
 const auto revision=envelope.region_revision;
 if(frame.sequence>hand_sequence_){
  hand_sequence_=frame.sequence;if(revision==revision_&&envelope.source_id==active_envelope_.source_id&&
     envelope.generation==active_envelope_.generation&&envelope.config_epoch==active_envelope_.config_epoch){
   services_.MergeHands(frame.hands,frame.hand_count,revision);stats_.hand_sequence=frame.sequence;
   if(last_hand_result_time_&&frame.source_timestamp_us>last_hand_result_time_){float fps=1e6F/float(frame.source_timestamp_us-last_hand_result_time_);stats_.hand_fps=stats_.hand_fps?stats_.hand_fps*.8F+fps*.2F:fps;}
   last_hand_result_time_=frame.source_timestamp_us;PublishObservation(ObservationKind::Hand,envelope);}
 }
}
BodySnapshot RuntimeSession::Copy(int64_t sample_time,HV_RuntimeStatsV1& stats,
                                  BodySnapshot* raw,FrameEnvelope* identity,HV_RuntimeStatsV2* metrics){
 HV0_LOCK(lock,mutex_,"lock.session_copy");stats=stats_;stats.dropped_frames=input_.dropped_frames()+body_.DroppedFrames()+hand_.DroppedFrames();
 if(identity)*identity=active_envelope_;
 if(raw)*raw=regions_pending_?BodySnapshot{}:services_.Raw();
 if(regions_pending_)return {};
 if(sample_time)stats_v2_.Sample(stats_.source_frame_id);
 if(metrics)*metrics=StatsV2Locked();
 if(sample_time&&!gpu_)return services_.Sample(sample_time);
 return raw?*raw:services_.Raw();
}
void RuntimeSession::RecordSourceArrival(bool rate_limited) noexcept {
 source_frames_seen_.fetch_add(1,std::memory_order_relaxed);
 if(rate_limited)source_rate_limited_drops_.fetch_add(1,std::memory_order_relaxed);
}
HV_RuntimeStatsV2 RuntimeSession::StatsV2(){
 HV0_LOCK(lock,mutex_,"lock.session_stats");return StatsV2Locked();
}
HV_RuntimeStatsV2 RuntimeSession::StatsV2Locked(){
 auto result=stats_v2_.Snapshot(0,capture_provenance_.load(std::memory_order_relaxed));
 result.source_frames_seen=source_frames_seen_.load(std::memory_order_relaxed);
 result.source_rate_limited_drops=source_rate_limited_drops_.load(std::memory_order_relaxed);
 const auto now=std::chrono::duration_cast<std::chrono::microseconds>(
     std::chrono::steady_clock::now().time_since_epoch()).count();
 if(gpu_){
  const auto pipeline=gpu_->Diagnostics();
  result.detector_interval_frames=pipeline.cadence_interval_frames;
  result.detector_attempted=pipeline.detector_attempted;
  result.detector_completed=pipeline.detector_execution_count;
  result.detector_late=pipeline.detector_late;
  result.detector_discarded=pipeline.delayed_detector_discards;
  result.missed_detector_deadlines=pipeline.missed_detector_deadlines;
  result.pose_validation_failures=pipeline.pose_validation_failures;
  result.pose_job_drops=gpu_->PoseJobDrops()+gpu_completion_rejections_;
  result.detector_age_ms=pipeline.last_detector_capture_steady_us>0
   ?float(std::max<int64_t>(0,now-pipeline.last_detector_capture_steady_us))/1000.f:0.f;
  result.detector_completion_lag_ms=pipeline.detector_completion_lag_ms;
  HV_AndroidGpuBridgeStatusV1 bridge{sizeof(bridge),HV_ANDROID_GPU_API_V1};
  gpu::GetUnityVulkanProducerStatus(bridge);
  result.copy_path=bridge.copy_path;
  if(auto* producer=gpu::UnityVulkanProducerBridge()){
   result.gpu_capture_submitted=producer->SuccessfulCopies();
   result.gpu_capture_fps=producer->SuccessfulCopyFps(now);
   result.gpu_copy_errors=producer->CopyErrors();
  }
  result.gpu_capture_requested=gpu_capture_requested_.load(std::memory_order_relaxed);
  result.gpu_bridge_no_free_slot_drops=gpu_no_slot_drops_.load(std::memory_order_relaxed);
  result.gpu_bridge_superseded_ready_drops=gpu_->SupersededReadyDrops();
 result.gpu_import_errors=gpu_->ImportErrors();
 }else{
  const auto pipeline=body_.Diagnostics();
  result.detector_interval_frames=pipeline.cadence_interval_frames;
  result.detector_attempted=pipeline.detector_attempted;
  result.detector_completed=pipeline.detector_execution_count;
  result.pose_validation_failures=pipeline.pose_validation_failures;
  // GPU capture counters intentionally remain zero for CPU-delivered input.
  // Its readback/copy times are reported by the managed input bridge instead.
 }
 return result;
}
std::string RuntimeSession::LastError()const{std::lock_guard<std::mutex> lock(mutex_);if(!error_.empty())return error_;if(gpu_)return gpu_->LastError();auto error=body_.LastError();return error.empty()?hand_.LastError():error;}
std::string RuntimeSession::Diagnostics()const{
 std::lock_guard<std::mutex> lock(mutex_);
 if(profile_&&profile_->gpu_route){
  const auto backend=factory_->SelectionDiagnostics();
  const auto pipeline=gpu_->Diagnostics();
  std::ostringstream out;
  out<<"Profile="<<profile_->id<<"\nPipeline="<<profile_->gpu_body->api.v1.plugin_id
     <<"\nRequested backend=backend.ncnn.vulkan\nActual backend="<<backend.actual
     <<"\nRaw observation bodies="<<services_.Raw().count
     <<"\nDetector cadence interval="<<pipeline.cadence_interval_frames
     <<"\nDetector executions="<<pipeline.detector_execution_count
     <<"\nMissed detector deadlines="<<pipeline.missed_detector_deadlines
     <<"\nDelayed detector discards="<<pipeline.delayed_detector_discards
     <<"\nPose validation failures="<<pipeline.pose_validation_failures
     <<"\nInference instances="<<gpu_->WorkerCount()<<"\nActive inference instances="<<gpu_->ActiveWorkers()
     <<"\nGPU worker error="<<gpu_->LastError();
  pose_totals_.Write(out,lab_.mode);
 if(lab_.Monitor())out<<"\nPoseCalls="<<pipeline.detector_execution_count;
  if(!pool_fallback_.empty())out<<"\nInstance pool fallback="<<pool_fallback_;
  return out.str();
 }
 const auto now=std::chrono::duration_cast<std::chrono::microseconds>(std::chrono::steady_clock::now().time_since_epoch()).count();
 const auto sample=services_.Diagnostics(now);const auto pipeline=body_.Diagnostics();const auto backend=factory_->SelectionDiagnostics();
 const auto state=sample.state==BodySampleState::Predicted?"Predicted":sample.state==BodySampleState::Held?"Held":"Stale";
 const double age=!external_clock_&&stats_.source_timestamp_us>0&&now>=stats_.source_timestamp_us?double(now-stats_.source_timestamp_us)/1000.:-1.;
 std::ostringstream out;out<<std::fixed<<std::setprecision(1)
  <<"Profile="<<profile_->id<<"\nPipeline="<<profile_->body.plugin->api.plugin_id
  <<"\nRequested backend="<<backend.requested<<"\nActual backend="<<backend.actual
  <<"\nRaw observation bodies="<<services_.Raw().count<<"\nTracked bodies="<<sample.tracked_body_count
  <<"\nSampled bodies="<<sample.sampled_body_count<<"\nRaw body FPS="<<stats_.body_fps
  <<"\nBody pre/infer/post ms="<<stats_.preprocess_ms<<" / "<<stats_.inference_ms<<" / "<<stats_.postprocess_ms
  <<"\nResult clock="<<(external_clock_?"external clock":"runtime monotonic")<<"\nResult age ms="<<age<<"\nObservation period EWMA ms="<<sample.observation_period_ewma_ms
  <<"\nRender hold ms="<<sample.render_hold_ms<<"\nSample age ms="<<sample.sample_age_ms
  <<"\nSample state="<<state<<"\nDropped input frames="<<input_.dropped_frames()
  <<"\nDropped body frames="<<body_.DroppedFrames()<<"\nHands enabled="<<(profile_->hands_enabled?"true":"false");
 pose_totals_.Write(out,lab_.mode);
 if(lab_.Monitor())out<<"\nPoseCalls="<<pipeline.detector_execution_count;
 out<<"\nInference instances="<<body_.WorkerCount()<<"\nActive inference instances="<<body_.ActiveWorkers();
 if(!pool_fallback_.empty())out<<"\nInstance pool fallback="<<pool_fallback_;
 const std::string pipeline_id=profile_->body.plugin->api.plugin_id;
 if(pipeline_id=="pipeline.rtmo")out<<"\nRaw detections="<<pipeline.raw_detection_count
  <<"\nAccepted detections="<<pipeline.accepted_detection_count<<"\nMax detection score="<<pipeline.max_detection_score;
 if(pipeline_id=="pipeline.topdown")out<<"\nDetector inference ms="<<pipeline.detector_inference_ms
  <<"\nDetector executions="<<pipeline.detector_execution_count<<"\nDetector FPS="<<pipeline.detector_fps
  <<"\nPose inference total ms="<<pipeline.pose_inference_total_ms<<"\nPose person count="<<pipeline.pose_person_count;
 const auto health=body_.Health();
 out<<"\nBody pipeline workers="<<health.workers<<" attempted_frame="<<health.attempt
    <<" last_success="<<health.success<<" consecutive_failures="<<health.consecutive
    <<" code="<<health.code<<" rebuild_required="<<RequiresRebuild();
 if(health.consecutive)out<<" reason="<<body_.LastError();
 const auto providers=factory_->Diagnostics();if(!providers.empty())out<<"\nBackend sessions="<<providers;
 if(!profile_->fallback_reason.empty())out<<"\nBackend selection notes="<<profile_->fallback_reason;
 return out.str();
}
void RuntimeSession::Notify() noexcept {
 {std::lock_guard<std::mutex> lock(event_mutex_);++notification_sequence_;}
 event_ready_.notify_one();
}
void RuntimeSession::PublishObservation(ObservationKind kind,const FrameEnvelope& envelope){
 ObservationEntry entry;
 entry.kind=kind;entry.body_sequence=stats_.body_sequence;entry.hand_sequence=stats_.hand_sequence;
 entry.envelope=envelope;
 const auto now=std::chrono::duration_cast<std::chrono::microseconds>(
     std::chrono::steady_clock::now().time_since_epoch()).count();
 entry.published={now,1,FrameClockDomain::kRuntimeMonotonic,FrameTimeSource::kPublished,true};
 const auto snapshot=services_.Raw();entry.body_count=snapshot.count;entry.bodies=snapshot.bodies;
 journal_->Publish(entry);
#if defined(HV_STAGE0_TRACE)
 auto key=hvstage0::Identity(envelope);key.body=entry.body_sequence;key.hand=entry.hand_sequence;
 HV0_EVENT(kind==ObservationKind::Body?"body_publish":"hand_publish",key,entry.body_count,stats_.source_timestamp_us);
 if(kind==ObservationKind::Body)for(uint32_t i=0;i<entry.body_count;++i){
    const auto& person=entry.bodies[i];
    HV0_EVENT("track",key,person.track_id,person.region_index);
 }
#endif
}
void RuntimeSession::DrainCompletions(){
 {
  std::lock_guard<std::mutex> lock(mutex_);
  if(regions_pending_){
   services_.Configure(profile_->max_people,regions_.data(),region_count_,revision_);
   last_hand_result_time_=0;body_admission_={};regions_pending_=false;
  }
 }
 if(gpu_){
  GpuRuntimeHost::Completion completion;
  for(int i=0;i<3&&gpu_->TryTakeCompletion(completion);++i){
   std::lock_guard<std::mutex> lock(mutex_);if(!AcceptGpuObservation(completion))++gpu_completion_rejections_;
  }
 }else{
  RuntimeHost::Completion completion;
  for(int i=0;i<3&&body_.TryTakeCompletion(completion);++i){
   HV0_LOCK(lock,mutex_,"lock.session_publish");AcceptBodyObservation(completion);
  }
  for(int i=0;i<3&&hand_.TryTakeCompletion(completion);++i){
   std::lock_guard<std::mutex> lock(mutex_);AcceptHandObservation(completion);
  }
 }
}
void RuntimeSession::Run(){
 FrameBuffer frame;FrameEnvelope envelope;RegionMaskPlan mask;
 uint64_t observed=0;
 for(;;){
  {
   std::unique_lock<std::mutex> lock(event_mutex_);
   event_ready_.wait(lock,[&]{return notification_sequence_!=observed||coordinator_stopped_.load();});
   observed=notification_sequence_;
  }
  try{
   DrainCompletions();
   if(coordinator_stopped_)return;
   if(closing_||gpu_||!input_.TryTake(frame,envelope))continue;
   std::array<HV_Rect,8> regions;uint32_t count;
   {
    HV0_LOCK(lock,mutex_,"lock.session_take");
    HV0_EVENT("input_taken",hvstage0::Identity(envelope));
    if(envelope.region_revision!=revision_){HV0_EVENT("input_stale",hvstage0::Identity(envelope));continue;}
    regions=regions_;count=region_count_;
   }
   std::string error;
   // Admission is measured separately from the earlier input slot overwrite.
   {HV0_SCOPE(maskTime,"mask",hvstage0::Identity(envelope));
   if(count&&!mask.Apply(frame,regions.data(),count,envelope.region_revision,error)){HV0_EVENT("mask_failed",hvstage0::Identity(envelope));std::lock_guard<std::mutex> lock(mutex_);error_=error;++runtime_errors_;continue;}
   }
   const auto source=frame.View();
   HV0_LOCK(lock,mutex_,"lock.session_admit");
   if(closing_||envelope.region_revision!=revision_||envelope.source_id!=active_envelope_.source_id||
      envelope.generation!=active_envelope_.generation||envelope.config_epoch!=active_envelope_.config_epoch){
    HV0_EVENT("input_stale",hvstage0::Identity(envelope));continue;
   }
   const auto decision=body_admission_.Decide(source.timestamp_us,profile_->body_fps);
   if(decision==FrameRateCredit::Decision::Accepted){
    HV0_EVENT("admit",hvstage0::Identity(envelope));
    // Hands may still need the original pixels. Only transfer an exclusive frame.
    const bool submitted=profile_->hands_enabled?body_.Submit(source,envelope,nullptr,0,error):
                                                body_.SubmitOwned(frame,envelope,error);
    if(!submitted){
     HV0_EVENT("submit_failed",hvstage0::Identity(envelope));error_=error;++runtime_errors_;
    }
   }else{
    HV0_EVENT(decision==FrameRateCredit::Decision::RateLimited?"rate_skip":"invalid_time",hvstage0::Identity(envelope));
   }
   if(profile_->hands_enabled&&!hand_.Busy()&&source.frame_id>stats_.source_frame_id&&
      source.timestamp_us>stats_.source_timestamp_us){
    HV_RegionOfInterestV1 rois[2]{};auto size=services_.HandRequests(rois,2,source.timestamp_us,1000000/profile_->hand_fps);
    if(size&&!hand_.Submit(source,envelope,rois,size,error)){error_=error;++runtime_errors_;}
   }
  }catch(const std::exception& e){std::lock_guard<std::mutex> lock(mutex_);error_=e.what();++runtime_errors_;}
  catch(...){std::lock_guard<std::mutex> lock(mutex_);error_="Runtime coordinator failed";++runtime_errors_;}
 }
}
}
