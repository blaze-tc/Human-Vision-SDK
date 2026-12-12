#pragma once
#include "humanvision_input_native.h"

namespace hvinput {
// Private capability for a session that never exposes analysis images.
// Only this paired wait function may borrow the CPU metadata and staging slot.
// The public OpenNativeV1 table and its image/fd lifetime remain unchanged.
struct PrivateReadbackApi {
  uint32_t size, version;
  decltype(&HV_Input_OpenNativeV1) open;
  decltype(&HV_Input_WaitNativeFrameV1) wait;
};
using QueryReadbackApi = int (HV_INPUT_CALL *)(PrivateReadbackApi*);

inline int OpenAnalysisInput(bool cpu_only, QueryReadbackApi query,
    const HV_InputNativeOptionsV1& options, decltype(PrivateReadbackApi::open) standard,
    decltype(PrivateReadbackApi::wait)& wait, HV_InputHandle* handle,
    char* error, uint32_t capacity) {
  if (cpu_only && options.enable_readback == 1 && query) {
    PrivateReadbackApi api{sizeof(api),1,nullptr,nullptr};
    if (query(&api)==HV_INPUT_OK && api.size==sizeof(api) && api.version==1 && api.open && api.wait) {
      const int result=api.open(&options,handle,error,capacity);
      if (result==HV_INPUT_OK) {
        if (!*handle) return HV_INPUT_ERROR;
        wait=api.wait;
        return result;
      }
      // No retry over a still-owned or contested session.
      if (*handle || result==HV_INPUT_BUSY) return result;
      if (capacity && error) error[0]=0;
    }
  }
  return standard(&options,handle,error,capacity);
}
} // namespace hvinput
