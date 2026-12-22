#include "core.h"
#include <wrl/client.h>
#include <d3d11.h>
#include <d2d1_1.h>
#include <cstring>

// Keep graphics-driver setup off the launch path, including DLL loading.
#pragma comment(lib,"d3d11.lib")
#pragma comment(lib,"d2d1.lib")
#pragma comment(lib,"user32.lib")
#pragma comment(lib,"gdi32.lib")
#pragma comment(lib,"delayimp.lib")
using Microsoft::WRL::ComPtr;

namespace {
constexpr auto format=DXGI_FORMAT_B8G8R8A8_UNORM;
auto props(D2D1_BITMAP_OPTIONS flags) {
    return D2D1::BitmapProperties1(flags,D2D1::PixelFormat(format,D2D1_ALPHA_MODE_IGNORE));
}

// One device per canvas. Construction takes place on an MTA worker. After
// handoff the UI thread has exclusive use, including uploads and readback.
struct Display {
    ComPtr<ID3D11Device> d3d;
    ComPtr<ID3D11DeviceContext> immediate;
    ComPtr<ID3D11Texture2D> texture;
    ComPtr<ID2D1DeviceContext> dc;
    ComPtr<ID2D1Bitmap1> source, target, staging;
    uint64_t loaded=0;

    bool init() {
        ComPtr<IDXGIDevice> dxgi;
        ComPtr<ID2D1Factory1> factory;
        ComPtr<ID2D1Device> device;
        if (FAILED(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,
            D3D11_CREATE_DEVICE_BGRA_SUPPORT,nullptr,0,D3D11_SDK_VERSION,&d3d,nullptr,&immediate)) ||
            FAILED(d3d.As(&dxgi)) ||
            FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_MULTI_THREADED,factory.GetAddressOf())) ||
            FAILED(factory->CreateDevice(dxgi.Get(),&device)) ||
            FAILED(device->CreateDeviceContext(D2D1_DEVICE_CONTEXT_OPTIONS_NONE,&dc))) return false;
        dc->SetDpi(96,96);
        return true;
    }

    void dropSource() {
        source.Reset();
        texture.Reset();
        loaded=0;
    }

    bool upload(const Pixels& p) {
        if (loaded==p.id) return true;
        auto size=D2D1::SizeU(p.width,p.height);
        if (!source || source->GetPixelSize().width!=size.width || source->GetPixelSize().height!=size.height) {
            dropSource();
            D3D11_TEXTURE2D_DESC desc{};
            desc.Width=size.width; desc.Height=size.height;
            desc.MipLevels=desc.ArraySize=desc.SampleDesc.Count=1;
            desc.Format=format;
            desc.Usage=D3D11_USAGE_DYNAMIC;
            desc.BindFlags=D3D11_BIND_SHADER_RESOURCE;
            desc.CPUAccessFlags=D3D11_CPU_ACCESS_WRITE;
            ComPtr<IDXGISurface> surface;
            auto properties=props(D2D1_BITMAP_OPTIONS_NONE);
            if (FAILED(d3d->CreateTexture2D(&desc,nullptr,&texture)) ||
                FAILED(texture.As(&surface)) ||
                FAILED(dc->CreateBitmapFromDxgiSurface(surface.Get(),&properties,&source))) return false;
        }
        // The whole photo changes on navigation. Discarding the old contents
        // avoids retaining a second, driver-managed upload copy on many GPUs.
        D3D11_MAPPED_SUBRESOURCE map{};
        if (FAILED(immediate->Map(texture.Get(),0,D3D11_MAP_WRITE_DISCARD,0,&map))) return false;
        auto rowBytes=size_t(size.width)*4;
        for (UINT y=0;y<size.height;y++)
            std::memcpy(static_cast<unsigned char*>(map.pData)+size_t(y)*map.RowPitch,
                        p.data.data()+size_t(y)*rowBytes,rowBytes);
        immediate->Unmap(texture.Get(),0);
        // The GPU owns a copy. No pointer into the decoder survives this call.
        loaded=p.id;
        return true;
    }

    bool buffers(UINT w,UINT h) {
        // Grow in steps during live resizing. Shrink again after a large reduction.
        auto size=D2D1::SizeU((w+127)&~127u,(h+127)&~127u);
        if (target) {
            auto old=target->GetPixelSize();
            if (w<=old.width && h<=old.height && uint64_t(size.width)*size.height*4>=uint64_t(old.width)*old.height)
                return true;
        }
        dc->SetTarget(nullptr);
        target.Reset();
        staging.Reset();
        if (FAILED(dc->CreateBitmap(size,nullptr,0,props(D2D1_BITMAP_OPTIONS_TARGET),&target)) ||
            FAILED(dc->CreateBitmap(size,nullptr,0,props(D2D1_BITMAP_OPTIONS_CPU_READ |
                D2D1_BITMAP_OPTIONS_CANNOT_DRAW),&staging))) return false;
        dc->SetTarget(target.Get());
        return true;
    }

    bool draw(Pixels& p,HDC dest,RECT area,RECT visible) {
        const UINT w=visible.right-visible.left, h=visible.bottom-visible.top;
        if (!upload(p) || !buffers(w,h)) return false;

        // Translate the full image, clipping the work to the visible canvas. Even
        // at 32x zoom the render and staging targets stay bounded by window size.
        auto box=D2D1::RectF(float(area.left-visible.left),float(area.top-visible.top),
                             float(area.right-visible.left),float(area.bottom-visible.top));
        const auto filter=area.right-area.left>=2*p.width ?
            D2D1_INTERPOLATION_MODE_NEAREST_NEIGHBOR : D2D1_INTERPOLATION_MODE_HIGH_QUALITY_CUBIC;
        dc->BeginDraw();
        dc->DrawBitmap(source.Get(),&box,1.0f,filter,nullptr,nullptr);
        if (FAILED(dc->EndDraw())) return false;
        const auto region=D2D1::RectU(0,0,w,h);
        if (FAILED(staging->CopyFromBitmap(nullptr,target.Get(),&region))) return false;
        D2D1_MAPPED_RECT map{};
        if (FAILED(staging->Map(D2D1_MAP_OPTIONS_READ,&map))) return false;
        // Use the mapped row pitch as the DIB width. Copy just the visible
        // columns, without allocating or repacking a managed frame.
        BITMAPINFO bi{};
        auto& header=bi.bmiHeader;
        header.biSize=sizeof(header);
        header.biWidth=LONG(map.pitch/4);
        header.biHeight=-LONG(h);
        header.biPlanes=1;
        header.biBitCount=32;
        header.biCompression=BI_RGB;
        const int lines=SetDIBitsToDevice(dest,visible.left,visible.top,w,h,0,0,0,h,
                                          map.bits,&bi,DIB_RGB_COLORS);
        GdiFlush();
        return SUCCEEDED(staging->Unmap()) && lines>0;
    }
};
}

