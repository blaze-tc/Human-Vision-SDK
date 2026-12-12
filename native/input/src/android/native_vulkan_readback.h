#pragma once
#include "../../include/humanvision_input.h"
#include "../../../diagnostics/stage0_trace.h"
#include <condition_variable>
#include <mutex>
namespace hvinput {
// Readers may see the publication while the worker returns the AImage.
// Keep the reader pinned until the driver finishes the release.
template <class Release>
void FinishNativeConversion(std::unique_lock<std::mutex>& lock,
                            std::condition_variable& changed,bool& working,Release release) {
  working=true;
  lock.unlock();
  changed.notify_all();
  release();
  lock.lock();
  working=false;
  changed.notify_all();
}

template <class State,class Copy>
int CopyNativeReadback(State& s,uint32_t i,uint64_t gen,uint64_t seq,
                       void* dst,uint32_t cap,Copy copy) {
  const auto current = [&] {
    return !s.closing && !s.draining && !s.source.stop && s.generation == gen &&
           s.slots.Readable(i, gen, seq);
  };
  const void* mapped;
  uint32_t bytes;
  {
    HV0_LOCK(lock,s.mutex,"lock.image_copy");
    if (!current()) return HV_INPUT_NO_FRAME;
    const auto& slot = s.gpu.slots[i];
    if (!slot.mapped || !dst) return HV_INPUT_INVALID;
    mapped = slot.mapped;
    bytes = slot.frame.frame.rgba_bytes;
    if (cap < bytes) return HV_INPUT_BUFFER_TOO_SMALL;
    if (!s.slots.BeginRead(i,gen,seq)) return HV_INPUT_NO_FRAME;
  }
  // The producer fence and cache invalidation precede publication. Only
  // the CPU mapping is pinned here. Never wait on a GPU in this path.
  struct Reader {
    State& state;
    uint32_t index;
    bool active = true;
    void FinishLocked() {
      state.slots.EndRead(index);
      active = false;
      state.changed.notify_all();
    }
    ~Reader() {
      if (active) {
        std::lock_guard<std::mutex> lock(state.mutex);
        FinishLocked();
      }
    }
  } reader{s,i};
  {
    HV0_SCOPE(span,"readback_copy",hvstage0::Image(gen,seq,i));
    copy(dst,mapped,bytes);
    HV0_EVENT("readback_bytes",hvstage0::Image(gen,seq,i),bytes);
  }
  HV0_LOCK(lock,s.mutex,"lock.image_copy_finish");
  const bool valid = current();
  reader.FinishLocked();
  return valid ? HV_INPUT_OK : HV_INPUT_NO_FRAME;
}
enum class FencePoll { Again, Signaled, Failed };
template<class Poll> bool WaitForNativeProof(Poll poll,unsigned attempts) {
  while(attempts--) {
    const auto status=poll();
    if(status!=FencePoll::Again)return status==FencePoll::Signaled;
  }
  return false;
}
enum class NativeReadbackProof { WaitFailed, InvalidateFailed, Visible };
// A coherent allocation still needs the submission fence. Noncoherent staging
// additionally requires cache invalidation after that fence signals.
template <class Wait, class Invalidate>
NativeReadbackProof CompleteNativeReadback(bool coherent, Wait wait,
                                           Invalidate invalidate) {
  if (!wait())
    return NativeReadbackProof::WaitFailed;
  if (!coherent && !invalidate())
    return NativeReadbackProof::InvalidateFailed;
  return NativeReadbackProof::Visible;
}
} // namespace hvinput
