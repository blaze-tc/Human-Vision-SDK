#pragma once
#include "core/frame_buffer.h"
#include <array>
namespace humanvision::runtime {
// Coordinator-owned. Eight rectangles divide the image into at most 17
// horizontal bands, each with at most nine gaps to black out.
class RegionMaskPlan {
public:
 bool Apply(FrameBuffer&,const HV_Rect*,uint32_t count,int64_t revision,std::string& error);
private:
 struct Gap { int begin,end; };
 struct Band { int top,bottom;std::array<Gap,9> gaps;int count; };
 std::array<Band,17> bands_{};
 std::array<HV_Rect,8> regions_{};
 int width_=0,height_=0,band_count_=0;
 uint32_t count_=0;
 int64_t revision_=0;
 void Build(int width,int height,const HV_Rect*,uint32_t count,int64_t revision);
};
bool MaskRegions(const HV_VideoFrame&,const HV_Rect*,uint32_t count,FrameBuffer&,std::string& error);
}