API Display* CreateDisplay() noexcept {
    auto hr=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
    if (FAILED(hr)) return nullptr;
    Display* result=nullptr;
    try {
        auto display=std::make_unique<Display>();
        if (display->init()) result=display.release();
    } catch (...) { }
    CoUninitialize();
    return result;
}
API void CloseDisplay(Display* display) noexcept { delete display; }
API void DropTexture(Display* display) noexcept { if (display) display->dropSource(); }

// 1 means rendered, 0 means use the CPU for this frame, -1 retires a failed device.
API int PaintAccelerated(Display* display,Pixels* p,HDC dc,int x,int y,int w,int h,
                         int canvasWidth,int canvasHeight) noexcept {
    if (!display || !dc || !p || w<=0 || h<=0) return 0;
    RECT area{x,y,x+w,y+h}, canvas{0,0,canvasWidth,canvasHeight}, visible{};
    if (!IntersectRect(&visible,&area,&canvas)) return 0;
    const auto limit=std::min(16384u,display->dc->GetMaximumBitmapSize());
    const UINT vw=visible.right-visible.left, vh=visible.bottom-visible.top;
    // Retain one source texture and two viewport-sized buffers. Huge images,
    // unusual surfaces and alpha compositing remain on the original renderer.
    if (UINT(p->width)>limit || UINT(p->height)>limit || uint64_t(p->width)*p->height>40000000 ||
        vw>limit || vh>limit || uint64_t(vw)*vh>18000000 || !p->isOpaque()) {
        display->dropSource();
        return 0;
    }
    try { return display->draw(*p,dc,area,visible) ? 1 : -1; }
    catch (...) { return -1; }
}
