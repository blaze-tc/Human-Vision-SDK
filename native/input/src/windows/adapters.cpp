#include "video.h"
#include <winternl.h>
#include <d3dkmthk.h>
#include <dxcore.h>
#include <sstream>
#include <iomanip>
extern "C" {
#include <libavutil/pixdesc.h>
}
namespace hvinput::winvideo {
namespace {
Kind Classify(LUID luid) {
    static HMODULE lib=LoadLibraryExW(L"dxcore.dll",nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32);
    using Create=HRESULT(WINAPI*)(REFIID,void**);
    auto create=lib?reinterpret_cast<Create>(GetProcAddress(lib,"DXCoreCreateAdapterFactory")):nullptr;
    ComPtr<IDXCoreAdapterFactory> factory;
    ComPtr<IDXCoreAdapter> adapter;
    bool integrated=false;
    if (create && SUCCEEDED(create(IID_PPV_ARGS(&factory))) &&
        SUCCEEDED(factory->GetAdapterByLuid(luid,IID_PPV_ARGS(&adapter))) &&
        SUCCEEDED(adapter->GetProperty(DXCoreAdapterProperty::IsIntegrated,&integrated)))
        return integrated?Kind::Integrated:Kind::Discrete;
    return Kind::Unknown;
}
std::string Identity(const DXGI_ADAPTER_DESC1& desc) {
    D3DKMT_OPENADAPTERFROMLUID open{};
    open.AdapterLuid=desc.AdapterLuid;
    if (D3DKMTOpenAdapterFromLuid(&open)<0) return {};
    wchar_t key[1024]{};
    UINT length=1024;
    D3DKMT_QUERY_PHYSICAL_ADAPTER_PNP_KEY pnp{};
    pnp.PnPKeyType=D3DKMT_PNP_KEY_HARDWARE;
    pnp.pDest=key;
    pnp.pCchDest=&length;
    D3DKMT_QUERYADAPTERINFO query{};
    query.hAdapter=open.hAdapter;
    query.Type=KMTQAITYPE_PHYSICALADAPTERPNPKEY;
    query.pPrivateDriverData=&pnp;
    query.PrivateDriverDataSize=sizeof(pnp);
    bool valid=D3DKMTQueryAdapterInfo(&query)>=0 && length<=1024 && key[0];
    D3DKMT_CLOSEADAPTER close{open.hAdapter};
    (void)D3DKMTCloseAdapter(&close);
    if (!valid) return {};
    // 只持久化本机设备实例的摘要。名称、显存、驱动版本、枚举顺序和会话 LUID 均不参与匹配。
    wchar_t host[MAX_COMPUTERNAME_LENGTH+1]{};
    DWORD count=MAX_COMPUTERNAME_LENGTH+1;
    if (!GetComputerNameW(host,&count)) return {};
    uint64_t hash=14695981039346656037ull;
    for (auto ch:std::wstring(host)+L"|"+std::wstring(key,wcsnlen(key,1024))) hash=(hash^ch)*1099511628211ull;
    std::ostringstream id;
    id<<"pnp1-"<<std::hex<<desc.VendorId<<"-"<<desc.DeviceId<<"-"<<desc.SubSysId<<"-"<<hash;
    return id.str();
}
bool Supports(ID3D11VideoDevice* video, GUID profile, DXGI_FORMAT format, UINT width, UINT height) {
    if (!video || !width || !height) return false;
    BOOL ok=FALSE;
    UINT count=0;
    D3D11_VIDEO_DECODER_DESC request{profile,width,height,format};
    return SUCCEEDED(video->CheckVideoDecoderFormat(&profile,format,&ok)) && ok &&
           SUCCEEDED(video->GetVideoDecoderConfigCount(&request,&count)) && count>0;
}
}
std::vector<Adapter> Adapters(ID3D11Device* renderer, const AVCodecParameters* codec) {
    ComPtr<IDXGIFactory1> factory;
    if (FAILED(CreateDXGIFactory1(IID_PPV_ARGS(&factory)))) return {};
    ComPtr<IDXGIDevice> graphics;
    ComPtr<IDXGIAdapter> adapter;
    DXGI_ADAPTER_DESC renderDesc{};
    bool known=renderer && SUCCEEDED(renderer->QueryInterface(IID_PPV_ARGS(&graphics))) &&
        SUCCEEDED(graphics->GetAdapter(&adapter)) && SUCCEEDED(adapter->GetDesc(&renderDesc));
    std::vector<Adapter> list;
    for (UINT n=0;;++n) {
        Adapter gpu{};
        if (FAILED(factory->EnumAdapters1(n,&gpu.dxgi))) break;
        auto& d=gpu.desc;
        if (FAILED(gpu.dxgi->GetDesc1(&d))) continue;
        char name[512]{};
        WideCharToMultiByte(CP_UTF8,0,d.Description,-1,name,sizeof(name),nullptr,nullptr);
        gpu.name=name;
        auto& dev=gpu.device;
        bool software=(d.Flags&DXGI_ADAPTER_FLAG_SOFTWARE)!=0;
        dev.id=software?"":Identity(d);
        dev.kind=software?Kind::Software:Classify(d.AdapterLuid);
        dev.same=known && !memcmp(&d.AdapterLuid,&renderDesc.AdapterLuid,sizeof(LUID));
        ComPtr<ID3D11Device> device;
        ComPtr<ID3D11VideoDevice> video;
        if (!software && SUCCEEDED(D3D11CreateDevice(gpu.dxgi.Get(),D3D_DRIVER_TYPE_UNKNOWN,nullptr,
                D3D11_CREATE_DEVICE_VIDEO_SUPPORT,nullptr,0,D3D11_SDK_VERSION,&device,nullptr,nullptr)))
            device.As(&video);
        UINT w=codec?codec->width:3840,h=codec?codec->height:2160;
        bool avc=Supports(video.Get(),D3D11_DECODER_PROFILE_H264_VLD_NOFGT,DXGI_FORMAT_NV12,w,h);
        bool hevc=Supports(video.Get(),D3D11_DECODER_PROFILE_HEVC_VLD_MAIN,DXGI_FORMAT_NV12,w,h);
        bool ten=Supports(video.Get(),D3D11_DECODER_PROFILE_HEVC_VLD_MAIN10,DXGI_FORMAT_P010,w,h);
        if (codec) {
            bool yuv8=codec->format==AV_PIX_FMT_YUV420P || codec->format==AV_PIX_FMT_YUVJ420P || codec->format==AV_PIX_FMT_NV12;
            int p=codec->profile;
            dev.supported=w<=4096 && h<=4096 && !(w%2 || h%2) &&
                ((codec->codec_id==AV_CODEC_ID_H264 && avc && yuv8 &&
                (p==AV_PROFILE_H264_CONSTRAINED_BASELINE || p==AV_PROFILE_H264_BASELINE ||
                 p==AV_PROFILE_H264_MAIN || p==AV_PROFILE_H264_HIGH)) ||
                 (codec->codec_id==AV_CODEC_ID_HEVC && ((p==AV_PROFILE_HEVC_MAIN && hevc && yuv8) ||
                 (p==AV_PROFILE_HEVC_MAIN_10 && ten && codec->format==AV_PIX_FMT_YUV420P10LE))));
        }
        LARGE_INTEGER version{};
        auto driver=gpu.dxgi->CheckInterfaceSupport(__uuidof(IDXGIDevice),&version);
        std::ostringstream desc;
        desc<<dev.id<<"\t"<<name<<"\t"<<int(dev.kind)<<"\t"<<(d.DedicatedVideoMemory>>20)<<"\t"<<(d.SharedSystemMemory>>20)
            <<"\t"<<(dev.same?"same":known?"other":"unknown")<<"\t"<<std::hex<<d.AdapterLuid.HighPart<<"-"<<d.AdapterLuid.LowPart
            <<std::dec<<"\t"<<avc<<"\t"<<hevc<<"\t"<<ten<<"\t";
        if (SUCCEEDED(driver)) desc<<(version.HighPart>>16)<<"."<<(version.HighPart&65535)<<"."<<(version.LowPart>>16)<<"."<<(version.LowPart&65535);
        else desc<<"unknown";
        gpu.summary=desc.str();
        list.push_back(std::move(gpu));
    }
    // 间接显示驱动可能为同一物理 PnP 实例再返回多个没有 DXCore 身份的渲染别名。
    // 只有物理实例完全相同且已有可核实的 DXCore 设备时才忽略别名，同型号不同实例保留。
    std::vector<std::string> knownDevices;
    for (auto& a:list) if (a.device.kind==Kind::Integrated || a.device.kind==Kind::Discrete)
        knownDevices.push_back(a.device.id);
    list.erase(std::remove_if(list.begin(),list.end(),[&](const Adapter& a) {
        return a.device.kind==Kind::Unknown && !a.device.id.empty() && !a.device.same &&
            std::find(knownDevices.begin(),knownDevices.end(),a.device.id)!=knownDevices.end();
    }),list.end());
    return list;
}
}
