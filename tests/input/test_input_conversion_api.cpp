#include "android/input_conversion_api.h"
#include "android/native_transfer_policy.h"
#include "android/native_vulkan_timing.h"
#include "android/native_vulkan_readback.h"
// Defensive host tests execute the production loader with synthetic lookups.
// No Vulkan driver is called; these do not reproduce RK3588 startup or reset.
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <stdexcept>
#include <string>
#ifdef _WIN32
#include <Windows.h>
#endif

using hvinput::InputConversionApi;
#define CHECK(x) do { if (!(x)) throw std::runtime_error(#x); } while (0)
namespace {
int instance_calls{}, device_calls{}, physical_device_lookups{};
bool missing_device_loader{};
const char* missing_function = nullptr;
void VKAPI_CALL DeviceFunction() {}
void VKAPI_CALL InstanceFunction() {}
PFN_vkVoidFunction VKAPI_CALL DeviceProc(VkDevice, const char* name) {
  ++device_calls;
  if (!std::strcmp(name, "vkGetPhysicalDeviceMemoryProperties") ||
      !std::strcmp(name, "vkGetPhysicalDeviceFormatProperties"))
    ++physical_device_lookups;
  if (missing_function && !std::strcmp(name, missing_function)) return nullptr;
  return &DeviceFunction;
}
PFN_vkVoidFunction VKAPI_CALL InstanceProc(VkInstance, const char* name) {
  ++instance_calls;
  if (!std::strcmp(name, "vkGetDeviceProcAddr"))
    return missing_device_loader ? nullptr
        : reinterpret_cast<PFN_vkVoidFunction>(&DeviceProc);
  if (missing_function && !std::strcmp(name, missing_function)) return nullptr;
  return &InstanceFunction;
}
VkDevice Device() { return reinterpret_cast<VkDevice>(uintptr_t{1}); }
VkInstance Instance() { return reinterpret_cast<VkInstance>(uintptr_t{2}); }
struct Context {
  VkInstance instance = Instance();
  VkPhysicalDevice physicalDevice = reinterpret_cast<VkPhysicalDevice>(uintptr_t{3});
  VkDevice device = Device();
  VkQueue graphicsQueue = reinterpret_cast<VkQueue>(uintptr_t{4});
  PFN_vkGetInstanceProcAddr getInstanceProcAddr = &InstanceProc;
};
namespace timing_test {
using Timing=hvinput::NativeGpuTiming;
uint32_t issued{},resets{},reads{},destroyed{};
bool allocation_failed{},ready=true;
VkResult read_result=VK_SUCCESS;
VkResult VKAPI_CALL Create(VkDevice,const VkQueryPoolCreateInfo* info,const VkAllocationCallbacks*,VkQueryPool* out){
  CHECK(info->queryType==VK_QUERY_TYPE_TIMESTAMP && info->queryCount>=5);
  if(allocation_failed)return VK_ERROR_OUT_OF_DEVICE_MEMORY;
  *out=(VkQueryPool)(uintptr_t)7;
  return VK_SUCCESS;
}
void VKAPI_CALL Destroy(VkDevice,VkQueryPool,const VkAllocationCallbacks*){++destroyed;}
void VKAPI_CALL Reset(VkCommandBuffer,VkQueryPool,uint32_t first,uint32_t count){
  CHECK(!first && count>=5);++resets;issued=0;
}
void VKAPI_CALL Stamp(VkCommandBuffer,VkPipelineStageFlagBits,VkQueryPool,uint32_t index){
  CHECK(index==issued);++issued;
}
VkResult VKAPI_CALL Results(VkDevice,VkQueryPool,uint32_t first,uint32_t n,size_t size,void* target,
                             VkDeviceSize stride,VkQueryResultFlags flags){
  ++reads;
  CHECK(!first && n==issued && size>=n*16 && stride==16);
  CHECK(flags==(VK_QUERY_RESULT_64_BIT|VK_QUERY_RESULT_WITH_AVAILABILITY_BIT));
  const uint64_t ticks[]={(1ull<<36)-10,10,30,55,65};
  for(unsigned i=0;i<n;++i){
    auto* row=static_cast<unsigned char*>(target)+i*stride;
    const uint64_t pair[]={ticks[i],uint64_t(ready || i>0)};
    std::memcpy(row,pair,sizeof(pair));
  }
  return read_result;
}
PFN_vkVoidFunction VKAPI_CALL Lookup(VkDevice,const char* name){
  if(missing_function&&!std::strcmp(name,missing_function))return nullptr;
  if(!std::strcmp(name,"vkCreateQueryPool"))return (PFN_vkVoidFunction)Create;
  if(!std::strcmp(name,"vkDestroyQueryPool"))return (PFN_vkVoidFunction)Destroy;
  if(!std::strcmp(name,"vkCmdResetQueryPool"))return (PFN_vkVoidFunction)Reset;
  if(!std::strcmp(name,"vkCmdWriteTimestamp"))return (PFN_vkVoidFunction)Stamp;
  if(!std::strcmp(name,"vkGetQueryPoolResults"))return (PFN_vkVoidFunction)Results;
  return nullptr;
}
void CheckGpuTiming(){
  Timing t;
  CHECK(!t.Open(Lookup,Device(),0,2));
  CHECK(!t.Open(Lookup,Device(),64,0));
  missing_function="vkGetQueryPoolResults";
  CHECK(!t.Open(Lookup,Device(),64,2));missing_function=nullptr;
  allocation_failed=true;CHECK(!t.Open(Lookup,Device(),36,2));allocation_failed=false;
  auto cmd=reinterpret_cast<VkCommandBuffer>(uintptr_t{9});
  t.Begin(cmd);t.Mark(cmd,Timing::End);t.Close(Device());
  CHECK(!resets&&!destroyed&&!issued);
  CHECK(t.Open(Lookup,Device(),36,2));
  for(int mode:{3,1,2}){
    t.Begin(cmd);
    if(mode&1)t.Mark(cmd,Timing::Analysis);
    if(mode&2){t.Mark(cmd,Timing::LiveReady);t.Mark(cmd,Timing::LiveDone);}
    t.Mark(cmd,Timing::End);
    CHECK(issued==2+unsigned(mode&1)+unsigned(mode&2));
    unsigned events=0;
    auto report=[&](const char* label,int64_t duration){
      ++events;
      if(!std::strcmp(label,"gpu_analysis_ns"))CHECK((mode&1)&&duration==40);
      else if(!std::strcmp(label,"gpu_live_copy_ns"))CHECK((mode&2)&&duration==(mode==3?50:40));
      else if(!std::strcmp(label,"gpu_post_analysis_ns"))CHECK(mode==3&&duration==110);
      else if(!std::strcmp(label,"gpu_live_ns"))CHECK((mode&2)&&duration==(mode==3?90:80));
      else CHECK(!std::strcmp(label,"gpu_total_ns")&&duration==(mode==3?150:mode==1?80:130));
    };
    ready=false;CHECK(!t.Read(Device(),report)&&!events);ready=true;
    read_result=VK_NOT_READY;CHECK(!t.Read(Device(),report)&&!events);
    read_result=VK_SUCCESS;CHECK(t.Read(Device(),report));
    CHECK(events==(mode==3?5:mode==1?2:3));
  }
  t.Close(Device());CHECK(destroyed==1&&resets==3&&reads==9);
  CHECK(Timing::Delta(64,UINT64_MAX-3,5)==9);
}
int support=0;
VkResult VKAPI_CALL Inspect(VkPhysicalDevice,const VkPhysicalDeviceImageFormatInfo2* info,VkImageFormatProperties2* caps){
  CHECK((info->usage&VK_IMAGE_USAGE_STORAGE_BIT)&& (info->usage&VK_IMAGE_USAGE_TRANSFER_SRC_BIT));
  if(support==0)return VK_ERROR_FORMAT_NOT_SUPPORTED;
  caps->imageFormatProperties.maxExtent={support==1?1920u:3840u,2160,1};
  auto* external=static_cast<VkExternalImageFormatProperties*>(caps->pNext);
  if(support!=2)external->externalMemoryProperties.externalMemoryFeatures=VK_EXTERNAL_MEMORY_FEATURE_IMPORTABLE_BIT;
  static_cast<VkAndroidHardwareBufferUsageANDROID*>(external->pNext)->androidHardwareBufferUsage=123;
  return VK_SUCCESS;
}
void CheckStorageProbe(){
  VkPhysicalDeviceImageFormatInfo2 info{VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_FORMAT_INFO_2};
  info.usage=VK_IMAGE_USAGE_TRANSFER_SRC_BIT;
  for(support=0;support<=3;++support){
    uint64_t usage=999;
    CHECK(hvinput::ProbeLiveStorage(Inspect,Context{}.physicalDevice,info,3840,2160,usage)==(support==3));
    CHECK(info.usage==VK_IMAGE_USAGE_TRANSFER_SRC_BIT);
    CHECK(usage==(support==3?123u:0u));
  }
}
}
void Run(const std::string& name) {
  if(name=="NonblockingGpuTiming"){timing_test::CheckGpuTiming();return;}
  if(name=="DirectLiveCapabilityAndFallback"){timing_test::CheckStorageProbe();return;}
  InputConversionApi api;
  if (name == "CachedMappingStillInvalidatesWhenRequired") {
    constexpr auto visible = VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT;
    constexpr auto coherent = VK_MEMORY_PROPERTY_HOST_COHERENT_BIT;
    constexpr auto cached = VK_MEMORY_PROPERTY_HOST_CACHED_BIT;
    VkPhysicalDeviceMemoryProperties memory{};
    memory.memoryTypeCount = 5;
    memory.memoryTypes[0].propertyFlags = visible | coherent;
    memory.memoryTypes[1].propertyFlags = cached;
    memory.memoryTypes[2].propertyFlags = visible | cached;
    memory.memoryTypes[3].propertyFlags = visible | cached | coherent;
    memory.memoryTypes[4].propertyFlags = visible;
    CHECK(hvinput::SelectReadbackTypes(memory, 31, false).selected == 0);
    CHECK(hvinput::SelectReadbackTypes(memory, 31, true).selected == 3);
    CHECK(hvinput::SelectReadbackTypes(memory, 3, true).selected == 0);
    CHECK(hvinput::SelectReadbackTypes(memory, 2, true).selected == UINT32_MAX);
    CHECK(hvinput::SelectReadbackTypes(memory, 16, true).selected == 4);
    auto plan = hvinput::SelectReadbackTypes(memory, 7, true);
    CHECK(plan.selected == 2 && plan.original == 0);
    int waits = 0, invalidates = 0;
    CHECK(hvinput::CompleteNativeReadback(plan.Coherent(memory), [&]{ ++waits; return true; },
       [&]{ ++invalidates; return waits == 1; }) == hvinput::NativeReadbackProof::Visible);
    CHECK(waits == 1 && invalidates == 1);
    CHECK(plan.TryFallback(VK_ERROR_MEMORY_MAP_FAILED));
    CHECK(plan.selected == 0 && plan.Coherent(memory));
    CHECK(!plan.TryFallback(VK_ERROR_OUT_OF_HOST_MEMORY));
    auto failure = hvinput::SelectReadbackTypes(memory, 31, true);
    CHECK(!failure.TryFallback(VK_ERROR_DEVICE_LOST));
    CHECK(failure.TryFallback(VK_ERROR_OUT_OF_DEVICE_MEMORY) && failure.selected == 0);
    memory.memoryTypes[0].propertyFlags |= cached;
    CHECK(hvinput::SelectReadbackTypes(memory, 31, true).selected == 0);
    return;
  }
  if (name == "NullDevice") {
    CHECK(!api.LoadFunctions(VK_NULL_HANDLE, Instance(), &InstanceProc));
    CHECK(instance_calls == 0 && device_calls == 0);
  } else if (name == "NullInstance") {
    CHECK(!api.LoadFunctions(Device(), VK_NULL_HANDLE, &InstanceProc));
    CHECK(instance_calls == 0 && device_calls == 0);
  } else if (name == "NullInstanceProc") {
    CHECK(!api.LoadFunctions(Device(), Instance(), nullptr));
  } else if (name == "MissingDeviceLoader") {
    missing_device_loader = true;
    CHECK(!api.LoadFunctions(Device(), Instance(), &InstanceProc));
    CHECK(instance_calls == 1 && device_calls == 0);
  } else if (name == "MissingRequiredFunction") {
    missing_function = "vkCreateFence";
    CHECK(!api.LoadFunctions(Device(), Instance(), &InstanceProc));
    CHECK(api.CreateFence == nullptr);
  } else if (name == "ValidDispatchDomains") {
    CHECK(api.LoadFunctions(Device(), Instance(), &InstanceProc));
    CHECK(device_calls > 0 && instance_calls > 0);
    CHECK(physical_device_lookups == 0);
    CHECK(reinterpret_cast<PFN_vkVoidFunction>(api.CreateImage) == &DeviceFunction);
    CHECK(reinterpret_cast<PFN_vkVoidFunction>(api.GetPhysicalDeviceMemoryProperties) == &InstanceFunction);
    CHECK(reinterpret_cast<PFN_vkVoidFunction>(api.GetPhysicalDeviceFormatProperties) == &InstanceFunction);
  } else if (name == "CompleteContext") {
    Context context;
    CHECK(hvinput::InputVulkanContextError(context) == nullptr);
    CHECK(instance_calls == 0 && device_calls == 0);
  } else if (name == "IncompleteContext") {
    Context context;
    context.instance = VK_NULL_HANDLE;
    CHECK(std::strstr(hvinput::InputVulkanContextError(context), "instance"));
    context = {}; context.physicalDevice = VK_NULL_HANDLE;
    CHECK(std::strstr(hvinput::InputVulkanContextError(context), "physical device"));
    context = {}; context.device = VK_NULL_HANDLE;
    CHECK(std::strstr(hvinput::InputVulkanContextError(context), "logical device"));
    context = {}; context.graphicsQueue = VK_NULL_HANDLE;
    CHECK(std::strstr(hvinput::InputVulkanContextError(context), "graphics queue"));
    context = {}; context.getInstanceProcAddr = nullptr;
    CHECK(std::strstr(hvinput::InputVulkanContextError(context), "vkGetInstanceProcAddr"));
    CHECK(instance_calls == 0 && device_calls == 0);
  } else throw std::runtime_error("unknown case");
}
}
int main(int argc, char** argv) {
#ifdef _WIN32
  SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX);
#endif
  try {
    CHECK(argc == 2);
    Run(argv[1]);
    std::puts("PASS");
    return 0;
  } catch (const std::exception& e) {
    std::fprintf(stderr, "FAIL %s\n", e.what());
    return 1;
  }
}
