#pragma once
#include "humanvision/humanvision_runtime_control.h"
#include "humanvision_input_native.h"
#include "common/frame_envelope.h"
#include "host/gpu_runtime_host.h"
#include "composition/preview_mailbox.h"
#include "humanvision_input_live.h"
#include <atomic>
#include <array>
#include <condition_variable>
#include <memory>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

namespace humanvision::runtime {
class RuntimeSession;
struct OwnedSourceConfig {
    uint32_t kind=0,flags=0,width=0,height=0,timeout_ms=5000,reconnect_delay_ms=1000;
    uint32_t transport_tcp=1,rotation_degrees=0,mirror_x=0;
    uint64_t source_id=0;
    std::string library,url,hardware_avc_codec;
    bool requires_wide_analysis=false;
};
inline bool NeedsCpuPreview(bool android,bool live_api,bool enabled) noexcept {
    return enabled&&(!android||!live_api);
}
inline bool MatchesWideAnalysis(const HV_InputNativeFrameV1& frame) noexcept {
    int64_t width=int64_t(frame.crop_right)-frame.crop_left,height=int64_t(frame.crop_bottom)-frame.crop_top;
    if(frame.rotation_degrees==90||frame.rotation_degrees==270)std::swap(width,height);
    return frame.rotation_degrees%90==0&&frame.rotation_degrees<360&&width>0&&height>0&&width*9==height*16&&
        frame.frame.width&&frame.frame.height&&uint64_t(frame.frame.width)*9==uint64_t(frame.frame.height)*16;
}
bool CopySourceConfig(const HV_RuntimeSourceV1&,OwnedSourceConfig&,std::string&);
struct InputClockMapping {
    uint64_t clock_id=0;
    int64_t offset_us=0,uncertainty_us=0;
    bool valid=false;
    bool Map(const HV_InputFrameInfo&,int64_t input_us,int64_t& runtime_us) const noexcept;
};
bool BuildInputClockMapping(const HV_InputClockInfo&,int64_t before_us,int64_t after_us,InputClockMapping&) noexcept;
FrameEnvelope EnvelopeForNativeFrame(const HV_InputFrameInfo&,const InputClockMapping&,
    uint64_t source_id,uint64_t epoch) noexcept;

// Dynamic boundary keeps the source plugin independent of Runtime and models.
struct NativeInputApi {
    decltype(&HV_Input_Open) open=nullptr;
    decltype(&HV_Input_Close) close=nullptr;
    decltype(&HV_Input_Release) release=nullptr;
    decltype(&HV_Input_GetState) state=nullptr;
    decltype(&HV_Input_GetLastError) error=nullptr;
    decltype(&HV_Input_PollFrame) poll=nullptr;
    decltype(&HV_Input_CopyRgba) copy=nullptr;
    decltype(&HV_Input_QueryClock) clock=nullptr;
    decltype(&HV_Input_OpenNativeV1) open_native=nullptr;
    decltype(&HV_Input_GetNativeDeviceV1) device=nullptr;
    decltype(&HV_Input_GetNativePoolV1) pool=nullptr;
    decltype(&HV_Input_AcquireNativeFrameV1) acquire=nullptr;
    decltype(&HV_Input_WaitNativeFrameV1) wait=nullptr;
    decltype(&HV_Input_CopyNativeRgbaV1) copy_native=nullptr;
    decltype(&HV_Input_ReleaseNativeFrameV1) release_native=nullptr;
    decltype(&HV_Input_RequestNativeCaptureV1) request_capture=nullptr;
    decltype(&HV_Input_CopyNativeCaptureV1) copy_capture=nullptr;
    decltype(&HV_Input_QueryLiveApiV1) query_live=nullptr;
    decltype(&HV_Input_GetSourceProgressV1) source_progress=nullptr;
};
struct NativeSourceProgress {
    uint64_t frames=0,generation=0,frame_id=0,errors=0;
    InputClockMapping clock;
    uint32_t source_width=0,source_height=0,analysis_width=0,analysis_height=0;
};
class NativeSourceBinding {
public:
    explicit NativeSourceBinding(PreviewMailbox::AllocationPolicy allocation={});
    ~NativeSourceBinding();
    NativeSourceBinding(const NativeSourceBinding&)=delete;
    bool Open(const OwnedSourceConfig&,bool gpu_route,uint64_t epoch,std::string&);
    bool StartIngestion(RuntimeSession&,uint64_t epoch,std::string&);
    void StopIngestion();
    void Close(); // control owner; only after RuntimeSession/imports retire
    GpuConsumerSource* GpuSource() const noexcept {return gpu_source_.get();}
    NativeSourceProgress Progress() const noexcept;
    std::string LastError() const;
    const OwnedSourceConfig& Config() const noexcept {return config_;}
    const NativeInputApi& Api() const noexcept {return api_;}
    HV_InputHandle Handle() const noexcept {return handle_;}
    const InputClockMapping& Clock() const noexcept {return mapping_;}
    bool UsesGpuImageService() const noexcept {return android_native_;}
    uint32_t State() const noexcept;
    int CopyPreview(uint64_t,void*,uint32_t,HV_RuntimePreviewV1*);
    int RequestSnapshot(uint64_t*);
    int CopySnapshot(uint64_t,void*,uint32_t,HV_RuntimePreviewV1*);
    int CancelSnapshot(uint64_t);
    std::string PreviewDiagnostics() const;
    int SourceProgress(HV_RuntimeSourceProgressV1*) const;
    int AttachLive(const HV_RuntimeLiveConfigV1*,HV_RuntimeLiveBindingV1*);
private:
    bool Load(const std::string&,std::string&);
    void Run(RuntimeSession*,uint64_t epoch);
    void SetError(const std::string&);
    void PreviewLoop(uint64_t epoch) noexcept;
    void PreviewLoopCore(uint64_t epoch);
    void PublishCpuPreview(const HV_InputFrameInfo&,uint64_t epoch);
    bool BuildPreviewInfo(const HV_InputFrameInfo&,uint64_t epoch,HV_RuntimePreviewV1&) const;
    void CheckSnapshot(RuntimeSession&);
    void FailPreview(const char*) noexcept;
    OwnedSourceConfig config_;
    uint64_t epoch_=0;
    NativeInputApi api_;
    std::shared_ptr<void> library_;
    HV_InputHandle handle_=nullptr;
    InputClockMapping mapping_;
    std::unique_ptr<GpuConsumerSource> gpu_source_;
    std::atomic<RuntimeSession*> runtime_{nullptr}; // session retires before source
    bool android_native_=false,has_live_api_=false;
    std::atomic<bool> ingestion_failed_{false};
    std::atomic<bool> running_{false};
    std::thread worker_;
    std::thread preview_worker_;
    PreviewMailbox preview_;
    std::atomic<uint64_t> capture_rgba_bytes_{0};
    std::atomic<bool> preview_failed_{false};
    std::atomic<bool> live_attached_{false};
    uint64_t snapshot_check_request_=0,snapshot_check_frame_=0,snapshot_check_cursor_=0;
    std::vector<uint8_t> pixels_;
    std::atomic<uint64_t> frames_{0},generation_{0},frame_id_{0},errors_{0};
    std::atomic<uint32_t> source_width_{0},source_height_{0},analysis_width_{0},analysis_height_{0};
    mutable std::mutex error_mutex_,wait_mutex_;
    std::condition_variable wake_;
    std::string error_;
    std::array<char,384> preview_error_{};
};
}
