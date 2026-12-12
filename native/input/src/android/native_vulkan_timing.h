#pragma once
#include <vulkan/vulkan_core.h>
#include <vulkan/vulkan_android.h>
#include <cmath>
#include <cstdint>

namespace hvinput {
// Trace builds only. One worker, one command buffer, one in-flight conversion.
// Timing samples are never used as completion proofs or scheduling inputs.
class NativeGpuTiming {
public:
  enum Point : uint32_t { Start, Analysis, LiveReady, LiveDone, End, Count };
  bool Open(PFN_vkGetDeviceProcAddr get,VkDevice device,uint32_t bits,float period) {
    if (!get || !bits || bits>64 || !(period>0) || !std::isfinite(period)) return false;
    auto create=reinterpret_cast<PFN_vkCreateQueryPool>(get(device,"vkCreateQueryPool"));
    destroy_=reinterpret_cast<PFN_vkDestroyQueryPool>(get(device,"vkDestroyQueryPool"));
    reset_=reinterpret_cast<PFN_vkCmdResetQueryPool>(get(device,"vkCmdResetQueryPool"));
    write_=reinterpret_cast<PFN_vkCmdWriteTimestamp>(get(device,"vkCmdWriteTimestamp"));
    read_=reinterpret_cast<PFN_vkGetQueryPoolResults>(get(device,"vkGetQueryPoolResults"));
    if (!create || !destroy_ || !reset_ || !write_ || !read_) return false;
    VkQueryPoolCreateInfo info{VK_STRUCTURE_TYPE_QUERY_POOL_CREATE_INFO};
    info.queryType=VK_QUERY_TYPE_TIMESTAMP;
    info.queryCount=Count;
    VkQueryPool pool{};
    if (create(device,&info,nullptr,&pool)!=VK_SUCCESS) return false;
    pool_=pool;
    bits_=bits;
    period_=period;
    return true;
  }
  void Close(VkDevice device) {
    if (pool_) destroy_(device,pool_,nullptr);
    pool_={};
  }
  void Begin(VkCommandBuffer cmd) {
    used_=0;
    if (!pool_) return;
    reset_(cmd,pool_,0,Count);
    Mark(cmd,Start);
  }
  void Mark(VkCommandBuffer cmd,Point point) {
    if (!pool_ || used_>=Count) return;
    points_[used_]=point;
    write_(cmd,point==Start?VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT:VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT,
           pool_,used_++);
  }
  static uint64_t Delta(uint32_t bits,uint64_t start,uint64_t end) {
    return (end-start)&(bits==64?UINT64_MAX:((uint64_t{1}<<bits)-1));
  }
  // Called only after a successful conversion fence on the worker. Missing
  // availability discards the whole sample, never substitute a previous frame.
  template<class Report> bool Read(VkDevice device,Report report) const {
    if (!pool_ || !used_ || points_[used_-1]!=End) return false;
    struct Value { uint64_t ticks,available; } values[Count]{};
    if (read_(device,pool_,0,used_,sizeof(values),values,sizeof(Value),
              VK_QUERY_RESULT_64_BIT|VK_QUERY_RESULT_WITH_AVAILABILITY_BIT)!=VK_SUCCESS) return false;
    bool present[Count]{};
    int64_t ns[Count]{};
    for (uint32_t i=0;i<used_;++i) {
      if (!values[i].available) return false;
      const auto elapsed=Delta(bits_,values[0].ticks,values[i].ticks)*period_;
      if (elapsed>=static_cast<double>(INT64_MAX)) return false;
      const auto point=points_[i];
      ns[point]=static_cast<int64_t>(elapsed);
      if (i && ns[point]<ns[points_[i-1]]) return false;
      present[point]=true;
    }
    report("gpu_total_ns",ns[End]);
    if (present[Analysis]) report("gpu_analysis_ns",ns[Analysis]);
    if (present[LiveReady] && present[LiveDone]) {
      report("gpu_live_ns",ns[LiveDone]-ns[Analysis]);
      report("gpu_live_copy_ns",ns[LiveDone]-ns[LiveReady]);
      if (present[Analysis]) report("gpu_post_analysis_ns",ns[End]-ns[Analysis]);
    }
    return true;
  }
private:
  PFN_vkDestroyQueryPool destroy_{};
  PFN_vkCmdResetQueryPool reset_{};
  PFN_vkCmdWriteTimestamp write_{};
  PFN_vkGetQueryPoolResults read_{};
  VkQueryPool pool_{};
  Point points_[Count]{};
  uint32_t bits_{},used_{};
  double period_{};
};

// A format query is only a precondition. Do not allocate, import, or select
// a new image path even on a positive response.
inline bool ProbeLiveStorage(PFN_vkGetPhysicalDeviceImageFormatProperties2 inspect,
    VkPhysicalDevice physical,VkPhysicalDeviceImageFormatInfo2 format,
    uint32_t width,uint32_t height,uint64_t& required_usage) {
  required_usage=0;
  format.usage|=VK_IMAGE_USAGE_STORAGE_BIT;
  VkAndroidHardwareBufferUsageANDROID usage{VK_STRUCTURE_TYPE_ANDROID_HARDWARE_BUFFER_USAGE_ANDROID};
  VkExternalImageFormatProperties properties{VK_STRUCTURE_TYPE_EXTERNAL_IMAGE_FORMAT_PROPERTIES,&usage};
  VkImageFormatProperties2 caps{VK_STRUCTURE_TYPE_IMAGE_FORMAT_PROPERTIES_2,&properties};
  if (!inspect || inspect(physical,&format,&caps)!=VK_SUCCESS ||
      !(properties.externalMemoryProperties.externalMemoryFeatures&VK_EXTERNAL_MEMORY_FEATURE_IMPORTABLE_BIT) ||
      width>caps.imageFormatProperties.maxExtent.width || height>caps.imageFormatProperties.maxExtent.height)
    return false;
  required_usage=usage.androidHardwareBufferUsage;
  return true;
}
} // namespace hvinput
