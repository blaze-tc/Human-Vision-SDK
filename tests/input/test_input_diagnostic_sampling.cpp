#include <cstdio>
#include <fstream>
#include <string>
#include <thread>
#include <chrono>
#include "../../native/diagnostics/stage0_trace.h"

static bool TraceOverflowDoesNotBlock() {
    hvstage0::Ring<8> ring;
    hvstage0::Event row{};
    for (int i=0;i<8;++i) {
        row.key.frame=i;
        if(!ring.TryPush(row))return false;
    }
    if(ring.TryPush(row) || ring.Lost()!=1)return false;
    for(int i=0;i<8;++i)if(!ring.Pop(row)||row.key.frame!=i)return false;
    std::thread writers[4];
    for(auto& thread:writers) thread=std::thread([&] {
        for(int i=0;i<1000;++i) {
            hvstage0::Event item{};item.key.frame=i;item.value=i*2;
            ring.TryPush(item);
        }
    });
    for(auto& thread:writers)thread.join();
    int read=0;
    while(ring.Pop(row)){if(row.key.frame*2!=row.value)return false;++read;}
    return read==8 && read+ring.Lost()==4001 && ring.TryPush(row) && ring.Pop(row);
}
// A real flush, including idle time and shutdown. Keep evidence in the test build.
static bool TraceStopsAndDrains() {
    const auto run=static_cast<uint64_t>(hvstage0::Now());
    const auto name="hv0-input-"+std::to_string(run)+".csv";
    if(hvstage0::Begin("",run)||hvstage0::Begin(".",0)||!hvstage0::Begin(".",run))return false;
    hvstage0::Write("test_image",hvstage0::Image(4,19,2,7),31,41);
    std::thread worker([]{hvstage0::Write("test_worker");});
    worker.join();
    std::this_thread::sleep_for(std::chrono::milliseconds(40));
    hvstage0::End();
    hvstage0::Write("after_stop");
    hvstage0::End();
    if(hvstage0::Begin(".",run))return false;
    std::ifstream f(name);
    std::string row;
    int count=0,images=0,workers=0,ends=0,losses=0;
    while(std::getline(f,row)){
        ++count;
        if(row.find(",test_image,"+std::to_string(run)+",0,4,0,0,19,0,0,-1,2,7,31,41")!=std::string::npos)++images;
        if(row.find(",test_worker,")!=std::string::npos)++workers;
        if(row.find(",trace_end,")!=std::string::npos)++ends;
        if(row.find(",trace_lost,")!=std::string::npos)++losses;
    }
    return count==5 && images==1 && workers==1 && ends==1 && losses==1;
}
#if __has_include("input_diagnostic_sampling.h")
#include "input_diagnostic_sampling.h"
#endif

int main() {
#if !__has_include("input_diagnostic_sampling.h")
    std::puts("FAIL missing bounded production input diagnostic policy");
    return 1;
#else
    if(!TraceOverflowDoesNotBlock())return 6;
    if(!TraceStopsAndDrains())return 7;
    unsigned logged = 0;
    for (uint64_t frame = 1; frame <= 10000; ++frame) {
        const bool selected = hvinput::ShouldLogInputFrame(frame, false);
        if (selected) ++logged;
        if (selected != (frame <= 3 || frame % 64 == 0)) return 2;
        if (!hvinput::ShouldLogInputFrame(frame, true)) return 3; // Private qualification keeps full proof.
    }
    if (logged != 159 || hvinput::ShouldLogInputFrame(0, false)) return 4;
    if (!hvinput::ShouldLogInputFrame(UINT64_MAX - 63, false)) return 5;
    std::printf("PASS 10000 production frames -> %u details; diagnostic gate retains every frame\n", logged);
    return 0;
#endif
}
