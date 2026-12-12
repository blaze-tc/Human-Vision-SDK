#include "services/region_mask.h"
#include <algorithm>
#include <cstring>
#include <cmath>
namespace humanvision::runtime {
namespace {
// Binary search uses exactly the reference pixel-centre comparison, including
// float rounding at an edge. Computing ceil(edge * width - .5) can differ.
int FirstPixel(int extent,float edge) {
 int lo=0,hi=extent;
 while(lo<hi){
  const int mid=lo+(hi-lo)/2;
  if((mid+.5F)/extent<edge)lo=mid+1;
  else hi=mid;
 }
 return lo;
}
}
void RegionMaskPlan::Build(int width,int height,const HV_Rect* regions,uint32_t count,int64_t revision) {
 struct Rect {int left,right,top,bottom;};
 std::array<Rect,8> boxes{};
 std::array<int,18> edges{0,height};
 for(uint32_t i=0;i<count;++i){
  const auto r=regions[i];
  boxes[i]={FirstPixel(width,r.x),FirstPixel(width,r.x+r.width),
            FirstPixel(height,r.y),FirstPixel(height,r.y+r.height)};
  edges[2*i+2]=boxes[i].top;edges[2*i+3]=boxes[i].bottom;
 }
 std::sort(boxes.begin(),boxes.begin()+count,[](const Rect& a,const Rect& b){return a.left<b.left;});
 const auto end=edges.begin()+2*count+2;
 std::sort(edges.begin(),end);
 band_count_=0;
 for(auto it=edges.begin()+1;it!=end;++it){
  if(*it==it[-1])continue;
  auto& band=bands_[band_count_++];
  band.top=it[-1];band.bottom=*it;band.count=0;
  int x=0;
  for(uint32_t i=0;i<count;++i){
   const auto& box=boxes[i];
   if(band.top<box.top||band.top>=box.bottom||box.left>=box.right)continue;
   if(x<box.left)band.gaps[band.count++]={x,box.left};
   x=std::max(x,box.right);
  }
  if(x<width)band.gaps[band.count++]={x,width};
 }
 width_=width;height_=height;revision_=revision;count_=count;
 std::copy_n(regions,count,regions_.begin());
}
bool RegionMaskPlan::Apply(FrameBuffer& owned,const HV_Rect* regions,uint32_t count,int64_t revision,std::string& error) {
 const auto frame=owned.View();
 if(ValidateVideoFrame(&frame,error)!=HV_OK)return false;
 if(!count)return true;
 if(count>regions_.size()||!regions){error="Invalid region count";return false;}
 if(count!=count_||revision!=revision_||frame.width!=width_||frame.height!=height_||
    std::memcmp(regions,regions_.data(),count*sizeof(HV_Rect))!=0){
  for(uint32_t i=0;i<count;++i){
   const auto r=regions[i];
   if(!std::isfinite(r.x)||!std::isfinite(r.y)||!std::isfinite(r.width)||!std::isfinite(r.height)||r.width<0||r.height<0){
    error="Invalid region rectangle";return false;
   }
  }
  Build(frame.width,frame.height,regions,count,revision);
 }
 const int bpp=BytesPerPixel(frame.pixel_format);
 for(int k=0;k<band_count_;++k){
  const auto& band=bands_[k];if(!band.count)continue;
  for(int y=band.top;y<band.bottom;++y){
   auto* row=owned.bytes.data()+size_t(y)*frame.stride_bytes;
   for(int j=0;j<band.count;++j){
    const auto gap=band.gaps[j];auto* p=row+gap.begin*bpp;
    if(bpp==3)std::memset(p,0,size_t(gap.end-gap.begin)*3);
    else for(int x=gap.begin;x<gap.end;++x,p+=4)p[0]=p[1]=p[2]=0;
   }
  }
 }
 return true;
}
bool MaskRegions(const HV_VideoFrame& source,const HV_Rect* regions,uint32_t count,FrameBuffer& out,std::string& error){
 if(count>8||(count&&!regions)){error="Invalid region count";return false;}
 if(ValidateVideoFrame(&source,error)!=HV_OK)return false;
 for(uint32_t i=0;i<count;++i){auto r=regions[i];if(!std::isfinite(r.x)||!std::isfinite(r.y)||!std::isfinite(r.width)||!std::isfinite(r.height)||r.width<0||r.height<0){error="Invalid region rectangle";return false;}}
 out.width=source.width;out.height=source.height;out.stride_bytes=source.stride_bytes;out.pixel_format=source.pixel_format;out.frame_id=source.frame_id;out.timestamp_us=source.timestamp_us;out.bytes.resize(source.data_bytes);std::memcpy(out.bytes.data(),source.data,source.data_bytes);
 if(!count)return true;const int bpp=BytesPerPixel(source.pixel_format);
 for(int y=0;y<source.height;++y)for(int x=0;x<source.width;++x){bool keep=false;float nx=(x+.5F)/source.width,ny=(y+.5F)/source.height;
  for(uint32_t i=0;i<count&&!keep;++i){auto r=regions[i];keep=nx>=r.x&&ny>=r.y&&nx<r.x+r.width&&ny<r.y+r.height;}
  if(!keep){auto* p=out.bytes.data()+size_t(y)*source.stride_bytes+size_t(x)*bpp;p[0]=p[1]=p[2]=0;}
 }
 return true;
}
}
