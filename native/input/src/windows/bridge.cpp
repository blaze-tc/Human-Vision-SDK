#include "video.h"
#include "input_dimensions.h"
#include <IUnityGraphics.h>
#include <IUnityGraphicsD3D11.h>
#include <unordered_map>
#include <sstream>
#include <cstring>
namespace hvinput::winvideo {
namespace {
std::mutex registry;
ComPtr<ID3D11Device> unity;
IUnityInterfaces* interfaces=nullptr;
std::unordered_map<uint64_t,std::shared_ptr<Video>> sessions;
std::unordered_map<int,std::shared_ptr<Surface>> leases;
int nextLease=0;
void UNITY_INTERFACE_API DeviceEvent(UnityGfxDeviceEventType type) {
    std::lock_guard<std::mutex> lock(registry);
    unity.Reset();
    if (type==kUnityGfxDeviceEventInitialize || type==kUnityGfxDeviceEventAfterReset) {
        auto* graphics=interfaces->Get<IUnityGraphics>();
        if (graphics && graphics->GetRenderer()==kUnityGfxRendererD3D11) {
            auto* d3d=interfaces->Get<IUnityGraphicsD3D11>();
            if (d3d) unity=d3d->GetDevice();
        }
    } else {
        for (auto& entry:sessions) entry.second->transportFailed=true;
        leases.clear();
    }
}
std::shared_ptr<Video> Find(uint64_t id) {
    std::lock_guard<std::mutex> lock(registry);
    auto it=sessions.find(id);
    return it==sessions.end()?nullptr:it->second;
}
// 只在渲染线程向 Unity 队列追加完成查询。退休中的槽位跨帧保留，绝不等待 GPU。
void UNITY_INTERFACE_API RetireLease(int id) {
    std::lock_guard<std::mutex> lock(registry);
    if (!unity) return;
    ComPtr<ID3D11DeviceContext> context;
    unity->GetImmediateContext(&context);
    for (auto it=leases.begin();it!=leases.end();) {
        auto& surface=*it->second;
        if (it->first!=id && surface.state!=Surface::Retiring) {++it;continue;}
        auto session=sessions.find(surface.frame.session);
        if (session==sessions.end()) {
            // 会话已关闭，不再复用，剩余 GPU 工作由 D3D 持有。
            it=leases.erase(it);
            continue;
        }
        if (surface.state==Surface::Leased) {
            context->End(surface.sampled.Get());
            surface.state=Surface::Retiring;
            ++it;
            continue;
        }
        // 空闲渲染队列也要允许驱动提交事件。只查询一次，未完成留到下帧。
        BOOL complete=FALSE;
        HRESULT done=context->GetData(surface.sampled.Get(),&complete,sizeof(complete),0);
        if (done==S_FALSE) {++session->second->delayed;++it;continue;}
        if (done==S_OK) {
            ++session->second->completed;
            surface.state=Surface::Idle;
        } else session->second->transportFailed=true;
        it=leases.erase(it);
    }
}
int Text(const std::string& str,char* buffer,uint32_t capacity) {
    if (!buffer || capacity<=str.size()) return HV_INPUT_BUFFER_TOO_SMALL;
    memcpy(buffer,str.c_str(),str.size()+1);
    return 0;
}
}
ComPtr<ID3D11Device> Renderer() {
    std::lock_guard<std::mutex> lock(registry);
    return unity;
}
bool Bind(Session& session) {
    // 旧控制器只转交不含凭据的一次性本地引用。解析失败时拒绝，永不将该引用发送至网络。
    const std::string prefix="rtsp://hv-input.invalid/";
    if (session.url.compare(0,prefix.size(),prefix)!=0) return false;
    auto v=Find(std::stoull(session.url.substr(prefix.size())));
    if (!v) return false;
    std::lock_guard<std::mutex> lock(v->gate);
    if (v->closed || v->owner || v->url.empty()) return false;
    session.url=std::move(v->url);
    v->owner=&session;
    session.video=v;
    return true;
}
void Detach(Session& session) {
    auto v=session.video;
    if (v) {
        std::lock_guard<std::mutex> lock(v->gate);
        v->owner=nullptr;
    }
}
int Video::Read(uint64_t after,HVW_FrameV1& out,void* cpu,uint32_t capacity,bool bottomUp,bool texture) {
    std::unique_lock<std::mutex> lock(gate,std::try_to_lock);
    if (!lock || !owner || closed || owner->state!=HV_INPUT_STREAMING) return HV_INPUT_NO_FRAME;
    if (compatibility) {
        std::unique_lock<std::mutex> image(owner->mutex,std::try_to_lock);
        if (!image || owner->latest.empty() || owner->info.sequence<=after) return HV_INPUT_NO_FRAME;
        const auto& meta=owner->info;
        out={sizeof(out),1,meta.width,meta.height,token,meta.generation,meta.sequence,meta.decoded_timestamp_us,
            meta.presentation_timestamp_us,NowUs()-meta.decoded_timestamp_us,nullptr,0,meta.rgba_bytes};
        if (!cpu || capacity<meta.rgba_bytes) return HV_INPUT_BUFFER_TOO_SMALL;
        auto begin=NowUs();
        if (bottomUp) {
            auto* dst=static_cast<uint8_t*>(cpu);
            for (uint32_t y=0;y<meta.height;++y)
                memcpy(dst+size_t(meta.height-y-1)*meta.stride_bytes,
                    owner->latest.data()+size_t(y)*meta.stride_bytes,meta.stride_bytes);
        } else memcpy(cpu,owner->latest.data(),meta.rgba_bytes);
        cpuBytes+=meta.rgba_bytes; cpuUs+=NowUs()-begin;
        ++delivered;
        return 0;
    }
    std::shared_ptr<Surface> best;
    for (auto& surface:pool) {
        if (!surface || surface->state!=Surface::Ready || surface->frame.generation!=generation ||
            surface->frame.sequence<=after) continue;
        if (!best || best->frame.sequence<surface->frame.sequence) best=surface;
    }
    if (!best) return HV_INPUT_NO_FRAME;
    best->state=Surface::Leased;
    auto pending=selected.find("event-pending");
    if (pending!=std::string::npos) selected.replace(pending,13,"event-shared");
    out=best->frame; out.age_us=NowUs()-out.decoded_us;
    if (texture) out.view=best->imported.Get();
    {
        std::lock_guard<std::mutex> guard(registry);
        if (leases.size()>=128) {
            best->state=Surface::Idle;
            transportFailed=true; return HV_INPUT_ERROR;
        }
        do {nextLease=nextLease==INT_MAX?1:nextLease+1;} while (leases.count(nextLease));
        leases.emplace(nextLease,best); out.lease=nextLease;
    }
    ++delivered;
    return 0;
}
std::string Video::Status() {
    std::lock_guard<std::mutex> lock(gate);
    size_t depth=0,held=0;
    uint64_t bytes=0;
    for (const auto& item:pool) if (item) {
        depth+=item->state==Surface::Ready; held+=item->state==Surface::Leased;
        bytes+=uint64_t(item->frame.width)*item->frame.height*4;
    }
    std::ostringstream s;
    s<<"[HVWin] session="<<token<<" mode="<<int(mode)<<" preferred="<<preferred<<" allow="<<fallback
     <<" requested_share="<<sharing<<" "<<selected<<" "<<stream<<" packets="<<packets<<" decoded="<<frames
     <<" hw_frames="<<hardware<<" generation="<<generation<<" frame="<<sequence<<" decoded_us="<<timestamp
     <<" gpu_published="<<published<<" delivered="<<delivered<<" slots_bytes="<<bytes<<" ready="<<depth
     <<" held="<<held<<" no_slot="<<busy<<" superseded="<<stale<<" producer_busy="<<waits
     <<" renderer_completed="<<completed<<" pending_polls="<<delayed
     <<" layout="<<layout<<" gpu_copy_bytes="<<gpuBytes<<" dispatch_cpu_us="<<dispatchUs<<" conversions="<<converted
     <<" analysis_readback_bytes="<<readbackBytes<<" readback_us="<<readbackUs
     <<" preview_cpu_bytes="<<cpuBytes<<" preview_cpu_us="<<cpuUs
     <<" reason="<<(failure.empty()?"none":failure);
    return s.str();
}
}
using namespace hvinput::winvideo;
extern "C" {
void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginLoad(IUnityInterfaces* api) {
    interfaces=api;
    auto* graphics=api->Get<IUnityGraphics>();
    if (graphics) graphics->RegisterDeviceEventCallback(DeviceEvent);
    DeviceEvent(kUnityGfxDeviceEventInitialize);
}
void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginUnload() {
    if (interfaces) if (auto* g=interfaces->Get<IUnityGraphics>()) g->UnregisterDeviceEventCallback(DeviceEvent);
    DeviceEvent(kUnityGfxDeviceEventShutdown);
    interfaces=nullptr;
}
int HVW_ModuleV1(void* path,uint32_t length) {
    HMODULE module=nullptr;
    if (!path || !GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
        reinterpret_cast<LPCWSTR>(&HVW_ModuleV1),&module)) return -1;
    DWORD count=GetModuleFileNameW(module,static_cast<wchar_t*>(path),length);
    return count && count<length ? 0:-1;
}
int HVW_EnumerateV1(char* text,uint32_t capacity) try {
    std::string list;
    for (auto& gpu:Adapters(Renderer().Get(),nullptr)) list+=gpu.summary+"\n";
    return Text(list,text,capacity);
} catch (...) {return HV_INPUT_ERROR;}
uint32_t HVW_CapabilitiesV1() { return 31; }
int HVW_CreateV1(const HVW_ConfigV1* request) { return HVW_CreateUnityV1(request,0); }
int HVW_CreateUnityV1(const HVW_ConfigV1* request,uint32_t layout) try {
    if (layout>2) return HV_INPUT_INVALID;
    if (!request || request->size!=sizeof(*request) || request->version!=1 || !request->session ||
        request->mode<1 || request->mode>4 || !request->url || strncmp(request->url,"rtsp://",7) ||
        !hvinput::ValidInputBounds(request->max_width,request->max_height)) return HV_INPUT_INVALID;
    auto video=std::make_shared<Video>();
    video->layout=layout;
    video->mode=Mode(request->mode); video->token=request->session;
    video->fallback=request->fallback!=0; video->sharing=request->shared!=0;
    video->preview=request->preview!=0; video->maxWidth=request->max_width; video->maxHeight=request->max_height;
    video->url=request->url;
    if (request->adapter_id) video->preferred=request->adapter_id;
    if (video->preferred.size()>128 || video->preferred.find_first_not_of("0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ-_")!=std::string::npos)
        return HV_INPUT_INVALID;
    std::lock_guard<std::mutex> lock(registry);
    if (sessions.size()>=16 || !sessions.emplace(video->token,video).second) return HV_INPUT_BUSY;
    return 0;
} catch (...) {return HV_INPUT_ERROR;}
void HVW_CloseV1(uint64_t token) {
    std::lock_guard<std::mutex> lock(registry);
    auto it=sessions.find(token);
    if (it!=sessions.end()) { it->second->closed=true; sessions.erase(it); }
    for (auto p=leases.begin();p!=leases.end();) {
        if (p->second->frame.session==token && p->second->state==Surface::Retiring) p=leases.erase(p);
        else ++p;
    }
}
int HVW_ReadV1(uint64_t token,uint64_t after,HVW_FrameV1* out,void* cpu,uint32_t capacity) try {
    auto v=Find(token);
    if (!v || !out || out->version!=1 || out->size!=sizeof(*out)) return HV_INPUT_INVALID;
    return v->Read(after,*out,cpu,capacity);
} catch (...) {return HV_INPUT_ERROR;}
void HVW_MatchV1(uint64_t token,int enabled) {
    if (auto v=Find(token)) v->full=enabled!=0;
}
int HVW_ReadUnityV1(uint64_t token,uint64_t after,HVW_FrameV1* out,void* cpu,uint32_t capacity) try {
    auto v=Find(token);
    if (!v || !out || out->version!=1 || out->size!=sizeof(*out)) return HV_INPUT_INVALID;
    return v->Read(after,*out,cpu,capacity,true);
} catch (...) {return HV_INPUT_ERROR;}
int HVW_ReadUnityTextureV1(uint64_t token,uint64_t after,HVW_FrameV1* out,void* cpu,uint32_t capacity) try {
    auto v=Find(token);
    if (!v || !out || out->version!=1 || out->size!=sizeof(*out)) return HV_INPUT_INVALID;
    return v->Read(after,*out,cpu,capacity,true,true);
} catch (...) {return HV_INPUT_ERROR;}
void HVW_ReportImportFailureV1(uint64_t token) {
    if (auto v=Find(token)) v->transportFailed=true;
}
int HVW_StatusV1(uint64_t token,char* text,uint32_t capacity) try {
    auto v=Find(token);
    return v?Text(v->Status(),text,capacity):HV_INPUT_INVALID;
} catch (...) {return HV_INPUT_ERROR;}
void* HVW_RetireEventV1() {return reinterpret_cast<void*>(&RetireLease);}
}
