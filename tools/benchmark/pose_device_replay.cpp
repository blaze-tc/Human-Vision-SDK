// Device C ABI probe. Wait only in this command-line harness, never on a Unity render thread.
// Supply the same 960x540 RGB24 evidence file used by pose_runtime_replay.py.
#include "humanvision/humanvision_v2.h"
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <fstream>
#include <stdexcept>
#include <string>
#include <thread>
#include <chrono>
#include <vector>
#include <sys/resource.h>

namespace {
constexpr int kBytes = 960 * 540 * 3;
struct Session {
    HV_RuntimeHandle h{};
    ~Session() { if (h) HV_RuntimeDestroy(h); }
};
long long CpuUs() {
    struct rusage info{};
    if (getrusage(RUSAGE_SELF, &info) != 0) throw std::runtime_error("getrusage failed");
    return (info.ru_utime.tv_sec + info.ru_stime.tv_sec) * 1000000LL +
            info.ru_utime.tv_usec + info.ru_stime.tv_usec;
}

void Run(const char* root, const std::vector<unsigned char>& rgb, int flag, int run, int interval_ms) {
    Session owner;
    const auto profile = "android-cpu-nohands#bench=" + std::to_string(flag);
    HV_RuntimeConfigV1 cfg{sizeof(cfg),HV_API_VERSION_040,root,profile.c_str(),4,0};
    char buf[8192]{};
    if (HV_RuntimeCreate(&cfg,&owner.h,buf,sizeof(buf)) != HV_OK)
        throw std::runtime_error(buf);
    const int n = static_cast<int>(rgb.size() / kBytes);
    HV_CanonicalBodyV1 bodies[HV_MAX_PEOPLE]{};
    HV_RuntimeStatsV1 stats{sizeof(stats),HV_API_VERSION_040};
    int64_t before = 0;
    for (int i = 0; i < n * 3; ++i) {
        const int64_t due = before + 1000*interval_ms;
        std::this_thread::sleep_for(std::chrono::microseconds(due-HV_RuntimeClockUs()));
        uint32_t count = 0;
        const auto cpu = CpuUs();
        before = HV_RuntimeClockUs();
        HV_VideoFrame f{sizeof(f),960,540,960*3,HV_PIXEL_RGB24,i+1,before,
                        rgb.data() + (i%n)*kBytes,kBytes};
        if (HV_RuntimeSubmit(owner.h,&f) != HV_OK) throw std::runtime_error("Submit failed");
        const auto submitted = HV_RuntimeClockUs();
        while (stats.source_frame_id != f.frame_id) {
            if (HV_RuntimeCopy(owner.h,0,bodies,HV_MAX_PEOPLE,&count,&stats) != HV_OK)
                throw std::runtime_error("Copy failed");
            if (HV_RuntimeClockUs()-before > 8000000) {
                HV_RuntimeGetError(owner.h,buf,sizeof(buf));
                throw std::runtime_error(std::string("Timeout ") + buf);
            }
            if (stats.source_frame_id != f.frame_id)
                std::this_thread::sleep_for(std::chrono::microseconds(400));
        }
        const auto end = HV_RuntimeClockUs();
        const auto spent = CpuUs()-cpu;
        if (stats.body_sequence != f.frame_id || stats.source_timestamp_us != before ||
            stats.dropped_frames || count > 4) throw std::runtime_error("Stale result");
        if (i < n) continue;
        uint64_t hash = 14695981039346656037ULL;
        auto mix = [&hash](const auto& field) {
            const auto* b = reinterpret_cast<const unsigned char*>(&field);
            for (size_t k = 0; k < sizeof(field); ++k) hash = (hash ^ b[k]) * 1099511628211ULL;
        };
        for (uint32_t j = 0; j < count; ++j) {
            const auto& b = bodies[j];
            if (b.source_frame_id != f.frame_id || b.observation_timestamp_us != before)
                throw std::runtime_error("Held body");
            for (const auto& pt : b.joints) {
                mix(pt.x_px); mix(pt.y_px); mix(pt.confidence); mix(pt.valid);
            }
        }
        std::printf("%d,%d,%d,%u,%.4f,%.4f,%.4f,%.4f,%.4f,%.4f,%016llx\n",run,flag,i,count,
                    (submitted-before)/1000.,stats.preprocess_ms,stats.inference_ms,stats.postprocess_ms,
                    (end-before)/1000.,spent/1000.,static_cast<unsigned long long>(hash));
    }
    if (HV_RuntimeGetDiagnostics(owner.h,buf,sizeof(buf)) != HV_OK) throw std::runtime_error("Diagnostics failed");
    const std::string diag = buf;
    std::fprintf(stderr,"Run %d\n%s\n",run,buf);
    if (diag.find("\nActual backend=CPU\n")==std::string::npos ||
        diag.find("\nPoseLab="+std::to_string(flag)+",")==std::string::npos ||
        diag.find("\nPoseCalls="+std::to_string(n*3)+"\n")==std::string::npos)
        throw std::runtime_error("Missing CPU or observation counters");
}
}

int main(int argc,char** argv) {
    try {
        if (argc<3 || argc>4) throw std::runtime_error("Expected runtime root, RGB24 frames, optional interval in ms");
        const int interval = argc==4 ? std::stoi(argv[3]) : 50;
        if (interval < 40 || interval > 500) throw std::runtime_error("Use 40 to 500 ms interval");
        std::ifstream in(argv[2],std::ios::binary|std::ios::ate);
        const auto size = static_cast<std::streamoff>(in.tellg());
        if (size <= 0 || size % kBytes || size > 64*kBytes) throw std::runtime_error("Need 1-64 RGB24 frames");
        std::vector<unsigned char> rgb(static_cast<size_t>(size));
        if (!in.seekg(0).read(reinterpret_cast<char*>(rgb.data()),size)) throw std::runtime_error("Read failed");
        std::puts("run,flags,index,people,submit_ms,pre_ms,infer_ms,post_ms,observe_ms,cpu_ms,digest");
        int run = 0;
        for (const int flag : {1,25,25,1}) Run(argv[1],rgb,flag,++run,interval);
        return 0;
    } catch (const std::exception& e) {
        std::fprintf(stderr,"Probe rejected: %s\n",e.what());
        return 1;
    }
}
