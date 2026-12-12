#include "stage0_trace.h"
#include <chrono>
#include <cinttypes>
#include <cstdio>
#include <thread>
#if defined(__ANDROID__)
#include <unistd.h>
#include <time.h>
#elif defined(_WIN32)
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#endif

namespace hvstage0 {
int64_t Now() noexcept {
    return std::chrono::duration_cast<std::chrono::microseconds>(
        std::chrono::steady_clock::now().time_since_epoch()).count();
}
namespace {
#ifdef HV_STAGE0_INPUT
constexpr const char* module="input";
#else
constexpr const char* module="runtime";
#endif
uint64_t ThreadNumber() noexcept {
#if defined(__ANDROID__)
    return static_cast<uint64_t>(gettid());
#elif defined(_WIN32)
    return GetCurrentThreadId();
#else
    return std::hash<std::thread::id>{}(std::this_thread::get_id());
#endif
}
struct Recorder {
    Ring<512> lanes[32];
    std::atomic<uint32_t> next_lane{0}, producers{0};
    std::atomic<int32_t> unity{-1};
    std::atomic<uint64_t> session{0};
    std::atomic<bool> active{false};
    std::mutex lifecycle;
    std::thread drain;
    void Stop() noexcept {
        std::lock_guard<std::mutex> guard(lifecycle);
        active.store(false);
        if(drain.joinable())drain.join();
    }
    ~Recorder(){Stop();}
};
Recorder recorder;

void Drain(FILE* f) noexcept {
    const uint64_t session=recorder.session.load();
    auto emit=[&](const Event& e){
        const auto& k=e.key;
        std::fprintf(f,"%s,%" PRIu64 ",%" PRId64 ",%" PRId64 ",%s,%" PRIu64
            ",%" PRIu64 ",%" PRIu64 ",%" PRIu64 ",%" PRId64 ",%" PRId64 ",%" PRId64
            ",%" PRId64 ",%" PRId32 ",%" PRId64 ",%" PRIu64 ",%" PRId64 ",%" PRId64 "\n",
            module,e.tid,e.begin,e.end,e.stage,e.session,k.source,k.generation,k.epoch,k.revision,
            k.frame,k.body,k.hand,e.unity,k.slot,k.version,e.value,e.aux);
    };
    std::fputs("module,tid,begin_us,end_us,stage,session,source,generation,epoch,revision,frame,body,hand,unity_frame,slot,version,value,aux\n",f);
    uint64_t previous=0, rows=0;
    int64_t next_sync=0;
    for(;;) {
        const bool final=!recorder.active.load() && !recorder.producers.load();
        uint64_t lost=0;
        for(auto& lane:recorder.lanes) {
            Event e;
            for(unsigned n=0;n<512 && lane.Pop(e);++n){emit(e);++rows;}
            lost+=lane.Lost();
        }
        const auto now=Now();
        if(lost!=previous || final){
            emit({"trace_lost",{},now,now,static_cast<int64_t>(lost-previous),0,ThreadNumber(),session});
            previous=lost;
        }
#if defined(__ANDROID__)
        // CLOCK_BOOTTIME is a separate clock. Repeat the bracket after suspend.
        if(now>=next_sync) {
            timespec instant{};
            if(clock_gettime(CLOCK_BOOTTIME,&instant)==0)
                emit({"boot_sync",{},now,Now(),instant.tv_sec*1000000LL+instant.tv_nsec/1000,0,ThreadNumber(),session});
            next_sync=now+1000000;
        }
#else
        (void)next_sync;
#endif
        if(final || rows>=4000000) {
            emit({final?"trace_end":"trace_limit",{},now,now,static_cast<int64_t>(rows),0,ThreadNumber(),session});
            recorder.active.store(false);break;
        }
        if(std::fflush(f)!=0 || std::ferror(f)){recorder.active.store(false);break;}
        std::this_thread::sleep_for(std::chrono::milliseconds(30));
    }
    std::fclose(f);
}
}

bool Begin(const char* directory,uint64_t session) noexcept {
    if(!directory || !*directory || !session)return false;
    std::lock_guard<std::mutex> guard(recorder.lifecycle);
    // One bounded recording per process. Session starts are separate markers.
    if(recorder.drain.joinable() || recorder.session.load())return false;
    char path[1024];
    int n=std::snprintf(path,sizeof(path),"%s/hv0-%s-%" PRIu64 ".csv",directory,module,session);
    if(n<=0 || size_t(n)>=sizeof(path))return false;
#if defined(_WIN32)
    FILE* f=nullptr;
    if(fopen_s(&f,path,"wb")!=0)return false;
#else
    FILE* f=std::fopen(path,"wb");
#endif
    if(!f)return false;
    recorder.session.store(session);recorder.active.store(true);
    try{recorder.drain=std::thread(Drain,f);}
    catch(...){recorder.active.store(false);std::fclose(f);return false;}
    return true;
}
void End() noexcept {recorder.Stop();}
void Write(const char* stage,Key key,int64_t value,int64_t aux,int64_t begin) noexcept {
    if(!recorder.active.load(std::memory_order_relaxed))return;
    const auto now=Now();
    recorder.producers.fetch_add(1);
    if(recorder.active.load()){
        thread_local const auto lane=recorder.next_lane.fetch_add(1)%32;
        thread_local const auto tid=ThreadNumber();
        recorder.lanes[lane].TryPush({stage,key,begin?begin:now,now,value,aux,
            tid,recorder.session.load(std::memory_order_relaxed),recorder.unity.load(std::memory_order_relaxed)});
    }
    recorder.producers.fetch_sub(1);
}

// Only the paired local diagnostic build has this entry. Codes are fixed
// so managed polling never allocates strings or mutates the public V1 tables.
#if defined(__ANDROID__)
extern "C" __attribute__((visibility("default"))) int HV_Stage0Begin(const char* path,uint64_t session) {
    return Begin(path,session)?1:0;
}
extern "C" __attribute__((visibility("default"))) int64_t HV_Stage0Mark(
    int code,int unity,int64_t begin,uint64_t source,uint64_t generation,int64_t frame,
    int64_t body,int64_t hand,int64_t slot,uint64_t version,int64_t value,int64_t aux) {
    if(!code)return Now();
    if(unity>=0)recorder.unity.store(unity,std::memory_order_relaxed);
    static const char* const labels[]={"","unity_update","poll_result","refresh_stats","result_event",
        "journal_copy","journal_progress","borrow","sample_complete","live_tick","live_ready","trace_stop",
        "raw_identity","body_track","sample_submit","unity_pause","unity_resume"};
    if(code>0 && size_t(code)<sizeof(labels)/sizeof(labels[0])){
        Key key{source,generation,0,0,frame,body,hand,slot,version};
        if(code==12){key.epoch=static_cast<uint64_t>(value);key.revision=aux;}
        Write(labels[code],key,value,aux,begin);
        if(code==11)recorder.active.store(false);
    }
    return 0;
}
#endif
} // namespace hvstage0
