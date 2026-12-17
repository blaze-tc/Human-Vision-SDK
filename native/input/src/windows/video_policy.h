#pragma once
#include <algorithm>
#include <string>
#include <vector>
namespace hvinput::winvideo {
enum class Mode { Legacy, Auto, Discrete, Integrated, Manual, Cpu };
enum class Kind { Unknown, Discrete, Integrated, Software };
struct Device {
    std::string id;
    Kind kind;
    bool supported, same;
};
struct Choice {
    int index;
    bool shared;
};
inline std::vector<Choice> Rank(const std::vector<Device>& devices, Mode mode,
                                bool fallback, bool sharing, const std::string& preferred) {
    if (mode == Mode::Legacy || mode == Mode::Cpu) return {{-1,false}};
    std::vector<Choice> choices;
    int manual = -1;
    for (int n=0; n<int(devices.size()); ++n) {
        if (!preferred.empty() && devices[n].id == preferred) manual = manual == -1 ? n : -2;
    }
    const bool prefer = mode == Mode::Discrete || mode == Mode::Integrated;
    const Kind first = mode == Mode::Integrated ? Kind::Integrated : Kind::Discrete;
    for (int n=0; n<int(devices.size()); ++n) {
        const auto& gpu = devices[n];
        if (!gpu.supported || gpu.kind == Kind::Software) continue;
        if (!fallback && ((mode == Mode::Manual && n != manual) || (prefer && gpu.kind != first))) continue;
        if (sharing && gpu.same) choices.push_back({n,true});
        if (!sharing || fallback) choices.push_back({n,false});
    }
    auto cost = [&](Choice c) {
        const auto& d = devices[c.index];
        const int type = d.kind == first ? 0 : d.kind == Kind::Unknown ? 2 : 1;
        const int manualPenalty = mode == Mode::Manual && c.index != manual ? 100 : 0;
        return manualPenalty + (prefer ? type*10 + !c.shared*2 + !d.same :
                                !c.shared*10 + type*2 + !d.same);
    };
    std::stable_sort(choices.begin(),choices.end(),[&](Choice a, Choice b){return cost(a)<cost(b);});
    if (!fallback && mode == Mode::Auto && choices.size()>1) choices.resize(1);
    if (fallback) choices.push_back({-1,false});
    return choices;
}
}
