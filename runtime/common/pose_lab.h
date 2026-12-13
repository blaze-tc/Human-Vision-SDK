#pragma once
#include <chrono>
#include <cstdint>
#include <string>
#include <string_view>
#include <ostream>

namespace humanvision::runtime::detail {
// Session-local opt-in. Never passed to filesystem lookup, model hash validation
// or the public ABI as new fields. Managed profile identity stays canonical.
struct PoseLab {
    std::string profile;
    int mode=0;
    static std::string_view Base(std::string_view id) noexcept {return id.substr(0,id.find("#bench="));}
    bool Parse(const std::string& id) {
        profile=Base(id);mode=0;
        if(profile==id)return true;
        auto suffix=std::string_view(id).substr(profile.size()+7);
        if(profile.empty()||suffix.empty()||suffix.size()>3)return false;
        for(char c:suffix){if(c<'0'||c>'9')return false;mode=10*mode+(c-'0');}
        return mode>0 && mode<192 && (mode&6)!=6;
    }
    bool Monitor() const noexcept {return (mode&1)!=0;}
    int CoreMask() const noexcept {
        constexpr int masks[]={7,0,1,2,4,7};
        return mode>=0&&mode<192 ? masks[mode>>5] : -1;
    }
    bool Allowed(std::string_view pipeline) const noexcept {
        if(!mode)return true;
        if(pipeline=="pipeline.yolo.pose")return !(mode&~23);
        if(pipeline=="pipeline.yolo.cpu"||pipeline=="pipeline.yolo.desktop")return !(mode&~25);
        if(pipeline=="pipeline.yolo.tensor")return !(mode&14);
        return false;
    }
};

// Durations follow one completed frame, even when workers run out of order.
// Unavailable stages stay negative, avoiding false zeroes in a report.
struct PoseSlice {
    int64_t begin=0, prep=-1, execute=-1, copy=-1, transfer=-1, nms=-1, decode=-1, filter=-1;
    bool ordered=false;
    static int64_t Now() noexcept {
        return std::chrono::duration_cast<std::chrono::microseconds>(
            std::chrono::steady_clock::now().time_since_epoch()).count();
    }
    void Start(int flags) noexcept {
        *this={};ordered=(flags&16)!=0;
        if(flags&1)begin=Now();
    }
    int64_t Mark() const noexcept {return begin?Now():0;}
};
inline thread_local PoseSlice pose_slice;

struct PoseTotals {
    enum Stage {Prepare,Execute,Copy,Transfer,Decode,Nms,Track,Filter,Queue,EndToEnd,Count};
    int64_t sums[Count]{},samples[Count]{};
    void Add(Stage index,int64_t us) noexcept {
        if(us>=0){sums[index]+=us;++samples[index];}
    }
    void Observe(const PoseSlice& f,int64_t start,int64_t capture,int64_t submitted) noexcept {
        if(!f.begin)return;
        const auto end=PoseSlice::Now();
        Add(Prepare,f.prep);Add(Execute,f.execute);Add(Copy,f.copy);Add(Transfer,f.transfer);
        Add(Decode,f.decode);Add(Nms,f.nms);
        Add(Filter,pose_slice.filter);Add(Track,end-start-(pose_slice.filter>0?pose_slice.filter:0));
        if(submitted>0&&submitted<=f.begin)Add(Queue,f.begin-submitted);
        if(capture>0&&capture<=f.begin)Add(EndToEnd,end-capture);
        pose_slice={};
    }
    void Write(std::ostream& stream,int mode) const {
        if(!mode)return;
        stream<<"\nPoseLab="<<mode;
        for(int i=0;i<Count;++i)stream<<','<<sums[i]<<','<<samples[i];
    }
};
} // namespace humanvision::runtime::detail
