#include "humanvision_winvideo.h"
#include <d3d11.h>
#include <wrl/client.h>
#include <IUnityGraphics.h>
#include <IUnityGraphicsD3D11.h>
#include <cstdio>
#include <cstdlib>
#include <cmath>
#include <string>
#include <vector>
#include <fstream>
using Microsoft::WRL::ComPtr;
static ComPtr<ID3D11Device> device;
static IUnityGraphics graphics{};
static IUnityGraphicsD3D11 d3d{};
static IUnityInterface* UNITY_INTERFACE_API Interface(UnityInterfaceGUID id) {
    if (id==GetUnityInterfaceGUID<IUnityGraphicsD3D11>()) return &d3d;
    if (id==GetUnityInterfaceGUID<IUnityGraphics>()) return &graphics;
    return nullptr;
}
static bool CheckPixels(const HVW_FrameV1& f,HV_InputHandle input) {
    auto* view=static_cast<ID3D11ShaderResourceView*>(f.view);
    ComPtr<ID3D11Resource> output;
    view->GetResource(&output);
    HV_InputFrameInfo info{sizeof(info),1};
    std::vector<unsigned char> rgba(4096ull*4096*4);
    if (HV_Input_CopyRgba(input,f.sequence,rgba.data(),UINT(rgba.size()),&info)!=0 || info.generation!=f.generation) return false;
    if (!f.width || !f.height || f.width>info.width || f.height>info.height) return false;
    if (info.width*f.height!=info.height*f.width) return false;
    ComPtr<ID3D11DeviceContext> context;
    device->GetImmediateContext(&context);
    D3D11_TEXTURE2D_DESC desc{};
    desc.Width=f.width;desc.Height=f.height;desc.ArraySize=1;desc.MipLevels=1;
    desc.SampleDesc.Count=1;desc.Usage=D3D11_USAGE_STAGING;desc.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
    desc.Format=DXGI_FORMAT_R8G8B8A8_TYPELESS;
    ComPtr<ID3D11Texture2D> staging;
    if (FAILED(device->CreateTexture2D(&desc,nullptr,&staging))) return false;
    context->CopyResource(staging.Get(),output.Get());
    D3D11_MAPPED_SUBRESOURCE read{};
    if (FAILED(context->Map(staging.Get(),0,D3D11_MAP_READ,0,&read))) return false;
    long long diff=0,above=0,squared=0,vertical=0,horizontal=0;
    int maximum=0;
    // 以同代同帧的分析 RGBA 做中心对齐双线性参考。同时量化倒置和镜像，用于检查方向。
    const double scale=double(info.width)/f.width;
    for (unsigned y=0;y<f.height;++y) {
        auto* row=static_cast<unsigned char*>(read.pData)+(f.height-1-y)*read.RowPitch;
        auto* opposite=static_cast<unsigned char*>(read.pData)+y*read.RowPitch;
        const double sy=(y+0.5)*scale-0.5;
        const unsigned top=unsigned(sy);
        const unsigned bottom=top+1<info.height?top+1:top;
        const double dy=sy-top;
        for (unsigned x=0;x<f.width*4;++x) if (x%4!=3) {
            const double sx=(x/4+0.5)*scale-0.5;
            const unsigned left=unsigned(sx);
            const unsigned right=left+1<info.width?left+1:left;
            const double dx=sx-left;
            auto sample=[&](unsigned line) {
                auto* p=rgba.data()+line*info.stride_bytes+x%4;
                return p[left*4]*(1-dx)+p[right*4]*dx;
            };
            const int reference=int(sample(top)*(1-dy)+sample(bottom)*dy+0.5);
            auto delta=abs(int(row[x])-reference);
            diff+=delta;
            squared+=delta*delta;
            vertical+=abs(int(opposite[x])-reference);
            horizontal+=abs(int(row[4*(f.width-1-x/4)+x%4])-reference);
            maximum=maximum>delta?maximum:delta;
            above+=delta>8;
        }
    }
    context->Unmap(staging.Get(),0);
    const double n=3.*f.width*f.height;
    printf("GPU_SAMPLE frame=%llu pts=%lld size=%ux%u mae=%.5f max=%d channels_gt8=%lld psnr=%.4f vertical_mae=%.4f mirror_mae=%.4f\n",
           f.sequence,f.pts_us,f.width,f.height,diff/n,maximum,above,squared?10*std::log10(255.*255*n/squared):INFINITY,vertical/n,horizontal/n);
    return true;
}
int main(int argc,char** argv) {
    if (argc<6) return 2;
    ComPtr<IDXGIFactory1> factory;
    ComPtr<IDXGIAdapter1> adapter;
    if (FAILED(CreateDXGIFactory1(IID_PPV_ARGS(&factory))) || FAILED(factory->EnumAdapters1(atoi(argv[1]),&adapter))) return 3;
    if (FAILED(D3D11CreateDevice(adapter.Get(),D3D_DRIVER_TYPE_UNKNOWN,nullptr,0,nullptr,0,D3D11_SDK_VERSION,&device,nullptr,nullptr))) return 4;
    IUnityInterfaces api{};
    api.GetInterface=Interface;
    graphics.GetRenderer=[]() {return kUnityGfxRendererD3D11;};
    graphics.RegisterDeviceEventCallback=[](IUnityGraphicsDeviceEventCallback){};
    graphics.UnregisterDeviceEventCallback=graphics.RegisterDeviceEventCallback;
    d3d.GetDevice=[](){return device.Get();};
    HMODULE module=GetModuleHandleW(L"humanvision_winvideo.dll");
    auto load=reinterpret_cast<decltype(&UnityPluginLoad)>(GetProcAddress(module,"UnityPluginLoad"));
    auto unload=reinterpret_cast<decltype(&UnityPluginUnload)>(GetProcAddress(module,"UnityPluginUnload"));
    if (!load || !unload) return 5;
    load(&api);
    char text[8192]{};
    if (HVW_EnumerateV1(text,sizeof(text))!=0) return 6;
    puts(text);
    HVW_ConfigV1 c{sizeof(c),1,(unsigned)atoi(argv[2]),(unsigned)atoi(argv[3]),(unsigned)atoi(argv[4]),1,0,0,8571,
        argc>6?argv[6]:"",argv[5]};
    if (argc>8) {c.max_width=atoi(argv[8]);c.max_height=c.max_width*9/16;}
    const char* layout=std::getenv("HVW_TEST_LAYOUT");
    unsigned format=layout?unsigned(atoi(layout)):0;
    if ((HVW_CapabilitiesV1()&31)!=31 || (layout?HVW_CreateUnityV1(&c,format):HVW_CreateV1(&c))!=0) return 7;
    HV_InputOptions o{sizeof(o),1,"rtsp://hv-input.invalid/8571",0,0,4000,500,1};
    HV_InputHandle input=nullptr;
    if (HV_Input_Open(&o,&input)!=0) return 8;
    std::vector<unsigned char> raw(4096ull*4096*4);
    auto release=reinterpret_cast<UnityRenderingEvent>(HVW_RetireEventV1());
    ULONGLONG start=GetTickCount64(),end=start+10000;
    uint64_t last=0,gen=0;
    unsigned samples=0,received=0;
    ComPtr<ID3D11DeviceContext> queue;
    device->GetImmediateContext(&queue);
    int retained[3]{};
    while (GetTickCount64()<end) {
        HVW_FrameV1 f{sizeof(f),1};
        // 轮流验证旧版 Unity 的纹理和新版 Unity 的视图，避免接口指针混用。
        bool texture=(received%2)!=0;
        int rc=(texture?HVW_ReadUnityTextureV1:HVW_ReadUnityV1)(c.session,last,&f,raw.data(),UINT(raw.size()));
        if (rc==0 && f.view && texture) {
            ComPtr<ID3D11Texture2D> resource;
            if (FAILED(static_cast<IUnknown*>(f.view)->QueryInterface(IID_PPV_ARGS(&resource)))) return 13;
            D3D11_TEXTURE2D_DESC shape{};
            resource->GetDesc(&shape);
            if (shape.Width!=f.width || shape.Height!=f.height) return 14;
            if (shape.Format!=(format==1?DXGI_FORMAT_R8G8B8A8_UNORM:
                format==2?DXGI_FORMAT_R8G8B8A8_UNORM_SRGB:DXGI_FORMAT_R8G8B8A8_TYPELESS)) return 15;
        }
        uint32_t state=0;
        HV_Input_GetState(input,&state);
        if (rc<0 || state==HV_INPUT_FAILED) break;
        if (rc==0) {
            if (!received++) end=GetTickCount64()+(argc>7?atoi(argv[7]):3000);
            if (gen!=f.generation || received==2)
                printf("frame=%llu gen=%llu size=%ux%u shared=%d pts=%lld\n",f.sequence,f.generation,f.width,f.height,f.view!=nullptr,f.pts_us);
            last=f.sequence;gen=f.generation;
            if (f.view && !texture && samples<2 && received%11==0 && CheckPixels(f,input)) ++samples;
            if (!f.view && samples<2 && received%11==0) {
                HV_InputFrameInfo info{sizeof(info),1};
                std::vector<unsigned char> top(f.cpu_bytes);
                if (HV_Input_CopyRgba(input,f.sequence,top.data(),f.cpu_bytes,&info)==0) {
                    for (unsigned y=0;y<f.height;++y)
                        if (memcmp(raw.data()+(f.height-1-y)*info.stride_bytes,top.data()+y*info.stride_bytes,info.stride_bytes)) return 12;
                    ++samples;
                    printf("COMPAT_SAMPLE frame=%llu rows=%u exact=1\n",f.sequence,f.height);
                }
            }
            if (received==18 && argc>10) {
                printf("inject renderer import failure\n");
                HVW_ReportImportFailureV1(c.session);
            }
            if (f.lease) {
                // 模拟场景加载时停取预览、同时持有三张外部纹理和渲染线程延后提交。
                int& previous=retained[received%3];
                if (previous) release(previous);
                previous=f.lease;
                queue->Flush();
                if (received==12 && argc>9) Sleep(atoi(argv[9]));
            }
        } else release(0);
        Sleep(1);
    }
    for (int id:retained) if (id) release(id);
    queue->Flush();
    HVW_StatusV1(c.session,text,sizeof(text));
    puts(text);
    // 有效的解码帧必然来自读取过的压缩包。该检查也能发现跨编译单元的布局不一致。
    const bool packetMismatch=received && std::string(text).find(" packets=0 ")!=std::string::npos;
    HV_Input_GetLastError(input,text,sizeof(text));printf("error=%s\n",text);
    HV_Input_Close(input);
    auto close=GetTickCount64();
    while (HV_Input_Release(input)!=0) { if (GetTickCount64()-close>8000) return 9;Sleep(5); }
    HVW_CloseV1(c.session);
    unload();
    printf("closed_ms=%llu received=%u samples=%u\n",GetTickCount64()-close,received,samples);
    if (packetMismatch) return 16;
    if (std::getenv("HVW_REQUIRE_SAMPLES") && !samples) return 17;
    if (argc>9 && received<=24) return 11;
    return received?0:10;
}
