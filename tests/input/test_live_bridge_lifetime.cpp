#include "live_bridge_state.h"
#include "live_device_lifetime.h"
#include <iostream>
#include <future>
#include <chrono>
#define CHECK(x) do { if(!(x)){std::cerr<<__LINE__<<": " #x "\n";return 1;} }while(false)
using hvinput::LiveBridgeState;
// Pause inside the same exclusive driver reservation used by RenderLive and
// SubmitLive. Poll must be able to return Busy while a driver owns the ledger.
static int InlineAndDeferredSubmitVsStop() {
 for(bool deferred:{false,true}){
  std::mutex mutex;
  hvinput::LiveDispatch dispatch;
  LiveBridgeState s;
  CHECK(s.Bind(42)&&s.QueueEvent());
  CHECK(s.Begin(5,19)>=0);s.QueueSubmission();
  if(deferred)s.EventFinished();
  std::promise<void> entered,resume;
  auto released=resume.get_future();
  auto submit=std::async(std::launch::async,[&]{
   hvinput::LiveDriverOperation driver(mutex,dispatch,s);
   entered.set_value();
   released.wait_for(std::chrono::seconds(2));
   s.SubmissionFinished();
  });
  entered.get_future().wait();
  auto poll=std::async(std::launch::async,[&]{
   std::lock_guard<std::mutex> lock(mutex);
   if(!dispatch.Busy())return false;
   dispatch.Stop(s,true);
   return dispatch.Busy();
  });
  const bool free=poll.wait_for(std::chrono::milliseconds(200))==std::future_status::ready;
  resume.set_value();submit.get();
  CHECK(free&&poll.get()&&!dispatch.Busy());
  CHECK(s.Closing()&&!s.Finish(true));
  if(!deferred)s.EventFinished();
  CHECK(s.Retired()&&s.Acquire(0)<0);
 }
 return 0;
}
static int NoNewImageStillRetires(){
 LiveBridgeState s;CHECK(s.Bind(1));
 CHECK(s.CanSkipPump(false,false));
 CHECK(!s.CanSkipPump(true,false)&&!s.CanSkipPump(false,true));
 CHECK(s.Begin(1,1)>=0&&!s.CanSkipPump(false,false));
 CHECK(s.Finish(true));int slot=s.Acquire(0);CHECK(slot>=0);
 s.RetireTargets();CHECK(!s.CanSkipPump(false,false));
 CHECK(s.Release(slot,1,1));s.Close();CHECK(!s.CanSkipPump(false,false)&&s.Retired());
 return 0;
}
// Only a copy submitted after the flushed Unity reads can cover sampling.
static int PairedQueueFence() {
 for(bool enabled:{false,true})for(bool earlier:{false,true})for(bool requested:{false,true}){
  for(bool active:{false,true})for(int fault:{0,1,2}){
   bool inflight=earlier,unknown=false;
   int copies=0,aux=0;
   const bool paired=hvinput::SubmitLiveCommands(enabled,requested,active,inflight,unknown,
    [&]{if(!active||inflight)return;++copies;if(fault==2)unknown=true;else if(!fault)inflight=true;},
    [&]{if(requested)++aux;});
   CHECK(copies==int(active&&!earlier));
   CHECK(paired==(enabled&&requested&&active&&!earlier&&!fault));
   CHECK(aux==int(requested&&!paired&&!(enabled&&unknown)));
  }
 }
 return 0;
}
int main(){
 CHECK(PairedQueueFence()==0);
 CHECK(InlineAndDeferredSubmitVsStop()==0);
 CHECK(NoNewImageStillRetires()==0);
 hvinput::LiveDeviceLifetime device;
 CHECK(!device.Acquire().Epoch());
 device.Activate();
 const auto first_epoch=device.Acquire().Epoch();CHECK(first_epoch);
 CHECK(device.Acquire().Matches(first_epoch));
 device.Invalidate();CHECK(!device.Acquire().Matches(first_epoch));
 device.Activate();CHECK(device.Acquire().Epoch()!=first_epoch);
 CHECK(!device.Acquire().Matches(first_epoch));

 LiveBridgeState s;CHECK(s.Bind(9));CHECK(s.QueueEvent());CHECK(!s.QueueEvent());
 CHECK(s.Begin(2,1)>=0);CHECK(!s.Finish(false));CHECK(s.Writing());
 CHECK(s.Finish(true));int held=s.Acquire(0);CHECK(held>=0);
 for(unsigned n=2;n<=61;++n){CHECK(s.Begin(2,n)>=0);CHECK(s.Finish(true));}
 int latest=s.Acquire(1);CHECK(latest>=0);CHECK(s.Sequence(latest)==61);
 CHECK(s.Release(held,2,1));CHECK(s.Release(latest,2,61));
 CHECK(s.Begin(2,62)>=0);s.AdmitGeneration(3);CHECK(!s.Finish(true));CHECK(s.Acquire(0)<0);
 CHECK(s.Begin(3,63)>=0);CHECK(s.Finish(true));held=s.Acquire(0);CHECK(held>=0);
 s.Close();CHECK(!s.Retired());CHECK(s.Begin(3,64)<0);CHECK(s.Release(held,3,63));
 CHECK(!s.Retired());s.EventFinished();CHECK(s.Retired());
 LiveBridgeState full;CHECK(full.Bind(10));int pins[3];
 for(unsigned n=1;n<=3;++n){CHECK(full.Begin(1,n)>=0);CHECK(full.Finish(true));pins[n-1]=full.Acquire(n-1);CHECK(pins[n-1]>=0);}
 CHECK(full.Begin(1,4)<0);CHECK(full.Release(pins[0],1,1));CHECK(full.Begin(1,4)>=0);
 full.RetireTargets();CHECK(!full.TargetsRetired());CHECK(!full.Finish(true));
 CHECK(full.Release(pins[1],1,2));CHECK(full.Release(pins[2],1,3));CHECK(full.TargetsRetired());
 LiveBridgeState stopped;CHECK(stopped.Bind(11));CHECK(stopped.Begin(1,1)>=0);
 stopped.Close();CHECK(!stopped.Finish(true));CHECK(stopped.Acquire(0)<0);CHECK(stopped.Retired());
 LiveBridgeState deferred;CHECK(deferred.Bind(12));CHECK(deferred.QueueEvent());CHECK(deferred.Begin(1,1)>=0);
 deferred.QueueSubmission();deferred.EventFinished();deferred.Close();
 CHECK(!deferred.Retired());CHECK(!deferred.Finish(true));CHECK(!deferred.Retired());
 deferred.SubmissionFinished();CHECK(deferred.Retired());
 std::cout<<"live target latest/fence/lease/generation/close contracts passed\n";
}
