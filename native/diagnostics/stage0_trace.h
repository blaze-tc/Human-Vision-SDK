#pragma once
#include <atomic>
#include <cstdint>
#include <cstddef>
#include <mutex>

namespace hvstage0 {
struct Key {
    uint64_t source=0, generation=0, epoch=0;
    int64_t revision=0, frame=0, body=0, hand=0;
    int64_t slot=-1;
    uint64_t version=0;
};
struct Event {
    const char* stage=nullptr; // Only string literals owned by the emitting module.
    Key key{};
    int64_t begin=0, end=0, value=0, aux=0;
    uint64_t tid=0, session=0;
    int32_t unity=-1;
};

// Each thread normally has a separate lane. A collision never waits for an
// interrupted producer. The single drain thread never holds the writer flag.
template<size_t Capacity> class Ring {
    Event data_[Capacity]{};
    std::atomic<uint64_t> head_{0}, tail_{0}, lost_{0};
    std::atomic_flag writer_=ATOMIC_FLAG_INIT;
public:
    bool TryPush(const Event& event) noexcept {
        if(writer_.test_and_set(std::memory_order_acquire)) {
            lost_.fetch_add(1,std::memory_order_relaxed); return false;
        }
        const auto next=head_.load(std::memory_order_relaxed);
        const bool space=next-tail_.load(std::memory_order_acquire)<Capacity;
        if(space) {
            data_[next%Capacity]=event;
            head_.store(next+1,std::memory_order_release);
        } else lost_.fetch_add(1,std::memory_order_relaxed);
        writer_.clear(std::memory_order_release);
        return space;
    }
    bool Pop(Event& event) noexcept {
        const auto pos=tail_.load(std::memory_order_relaxed);
        if(pos==head_.load(std::memory_order_acquire))return false;
        event=data_[pos%Capacity];tail_.store(pos+1,std::memory_order_release);return true;
    }
    uint64_t Lost() const noexcept {return lost_.load(std::memory_order_relaxed);}
};

#if defined(HV_STAGE0_TRACE)
#if defined(__ANDROID__)
#pragma GCC visibility push(hidden)
#endif
int64_t Now() noexcept;
void Write(const char* stage,Key key={},int64_t value=0,int64_t aux=0,int64_t begin=0) noexcept;
bool Begin(const char* directory,uint64_t session) noexcept;
void End() noexcept;
template<class Envelope> Key Identity(const Envelope& e) noexcept {
    return {e.source_id,e.generation,e.config_epoch,e.region_revision,e.frame_id};
}
inline Key Image(uint64_t gen,uint64_t frame,int64_t slot=-1,uint64_t version=0) noexcept {
    Key k{};k.generation=gen;k.frame=static_cast<int64_t>(frame);k.slot=slot;k.version=version;return k;
}
struct Span {
    const char* name;
    Key key;
    int64_t start=Now();
    ~Span(){Write(name,key,0,0,start);}
};
class Lock {
    std::mutex& mutex_;
    const char* stage_;
    const int64_t begin_=Now();
    int64_t held_;
public:
    Lock(std::mutex& mutex,const char* stage):mutex_(mutex),stage_(stage) {
        mutex_.lock();held_=Now();
    }
    Lock(const Lock&)=delete;
    ~Lock(){
        const auto end=Now();
        mutex_.unlock();
        // Local correlation token, not a dereferenceable address.
        auto hash=(reinterpret_cast<uintptr_t>(&mutex_)>>3)*2654435761ull;
        Key key{};key.version=static_cast<uint32_t>(hash);
        Write(stage_,key,held_-begin_,end-held_,begin_);
    }
};
#if defined(__ANDROID__)
#pragma GCC visibility pop
#endif
#define HV0_TIMED(label,...) ([&](){ ::hvstage0::Span timer{label,{}}; return (__VA_ARGS__); }())
#define HV0_EVENT(...) ::hvstage0::Write(__VA_ARGS__)
#define HV0_SCOPE(var,label,key) ::hvstage0::Span var{label,key}
#define HV0_LOCK(var,mutex,label) ::hvstage0::Lock var(mutex,label)
#else
#define HV0_TIMED(label,...) (__VA_ARGS__)
#define HV0_EVENT(...) ((void)0)
#define HV0_SCOPE(var,label,key) ((void)0)
#define HV0_LOCK(var,guarded,label) std::lock_guard<std::mutex> var(guarded)
#endif
} // namespace hvstage0
