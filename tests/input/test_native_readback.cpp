#include "android/native_vulkan_readback.h"
#include <cstdio>
using namespace hvinput;
#define CHECK(e)                                                               \
  do {                                                                         \
    if (!(e)) {                                                                \
      std::fprintf(stderr, "line %d: %s\n", __LINE__, #e);                     \
      return 1;                                                                \
    }                                                                          \
  } while (false)
#include <chrono>
#include <condition_variable>
#include <cstring>
#include <future>
#include <thread>
#include <vector>
#include <mutex>
#include "android/native_output_slots.h"

namespace {
struct TestImageState {
  NativeOutputSlots slots;
  std::mutex mutex;
  std::condition_variable changed;
  struct { bool stop{}; } source;
  bool draining{}, closing{};
  uint64_t generation=3;
  struct {
    struct {
      const void* mapped{};
      struct { struct { uint32_t rgba_bytes{}; } frame; } frame;
    } slots[3];
  } gpu;
};
int ReleaseDuringUnlockedCopy(unsigned width, unsigned height) {
  using namespace std::chrono_literals;
  TestImageState s;
  const uint32_t size=width*height*4;
  std::vector<unsigned char> src(size), a(size), b(size);
  for(uint32_t j=0;j<size;++j)src[j]=static_cast<unsigned char>(j*31);
  int id=s.slots.Begin();
  CHECK(s.slots.Publish(id,3,9,true,true)&&s.slots.Acquire(0)==id);
  auto& slot=s.gpu.slots[id];slot.frame.frame.rgba_bytes=size;
  CHECK(CopyNativeReadback(s,id,3,9,a.data(),size,std::memcpy)==HV_INPUT_INVALID);
  slot.mapped=src.data();
  CHECK(CopyNativeReadback(s,id,3,9,a.data(),size-1,std::memcpy)==HV_INPUT_BUFFER_TOO_SMALL);
  CHECK(CopyNativeReadback(s,id,2,9,a.data(),size,std::memcpy)==HV_INPUT_NO_FRAME);
  CHECK(CopyNativeReadback(s,id,3,8,a.data(),size,std::memcpy)==HV_INPUT_NO_FRAME);
  CHECK(CopyNativeReadback(s,id,3,9,a.data(),size,std::memcpy)==HV_INPUT_OK&&src==a);
  const auto other=s.slots.Begin(),last=s.slots.Begin();
  std::promise<void> entered[2],resume[2];
  auto read=[&](int n,void* dst){
    return CopyNativeReadback(s,id,3,9,dst,size,[&](void* d,const void* from,size_t bytes){
      entered[n].set_value();resume[n].get_future().wait_for(3s);std::memcpy(d,from,bytes);
    });
  };
  auto one=std::async(std::launch::async,read,0,a.data());
  entered[0].get_future().wait();
  // Geometry and Release take precisely this mutex. Do not depend on scheduler timing.
  if(!s.mutex.try_lock()){
    resume[0].set_value();one.get();
    std::fprintf(stderr,"geometry blocked by %u x %u readback\n",width,height);return 1;
  }
  s.mutex.unlock();
  auto two=std::async(std::launch::async,read,1,b.data());
  CHECK(entered[1].get_future().wait_for(2s)==std::future_status::ready);
  {
    std::lock_guard<std::mutex> lock(s.mutex);
    CHECK(s.slots.Release(id,3,9)&&!s.slots.Release(id,3,9));
    CHECK(!s.slots.CanBegin()&&s.slots.Begin()==-1);
    s.slots.Discard(other);s.slots.Discard(last);
    CHECK(!s.slots.Retired());s.draining=true;
  }
  resume[0].set_value();CHECK(one.get()==HV_INPUT_NO_FRAME);
  {std::lock_guard<std::mutex> lock(s.mutex);CHECK(!s.slots.Retired());}
  resume[1].set_value();CHECK(two.get()==HV_INPUT_NO_FRAME&&b==src);
  CHECK(s.slots.Retired());
  CHECK(!s.slots.HasReaders());
  s.draining=false;
  CHECK(s.slots.Begin()==id&&s.slots.Publish(id,3,10,true,true)&&s.slots.Acquire(0)==id);
  try {
    CopyNativeReadback(s,id,3,10,a.data(),size,[](void*,const void*,size_t){throw 1;});
    return 1;
  }catch(int){CHECK(!s.slots.HasReaders());}
  s.slots.RevokeReads();
  CHECK(CopyNativeReadback(s,id,3,10,a.data(),size,std::memcpy)==HV_INPUT_NO_FRAME);
  CHECK(s.slots.Release(id,3,10)&&s.slots.Retired());
  for(int scenario=0;scenario<4;++scenario){
    s.source.stop=s.closing=s.draining=false;s.generation=3;
    CHECK(s.slots.Begin()==id&&s.slots.Publish(id,3,10,true,true)&&s.slots.Acquire(0)==id);
    int result=CopyNativeReadback(s,id,3,10,a.data(),size,[&](void* d,const void* from,size_t bytes){
      std::lock_guard<std::mutex> lock(s.mutex);
      if(scenario==0)++s.generation;
      if(scenario==1)s.closing=true;
      if(scenario==2)s.source.stop=true;
      if(scenario==3)s.draining=true;
      std::memcpy(d,from,bytes);
    });
    CHECK(result==HV_INPUT_NO_FRAME&&s.slots.Release(id,3,10)&&s.slots.Retired());
  }
  return 0;
}
}
// A released AImage can re-enter the driver. Progress must remain observable
// while DrainReader still sees the active worker as the reader's owner.
static int DecoderReturnDoesNotHoldPublicationLock() {
  using namespace std::chrono_literals;
  std::mutex mutex;
  std::condition_variable changed;
  bool working=true;
  std::promise<void> entered,resume;
  bool guarded=false;
  auto job=std::async(std::launch::async,[&] {
    std::unique_lock<std::mutex> lock(mutex);
    FinishNativeConversion(lock,changed,working,[&] {
      entered.set_value();
      resume.get_future().wait();
    });
    return lock.owns_lock() && !working;
  });
  const bool paused=entered.get_future().wait_for(2s)==std::future_status::ready;
  {
    std::unique_lock<std::mutex> query(mutex,std::try_to_lock);
    guarded=query.owns_lock() && working;
  }
  resume.set_value();
  CHECK(job.get());
  CHECK(paused && guarded);
  return 0;
}
int main() {
  CHECK(DecoderReturnDoesNotHoldPublicationLock()==0);
  // RetireWithoutFenceProof: only an observed signal permits retirement.
  int calls=0;
  CHECK(WaitForNativeProof([&]{return ++calls==3?FencePoll::Signaled:FencePoll::Again;},4));
  CHECK(calls==3);
  calls=0;CHECK(!WaitForNativeProof([&]{++calls;return FencePoll::Again;},5));CHECK(calls==5);
  calls=0;CHECK(!WaitForNativeProof([&]{++calls;return FencePoll::Failed;},5));CHECK(calls==1);
  CHECK(ReleaseDuringUnlockedCopy(640,360)==0);
  CHECK(ReleaseDuringUnlockedCopy(960,540)==0);
  int waits = 0, invalidations = 0;
  auto failed_wait = [&] {
    ++waits;
    return false;
  };
  auto wait = [&] {
    ++waits;
    return true;
  };
  auto invalidate = [&] {
    ++invalidations;
    return true;
  };
  auto failed_invalidate = [&] {
    ++invalidations;
    return false;
  };
  CHECK(CompleteNativeReadback(false, failed_wait, invalidate) ==
        NativeReadbackProof::WaitFailed);
  CHECK(waits == 1 && invalidations == 0);
  CHECK(CompleteNativeReadback(false, wait, failed_invalidate) ==
        NativeReadbackProof::InvalidateFailed);
  CHECK(waits == 2 && invalidations == 1);
  CHECK(CompleteNativeReadback(true, wait, failed_invalidate) ==
        NativeReadbackProof::Visible);
  CHECK(waits == 3 && invalidations == 1);
  CHECK(CompleteNativeReadback(false, wait, invalidate) ==
        NativeReadbackProof::Visible);
  CHECK(waits == 4 && invalidations == 2);
  return 0;
}
