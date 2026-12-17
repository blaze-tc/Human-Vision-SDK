#include "video.h"
#include "input_dimensions.h"
#include <sstream>
#include <algorithm>
#include <stdexcept>
#include <emmintrin.h>
extern "C" {
#include <libavutil/hwcontext.h>
#include <libavutil/hwcontext_d3d11va.h>
#include <libavutil/pixdesc.h>
}
namespace hvinput::winvideo {
namespace {
AVPixelFormat ChooseFormat(AVCodecContext*,const AVPixelFormat* formats) {
    while (*formats!=AV_PIX_FMT_NONE) {
        if (*formats==AV_PIX_FMT_D3D11) return *formats;
        ++formats;
    }
    return AV_PIX_FMT_NONE;
}
void AttachDevice(AVCodecContext* codec,ID3D11Device* device) {
    auto* ref=av_hwdevice_ctx_alloc(AV_HWDEVICE_TYPE_D3D11VA);
    if (!ref) throw std::runtime_error("av_hwdevice_ctx_alloc");
    auto* context=reinterpret_cast<AVHWDeviceContext*>(ref->data);
    auto* d3d=static_cast<AVD3D11VADeviceContext*>(context->hwctx);
    device->AddRef();
    d3d->device=device;
    int status=av_hwdevice_ctx_init(ref);
    if (status<0) {
        av_buffer_unref(&ref);
        throw std::runtime_error("av_hwdevice_ctx_init "+std::to_string(status));
    }
    codec->hw_device_ctx=ref;
    codec->get_format=ChooseFormat;
    codec->thread_count=1;
}
// 与正式版软件解码使用相同的平面输入和 swscale 矩阵，NV12 只拆分色度，不降采样。
void SplitChroma(AVFrame& f,std::vector<uint8_t>& storage) {
    int w=f.width/2,h=f.height/2;
    const int stride=(w+31)&~31;
    storage.resize(2*stride*h+64);
    auto* u=storage.data();
    auto* v=u+stride*h;
    const __m128i mask=_mm_set1_epi16(255);
    for (int j=0;j<h;++j) {
        const auto* src=f.data[1]+j*f.linesize[1];
        int i=0;
        for (;i+16<=w;i+=16) {
            auto a=_mm_loadu_si128(reinterpret_cast<const __m128i*>(src+2*i));
            auto b=_mm_loadu_si128(reinterpret_cast<const __m128i*>(src+2*i+16));
            _mm_storeu_si128(reinterpret_cast<__m128i*>(u+j*stride+i),_mm_packus_epi16(_mm_and_si128(a,mask),_mm_and_si128(b,mask)));
            _mm_storeu_si128(reinterpret_cast<__m128i*>(v+j*stride+i),_mm_packus_epi16(_mm_srli_epi16(a,8),_mm_srli_epi16(b,8)));
        }
        for (;i<w;++i) { u[j*stride+i]=src[2*i];v[j*stride+i]=src[2*i+1]; }
    }
    f.format=f.color_range==AVCOL_RANGE_JPEG?AV_PIX_FMT_YUVJ420P:AV_PIX_FMT_YUV420P;
    f.data[1]=u; f.data[2]=v; f.linesize[1]=f.linesize[2]=stride;
}
}
Video::~Video() { av_frame_free(&transfer); }
void Video::Retire() {
    std::lock_guard<std::mutex> lock(gate);
    pool={};
    generation=0;
    sequence=0;
    decoder.Reset();
    converter={};
    av_frame_free(&transfer);
}
bool Video::Configure(AVCodecContext* codec,AVStream* input) {
    Retire();
    auto* p=input->codecpar;
    auto renderer=Renderer();
    auto adapters=Adapters(renderer.Get(),p);
    std::vector<Device> devices;
    for (auto& a:adapters) devices.push_back(a.device);
    auto choices=Rank(devices,mode,fallback,sharing&&preview,preferred);
    std::ostringstream desc;
    auto* fmt=av_pix_fmt_desc_get(AVPixelFormat(p->format));
    desc<<"codec="<<avcodec_get_name(p->codec_id)<<" profile="<<p->profile<<" bits="<<(fmt?fmt->comp[0].depth:0)
        <<" format="<<(fmt?fmt->name:"unknown")<<" source="<<p->width<<"x"<<p->height
        <<" fps="<<input->avg_frame_rate.num<<"/"<<input->avg_frame_rate.den;
    {
        std::lock_guard<std::mutex> lock(gate);
        stream=desc.str();
        if (mode==Mode::Manual && (choices.empty() || choices.front().index<0 || devices[choices.front().index].id!=preferred))
            failure="manual-adapter-missing-ambiguous-or-unsupported";
        else if (choices.empty()) failure="no-compatible-adapter-or-transfer";
    }
    for (auto choice:choices) {
        if (choice.index<0) {
            accelerated=false;
            shared=false;
            std::lock_guard<std::mutex> lock(gate);
            compatibility=true;
            selected="decoder=cpu transfer=cpu";
            if (failure.empty()) failure="no-compatible-hardware";
            return true;
        }
        auto& gpu=adapters[choice.index];
        auto identity=std::make_pair(gpu.device.id.empty()?gpu.summary:gpu.device.id,choice.shared);
        if (std::find(rejected.begin(),rejected.end(),identity)!=rejected.end()) continue;
        try {
            ComPtr<ID3D11Device> d;
            HRESULT hr=D3D11CreateDevice(gpu.dxgi.Get(),D3D_DRIVER_TYPE_UNKNOWN,nullptr,
                D3D11_CREATE_DEVICE_VIDEO_SUPPORT,nullptr,0,D3D11_SDK_VERSION,&d,nullptr,nullptr);
            if (FAILED(hr)) throw std::runtime_error("D3D11CreateDevice "+std::to_string(hr));
            Converter candidate;
            if (choice.shared) {
                candidate.layout=layout;
                candidate.Init(d.Get(),renderer.Get());
                Surface probe;
                candidate.Create(probe,64,64);
            }
            AttachDevice(codec,d.Get());
            decoder=d; converter=std::move(candidate);
            accelerated=true;
            shared=choice.shared;
            currentId=identity.first;
            transportFailed=false;
            std::lock_guard<std::mutex> lock(gate);
            compatibility=!shared;
            if (failure.empty() && sharing && preview && !shared) failure="no-same-adapter-sharing";
            if (failure.empty() && ((mode==Mode::Discrete && gpu.device.kind!=Kind::Discrete) ||
                (mode==Mode::Integrated && gpu.device.kind!=Kind::Integrated))) failure="preferred-class-unavailable";
            selected="decoder=d3d11va-pending adapter="+gpu.device.id+" name=\""+gpu.name+"\" same="+
                (gpu.device.same?"yes":renderer?"no":"unknown")+" transfer="+(shared?"event-pending":"cpu");
            return true;
        } catch (const std::exception& e) {
            std::lock_guard<std::mutex> lock(gate);
            failure=gpu.name+" "+e.what();
            rejected.push_back(identity);
        }
    }
    owner->SetGpuError("Windows video",failure.c_str());
    return false;
}
void Video::Fail(const char* reason) {
    if (owner->stop) return;
    std::lock_guard<std::mutex> lock(gate);
    failure=reason;
    if (accelerated) rejected.emplace_back(currentId,shared);
    if (!accelerated || (!fallback && (mode==Mode::Manual || mode==Mode::Auto)))
        owner->SetGpuError("Windows video",reason);
    else owner->SetError("Windows video path failed",AVERROR_EXTERNAL);
}
bool Video::Process(AVFrame* frame,SwsContext*& scaler,AVRational time,int64_t received) try {
    if (closed || owner->stop) return false;
    if (!accelerated) {
        owner->Publish(frame,scaler,time,received);
        std::lock_guard<std::mutex> lock(gate);
        ++frames;
        generation=owner->info.generation; sequence=owner->info.sequence; timestamp=owner->info.decoded_timestamp_us;
        return true;
    }
    if (frame->format!=AV_PIX_FMT_D3D11 || !frame->data[0] || FAILED(decoder->GetDeviceRemovedReason()))
        throw std::runtime_error("D3D11VA output missing or device lost");
    if (shared && transportFailed) throw std::runtime_error("render device or completion query lost");
    if (frame->crop_left || frame->crop_top || frame->colorspace==AVCOL_SPC_BT2020_CL ||
        frame->color_trc==AVCOL_TRC_SMPTE2084 || frame->color_trc==AVCOL_TRC_ARIB_STD_B67)
        throw std::runtime_error("unsupported crop or HDR color contract");
    ++hardware;
    std::shared_ptr<Surface> slot;
    if (shared) {
        uint32_t w,h;
        bool original=full.load();
        if (!FitInputDimensions(frame->width,frame->height,original?0:maxWidth,original?0:maxHeight,w,h))
            throw std::runtime_error("preview extent");
        {
            std::lock_guard<std::mutex> lock(gate);
            for (auto& item:pool) {
                if (!item || item->state!=Surface::Idle) continue;
                if (item->frame.width==w && item->frame.height==h) {slot=item;break;}
            }
        }
        if (!slot) {
            auto fresh=std::make_shared<Surface>();
            bool available=false;
            {
                std::lock_guard<std::mutex> lock(gate);
                for (const auto& item:pool) if (!item || item->state==Surface::Idle) {available=true;break;}
            }
            if (available) {
                converter.Create(*fresh,w,h);
                std::lock_guard<std::mutex> lock(gate);
                for (auto& item:pool) if (!item || item->state==Surface::Idle) {item=fresh;slot=item;break;}
            }
        }
        if (slot) {
            slot->state=Surface::Writing;
            auto begin=NowUs();
            converter.Draw(*slot,*frame);
            dispatchUs+=NowUs()-begin;
            ++converted;
            gpuBytes+=uint64_t(converter.textureWidth)*converter.textureHeight*(converter.format==DXGI_FORMAT_P010?3:1.5);
            if (layout==2) gpuBytes+=uint64_t(w)*h*4;
        } else ++busy;
    }
    // 识别保留原图。只有这一次 YUV 回读，预览不经过此缓冲。
    if (!transfer) transfer=av_frame_alloc();
    if (!transfer) throw std::bad_alloc();
    auto begin=NowUs();
    if (transfer->width!=frame->width || transfer->height!=frame->height) av_frame_unref(transfer);
    int rc=av_hwframe_transfer_data(transfer,frame,0);
    if (rc<0) throw std::runtime_error("D3D11 analysis transfer "+std::to_string(rc));
    readbackUs+=NowUs()-begin;
    readbackBytes+=uint64_t(frame->width)*frame->height*(transfer->format==AV_PIX_FMT_P010?3:1.5);
    AVFrame cpu=*transfer;
    cpu.colorspace=frame->colorspace; cpu.color_range=frame->color_range;
    cpu.color_trc=frame->color_trc; cpu.color_primaries=frame->color_primaries;
    cpu.best_effort_timestamp=frame->best_effort_timestamp;
    if (cpu.format==AV_PIX_FMT_NV12) SplitChroma(cpu,chroma);
    else if (cpu.format!=AV_PIX_FMT_P010) throw std::runtime_error("unexpected analysis transfer format");
    auto previous=owner->info.sequence;
    owner->Publish(&cpu,scaler,time,received);
    if (owner->stop) return false;
    if (owner->info.sequence==previous) throw std::runtime_error("full resolution conversion failed");
    if (slot) {
        HRESULT done=converter.context->GetData(slot->produced.Get(),nullptr,0,D3D11_ASYNC_GETDATA_DONOTFLUSH);
        if (FAILED(done)) throw std::runtime_error("producer completion");
        if (done!=S_OK) {
            // 未交给 Unity 的输出只能由同一解码队列顺序覆盖，不能提前发布。
            ++waits;
            slot->state=Surface::Idle;
            slot.reset();
        }
    }
    {
        std::lock_guard<std::mutex> lock(gate);
        if (sequence==0) {
            auto pos=selected.find("-pending");
            if (pos!=std::string::npos) selected.erase(pos,8);
        }
        ++frames;
        generation=owner->info.generation; sequence=owner->info.sequence; timestamp=owner->info.decoded_timestamp_us;
        if (slot) {
            auto& f=slot->frame;
            f.size=sizeof(f); f.version=1; f.session=token; f.generation=generation;
            f.sequence=sequence; f.decoded_us=timestamp; f.pts_us=owner->info.pts_valid?owner->info.presentation_timestamp_us:-1;
            slot->state=Surface::Ready;
            ++published;
        }
        // 未领取的旧纹理没有消费者。禁止从解码线程操作 Unity 的渲染队列或 DXGI 键。
        for (auto& item:pool) if (item && item!=slot && item->state==Surface::Ready &&
            item->frame.sequence+1<sequence) {
            item->state=Surface::Idle;
            ++stale;
        }
    }
    return true;
} catch (const std::exception& e) {
    Fail(e.what());
    return false;
}
}
