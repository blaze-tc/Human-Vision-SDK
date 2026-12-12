#include "input_internal.h"
#include "../../../../native/diagnostics/stage0_trace.h"
#include "android_input_gpu.h"
#include "input_vulkan_private.h"
#include "native_vulkan_image_service.h"
#include "native_decode_metadata.h"
#include "input_h264_color.h"
#include "input_dimensions.h"
#include "input_frame_ring.h"
#include "input_diagnostic_sampling.h"
#include "input_decode_timing.h"
#include "input_output_pump.h"
#include "input_android_decoder_policy.h"
#include <android/log.h>
#include <media/NdkImageReader.h>
#include <media/NdkMediaCodec.h>
#include <media/NdkMediaFormat.h>
#include <memory>
#include <cstring>
#include <unistd.h>
#include <new>
#include <utility>
#include <dlfcn.h>
#include <limits>
#include <sys/system_properties.h>

// Capability evidence only. PRIVATE decoder images cannot be reinterpreted as
// NV12 or imported through an arbitrary native_handle fd. Android's public NDK
// librga currently lacks the documented platform AHardwareBuffer entry point;
// an accessible BSP library and an actual pixel/fence gate are required first.
static void LogRgaCapabilities(const AHardwareBuffer_Desc& desc) {
    void* library=dlopen("librga.so",RTLD_NOW|RTLD_LOCAL);
    if(!library){const char* reason=dlerror();
        __android_log_print(ANDROID_LOG_INFO,"HVInputGate",
            "rga_capability library_accessible=0 enabled=0 ahb_format=%u stride=%u usage=%llu reason=%.220s",
            desc.format,desc.stride,(unsigned long long)desc.usage,reason?reason:"library unavailable");return;}
    // Itanium C++ name of the published Android platform API. Merely finding
    // symbols does not authorize calling them on an unknown gralloc allocation.
    const bool ahb_import=dlsym(library,"_Z28importbuffer_AHardwareBufferP15AHardwareBuffer")!=nullptr;
    const bool release=dlsym(library,"releasebuffer_handle")!=nullptr;
    const bool process=dlsym(library,"improcess")!=nullptr;
    __android_log_print(ANDROID_LOG_INFO,"HVInputGate",
        "rga_capability library_accessible=1 ahb_import_symbol=%d release_symbol=%d process_symbol=%d enabled=0 ahb_format=%u stride=%u usage=%llu reason=%s",
        ahb_import,release,process,desc.format,desc.stride,(unsigned long long)desc.usage,
        ahb_import&&release&&process?"actual PRIVATE import, modifier, fences and pixel/pose validation still required":"documented Android platform AHB import path unavailable");
    dlclose(library);
}
namespace hvinput {
static std::atomic<int> live_images{0}, live_ahb_references{0}, live_owned_fds{0};
// No pixel mapping or sampling occurs during Task5. Returning the original
// acquire fence as release fence preserves producer completion even on failure.
AndroidDecodedImage::~AndroidDecodedImage() {
  const int fd=acquire_fd;const int returned_release_fd=release_fd;
  if(gpu_submitted&&acquire_fd>=0)close(acquire_fd);
  if(image) { AImage_deleteAsync(image,gpu_submitted?release_fd:acquire_fd); acquire_fd=-1;release_fd=-1; }
  else if(acquire_fd>=0) close(acquire_fd);
  if(buffer) AHardwareBuffer_release(buffer);
  if(image_counted) {--live_images;if(fd>=0)--live_owned_fds;}
  if(buffer) --live_ahb_references;
  if(release_fd_counted)--live_owned_fds;
  if(log_frame_details&&release_fd_counted)__android_log_print(ANDROID_LOG_INFO,"HVInputGate","release_fd_transferred_to_AImage=%d active_owned_fds=%d",returned_release_fd,live_owned_fds.load());
  if(log_frame_details&&image) __android_log_print(ANDROID_LOG_INFO,"HVInputGate","decoded_lease_returned=true acquire_fd=%d release_fence=%s gpu_fence_complete=%d no_gpu_work=%d ahb_reference_released=%d active_images=%d active_ahb_references=%d active_owned_fds=%d",fd,gpu_submitted?"actual_gpu_release":"original_acquire",gpu_submitted,!gpu_submitted,buffer!=nullptr,live_images.load(),live_ahb_references.load(),live_owned_fds.load());
}
void AndroidDecodedImage::CountReleaseFd() noexcept {if(release_fd>=0&&!release_fd_counted){release_fd_counted=true;++live_owned_fds;if(log_frame_details)__android_log_print(ANDROID_LOG_INFO,"HVInputGate","release_fd_held=%d active_owned_fds=%d",release_fd,live_owned_fds.load());}}
void AndroidDecodedImage::Reset() noexcept {this->~AndroidDecodedImage();new(this)AndroidDecodedImage();}
void AndroidDecodedImage::TakeFrom(AndroidDecodedImage& s) noexcept {
 image=std::exchange(s.image,nullptr);reader=std::exchange(s.reader,nullptr);buffer=std::exchange(s.buffer,nullptr);acquire_fd=std::exchange(s.acquire_fd,-1);image_counted=std::exchange(s.image_counted,false);
 release_fd=std::exchange(s.release_fd,-1);release_fd_counted=std::exchange(s.release_fd_counted,false);gpu_submitted=std::exchange(s.gpu_submitted,false);generation=s.generation;pts_valid=s.pts_valid;pts_us=s.pts_us;received_us=s.received_us;decoded_us=s.decoded_us;
 log_frame_details=std::exchange(s.log_frame_details,false);
 matrix=s.matrix;color_range=s.color_range;transfer=s.transfer;primaries=s.primaries;width=s.width;height=s.height;crop_left=s.crop_left;crop_top=s.crop_top;crop_right=s.crop_right;crop_bottom=s.crop_bottom;
}
static std::mutex gate_mutex;
static std::unique_ptr<HV_InputSessionOpaque> gate;
static std::string codec_name;
static void SafeLog(void*,int,const char*,va_list) {}
void InstallSafeLog() {
  static std::once_flag once;
  std::call_once(once,[]{av_log_set_callback(SafeLog); avformat_network_init();});
}
struct Resources {
  NativeVulkanImageService* output=nullptr;
  AVFormatContext* format=avformat_alloc_context();
  AVPacket* packet=av_packet_alloc();
  AImageReader* reader=nullptr;
  AMediaCodec* codec=nullptr;
  AMediaFormat* configuration=nullptr;
  bool started=false;
  ~Resources() {
    if(output)output->DrainReader(); else DrainColorImagesBeforeReaderClose();
    if(codec) { if(started) AMediaCodec_stop(codec); AMediaCodec_delete(codec); }
    if(configuration) AMediaFormat_delete(configuration);
    if(reader) AImageReader_delete(reader);
    av_packet_free(&packet); avformat_close_input(&format);
    __android_log_print(ANDROID_LOG_INFO,"HVInputGate","decoder_resources_closed=true active_images=%d active_ahb_references=%d active_owned_fds=%d",live_images.load(),live_ahb_references.load(),live_owned_fds.load());
  }
};
void Session::Decode() {
  const bool native=bool(native_output);
  const bool production=native || InputGpuProduction(this);
  if(production && !native)PrepareInputGpuGeneration(this);
  std::string name;
  if(native)name=hardware_codec;
  else {std::lock_guard<std::mutex> lock(gate_mutex);name=codec_name;}
  char model[PROP_VALUE_MAX]{}, api[PROP_VALUE_MAX]{};
  if(production && name=="OMX.hisi.video.decoder.avc") {
    __system_property_get("ro.product.model",model);
    __system_property_get("ro.build.version.sdk",api);
  }
  const int reader_depth=AndroidPrivateReaderDepth(model,api,name,production);
  const bool limited_reader=reader_depth<kAndroidPrivateReaderDepth;
  constexpr const char* output_mode="AImageReader_PRIVATE_GPU_SAMPLED_IMAGE";
  Resources r; r.output=native_output.get();
  auto fail=[&,this](const char* stage,int code){SetError(stage,code); state=HV_INPUT_FAILED;
    __android_log_print(ANDROID_LOG_ERROR,"HVInputGate","capability_result=FAIL stage=%s code=%d decoder=%s output_mode=%s reader_max_images=%d",stage,code,name.c_str(),output_mode,reader_depth); stop=true;};
  if(!tcp) {fail("Android capability gate requires RTSP TCP",AVERROR(EINVAL));return;}
  if(!r.format || !r.packet) {fail("allocate compressed demux",AVERROR(ENOMEM));return;}
  r.format->interrupt_callback={Interrupt,this};
  AVDictionary* options=nullptr; av_dict_set(&options,"rtsp_transport","tcp",0);
  deadline=NowUs()+int64_t(timeout_ms)*1000;
  int status=avformat_open_input(&r.format,url.c_str(),nullptr,&options); av_dict_free(&options);
  if(status<0) {SetError("open compressed RTSP",status);SetDecoderState(HV_INPUT_RECONNECTING);if(!production)stop=true;return;}
  // RTSP SDP already declares streams/extradata; never call find_stream_info,
  // avcodec_open or receive_frame, which may decode CPU frames while probing.
  int stream=-1;
  for(unsigned i=0;i<r.format->nb_streams;++i) if(r.format->streams[i]->codecpar->codec_type==AVMEDIA_TYPE_VIDEO) {stream=i;break;}
  if(stream<0 || r.format->streams[stream]->codecpar->codec_id!=AV_CODEC_ID_H264) {fail("RTSP stream must be H264",AVERROR_INVALIDDATA);return;}
  auto* params=r.format->streams[stream]->codecpar;
  int initial_width=params->width,initial_height=params->height;
  if(!max_width && params->extradata_size>0) {
    int visible_w=0,visible_h=0;
    if(ParseH264Geometry(params->extradata,size_t(params->extradata_size),visible_w,visible_h)) {
      initial_width=visible_w;initial_height=visible_h;
    }
  }
  uint32_t decoder_width=0,decoder_height=0;
  if(!ResolveInputDecoderHint(max_width,max_height,
      initial_width>0?uint32_t(initial_width):0,initial_height>0?uint32_t(initial_height):0,
      decoder_width,decoder_height)) {
    fail("original-size decoder requires valid H264 source geometry up to 4096 per axis",AVERROR_INVALIDDATA);return;
  }
  H264Color declared{};bool valid_sps=ParseH264Color(params->extradata,params->extradata_size>0?size_t(params->extradata_size):0,declared);
  if((production||ColorProbeEnabled())&&params->extradata_size>0&&!valid_sps){fail("H264 SPS color contract malformed or unsupported",AVERROR_INVALIDDATA);return;}
  __android_log_print(ANDROID_LOG_INFO,"HVInputGate","source_h264_vui valid_sps=%d present=%d matrix=%u range=%u matrix_code=%u primaries=%u transfer=%u demux_av_colorspace=%d demux_av_range=%d metadata_domain=H264_SPS_VUI",valid_sps,declared.present,declared.matrix,declared.range,declared.matrix_code,declared.primaries,declared.transfer,params->color_space,params->color_range);
  ANativeWindow* window=nullptr;
  status=AImageReader_newWithUsage(decoder_width,decoder_height,AIMAGE_FORMAT_PRIVATE,AHARDWAREBUFFER_USAGE_GPU_SAMPLED_IMAGE,reader_depth,&r.reader);
  if(status==AMEDIA_OK)status=AImageReader_getWindow(r.reader,&window);
  if(status!=AMEDIA_OK) {fail("PRIVATE GPU sampled ImageReader",status);return;}
  if(production||ColorProbeEnabled()) {
    // No borrowed stack callback context. Reader deletion quiesces its listener;
    // callback-supplied reader/AHB values identify the registered source domain.
    AImageReader_BufferRemovedListener listener{r.output,[](void* ctx,AImageReader* reader,AHardwareBuffer* b){
      if(ctx)static_cast<NativeVulkanImageService*>(ctx)->Removed(reader,b);
      else NotifyRemovedBuffer(reader,b);
    }};
    status=AImageReader_setBufferRemovedListener(r.reader,&listener);
    if(status!=AMEDIA_OK){fail("register AHB buffer removal listener",status);return;}
    __android_log_print(ANDROID_LOG_INFO,"HVInputGate","buffer_removed_listener_registered=true reader=%p status=%d",r.reader,status);
  }
  if(name.empty()) {fail("hardware codec capability selection missing",AVERROR(EINVAL));return;}
  r.codec=AMediaCodec_createCodecByName(name.c_str());
  r.configuration=AMediaFormat_new();
  if(!r.codec || !r.configuration) {fail("create selected hardware AVC codec",AVERROR_DECODER_NOT_FOUND);return;}
  AMediaFormat_setString(r.configuration,AMEDIAFORMAT_KEY_MIME,"video/avc");
  AMediaFormat_setInt32(r.configuration,AMEDIAFORMAT_KEY_WIDTH,decoder_width);
  AMediaFormat_setInt32(r.configuration,AMEDIAFORMAT_KEY_HEIGHT,decoder_height);
  if(params->extradata_size>0) AMediaFormat_setBuffer(r.configuration,"csd-0",params->extradata,params->extradata_size);
  status=AMediaCodec_configure(r.codec,r.configuration,window,nullptr,0);
  if(status!=AMEDIA_OK) {fail("configure hardware PRIVATE Surface",status);return;}
  status=AMediaCodec_start(r.codec);
  if(status!=AMEDIA_OK) {fail("start hardware decoder",status);return;} r.started=true;
  __android_log_print(ANDROID_LOG_INFO,"HVInputGate","hardware_codec=%s requested_width=%u requested_height=%u csd_bytes=%d generation=%llu output_mode=%s reader_max_images=%d hlk_android10_compat=%d",name.c_str(),max_width,max_height,params->extradata_size,(unsigned long long)info.generation,output_mode,reader_depth,limited_reader);
  // Input and output have independent workers. An av_read_frame TCP wait must
  // not delay releasing codec outputs or acquiring an already-ready AImage.
  // Only the input worker touches AVFormat/AVPacket; only the output worker
  // touches format/crop state and AImageReader. Codec stop/delete occurs after
  // the scoped output pump has joined on every return (including reconnect).
  std::atomic<int> decoded{0};
  std::atomic<int64_t> last_received_us{0};
  std::atomic<uint64_t> packets_received{0}, inputs_queued{0};
  uint64_t outputs_released=0, acquire_empty=0, acquire_pressure=0;
  bool first_video_output=true, logged_dequeue_error=false;
  uint64_t generation=info.generation;
  int64_t last_report_us=NowUs();
  uint64_t last_packets=0,last_queued=0,last_outputs=0,last_images=0;
  uint32_t matrix=declared.matrix,range=declared.range,transfer=0,primaries=0;
  AImageCropRect codec_crop{};bool codec_crop_known=false;
  int32_t visible_width=0,visible_height=0;
  unsigned old_surface_images_remaining=0;
  NativePacketLedger native_packets;
  NativeSurfaceLedger native_surfaces(generation);
  InputDecodeTiming decode_timing;
  InputSurfaceReleasePacer release_pacer;
  if (production) __android_log_print(ANDROID_LOG_INFO, "HVInputGate",
      "input_surface_release order=decoder spacing_us=%lld",
      static_cast<long long>(InputSurfaceReleasePacer::kSpacingUs));
  auto drain=[&] {
    AMediaCodecBufferInfo output{};
    for(int count=0;count<16 && !stop;++count) {
      // Release in decoder dequeue order. Pacing leaves the reader poll below
      // active between releases so Surface bursts cannot hide acquired images.
      if (production && !release_pacer.Ready(NowUs())) break;
      // A bounded wait avoids a hot spin; subsequent outputs drain immediately.
      auto index=AMediaCodec_dequeueOutputBuffer(r.codec,&output,count==0?2000:0);
      if(index==AMEDIACODEC_INFO_OUTPUT_FORMAT_CHANGED) {
        auto* actual=AMediaCodec_getOutputFormat(r.codec);
        codec_crop_known=false;codec_crop={}; // Never retain a stale declaration after a format change.
        // getRect is optional API28; API26 never imports that symbol strongly.
        using GetRect=bool(*)(AMediaFormat*,const char*,int32_t*,int32_t*,int32_t*,int32_t*);
        static auto get_rect=reinterpret_cast<GetRect>(dlsym(RTLD_DEFAULT,"AMediaFormat_getRect"));
        int32_t left=0,top=0,right=0,bottom=0;
        bool got=get_rect&&get_rect(actual,"crop",&left,&top,&right,&bottom);
        if(!got)got=AMediaFormat_getInt32(actual,"crop-left",&left)&&AMediaFormat_getInt32(actual,"crop-top",&top)&&AMediaFormat_getInt32(actual,"crop-right",&right)&&AMediaFormat_getInt32(actual,"crop-bottom",&bottom);
        if(got&&left>=0&&top>=0&&right>=left&&bottom>=top&&right<std::numeric_limits<int32_t>::max()&&bottom<std::numeric_limits<int32_t>::max()){codec_crop={left,top,right+1,bottom+1};codec_crop_known=true;}
        // The output format event can precede delivery of already released
        // buffers. Drop only the previous geometry, and only up to the reader's
        // bounded capacity; do not reinterpret it using the new coded crop.
        old_surface_images_remaining=production&&!native&&codec_crop_known&&visible_width&&
            (codec_crop.right-codec_crop.left!=visible_width||codec_crop.bottom-codec_crop.top!=visible_height)?4:0;
        __android_log_print(ANDROID_LOG_INFO,"HVInputGate","actual_codec_crop known=%d left=%d top=%d right_exclusive=%d bottom_exclusive=%d optional_api28_getRect=%d",codec_crop_known,codec_crop.left,codec_crop.top,codec_crop.right,codec_crop.bottom,get_rect!=nullptr);
        if(native){matrix=declared.matrix;range=declared.range;transfer=primaries=0;}
        int32_t value=0;
        if(AMediaFormat_getInt32(actual,"color-standard",&value)){auto known=value==1?2u:(value==2||value==4?1u:0u);primaries=uint32_t(value);if(known&&declared.matrix&&known!=declared.matrix){AMediaFormat_delete(actual);fail("decoder matrix conflicts with H264 VUI",AVERROR_INVALIDDATA);return;}matrix=known?known:declared.matrix;}
        if(AMediaFormat_getInt32(actual,"color-range",&value)){auto known=value==1?1u:(value==2?2u:0u);if(known&&declared.range&&known!=declared.range){AMediaFormat_delete(actual);fail("decoder range conflicts with H264 VUI",AVERROR_INVALIDDATA);return;}range=known?known:declared.range;}
        if(AMediaFormat_getInt32(actual,"color-transfer",&value))transfer=uint32_t(value); // Android codes retained; no sRGB assumption
        __android_log_print(ANDROID_LOG_INFO,"HVInputGate","actual_codec_format=%s",AMediaFormat_toString(actual));
        __android_log_print(ANDROID_LOG_INFO,"HVInputGate","resolved_color matrix=%u range=%u vui_matrix=%u vui_range=%u android_raw_standard=%u android_raw_transfer=%u vui_primaries=%u vui_transfer=%u unknown_output_color_space=0",matrix,range,declared.matrix,declared.range,primaries,transfer,declared.primaries,declared.transfer);
        if(native){
          const DecodedFormat format{codec_crop.left,codec_crop.top,codec_crop.right,codec_crop.bottom,
            matrix,range,transfer,primaries,codec_crop_known};
          generation=native_surfaces.SetFormat(format);
          AndroidDecodedImage displaced;
          std::lock_guard<std::mutex> lock(mutex);
          info.generation=generation;
          if(native_output)native_output->BeginGeneration(generation,displaced);
        }
        AMediaFormat_delete(actual); continue;
      }
      if(index<0) {
        if(!stop && !logged_dequeue_error && index!=AMEDIACODEC_INFO_TRY_AGAIN_LATER && index!=AMEDIACODEC_INFO_OUTPUT_BUFFERS_CHANGED) {
          __android_log_print(ANDROID_LOG_ERROR,"HVInputGate","decoder_output_error stage=%s code=%lld decoder=%s output_mode=%s reader_max_images=%d generation=%llu",first_video_output?"before_first_decoded_frame":"after_first_decoded_frame",(long long)index,name.c_str(),output_mode,reader_depth,(unsigned long long)generation);
          logged_dequeue_error=true;
        }
        break; // Preserve existing reader drain and reconnect behavior.
      }
      const int64_t dequeued_us=NowUs();
      const bool control_output=(output.flags&AMEDIACODEC_BUFFER_FLAG_CODEC_CONFIG) ||
          ((output.flags&AMEDIACODEC_BUFFER_FLAG_END_OF_STREAM) && !output.size);
      const PacketStamp packet=native && !control_output?native_packets.Take(output.presentationTimeUs):PacketStamp{};
            HV0_EVENT(control_output?"codec_control":"codec_video",hvstage0::Image(generation,0),dequeued_us,output.presentationTimeUs);
      if (control_output) {
        decode_timing.RecordSkippedOutput();
      } else {
        decode_timing.RecordOutput(output.presentationTimeUs, dequeued_us);
        if(first_video_output) {
          __android_log_print(ANDROID_LOG_INFO,"HVInputGate","decoder_first_output decoder=%s output_mode=%s reader_max_images=%d generation=%llu pts_us=%lld bytes=%d",name.c_str(),output_mode,reader_depth,(unsigned long long)generation,(long long)(native?packet.pts_us:output.presentationTimeUs),output.size);
          first_video_output=false;
        }
      }
      media_status_t release;
      if(native && !control_output){
        // This clock is Android CLOCK_MONOTONIC. The stamp is a Surface
        // correlation key only, independent of the original media PTS.
        auto now_ns=std::chrono::duration_cast<std::chrono::nanoseconds>(
            std::chrono::steady_clock::now().time_since_epoch()).count();
        const auto stamp=native_surfaces.Release(now_ns,packet);
        release=AMediaCodec_releaseOutputBufferAtTime(r.codec,index,stamp);
      } else {
        release=AMediaCodec_releaseOutputBuffer(r.codec,index,!native);
      }
      if(release!=AMEDIA_OK) {fail("render hardware output Surface",release);return;}
      ++outputs_released;++decoded_frames;
      if (production) release_pacer.RecordRelease(NowUs());
    }
    AndroidDecodedImage image;
    int acquired=AImageReader_acquireLatestImageAsync(r.reader,&image.image,&image.acquire_fd);
    if(acquired==AMEDIA_IMGREADER_NO_BUFFER_AVAILABLE) {++acquire_empty;return;}
    // A full compatibility reader is temporary while the Vulkan fence owns
    // the decoded image. Let the normal retirement path return its lease.
    if(limited_reader && acquired==AMEDIA_IMGREADER_MAX_IMAGES_ACQUIRED) {++acquire_pressure;return;}
    if(acquired!=AMEDIA_OK) {fail("acquireLatestImageAsync",acquired);return;}
    ++acquired_frames;
    image.reader=r.reader;image.image_counted=true; ++live_images;if(image.acquire_fd>=0)++live_owned_fds;
    AHardwareBuffer* borrowed=nullptr;
    if(AImage_getHardwareBuffer(image.image,&borrowed)!=AMEDIA_OK || !borrowed) {fail("decoded AHB missing",AVERROR_INVALIDDATA);return;}
    AHardwareBuffer_acquire(borrowed); image.buffer=borrowed;++live_ahb_references;
    int64_t ns=0;
    const auto timestamp_status=AImage_getTimestamp(image.image,&ns);
    SurfaceRecord matched{};
    if(native){
      if(timestamp_status!=AMEDIA_OK){
        fail("native decoder Surface timestamp unavailable",AVERROR_INVALIDDATA);return;
      }
      const auto match=native_surfaces.Take(ns,matched);
      if(match==SurfaceMatch::Obsolete)return;
      if(match!=SurfaceMatch::Ready){
        fail("native decoder Surface timestamp has no matching output release",AVERROR_INVALIDDATA);return;
      }
      image.pts_valid=matched.packet.pts_valid;
      image.pts_us=matched.packet.pts_us;
      image.received_us=matched.packet.received_us;
    } else {
      image.pts_us=ns/1000;
      image.received_us=last_received_us.load(); // legacy demux activity
    }
    image.decoded_us=NowUs();
        HV0_EVENT("image_acquired",hvstage0::Image(native?matched.generation:generation,0),image.decoded_us,image.pts_us);
    // The color converter is enabled in production too; it is not a diagnostic
    // mode flag. Only the private non-production gate retains every frame.
    image.log_frame_details=ShouldLogInputFrame(uint64_t(decoded)+1,!production);
    image.matrix=native?matched.format.matrix:matrix;
    image.color_range=native?matched.format.range:range;
    image.transfer=native?matched.format.transfer:transfer;
    image.primaries=native?matched.format.primaries:primaries;
    AImage_getWidth(image.image,&image.width);AImage_getHeight(image.image,&image.height);AImageCropRect crop{};
    if(AImage_getCropRect(image.image,&crop)!=AMEDIA_OK){fail("query actual decoder crop",AVERROR_INVALIDDATA);return;}
    AHardwareBuffer_Desc allocation{};AHardwareBuffer_describe(image.buffer,&allocation);
    if(decoded==0)LogRgaCapabilities(allocation);
    const bool gpu_output=production||ColorProbeEnabled();
    const auto frame_crop=native?AImageCropRect{matched.format.left,matched.format.top,matched.format.right,matched.format.bottom}:codec_crop;
    const bool frame_crop_known=native?matched.format.crop_known:codec_crop_known;
    if(gpu_output&&(!frame_crop_known||frame_crop.right>int64_t(allocation.width)||frame_crop.bottom>int64_t(allocation.height)||frame_crop.right-frame_crop.left!=image.width||frame_crop.bottom-frame_crop.top!=image.height)){
      if(old_surface_images_remaining&&image.width==visible_width&&image.height==visible_height){
        --old_surface_images_remaining;
        return;
      }
      fail("actual decoder crop unavailable or incompatible with AHB/display geometry",AVERROR_INVALIDDATA);return;
    }
    const auto actual_crop=gpu_output?frame_crop:crop;
    image.crop_left=actual_crop.left;image.crop_top=actual_crop.top;image.crop_right=actual_crop.right;image.crop_bottom=actual_crop.bottom;
    if(production && !native){
      const int32_t width=actual_crop.right-actual_crop.left,height=actual_crop.bottom-actual_crop.top;
      if(visible_width&&(width!=visible_width||height!=visible_height)){
        {
          std::lock_guard<std::mutex> lock(mutex);
          generation=++info.generation;
        }
        __android_log_print(ANDROID_LOG_INFO,"HVInputGate","input_decoded_geometry_changed previous=%dx%d decoded=%dx%d generation=%llu",visible_width,visible_height,width,height,(unsigned long long)generation);
      }
      visible_width=width;visible_height=height;old_surface_images_remaining=0;
    }
    image.generation=native?matched.generation:generation;
    if(image.log_frame_details&&(production||ColorProbeEnabled()))__android_log_print(ANDROID_LOG_INFO,"HVInputGate","resolved_ahb_crop left=%d top=%d right_exclusive=%d bottom_exclusive=%d ahb_width=%u ahb_height=%u aimage_rect=%d,%d,%d,%d crop_source=MediaCodec_coded_rect",actual_crop.left,actual_crop.top,actual_crop.right,actual_crop.bottom,allocation.width,allocation.height,crop.left,crop.top,crop.right,crop.bottom);
    if(image.log_frame_details&&(production||ColorProbeEnabled()))__android_log_print(ANDROID_LOG_INFO,"HVInputGate","decoded_crop generation=%llu image_width=%d image_height=%d left=%d top=%d right=%d bottom=%d display_width=%d display_height=%d matrix=%u range=%u transfer=%u primaries=%u crop_metadata_domain=AImage_full_window matrix_range_domain=resolved_Android_or_H264_VUI raw_transfer_primaries_domain=AndroidMediaFormat",(unsigned long long)image.generation,image.width,image.height,crop.left,crop.top,crop.right,crop.bottom,crop.right-crop.left,crop.bottom-crop.top,matrix,range,transfer,primaries);
    if(decoded==0) __android_log_print(ANDROID_LOG_INFO,"HVInputGate","decoder_first_image decoder=%s output_mode=%s reader_max_images=%d generation=%llu pts_us=%lld visible=%dx%d ahb=%ux%u",name.c_str(),output_mode,reader_depth,(unsigned long long)generation,(long long)image.pts_us,actual_crop.right-actual_crop.left,actual_crop.bottom-actual_crop.top,allocation.width,allocation.height);
    if(!native && (!production||decoded==0))RecordDecodedCapability(image,name.c_str()); ++decoded;
    if(production)SetDecoderState(HV_INPUT_STREAMING);
    if(native)native_output->Queue(image);
    else if(production||ColorProbeEnabled())QueueColorImage(image);
  };
  InputOutputPump output_pump([&] {
    if(stop)return;
    drain();
    const int64_t now=NowUs();
    if(now-last_report_us>=1000000) {
      const auto packets=packets_received.load(),queued=inputs_queued.load();
      const auto images=uint64_t(decoded.load());
      const double seconds=double(now-last_report_us)/1000000.0;
      const auto decode=decode_timing.TakeWindow();
      __android_log_print(ANDROID_LOG_INFO,"HVInputGate",
          "input_decode_cadence generation=%llu interval_ms=%.3f video_packets=%llu codec_inputs=%llu codec_outputs=%llu acquired_images=%llu packet_rate=%.3f queued_rate=%.3f codec_output_fps=%.3f acquired_image_fps=%.3f acquire_empty=%llu independent_output_pump=1 packet_rate_is_not_camera_fps=1"
          " codec_decode_scope=queue_begin_to_output_dequeue_pts codec_decode_samples=%llu codec_decode_mean_ms=%.3f codec_decode_max_ms=%.3f"
          " codec_decode_unmatched_outputs=%llu codec_decode_invalid_inputs=%llu codec_decode_invalid_outputs=%llu codec_decode_ambiguous_outputs=%llu"
          " codec_decode_evicted_inputs=%llu codec_decode_pending_inputs=%llu codec_decode_skipped_outputs=%llu acquired_max_images=%llu",
          (unsigned long long)generation,seconds*1000,(unsigned long long)packets,
          (unsigned long long)queued,(unsigned long long)outputs_released,(unsigned long long)images,
          (packets-last_packets)/seconds,(queued-last_queued)/seconds,
          (outputs_released-last_outputs)/seconds,(images-last_images)/seconds,
          (unsigned long long)acquire_empty, (unsigned long long)decode.samples,
          decode.samples?double(decode.total_us)/decode.samples/1000.0:0.0, double(decode.max_us)/1000.0,
          (unsigned long long)decode.unmatched_outputs, (unsigned long long)decode.invalid_inputs,
          (unsigned long long)decode.invalid_outputs, (unsigned long long)decode.ambiguous_outputs,
          (unsigned long long)decode.evicted_inputs, (unsigned long long)decode.pending_inputs,
          (unsigned long long)decode.skipped_outputs, (unsigned long long)acquire_pressure);
      last_report_us=now;last_packets=packets;last_queued=queued;
      last_outputs=outputs_released;last_images=images;
    }
  },[&]{fail("independent hardware output worker",AVERROR_UNKNOWN);});
  InputEncodedBacklog backlog;backlog.Reset(NowUs()+int64_t(timeout_ms)*1000);uint32_t startup_dropped=0;
  // One compressed packet is retained. Pressure cannot accumulate an unbounded application queue.
  // On decoder pressure, recreate RTSP/decoder resources, then require a new keyframe.
  const auto reconnect=[&](const char* stage,int code){SetError(stage,code);if(SetDecoderState(HV_INPUT_RECONNECTING))__android_log_print(ANDROID_LOG_INFO,"HVInputGate","encoded_backlog_controlled_reconnect=1 wait_for_keyframe=1 stage=%s",stage);};
  while(!stop && (production||ColorProbeEnabled()||decoded<3)) {
    deadline=NowUs()+int64_t(timeout_ms)*1000;
    status=av_read_frame(r.format,r.packet);
    const auto received_us=RecordDemuxRead(status,status>=0?r.packet->stream_index:-1,stream,NowUs(),
        native?nullptr:&last_received_us);
    if(status<0) {if(production)reconnect("read compressed H264",status);else fail("read compressed H264",status);return;}
    if(received_us<0) {av_packet_unref(r.packet);continue;}
    ++packets_received;
    // A newly joined RTSP stream may begin inside a GOP. Concealed decoder output
    // is not a valid source image: start the hardware decoder input at a keyframe.
    bool was_waiting=backlog.Waiting();
    if(!backlog.Admit((r.packet->flags&AV_PKT_FLAG_KEY)!=0)){++startup_dropped;av_packet_unref(r.packet);if(backlog.Expired(NowUs())){fail("RTSP startup keyframe not received within configured timeout",AVERROR(ETIMEDOUT));return;}continue;}
    if(was_waiting)__android_log_print(ANDROID_LOG_INFO,"HVInputGate","decoder_first_keyframe=true compressed_startup_packets_dropped=%u packet_flags=%d packet_pts=%lld",startup_dropped,r.packet->flags,(long long)r.packet->pts);
    ssize_t index=-1;
    while(!stop && NowUs()<deadline && (index=AMediaCodec_dequeueInputBuffer(r.codec,1000))<0) {}
    if(stop) return;
    if(index<0) {if(production)reconnect("bounded compressed queue pressure",AVERROR(ETIMEDOUT));else fail("bounded compressed queue pressure",AVERROR(ETIMEDOUT));return;}
    size_t capacity=0; auto* data=AMediaCodec_getInputBuffer(r.codec,index,&capacity);
    if(!data || r.packet->size<0 || size_t(r.packet->size)>capacity) {fail("compressed access unit exceeds codec buffer",AVERROR(ENOBUFS));return;}
    std::memcpy(data,r.packet->data,r.packet->size);
    int64_t pts=r.packet->pts==AV_NOPTS_VALUE?0:av_rescale_q(r.packet->pts,r.format->streams[stream]->time_base,AVRational{1,1000000});
    const bool pts_valid=r.packet->pts!=AV_NOPTS_VALUE;
    const auto codec_stamp=native?native_packets.Submit(pts_valid,pts,received_us):pts;
    decode_timing.RecordInput(codec_stamp, native || (pts_valid && pts>=0), NowUs());
    status=AMediaCodec_queueInputBuffer(r.codec,index,0,r.packet->size,codec_stamp,0); av_packet_unref(r.packet);
    if(status!=AMEDIA_OK) {fail("submit hardware compressed H264",status);return;}
    ++inputs_queued;
    if(was_waiting)__android_log_print(ANDROID_LOG_INFO,"HVInputGate","decoder_first_keyframe_submitted=true pts_us=%lld",(long long)pts);
  }
  output_pump.StopAndJoin();
  if(decoded) SetDecoderState(HV_INPUT_STREAMING);
  if(!production)stop=true; // Only the diagnostic is bounded.
}
void StartCapabilityProbe(const char* url) {
  std::lock_guard<std::mutex> lock(gate_mutex);
  if(gate || !url || std::strncmp(url,"rtsp://",7)) return;
  gate=std::make_unique<HV_InputSessionOpaque>(); gate->url=url; gate->tcp=true;
  gate->max_width=640; gate->max_height=360; gate->timeout_ms=5000;
  gate->info.generation=1; InstallSafeLog();
  gate->worker=std::thread(&Session::Run,gate.get());
}
void StopCapabilityProbe() {
  std::unique_ptr<HV_InputSessionOpaque> retiring;
  {std::lock_guard<std::mutex> lock(gate_mutex);retiring=std::move(gate);}
  if(retiring) {retiring->stop=true;retiring->wake.notify_all();if(retiring->worker.joinable())retiring->worker.join();}
}
}
extern "C" __attribute__((visibility("default"))) void HV_Input_SelectHardwareCodec(const char* name) {
  std::lock_guard<std::mutex> lock(hvinput::gate_mutex);
  hvinput::codec_name=name?name:"";
}
extern "C" __attribute__((visibility("default"))) HV_InputHandle HV_Input_GetCapabilityProbeHandle(){std::lock_guard<std::mutex> lock(hvinput::gate_mutex);return hvinput::gate.get();}

// Diagnostic shutdown is requested without joining. The render coroutine keeps
// polling actual GPU completion while the worker releases its reader resources.
extern "C" __attribute__((visibility("default"))) void HV_Input_RequestCapabilityProbeStop(){
 std::lock_guard<std::mutex> lock(hvinput::gate_mutex);
 if(hvinput::gate){hvinput::gate->stop=true;hvinput::gate->wake.notify_all();}
}
extern "C" __attribute__((visibility("default"))) int HV_Input_TryFinishCapabilityProbeStop(){
 std::unique_ptr<HV_InputSessionOpaque> retiring;
 {std::lock_guard<std::mutex> lock(hvinput::gate_mutex);
  if(!hvinput::gate)return 1;
  if(!hvinput::gate->worker_done)return 0;
  retiring=std::move(hvinput::gate);
 }
 // worker_done is published only after Decode's resources have been destroyed.
 if(retiring->worker.joinable())retiring->worker.join();
 return 1;
}
