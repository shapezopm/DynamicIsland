#define NOMINMAX
#include <windows.h>
#include <dxgi1_2.h>
#include <d3d11.h>
#include <d3dcompiler.h>
#pragma comment(lib,"d3dcompiler.lib")
#include <d2d1_1.h>
#include <d2d1effects.h>
#include <wrl/client.h>
#include <atomic>
#include <thread>
#include <memory>
#include <algorithm>
using Microsoft::WRL::ComPtr;
#define CHECK(call) do { HRESULT hr_=(call); if(FAILED(hr_))return hr_; } while(0)

struct GlassGpu {
    ComPtr<ID3D11Device> device;
    ComPtr<ID3D11DeviceContext> context;
    ComPtr<IDXGIOutputDuplication> duplication;
    ComPtr<IDXGISwapChain1> swap;
    ComPtr<ID3D11Texture2D> crop,last;
    ComPtr<ID3D11ComputeShader> compare;
    ComPtr<ID3D11ShaderResourceView> currentView,lastView;
    ComPtr<ID3D11Buffer> flag,readback,regionData;
    ComPtr<ID3D11UnorderedAccessView> flagView;
    // Duplication can report changes from our own excluded surface. Compare the
    // real desktop pixels on the adapter; only a one-word flag crosses to the CPU.
    HRESULT setupCompare(const D3D11_TEXTURE2D_DESC& tex){
        static const char code[]=R"(
            Texture2D<float4> a:register(t0), b:register(t1);
            RWBuffer<uint> changed:register(u0);
            cbuffer Region:register(b0){uint4 bounds;}
            groupshared uint differs;
            [numthreads(16,16,1)]
            void main(uint3 id:SV_DispatchThreadID, uint lane:SV_GroupIndex){
                if(lane==0)differs=0;
                GroupMemoryBarrierWithGroupSync();
                uint2 p=id.xy+bounds.xy;
                if(all(p<bounds.zw) && any(a[p].rgb!=b[p].rgb))InterlockedOr(differs,1);
                GroupMemoryBarrierWithGroupSync();
                if(lane==0 && differs)InterlockedOr(changed[0],1);
            })";
        ComPtr<ID3DBlob> blob;
        CHECK(D3DCompile(code,sizeof(code)-1,nullptr,nullptr,nullptr,"main","cs_5_0",D3DCOMPILE_OPTIMIZATION_LEVEL3,0,&blob,nullptr));
        CHECK(device->CreateComputeShader(blob->GetBufferPointer(),blob->GetBufferSize(),nullptr,&compare));
        CHECK(device->CreateTexture2D(&tex,nullptr,&last));
        CHECK(device->CreateShaderResourceView(crop.Get(),nullptr,&currentView));
        CHECK(device->CreateShaderResourceView(last.Get(),nullptr,&lastView));
        D3D11_BUFFER_DESC b{};
        b.ByteWidth=4;b.BindFlags=D3D11_BIND_UNORDERED_ACCESS;
        CHECK(device->CreateBuffer(&b,nullptr,&flag));
        D3D11_UNORDERED_ACCESS_VIEW_DESC view{};
        view.Format=DXGI_FORMAT_R32_UINT;view.ViewDimension=D3D11_UAV_DIMENSION_BUFFER;view.Buffer.NumElements=1;
        CHECK(device->CreateUnorderedAccessView(flag.Get(),&view,&flagView));
        b.BindFlags=0;b.Usage=D3D11_USAGE_STAGING;b.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
        CHECK(device->CreateBuffer(&b,nullptr,&readback));
        b={};b.ByteWidth=16;b.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
        CHECK(device->CreateBuffer(&b,nullptr,&regionData));
        return S_OK;
    }
    HRESULT pixelsChanged(const D3D11_BOX& box,bool& changed){
        UINT boundsData[]={box.left,box.top,box.right,box.bottom},zero[4]={};
        context->UpdateSubresource(regionData.Get(),0,nullptr,boundsData,0,0);
        context->ClearUnorderedAccessViewUint(flagView.Get(),zero);
        context->CSSetShader(compare.Get(),nullptr,0);
        ID3D11ShaderResourceView* views[]={currentView.Get(),lastView.Get()};
        context->CSSetShaderResources(0,2,views);
        context->CSSetConstantBuffers(0,1,regionData.GetAddressOf());
        context->CSSetUnorderedAccessViews(0,1,flagView.GetAddressOf(),nullptr);
        context->Dispatch((box.right-box.left+15)/16,(box.bottom-box.top+15)/16,1);
        views[0]=views[1]=nullptr;
        context->CSSetShaderResources(0,2,views);
        context->CopyResource(readback.Get(),flag.Get());
        D3D11_MAPPED_SUBRESOURCE map{};
        CHECK(context->Map(readback.Get(),0,D3D11_MAP_READ,0,&map));
        changed=*(UINT*)map.pData!=0;
        context->Unmap(readback.Get(),0);
        return S_OK;
    }
    ComPtr<ID2D1DeviceContext> dc;
    ComPtr<ID2D1Effect> blur;
    ComPtr<ID2D1Bitmap1> target,source;
    RECT area{},desktopArea{};
    std::atomic<float> sigma{12};
    std::atomic<bool> stop{false};
    std::atomic<int> frames{0};
    std::atomic<unsigned long long> bounds{0};
    std::atomic<bool> paused{false};
    std::thread worker;

    HRESULT setup(HWND window, int width,int height) {
        ComPtr<IDXGIFactory2> factory;
        CHECK(CreateDXGIFactory1(IID_PPV_ARGS(&factory)));
        ComPtr<IDXGIAdapter1> adapter;
        ComPtr<IDXGIOutput> output;
        DXGI_OUTPUT_DESC monitor{};
        auto active=MonitorFromWindow(window,MONITOR_DEFAULTTONEAREST);
        for(UINT i=0;factory->EnumAdapters1(i,&adapter)==S_OK;i++){
            for(UINT n=0;adapter->EnumOutputs(n,&output)==S_OK;n++){
                CHECK(output->GetDesc(&monitor));
                if(monitor.Monitor==active)goto found;
            }
        }
        return E_FAIL;
    found:
        DXGI_ADAPTER_DESC1 desc{};
        CHECK(adapter->GetDesc1(&desc));
        if(monitor.Rotation!=DXGI_MODE_ROTATION_IDENTITY)return E_NOTIMPL;
        RECT rect{};
        GetWindowRect(window,&rect);
        area.left=rect.left-monitor.DesktopCoordinates.left;
        area.top=rect.top-monitor.DesktopCoordinates.top;
        height=std::min(height,int(monitor.DesktopCoordinates.bottom-rect.top));
        area.right=area.left+width; area.bottom=area.top+height;
        desktopArea={0,0,monitor.DesktopCoordinates.right-monitor.DesktopCoordinates.left,
                          monitor.DesktopCoordinates.bottom-monitor.DesktopCoordinates.top};
        RECT visible{};
        if(!IntersectRect(&visible,&area,&desktopArea))return E_INVALIDARG;
        CHECK(D3D11CreateDevice(adapter.Get(),D3D_DRIVER_TYPE_UNKNOWN,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            nullptr,0,D3D11_SDK_VERSION,&device,nullptr,&context));
        ComPtr<IDXGIOutput1> out1;
        CHECK(output.As(&out1));
        CHECK(out1->DuplicateOutput(device.Get(),&duplication));

        DXGI_SWAP_CHAIN_DESC1 cfg{};
        cfg.Width=width; cfg.Height=height; cfg.Format=DXGI_FORMAT_B8G8R8A8_UNORM;
        cfg.SampleDesc.Count=1; cfg.BufferUsage=DXGI_USAGE_RENDER_TARGET_OUTPUT;
        cfg.BufferCount=2; cfg.SwapEffect=DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL;
        cfg.AlphaMode=DXGI_ALPHA_MODE_PREMULTIPLIED;
        CHECK(factory->CreateSwapChainForComposition(device.Get(),&cfg,nullptr,&swap));
        ComPtr<IDXGIDevice1> dxgi; CHECK(device.As(&dxgi));
        CHECK(dxgi->SetMaximumFrameLatency(1));
        ComPtr<ID2D1Device> d2d; CHECK(D2D1CreateDevice(dxgi.Get(),nullptr,&d2d));
        CHECK(d2d->CreateDeviceContext(D2D1_DEVICE_CONTEXT_OPTIONS_NONE,&dc));
        ComPtr<IDXGISurface> surface;
        CHECK(swap->GetBuffer(0,IID_PPV_ARGS(&surface)));
        auto props=D2D1::BitmapProperties1(D2D1_BITMAP_OPTIONS_TARGET|D2D1_BITMAP_OPTIONS_CANNOT_DRAW,
            D2D1::PixelFormat(cfg.Format,D2D1_ALPHA_MODE_PREMULTIPLIED));
        CHECK(dc->CreateBitmapFromDxgiSurface(surface.Get(),&props,&target));
        dc->SetTarget(target.Get());
        D3D11_TEXTURE2D_DESC tex{};
        tex.Width=width;tex.Height=height;tex.MipLevels=tex.ArraySize=tex.SampleDesc.Count=1;
        tex.Format=cfg.Format;tex.BindFlags=D3D11_BIND_SHADER_RESOURCE;
        CHECK(device->CreateTexture2D(&tex,nullptr,&crop));
        CHECK(setupCompare(tex));
        ComPtr<IDXGISurface> input;
        CHECK(crop.As(&input));
        props=D2D1::BitmapProperties1(D2D1_BITMAP_OPTIONS_NONE,D2D1::PixelFormat(cfg.Format,D2D1_ALPHA_MODE_IGNORE));
        CHECK(dc->CreateBitmapFromDxgiSurface(input.Get(),&props,&source));
        CHECK(dc->CreateEffect(CLSID_D2D1GaussianBlur,&blur));
        CHECK(blur->SetValue(D2D1_GAUSSIANBLUR_PROP_BORDER_MODE,D2D1_BORDER_MODE_HARD));
        CHECK(blur->SetValue(D2D1_GAUSSIANBLUR_PROP_OPTIMIZATION,D2D1_GAUSSIANBLUR_OPTIMIZATION_SPEED));
        blur->SetInput(0,source.Get());
        return S_OK;
    }

    HRESULT render() {
        float previous=-1;
        const int W=area.right-area.left,H=area.bottom-area.top;
        unsigned long long lastBounds=0;
        RECT dirty[512];
        while(!stop){
            if(paused){Sleep(10);continue;}
            DXGI_OUTDUPL_FRAME_INFO info{};
            ComPtr<IDXGIResource> frame;
            HRESULT hr=duplication->AcquireNextFrame(24,&info,&frame);
            if(hr==DXGI_ERROR_WAIT_TIMEOUT)continue;
            CHECK(hr);
            if(!info.LastPresentTime.QuadPart){duplication->ReleaseFrame();continue;}
            float amount=sigma.load();
            auto packed=bounds.load();
            int left=0,top=0,right=W,bottom=H;
            if(packed){
                left=std::max(0,int(packed&65535)-32);
                top=std::max(0,int((packed>>16)&65535)-32);
                right=std::min(W,int((packed>>32)&65535)+32);
                bottom=std::min(H,int((packed>>48)&65535)+32);
            }
            if(left>=right || top>=bottom){duplication->ReleaseFrame();continue;}
            int pad=int(3*amount)+4;
            RECT region{area.left+std::max(0,left-pad),area.top+std::max(0,top-pad),
                        area.left+std::min(W,right+pad),area.top+std::min(H,bottom+pad)};
            RECT clipped{};
            if(!IntersectRect(&clipped,&region,&desktopArea)){duplication->ReleaseFrame();continue;}
            region=clipped;
            UINT bytes=0;
            if(lastBounds==packed && previous==amount && info.TotalMetadataBufferSize &&
                SUCCEEDED(duplication->GetFrameDirtyRects(sizeof(dirty),dirty,&bytes)) && bytes==info.TotalMetadataBufferSize){
                bool refresh=false;
                for(UINT i=0;i<bytes/sizeof(RECT);i++){
                    RECT hit;
                    if(IntersectRect(&hit,&region,&dirty[i])){refresh=true;break;}
                }
                if(!refresh){duplication->ReleaseFrame();continue;}
            }
            bool force=lastBounds!=packed || previous!=amount;
            lastBounds=packed;
            ComPtr<ID3D11Texture2D> desktop;CHECK(frame.As(&desktop));
            D3D11_BOX box{(UINT)region.left,(UINT)region.top,0,(UINT)region.right,(UINT)region.bottom,1};
            context->CopySubresourceRegion(crop.Get(),0,region.left-area.left,region.top-area.top,0,desktop.Get(),0,&box);
            CHECK(duplication->ReleaseFrame());
            D3D11_BOX local{box.left-area.left,box.top-area.top,0,box.right-area.left,box.bottom-area.top,1};
            bool changed=true;
            if(!force)CHECK(pixelsChanged(local,changed));
            if(!changed)continue;
            context->CopySubresourceRegion(last.Get(),0,local.left,local.top,0,crop.Get(),0,&local);
            if(previous!=amount){
                CHECK(blur->SetValue(D2D1_GAUSSIANBLUR_PROP_STANDARD_DEVIATION,amount));
                previous=amount;
            }
            dc->BeginDraw();
            dc->PushAxisAlignedClip(D2D1::RectF(float(left),float(top),float(right),float(bottom)),D2D1_ANTIALIAS_MODE_ALIASED);
            dc->DrawImage(blur.Get());
            dc->PopAxisAlignedClip();
            CHECK(dc->EndDraw());
            CHECK(swap->Present(0,0));
            frames++;
        }
        return S_OK;
    }
    ~GlassGpu(){
        stop=true;
        if(worker.joinable())worker.join();
    }
};

extern "C" __declspec(dllexport) HRESULT StartGlass(HWND window,int width,int height,float sigma,GlassGpu** result,IDXGISwapChain1** swap){
    try{
        auto gpu=std::make_unique<GlassGpu>();
        CHECK(gpu->setup(window,width,height));
        gpu->sigma=sigma;
        gpu->worker=std::thread([p=gpu.get()](){
            auto hr=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
            auto status=p->render();
            if(FAILED(status))p->frames=(int)status;
            if(SUCCEEDED(hr))CoUninitialize();
        });
        gpu->swap.CopyTo(swap);
        *result=gpu.release();
        return S_OK;
    }catch(...){return E_FAIL;}
}
extern "C" __declspec(dllexport) int GlassFrames(GlassGpu* gpu,float sigma){gpu->sigma=sigma;return gpu->frames;}
extern "C" __declspec(dllexport) void StopGlass(GlassGpu* gpu){delete gpu;}

extern "C" __declspec(dllexport) void GlassRegion(GlassGpu* gpu,unsigned long long bounds){gpu->bounds=bounds;}
extern "C" __declspec(dllexport) void GlassPause(GlassGpu* gpu,int pause){gpu->paused=pause!=0;}
