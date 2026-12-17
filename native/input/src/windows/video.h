#pragma once
#include "input_internal.h"
#include "humanvision_winvideo.h"
#include "video_policy.h"
#include <d3d11.h>
#include <dxgi1_2.h>
#include <wrl/client.h>
#include <array>
namespace hvinput::winvideo {
using Microsoft::WRL::ComPtr;
struct Adapter {
    Device device;
    ComPtr<IDXGIAdapter1> dxgi;
    DXGI_ADAPTER_DESC1 desc{};
    std::string name, summary;
};
std::vector<Adapter> Adapters(ID3D11Device* renderer, const AVCodecParameters* codec);
ComPtr<ID3D11Device> Renderer();
struct Surface {
    ComPtr<ID3D11Texture2D> output, imported;
    ComPtr<ID3D11UnorderedAccessView> uav;
    ComPtr<ID3D11ShaderResourceView> view;
    ComPtr<ID3D11Query> produced, sampled;
    HVW_FrameV1 frame{};
    enum State { Idle, Writing, Ready, Leased, Retiring };
    std::atomic<State> state{Idle};
};
struct Converter {
    ComPtr<ID3D11Device> device, renderer;
    ComPtr<ID3D11DeviceContext> context;
    ComPtr<ID3D11Texture2D> planes, scratch;
    uint32_t layout=0;
    ComPtr<ID3D11ShaderResourceView> y, uv;
    ComPtr<ID3D11ComputeShader> shader;
    ComPtr<ID3D11Buffer> params;
    ComPtr<ID3D11SamplerState> sampler;
    UINT width=0, height=0, textureWidth=0, textureHeight=0;
    DXGI_FORMAT format=DXGI_FORMAT_UNKNOWN;
    void Init(ID3D11Device* decoder, ID3D11Device* unity);
    void Create(Surface& slot, UINT w, UINT h);
    void Draw(Surface& slot, const AVFrame& frame);
};
struct Video {
    uint64_t token=0;
    Mode mode=Mode::Legacy;
    bool fallback=false, sharing=false, preview=false;
    uint32_t maxWidth=0,maxHeight=0,layout=0;
    std::string preferred, url;
    std::mutex gate;
    Session* owner=nullptr;
    std::atomic<bool> full{false}, closed{false}, transportFailed{false};
    bool compatibility=false;
    std::array<std::shared_ptr<Surface>,7> pool{};
    std::string selected="opening", failure, stream;
    std::vector<std::pair<std::string,bool>> rejected;
    std::atomic<uint64_t> packets{0}, frames{0}, hardware{0}, published{0}, delivered{0}, busy{0}, stale{0},
        readbackBytes{0}, readbackUs{0}, gpuBytes{0}, dispatchUs{0}, cpuBytes{0}, cpuUs{0}, waits{0}, converted{0},
        completed{0}, delayed{0};
    uint64_t generation=0, sequence=0;
    int64_t timestamp=0;
    std::string currentId;
    bool shared=false, accelerated=false;
    ComPtr<ID3D11Device> decoder;
    Converter converter;
    AVFrame* transfer=nullptr;
    std::vector<uint8_t> chroma;
    ~Video();
    void Retire();
    bool Configure(AVCodecContext*,AVStream*);
    bool Process(AVFrame*,SwsContext*&,AVRational,int64_t);
    void Fail(const char* reason);
    int Read(uint64_t after, HVW_FrameV1&,void*,uint32_t,bool bottomUp=false,bool texture=false);
    std::string Status();
};
bool Bind(Session& session);
void Detach(Session& session);
}
