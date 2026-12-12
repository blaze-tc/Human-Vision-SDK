#pragma once
#include "android/native_output_slots.h"
#include <array>
#include <cstdint>
#include <mutex>
namespace hvinput {
// AccessQueue(flush=true) orders earlier sampling before a NEW copy on the
// same queue. A copy already submitted cannot cover the current draw.
template<class Copy,class Sample>
inline bool SubmitLiveCommands(bool allow_pair,bool new_sampling,bool has_copy,
                              const bool& inflight,const bool& unfenced,Copy copy,Sample sample){
 if(allow_pair&&new_sampling&&has_copy&&!inflight&&!unfenced){
  copy();
  if(unfenced)return false; // Uncertain submission: retain leases without proof.
  if(inflight)return true;
  sample(); // Copy setup failed before submission. Fence the reads separately.
  return false;
 }
 sample();
 copy();
 return false;
}
// Caller serializes every operation. This is the actual Unity-target lease and
// callback ledger; producer completion never retires a consumer's sampling lease.
class LiveBridgeState {
 NativeOutputSlots slots_;
 struct Identity{uint64_t generation{},sequence{};};
 std::array<Identity,3> identities_{};
 uint64_t generation_{},target_{};
 int writing_=-1;
 bool bound_{},retiring_{},closing_{},submission_pending_{};
 unsigned queued_{};
public:
 bool Bind(uint64_t target){if(!target||closing_||!TargetsRetired())return false;target_=target;bound_=true;retiring_=false;return true;}
 bool QueueEvent(){if(queued_)return false;++queued_;return true;}
 void EventFinished(){if(queued_)--queued_;}
 bool SubmissionPending()const{return submission_pending_;}
 void QueueSubmission(){submission_pending_=true;}
 void SubmissionFinished(){submission_pending_=false;}
 void AdmitGeneration(uint64_t generation){if(generation>generation_){generation_=generation;slots_.Invalidate();}}
 int Begin(uint64_t generation,uint64_t sequence){
  if(!bound_||retiring_||closing_||writing_>=0||!generation||!sequence||generation<generation_)return -1;
  AdmitGeneration(generation);int slot=slots_.Begin();if(slot<0)return -1;
  identities_[slot]={generation,sequence};writing_=slot;return slot;
 }
 bool Finish(bool complete){
  if(writing_<0||!complete)return false;
  int slot=writing_;writing_=-1;const auto id=identities_[slot];
  if(closing_||retiring_||id.generation!=generation_){slots_.Discard(slot);return false;}
  return slots_.Publish(slot,id.generation,id.sequence,true,true);
 }
 int Acquire(uint64_t after){return !closing_&&!retiring_?slots_.Acquire(after):-1;}
 bool Release(unsigned slot,uint64_t generation,uint64_t sequence){return slots_.Release(slot,generation,sequence);}
 uint64_t Sequence(unsigned slot)const{return slot<3?identities_[slot].sequence:0;}
 uint64_t Target()const{return target_;}
 bool CanSkipPump(bool available,bool completion)const{
  return bound_&&!closing_&&!retiring_&&!submission_pending_&&writing_<0&&!available&&!completion;
 }
 bool Writing()const{return writing_>=0;}
 bool CanBegin()const{return bound_&&!retiring_&&!closing_&&!submission_pending_&&writing_<0&&slots_.CanBegin();}
 void RetireTargets(){retiring_=true;bound_=false;slots_.Invalidate();}
 bool TargetsRetired()const{return !submission_pending_&&writing_<0&&slots_.Retired();}
 void Close(){closing_=true;RetireTargets();}
 bool Closing()const{return closing_;}
 bool Retiring()const{return retiring_;}
 bool Retired()const{return closing_&&TargetsRetired()&&!queued_;}
};

// Only one callback owns driver resources. Readers see Busy during the
// reservation and retirement requests are applied before handing back.
class LiveDispatch {
 uint64_t counter_{},active_{};
 bool stop_{},retire_{};
public:
 bool Busy() const {return active_!=0;}
 uint64_t Begin(){
  if(active_)return 0;
  if(!++counter_)++counter_;
  return active_=counter_;
 }
 void Stop(LiveBridgeState& state,bool close) {
  if(active_){retire_=true;stop_|=close;return;}
  if(close)state.Close();else state.RetireTargets();
 }
 void End(LiveBridgeState& state,uint64_t ticket){
  if(!ticket||active_!=ticket)return;
  active_=0;
  if(retire_)Stop(state,stop_);
  retire_=stop_=false;
 }
};

class LiveDriverOperation {
 std::mutex& mutex_;
 LiveDispatch& dispatch_;
 LiveBridgeState& state_;
 uint64_t ticket_;
public:
 LiveDriverOperation(std::mutex& m,LiveDispatch& d,LiveBridgeState& s):mutex_(m),dispatch_(d),state_(s){
  std::lock_guard<std::mutex> lock(mutex_);ticket_=dispatch_.Begin();
 }
 LiveDriverOperation(const LiveDriverOperation&)=delete;
 explicit operator bool() const {return ticket_!=0;}
 ~LiveDriverOperation(){
  std::lock_guard<std::mutex> lock(mutex_);dispatch_.End(state_,ticket_);
 }
};
}
