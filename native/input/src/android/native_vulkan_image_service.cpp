#include "native_vulkan_image_service.h"
#include "../../../../native/diagnostics/stage0_trace.h"
#include "input_internal.h"
#include "native_capture_request.h"
#include "native_output_slots.h"
#include "native_vulkan_readback.h"
#include <cstring>
#include "native_live_contract.h"
#include "native_vulkan_context.h"
#include <utility>
namespace hvinput {
struct NativeVulkanImageService::State {
  explicit State(Session &session) : source(session) {}
  Session &source;
  NativeVulkanContext gpu;
  NativeOutputSlots slots,live_slots;
  NativeCaptureRequest capture;
  HV_InputFrameInfo capture_info{};
  HV_InputLiveConfigV1 live_config{};
  uint64_t live_revision=0,analysis_published=0,analysis_claimed=0,live_published=0,live_dropped=0;
  uint32_t source_width=0,source_height=0,crop_width=0,crop_height=0;
  bool live_available=false;
  std::string live_error;
  bool capture_copying = false;
  AndroidDecodedImage pending, active;
  uint64_t generation{}, next_sequence{}, pending_sequence{};
  int rotation{};
  bool mirror{}, closing{}, working{}, done{}, draining{};
  std::thread worker;
  std::mutex mutex;
  std::condition_variable changed;
  void Fill(NativeRgbaSlot &slot,uint64_t sequence,uint32_t index,int degrees,bool mirrored,
            bool top_left=true) {
    AHardwareBuffer_Desc output{}, input{};
    if (slot.ahb) AHardwareBuffer_describe(slot.ahb, &output);
    else { output.width=gpu.AnalysisWidth(); output.height=gpu.AnalysisHeight(); }
    AHardwareBuffer_describe(active.buffer, &input);
    auto &f = slot.frame;f={};f.size=sizeof(f);f.version=1;
    f.hardware_buffer=slot.ahb;f.hardware_buffer_usage=slot.usage;
    f.source_width=input.width;f.source_height=input.height;f.slot=index;
    f.crop_left=active.crop_left;f.crop_top=active.crop_top;
    f.crop_right=active.crop_right;f.crop_bottom=active.crop_bottom;
    f.rotation_degrees=degrees;f.mirror_x=mirrored;
    f.matrix=active.matrix;f.range=active.color_range;f.transfer=active.transfer;f.primaries=active.primaries;
    auto& info=f.frame;info.size=sizeof(info);info.version=1;
    info.sequence=sequence;info.generation=active.generation;
    info.width=output.width;info.height=output.height;info.stride_bytes=output.width*4;
    info.rgba_bytes=info.stride_bytes*info.height;info.received_timestamp_us=active.received_us;
    info.decoded_timestamp_us=active.decoded_us;info.pts_valid=active.pts_valid;
    info.presentation_timestamp_us=info.pts_valid?active.pts_us:0;
    info.clock_id=ClockId();info.clock_domain=HV_INPUT_CLOCK_NATIVE_MONOTONIC;
    info.timestamp_kind=HV_INPUT_TIME_LOCAL_DECODE;info.row_origin=top_left?HV_INPUT_ROW_TOP_LEFT:0;
    info.decode_mode=2;
  }
  void Run() {
    std::unique_lock<std::mutex> lock(mutex);
    for(;;) {
      changed.wait(lock,[this]{return closing||(pending.image&&
        (slots.CanBegin()||(live_config.enabled&&live_error.empty()&&live_slots.CanBegin())));});
      if(closing)break;
      const auto config=live_config;const auto revision=live_revision;
      NativeLiveFit fit{};
      bool live=false;
      if(config.enabled&&live_error.empty()) {
        live=FitNativeLive(uint32_t(pending.crop_right-pending.crop_left),
          uint32_t(pending.crop_bottom-pending.crop_top),config.rotation_degrees,
          config.max_width,config.max_height,fit);
        if(!live) {
          live_error="Original live visible extent exceeds supported 4096 per axis; no reduced preview was published";
          live_available=false;
          live_slots.Invalidate();
        }
      }
      const bool resize=live&&(gpu.LiveWidth()!=fit.width||gpu.LiveHeight()!=fit.height);
      if(resize) {
        live_slots.Invalidate();
        // Consumer leases remain address-stable. A geometry change may skip
        // live work, but it never prevents analysis from taking this image.
        if(!live_slots.Retired())live=false;
      }
      auto reservation=ReserveNativeOutputs(slots,live_slots,live);
            HV0_EVENT(reservation.analysis<0?"analysis_no_slot":"analysis_selected",hvstage0::Image(pending.generation,pending_sequence,reservation.analysis));
            if(config.enabled)HV0_EVENT(!live?"live_unavailable":reservation.live<0?"live_no_slot":"live_selected",hvstage0::Image(pending.generation,pending_sequence,reservation.live));
      if(config.enabled&&reservation.live<0)++live_dropped;
      if(reservation.analysis<0&&reservation.live<0){
        active.TakeFrom(pending);
        FinishNativeConversion(lock,changed,working,[&]{active.Reset();});
        continue;
      }
      active.TakeFrom(pending);const auto sequence=pending_sequence;
      working=true;
      const bool capture_requested=reservation.analysis>=0&&capture.Begin();
      lock.unlock();
      bool ok=true;bool live_prepared=true;std::string allocation_error;
      int live_index=reservation.live;
      try {
        if(live_index>=0&&resize) {
          live_prepared=gpu.PrepareLive(fit.width,fit.height);
          if(!live_prepared){allocation_error=gpu.error;gpu.error.clear();live_index=-1;}
        }
        if(reservation.analysis>=0||live_index>=0) {
                    HV0_SCOPE(convert,"convert",hvstage0::Image(active.generation,sequence));
          ok=gpu.ConvertBranches(active,reservation.analysis,live_index,rotation,mirror,
            config.rotation_degrees,config.mirror_x!=0,capture_requested);
#ifdef HV_STAGE0_TRACE
          if(ok) {
            const auto key=hvstage0::Image(active.generation,sequence);
            const int mode=(reservation.analysis>=0?1:0)|(live_index>=0?2:0)|(capture_requested?4:0);
            if(!gpu.timing.Read(gpu.device,[&](const char* label,int64_t ns){HV0_EVENT(label,key,ns,mode);}))
              HV0_EVENT("gpu_time_missing",key,0,mode);
          }
#endif
        }
      }catch(...) {ok=false;gpu.error="exception during native Vulkan conversion";}
      // Only the producer owns Writing slots. Resolve AHB metadata before
      // taking the publication lock. Generation and revision are rechecked below.
      if(ok&&!gpu.unfenced) {
        if(reservation.analysis>=0)
          Fill(gpu.slots[reservation.analysis],sequence,reservation.analysis,rotation,mirror);
        if(live_index>=0)
          Fill(gpu.live_slots[live_index],sequence,live_index,
               config.rotation_degrees,config.mirror_x!=0,false);
      }
      if(!ok)source.SetGpuError("native Vulkan image service",gpu.error.c_str());
      lock.lock();
      if(gpu.unfenced) {
                if(reservation.analysis>=0)HV0_EVENT("analysis_failed",hvstage0::Image(active.generation,sequence,reservation.analysis));
                if(reservation.live>=0)HV0_EVENT("live_failed",hvstage0::Image(active.generation,sequence,reservation.live));
        // Neither ring nor the source AImage may retire without actual proof.
        closing=true;changed.notify_all();return;
      }
      if(!live_prepared){live_error=allocation_error;live_available=false;}
      const bool current=ok&&CanPublishNativeGeneration(active.generation,generation,
        closing,draining,source.stop);
      if(reservation.analysis>=0) {
        if(current) {
          if(slots.Publish(reservation.analysis,generation,sequence,true,true)) {
                    ++analysis_published;
                    HV0_EVENT("analysis_published",hvstage0::Image(generation,sequence,reservation.analysis));
                } else HV0_EVENT("analysis_rejected",hvstage0::Image(active.generation,sequence,reservation.analysis));
          if(capture_requested) {
            if(gpu.CaptureVisible()) {
              capture_info=gpu.slots[reservation.analysis].frame.frame;
              capture_info.width=gpu.CaptureWidth();capture_info.height=gpu.CaptureHeight();
              capture_info.stride_bytes=capture_info.width*4;capture_info.rgba_bytes=capture_info.stride_bytes*capture_info.height;
            }
            capture.Finish(gpu.CaptureVisible());
          }
            } else {
                HV0_EVENT(ok?"analysis_stale":"analysis_failed",hvstage0::Image(active.generation,sequence,reservation.analysis));
                slots.Discard(reservation.analysis);
            }
      }
      if(reservation.live>=0) {
        if(current&&live_prepared&&live_config.enabled&&revision==live_revision) {
          if(live_slots.Publish(reservation.live,generation,sequence,true,true)) {
            ++live_published;live_available=true;
                    HV0_EVENT("live_published",hvstage0::Image(generation,sequence,reservation.live));
          } else HV0_EVENT("live_rejected",hvstage0::Image(active.generation,sequence,reservation.live));
            } else {
                HV0_EVENT(ok&&live_prepared?"live_stale":"live_failed",hvstage0::Image(active.generation,sequence,reservation.live));
                live_slots.Discard(reservation.live);++live_dropped;
            }
      }
      if(!ok)closing=true;
      FinishNativeConversion(lock,changed,working,[&]{
        HV0_SCOPE(release,"decoded_return",hvstage0::Image(active.generation,sequence));
        active.Reset();
      });
    }
    if(pending.image) {
      HV0_EVENT("pending_discard",hvstage0::Image(pending.generation,pending_sequence));
      active.TakeFrom(pending);
      FinishNativeConversion(lock,changed,working,[&]{active.Reset();});
    }
    slots.Invalidate();live_slots.Invalidate();live_available=false;
    done=true;changed.notify_all();
  }
};
NativeVulkanImageService::NativeVulkanImageService(Session &s)
    : state_(std::make_unique<State>(s)) {}
NativeVulkanImageService::~NativeVulkanImageService() {
  Close();
  if (state_->worker.joinable())
    state_->worker.join();
}
bool NativeVulkanImageService::Open(const HV_InputNativeOptionsV1 &config,
                                    std::string &error, bool readback_only) {
  auto &s = *state_;
  if (!s.gpu.Open(config,readback_only)) {
    error = s.gpu.error;
    return false;
  }
  s.rotation = config.rotation_degrees;
  s.mirror = config.mirror_x != 0;
  s.worker = std::thread(&State::Run, &s);
  return true;
}
void NativeVulkanImageService::BeginGeneration(uint64_t generation,AndroidDecodedImage& displaced) {
  auto &s=*state_;
  std::lock_guard<std::mutex> lock(s.mutex);
  if(generation<=s.generation)return;
  s.generation=generation;
  s.slots.RevokeReads();s.slots.Invalidate();s.live_slots.Invalidate();
  s.live_available=false;s.capture.Invalidate();
  s.crop_width=s.crop_height=s.source_width=s.source_height=0;
  if(s.pending.image)HV0_EVENT("pending_discard",hvstage0::Image(s.pending.generation,s.pending_sequence));
  displaced.TakeFrom(s.pending);
  s.changed.notify_all();
}
void NativeVulkanImageService::Queue(AndroidDecodedImage &image) {
  auto &s = *state_;
  // Queue and BeginGeneration run on the decoder thread, before its reader
  // teardown. Destroy the displaced lease only after both publication locks.
  AndroidDecodedImage displaced;
  AHardwareBuffer_Desc descriptor{};AHardwareBuffer_describe(image.buffer,&descriptor);
  HV0_LOCK(lock,s.mutex,"lock.image_queue");
  if (s.closing || s.draining || s.source.stop)
    return;
  if (image.generation < s.generation) return;
  if (image.generation != s.generation) {
    if (s.generation)
      s.capture.Invalidate();
    s.slots.Invalidate();
    s.live_slots.Invalidate();s.live_available=false;
    s.generation = image.generation;
  }
  s.source_width=descriptor.width;s.source_height=descriptor.height;
  s.crop_width=uint32_t(image.crop_right-image.crop_left);
  s.crop_height=uint32_t(image.crop_bottom-image.crop_top);
    if(s.pending.image)HV0_EVENT("pending_replaced",hvstage0::Image(s.pending.generation,s.pending_sequence));
  if(s.pending.image&&s.live_config.enabled)++s.live_dropped;
  displaced.TakeFrom(s.pending);
  s.pending.TakeFrom(image);
  s.pending_sequence = ++s.next_sequence;
    HV0_EVENT("image_queued",hvstage0::Image(s.generation,s.pending_sequence),s.pending.decoded_us,s.pending.pts_us);
  s.changed.notify_all();
}
void NativeVulkanImageService::Removed(AImageReader *reader,
                                       AHardwareBuffer *buffer) {
  state_->gpu.registry.Notify(reader, buffer);
}
void NativeVulkanImageService::DrainReader() {
  auto &s = *state_;
  std::unique_lock<std::mutex> lock(s.mutex);
  s.draining = true;
  s.slots.RevokeReads();
  s.capture.Invalidate();
  s.slots.Invalidate();
  s.live_slots.Invalidate();s.live_available=false;
    if(s.pending.image)HV0_EVENT("pending_discard",hvstage0::Image(s.pending.generation,s.pending_sequence));
  AndroidDecodedImage discarded;
  discarded.TakeFrom(s.pending);
  lock.unlock();
  discarded.Reset();
  lock.lock();
  s.changed.wait(lock, [&] { return !s.working && !s.slots.HasReaders(); });
  // No worker or queued image can use the cache while draining. The
  // driver's destruction calls must not block LiveGeometry / FillProgress.
  lock.unlock();
  s.gpu.cache.RemoveAll();
  s.gpu.cache.Collect();
  lock.lock();
  s.draining = false;
}
void NativeVulkanImageService::Close() {
  auto &s = *state_;
  HV0_LOCK(lock,s.mutex,"lock.image_close");
  s.closing = true;
  s.capture.Invalidate();
  s.slots.Invalidate();
  s.live_slots.Invalidate();s.live_available=false;
  // The worker or decoder returns any pending image before reader teardown.
  s.changed.notify_all();
}
bool NativeVulkanImageService::Retired() {
  auto &s = *state_;
  HV0_LOCK(lock,s.mutex,"lock.image_retired");
  return s.done && !s.draining && !s.capture_copying && s.slots.Retired() && s.live_slots.Retired();
}
int NativeVulkanImageService::Device(HV_InputNativeDeviceV1 &d) {
  d = state_->gpu.identity;
  return HV_INPUT_OK;
}
int NativeVulkanImageService::Pool(HV_InputNativePoolV1 &pool) {
  if (state_->gpu.ReadbackOnly()) return HV_INPUT_INVALID;
  const auto &slots = state_->gpu.slots;
  AHardwareBuffer_Desc desc{};
  AHardwareBuffer_describe(slots[0].ahb, &desc);
  pool = {};
  pool.size = sizeof(pool);
  pool.version = 1;
  pool.width = desc.width;
  pool.height = desc.height;
  pool.format = desc.format;
  pool.slot_count = static_cast<uint32_t>(slots.size());
  for (size_t i = 0; i < slots.size(); ++i) {
    pool.hardware_buffers[i] = slots[i].ahb;
    pool.usage[i] = slots[i].usage;
  }
  return HV_INPUT_OK;
}
int NativeVulkanImageService::Acquire(uint64_t after,
                                      HV_InputNativeFrameV1 &frame,
                                      uint32_t timeout_ms, bool cpu_reader) {
  auto &s = *state_;
  if (cpu_reader != s.gpu.ReadbackOnly()) return HV_INPUT_INVALID;
  std::unique_lock<std::mutex> lock(s.mutex);
  if (timeout_ms)
    {
        HV0_SCOPE(sourceWait,"analysis_wait",hvstage0::Key{});
    s.changed.wait_for(lock, std::chrono::milliseconds(timeout_ms), [&] {
      return s.closing || s.source.stop || s.slots.Available(after);
    });
    }
  if (s.closing || s.source.stop)
    return HV_INPUT_NO_FRAME;
  int i = s.slots.Acquire(after);
  if (i < 0)
    return HV_INPUT_NO_FRAME;
  auto &slot = s.gpu.slots[i];
  frame = slot.frame;
  frame.producer_sync_fd = std::exchange(slot.producer_fd, -1);
  ++s.analysis_claimed;
    HV0_EVENT("analysis_claimed",hvstage0::Image(frame.frame.generation,frame.frame.sequence,frame.slot));
  return HV_INPUT_OK;
}
int NativeVulkanImageService::Copy(uint32_t i, uint64_t gen, uint64_t seq,
                                   void *dst, uint32_t cap) {
  return CopyNativeReadback(*state_, i, gen, seq, dst, cap, std::memcpy);
}
int NativeVulkanImageService::RequestCapture(uint64_t &id) {
  auto &s = *state_;
  HV0_LOCK(lock,s.mutex,"lock.image_capture");
  if (s.closing || s.source.stop || s.draining || s.capture_copying)
    return HV_INPUT_BUSY;
  id = s.capture.Request();
  return id ? HV_INPUT_OK : HV_INPUT_BUSY;
}
int NativeVulkanImageService::CopyCapture(uint64_t id, void *dst, uint32_t cap,
                                          HV_InputFrameInfo &info) {
  auto &s = *state_;
  std::unique_lock<std::mutex> lock(s.mutex);
  if (s.capture_copying)
    return HV_INPUT_BUSY;
  if (!s.capture.Matches(id))
    return HV_INPUT_INVALID;
  if (s.capture.Failed(id)) {
    s.capture.Consume(id);
    return HV_INPUT_ERROR;
  }
  if (!s.capture.Ready(id))
    return HV_INPUT_NO_FRAME;
  info = s.capture_info;
  if (!dst || cap < info.rgba_bytes)
    return HV_INPUT_BUFFER_TOO_SMALL;
  auto *pixels = s.gpu.CaptureBytes();
  s.capture_copying = true;
  lock.unlock();
  std::memcpy(dst, pixels, info.rgba_bytes);
  lock.lock();
  s.capture_copying = false;
  // Reconnect, drain or close can revoke this request during a full-size copy.
  // A completed memcpy alone does not authorize publishing these pixels.
  const bool current = s.capture.Ready(id) && CanPublishNativeGeneration(
      info.generation, s.generation, s.closing, s.draining, s.source.stop);
  s.capture.Consume(id);
  return current ? HV_INPUT_OK : HV_INPUT_INVALID;
}
int NativeVulkanImageService::Release(uint32_t i, uint64_t gen, uint64_t seq) {
  auto &s = *state_;
  HV0_LOCK(lock,s.mutex,"lock.image_release");
  if (!s.slots.Release(i, gen, seq))
    return HV_INPUT_INVALID;
  s.changed.notify_all();
  return HV_INPUT_OK;
}
int NativeVulkanImageService::ConfigureLive(const HV_InputLiveConfigV1& config,
                                            std::string& error) {
  if(config.size<sizeof(config)||config.version!=1||config.reserved||
     !ValidNativeLiveOptions(config.max_width,config.max_height,config.rotation_degrees,
                             config.mirror_x,config.enabled,config.reserved)) {
    error="Native live requires V1, paired zero original bounds or positive bounds up to 4096, and supported rotation/mirror";
    return HV_INPUT_INVALID;
  }
  auto& s=*state_;HV0_LOCK(lock,s.mutex,"lock.configure_live");
  if(s.closing||s.source.stop){error="Native source is closing";return HV_INPUT_NO_FRAME;}
  if(s.live_error.empty()&&s.live_config.size&&
     config.max_width==s.live_config.max_width&&config.max_height==s.live_config.max_height&&
     config.rotation_degrees==s.live_config.rotation_degrees&&config.mirror_x==s.live_config.mirror_x&&
     config.enabled==s.live_config.enabled){error.clear();return HV_INPUT_OK;}
   // First attach only stores configuration/revision. An active analysis job
   // already owns its disabled-live snapshot; the next source image prepares
   // live GPU resources on the producer thread. Existing live reconfiguration
   // must still wait for active conversion and consumer leases to retire.
   if(!CanConfigureNativeLiveMetadata(s.live_config.size!=0,s.working,s.closing,s.draining,s.source.stop)){
     error="Native conversion must retire before live reconfiguration";return HV_INPUT_BUSY;
   }
  s.live_slots.Invalidate();
  if(!s.live_slots.Retired()){error="Native live consumer leases must retire before reconfiguration";return HV_INPUT_BUSY;}
  s.live_config=config;++s.live_revision;s.live_available=false;s.live_error.clear();
  error.clear();s.changed.notify_all();return HV_INPUT_OK;
}
int NativeVulkanImageService::LiveGeometry(HV_InputLiveGeometryV1& geometry) {
  auto& s=*state_;HV0_LOCK(lock,s.mutex,"lock.live_geometry");
  if(!s.live_error.empty())return HV_INPUT_ERROR;
  if(s.closing||s.source.stop||s.source.state!=HV_INPUT_STREAMING||!s.live_config.enabled||!s.generation||!s.crop_width)return HV_INPUT_NO_FRAME;
  NativeLiveFit fit{};
  if(!FitNativeLive(s.crop_width,s.crop_height,s.live_config.rotation_degrees,
                   s.live_config.max_width,s.live_config.max_height,fit))return HV_INPUT_NO_FRAME;
  geometry={sizeof(geometry),1,s.generation,s.source_width,s.source_height,
    fit.width,fit.height,s.live_config.rotation_degrees,s.live_config.mirror_x};
  return HV_INPUT_OK;
}
bool NativeVulkanImageService::HasLiveAfter(uint64_t after) {
  auto &s=*state_;
  std::unique_lock<std::mutex> lock(s.mutex,std::try_to_lock);
  // 争用时不合并，实际领取仍复核槽位。
  return !lock || s.live_slots.Available(after);
}
int NativeVulkanImageService::AcquireLive(uint64_t after,HV_InputNativeFrameV1& frame) {
  auto& s=*state_;HV0_LOCK(lock,s.mutex,"lock.acquire_live");
  if(s.closing||s.source.stop||s.source.state!=HV_INPUT_STREAMING||!s.live_config.enabled)return HV_INPUT_NO_FRAME;
  int index=s.live_slots.Acquire(after);if(index<0)return HV_INPUT_NO_FRAME;
  frame=s.gpu.live_slots[index].frame;
  // Both branches were published only after WaitForFences completed. The live
  // consumer's separate Unity copy fence still owns this lease until release.
  frame.producer_sync_fd=-1;
  return HV_INPUT_OK;
}
int NativeVulkanImageService::ReleaseLive(uint32_t index,uint64_t generation,uint64_t sequence) {
  auto& s=*state_;HV0_LOCK(lock,s.mutex,"lock.release_live");
  if(!s.live_slots.Release(index,generation,sequence))return HV_INPUT_INVALID;
  s.changed.notify_all();return HV_INPUT_OK;
}
void NativeVulkanImageService::FillProgress(HV_InputSourceProgressV1& progress) {
  auto& s=*state_;HV0_LOCK(lock,s.mutex,"lock.fill_progress");
  // Session owns real decoder/acquisition counters and the Input clock/state.
  progress.generation=s.generation;progress.live_published_frames=s.live_published;
  progress.analysis_published_frames=s.analysis_published;progress.analysis_claimed_frames=s.analysis_claimed;
  progress.live_dropped_frames=s.live_dropped;progress.source_width=s.source_width;progress.source_height=s.source_height;
  progress.live_enabled=s.live_config.enabled;
  progress.live_available=s.live_config.enabled&&s.live_available&&!s.closing&&!s.source.stop&&s.live_error.empty();
  NativeLiveFit fit{};
  if(FitNativeLive(s.crop_width,s.crop_height,s.live_config.rotation_degrees,
                   s.live_config.max_width,s.live_config.max_height,fit)) {
    progress.live_width=fit.width;progress.live_height=fit.height;
  }
}
void NativeVulkanImageService::DisableLive() {
  auto& s=*state_;HV0_LOCK(lock,s.mutex,"lock.disable_live");
  s.live_config.enabled=0;++s.live_revision;s.live_available=false;
  s.live_slots.Invalidate();s.changed.notify_all();
}
std::string NativeVulkanImageService::LiveError() {
  auto& s=*state_;HV0_LOCK(lock,s.mutex,"lock.live_error");return s.live_error;
}
} // namespace hvinput
