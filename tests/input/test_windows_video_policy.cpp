#include "windows/video_policy.h"
#include <cstdio>
using namespace hvinput::winvideo;
#define CHECK(x) do { if (!(x)) { std::fprintf(stderr, "failed line %d: %s\n", __LINE__, #x); return 1; } } while (0)
int main() {
    Device d{"D", Kind::Discrete, true, true}, i{"I", Kind::Integrated, true, false};
    Device off{"O", Kind::Software, true, true}, no{"N", Kind::Discrete, false, true};
    auto order = [](std::vector<Device> devices, Mode mode, bool fallback = true, bool sharing = true, std::string id = "") {
        std::string result;
        for (auto choice : Rank(devices, mode, fallback, sharing, id)) {
            result += choice.index < 0 ? "CPU" : devices[choice.index].id + (choice.shared ? "+" : "-");
        }
        return result;
    };
    CHECK(order({off,no},Mode::Auto)=="CPU");
    CHECK(order({off,no},Mode::Auto,false)=="");
    CHECK(order({i},Mode::Auto)=="I-CPU");
    i.same = true;
    CHECK(order({i},Mode::Auto)=="I+I-CPU");
    CHECK(order({i,d},Mode::Auto,false)=="D+");
    CHECK(order({d,i},Mode::Auto)=="D+I+D-I-CPU");
    CHECK(order({i},Mode::Discrete,false)=="");
    CHECK(order({d},Mode::Integrated,false)=="");
    CHECK(order({d},Mode::Integrated)=="D+D-CPU");
    CHECK(order({d,i},Mode::Integrated,false)=="I+");
    CHECK(order({d,i},Mode::Manual,false,true,"I")=="I+");
    CHECK(order({i,d},Mode::Manual,false,true,"I")=="I+");
    CHECK(order({d,i},Mode::Manual,false,true,"gone")=="");
    CHECK(order({d,d},Mode::Manual,false,true,"D")=="");
    CHECK(order({d,i},Mode::Manual,true,true,"gone")=="D+I+D-I-CPU");
    i.same=false;
    CHECK(order({d,i},Mode::Integrated)=="I-D+D-CPU");
    CHECK(order({d,i},Mode::Manual,false,true,"I")=="");
    CHECK(order({d,i},Mode::Manual,false,false,"I")=="I-");
    CHECK(order({d,i},Mode::Manual,true,true,"I")=="I-D+D-CPU");
    CHECK(order({d,i},Mode::Auto,false,false)=="D-");
    CHECK(order({d,i},Mode::Cpu,false)=="CPU");
    CHECK(order({d,i},Mode::Legacy)=="CPU");
    CHECK(order({d,i},Mode::Auto)=="D+D-I-CPU");
    std::puts("PASS Windows video policy");
}
