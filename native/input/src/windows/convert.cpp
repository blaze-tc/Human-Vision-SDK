#include "video.h"
#include <d3dcompiler.h>
#include <stdexcept>
#include <sstream>
namespace hvinput::winvideo {
namespace {
void Check(HRESULT hr,const char* operation) {
    if (SUCCEEDED(hr)) return;
    std::ostringstream error;
    error<<operation<<" HRESULT=0x"<<std::hex<<unsigned(hr);
    throw std::runtime_error(error.str());
}
// 顶点原点相反，输出时只翻转一次。寻址限制在可见区，不能把解码表面的对齐填充当作图像。
const char code[]=R"(
Texture2D<float> luma : register(t0);
Texture2D<float2> chroma : register(t1);
SamplerState linearSampler : register(s0);
RWTexture2D<float4> rgba : register(u0);
cbuffer Config : register(b0) {
    float4 inputSize;
    float4 outputSize;
    float4 levels;
    float4 coeff;
};
[numthreads(16,16,1)]
void main(uint3 tid:SV_DispatchThreadID) {
    if (any(tid.xy >= (uint2)outputSize.xy)) return;
    float2 pix=(float2(tid.x,outputSize.y-1-tid.y)+.5)*inputSize.xy/outputSize.xy;
    float2 coord=(pix+outputSize.zw)*inputSize.zw;
    float y=luma.SampleLevel(linearSampler,coord,0);
    float2 uv=chroma.SampleLevel(linearSampler,
        (clamp(pix,1.0,inputSize.xy-1.0)+outputSize.zw)*inputSize.zw,0);
    y=(y-levels.x)*levels.y;
    uv=(uv-levels.z)*levels.w;
    rgba[tid.xy]=float4(y+coeff.x*uv.y,y-coeff.y*uv.x-coeff.z*uv.y,y+coeff.w*uv.x,1);
}
)";
}
void Converter::Init(ID3D11Device* gpu,ID3D11Device* unity) {
    device=gpu; renderer=unity;
    gpu->GetImmediateContext(&context);
    ComPtr<ID3DBlob> binary,errors;
    Check(D3DCompile(code,sizeof(code)-1,nullptr,nullptr,nullptr,"main","cs_5_0",
        D3DCOMPILE_OPTIMIZATION_LEVEL3,0,&binary,&errors),"compile YUV shader");
    Check(gpu->CreateComputeShader(binary->GetBufferPointer(),binary->GetBufferSize(),nullptr,&shader),"YUV shader");
    D3D11_BUFFER_DESC cb{};
    cb.ByteWidth=64; cb.Usage=D3D11_USAGE_DEFAULT; cb.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
    Check(gpu->CreateBuffer(&cb,nullptr,&params),"constants");
    D3D11_SAMPLER_DESC desc{};
    desc.Filter=D3D11_FILTER_MIN_MAG_LINEAR_MIP_POINT;
    desc.AddressU=desc.AddressV=desc.AddressW=D3D11_TEXTURE_ADDRESS_CLAMP;
    desc.ComparisonFunc=D3D11_COMPARISON_NEVER;
    Check(gpu->CreateSamplerState(&desc,&sampler),"sampler");
}
void Converter::Create(Surface& slot,UINT w,UINT h) {
    D3D11_TEXTURE2D_DESC desc{};
    desc.Width=w; desc.Height=h; desc.ArraySize=1; desc.MipLevels=1; desc.SampleDesc.Count=1;
    desc.Format=layout==1?DXGI_FORMAT_R8G8B8A8_UNORM:
        layout==2?DXGI_FORMAT_R8G8B8A8_UNORM_SRGB:DXGI_FORMAT_R8G8B8A8_TYPELESS;
    desc.BindFlags=D3D11_BIND_SHADER_RESOURCE;
    if (layout!=2) desc.BindFlags|=D3D11_BIND_UNORDERED_ACCESS;
    desc.MiscFlags=D3D11_RESOURCE_MISC_SHARED;
    Check(device->CreateTexture2D(&desc,nullptr,&slot.output),"create shared output");
    D3D11_UNORDERED_ACCESS_VIEW_DESC write{};
    write.ViewDimension=D3D11_UAV_DIMENSION_TEXTURE2D;
    write.Format=DXGI_FORMAT_R8G8B8A8_UNORM;
    // 老版 Unity 的 Linear 项目需要有类型的 sRGB 纹理。该格式不支持 UAV，
    // 因此在同一生产队列复用一个 UNORM 中间目标，并在完成事件前做显存内复制。
    if (layout==2 && (!scratch || width!=w || height!=h)) {
        desc.Format=DXGI_FORMAT_R8G8B8A8_UNORM;
        desc.BindFlags=D3D11_BIND_UNORDERED_ACCESS;
        desc.MiscFlags=0;
        Check(device->CreateTexture2D(&desc,nullptr,scratch.ReleaseAndGetAddressOf()),"linear conversion surface");
        width=w; height=h;
    }
    Check(device->CreateUnorderedAccessView(layout==2?scratch.Get():slot.output.Get(),&write,&slot.uav),"RGBA UAV");
    ComPtr<IDXGIResource> resource;
    HANDLE handle=nullptr;
    Check(slot.output.As(&resource),"DXGI resource");
    Check(resource->GetSharedHandle(&handle),"shared handle");
    // 旧式 DXGI 句柄由资源本身拥有，不能调用 CloseHandle。
    Check(renderer->OpenSharedResource(handle,IID_PPV_ARGS(&slot.imported)),"Unity import");
    D3D11_QUERY_DESC event{D3D11_QUERY_EVENT,0};
    Check(device->CreateQuery(&event,&slot.produced),"producer event");
    Check(renderer->CreateQuery(&event,&slot.sampled),"renderer event");
    D3D11_SHADER_RESOURCE_VIEW_DESC read{};
    read.ViewDimension=D3D11_SRV_DIMENSION_TEXTURE2D;
    read.Texture2D.MipLevels=1;
    read.Format=layout==1?DXGI_FORMAT_R8G8B8A8_UNORM:DXGI_FORMAT_R8G8B8A8_UNORM_SRGB;
    Check(renderer->CreateShaderResourceView(slot.imported.Get(),&read,&slot.view),"Unity RGBA SRV");
    slot.frame.width=w; slot.frame.height=h;
    slot.frame.view=slot.view.Get();
}
void Converter::Draw(Surface& slot,const AVFrame& frame) {
    auto* input=reinterpret_cast<ID3D11Texture2D*>(frame.data[0]);
    D3D11_TEXTURE2D_DESC desc{};
    input->GetDesc(&desc);
    bool ten=desc.Format==DXGI_FORMAT_P010;
    if (!ten && desc.Format!=DXGI_FORMAT_NV12) throw std::runtime_error("unsupported D3D11 planes");
    if (desc.Width!=textureWidth || desc.Height!=textureHeight || desc.Format!=format) {
        textureWidth=desc.Width; textureHeight=desc.Height; format=desc.Format;
        desc.ArraySize=1; desc.BindFlags=D3D11_BIND_SHADER_RESOURCE; desc.MiscFlags=0;
        Check(device->CreateTexture2D(&desc,nullptr,planes.ReleaseAndGetAddressOf()),"sample planes");
        D3D11_SHADER_RESOURCE_VIEW_DESC view{};
        view.ViewDimension=D3D11_SRV_DIMENSION_TEXTURE2D;
        view.Texture2D.MipLevels=1;
        view.Format=ten?DXGI_FORMAT_R16_UNORM:DXGI_FORMAT_R8_UNORM;
        Check(device->CreateShaderResourceView(planes.Get(),&view,y.ReleaseAndGetAddressOf()),"luma");
        view.Format=ten?DXGI_FORMAT_R16G16_UNORM:DXGI_FORMAT_R8G8_UNORM;
        Check(device->CreateShaderResourceView(planes.Get(),&view,uv.ReleaseAndGetAddressOf()),"chroma");
    }
    context->CopySubresourceRegion(planes.Get(),0,0,0,0,input,UINT(uintptr_t(frame.data[1])),nullptr);
    float kr=.299f,kb=.114f;
    if (frame.colorspace==AVCOL_SPC_BT709) {kr=.2126f;kb=.0722f;}
    if (frame.colorspace==AVCOL_SPC_BT2020_NCL) {kr=.2627f;kb=.0593f;}
    float kg=1.f-kr-kb;
    bool full=frame.color_range==AVCOL_RANGE_JPEG;
    float peak=ten?65535.f/256.f:255.f;
    float scale=ten?1023.f/4.f:255.f;
    const float values[16]={float(frame.width),float(frame.height),1.f/textureWidth,1.f/textureHeight,
        float(slot.frame.width),float(slot.frame.height),float(frame.crop_left),float(frame.crop_top),
        full?0.f:16.f/peak,peak/(full?scale:219.f),128.f/peak,peak/(full?scale:224.f),
        2*(1-kr),2*kb*(1-kb)/kg,2*kr*(1-kr)/kg,2*(1-kb)};
    context->UpdateSubresource(params.Get(),0,nullptr,values,0,0);
    ID3D11ShaderResourceView* reads[]={y.Get(),uv.Get()};
    context->CSSetShader(shader.Get(),nullptr,0);
    context->CSSetConstantBuffers(0,1,params.GetAddressOf());
    context->CSSetSamplers(0,1,sampler.GetAddressOf());
    context->CSSetShaderResources(0,2,reads);
    if (layout==2) {
        ComPtr<ID3D11Resource> converted;
        slot.uav->GetResource(&converted);
        context->CopyResource(slot.output.Get(),converted.Get());
    }
    context->CSSetUnorderedAccessViews(0,1,slot.uav.GetAddressOf(),nullptr);
    context->Dispatch((slot.frame.width+15)/16,(slot.frame.height+15)/16,1);
    ID3D11UnorderedAccessView* empty=nullptr;
    context->CSSetUnorderedAccessViews(0,1,&empty,nullptr);
    reads[0]=reads[1]=nullptr;
    context->CSSetShaderResources(0,2,reads);
    // 跨设备共享需要提交生产命令。完成查询在识别回读后检查，绝不等待 Unity。
    context->End(slot.produced.Get());
    context->Flush();
}
}
