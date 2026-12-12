#pragma once
#include <array>
#include <cstdint>
#include <cstdio>
#include <mutex>

namespace humanvision::runtime {
// Optional internal telemetry, deliberately outside the frozen plugin ABI.
// A backend publishes value snapshots; the host never references vendor code.
struct BackendStageSample {
    bool rebuild_required = false;
    char runtime_version[256]{};
    char driver_version[256]{};
    uint32_t core_mask = 0;
    float initialize_ms = 0;
    float input_set_ms = 0;
    float execute_ms = 0;
    float output_get_ms = 0;
    float output_release_ms = 0;
    // Owned fields only. A snapshot may outlive both the backend and the vendor library.
    char path[128]{}, testing[96]{}, previous[64]{}, reason[128]{};
    uint32_t compared=0, measured=0;
    double baseline_ms=0, candidate_ms=0, previous_baseline_ms=0, previous_candidate_ms=0;
};
struct BackendStageDiagnostics : BackendStageSample {
    char input_path[512]{};
    void FormatInputPath() noexcept {
        if (!path[0]) { input_path[0]=0; return; }
        std::snprintf(input_path,sizeof(input_path),
            "%s; compared=%u; measured=%u; baseline_ms=%.3f; candidate_ms=%.3f; testing=%s; previous=%s; reason=%s; previous_baseline_ms=%.3f; previous_candidate_ms=%.3f",
            path,compared,measured,measured?baseline_ms/measured:0,measured?candidate_ms/measured:0,
            testing,previous,reason,previous_baseline_ms,previous_candidate_ms);
    }
};
namespace detail {
struct BackendDiagnosticSlot { const void* owner = nullptr; BackendStageSample value{}; };
inline std::mutex backend_stage_mutex;
inline std::array<BackendDiagnosticSlot,32> backend_stage_slots{};
}
inline bool RegisterBackendDiagnostics(const void* owner) {
    if(!owner)return false;
    std::lock_guard<std::mutex> lock(detail::backend_stage_mutex);
    for(auto& slot:detail::backend_stage_slots)if(slot.owner==owner){slot.value={};return true;}
    for(auto& slot:detail::backend_stage_slots)if(!slot.owner){slot.owner=owner;slot.value={};return true;}
    return false;
}
inline void PublishBackendDiagnostics(const void* owner,const BackendStageSample& value) {
    std::lock_guard<std::mutex> lock(detail::backend_stage_mutex);
    for(auto& slot:detail::backend_stage_slots)if(slot.owner==owner){slot.value=value;return;}
}
inline bool CopyBackendSample(const void* owner,BackendStageSample& value) {
    std::lock_guard<std::mutex> lock(detail::backend_stage_mutex);
    for(const auto& slot:detail::backend_stage_slots)if(slot.owner==owner){value=slot.value;return true;}
    return false;
}
inline bool CopyBackendDiagnostics(const void* owner,BackendStageDiagnostics& value) {
    if (!CopyBackendSample(owner,value)) return false;
    value.FormatInputPath();
    return true;
}
inline void UnregisterBackendDiagnostics(const void* owner) {
    std::lock_guard<std::mutex> lock(detail::backend_stage_mutex);
    for(auto& slot:detail::backend_stage_slots)if(slot.owner==owner){slot={};return;}
}
}
