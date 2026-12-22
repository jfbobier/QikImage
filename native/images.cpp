#include "core.h"
#include <wincodec.h>
#include <wrl/client.h>
#include <turbojpeg.h>
using Microsoft::WRL::ComPtr;

namespace {
struct Apartment {
    HRESULT status = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    ~Apartment() { if (SUCCEEDED(status)) CoUninitialize(); }
};

int orientation(IWICBitmapFrameDecode* frame) {
    ComPtr<IWICMetadataQueryReader> reader;
    if (SUCCEEDED(frame->GetMetadataQueryReader(&reader))) {
        for (auto name : {L"/app1/ifd/{ushort=274}", L"/ifd/{ushort=274}"}) {
            PROPVARIANT v{};
            const auto hr = reader->GetMetadataByName(name, &v);
            int n = SUCCEEDED(hr) && v.vt == VT_UI2 ? v.uiVal : 0;
            PropVariantClear(&v);
            if (n >= 1 && n <= 8) return n;
        }
    }
    return 1;
}

Picture windowsDecode(const wchar_t* path, int& tag) {
    Apartment apartment;
    ComPtr<IWICImagingFactory> factory;
    ComPtr<IWICBitmapDecoder> decoder;
    ComPtr<IWICBitmapFrameDecode> frame;
    if (FAILED(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER,
                                IID_PPV_ARGS(&factory))) ||
        FAILED(factory->CreateDecoderFromFilename(path, nullptr, GENERIC_READ,
                                WICDecodeMetadataCacheOnDemand, &decoder)) ||
        FAILED(decoder->GetFrame(0, &frame))) return {};
    UINT w{},h{};
    if (FAILED(frame->GetSize(&w,&h)) || !valid(w,h)) return {};
    tag = orientation(frame.Get());
    // WIC flips before it rotates. Transpose (5) is a vertical flip then a
    // clockwise quarter turn and transverse (7) a horizontal flip then a turn.
    const int transforms[] = {0,0,8,2,16,1|16,1,1|8,3};
    ComPtr<IWICBitmapFlipRotator> turn;
    IWICBitmapSource* source = frame.Get();
    if (tag > 1) {
        if (FAILED(factory->CreateBitmapFlipRotator(&turn)) ||
            FAILED(turn->Initialize(source, WICBitmapTransformOptions(transforms[tag]))) ||
            FAILED(turn->GetSize(&w,&h))) return {};
        source = turn.Get();
    }
    ComPtr<IWICFormatConverter> converter;
    if (FAILED(factory->CreateFormatConverter(&converter)) ||
        FAILED(converter->Initialize(source, GUID_WICPixelFormat32bppBGRA,
               WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom))) return {};
    auto pic = std::make_unique<Pixels>(w,h);
    GUID format{};
    if (SUCCEEDED(decoder->GetContainerFormat(&format)) && format==GUID_ContainerFormatJpeg)
        pic->opaque=1;
    if (FAILED(converter->CopyPixels(nullptr, w*4, UINT(pic->data.size()), pic->data.data()))) return {};
    return pic;
}
}

API Pixels* OpenPixels(const wchar_t* path, const char* extra, int* width, int* height,
                       int* tag, void** bgra) noexcept {
    try {
        *tag = 1;
        auto pic = windowsDecode(path, *tag);
        if (!pic && extra && *extra) {
            *tag = 1;
            pic = decodeExtra(path, extra);
        }
        if (!pic) return nullptr;
        *width = pic->width;
        *height = pic->height;
        *bgra = pic->data.data();
        return pic.release();
    } catch (...) { return nullptr; }
}
API void ClosePixels(Pixels* pic) noexcept { delete pic; }

// Reject partial edge MCUs. Never fall back to trimming or pixel re-encoding.
API int RotateJpeg(const unsigned char* src, size_t len, int turns, int tag,
                   unsigned char** dst, size_t* size) noexcept {
    if (turns < 1 || turns > 3 || !src || !len) return 0;
    tjhandle codec = tj3Init(TJINIT_TRANSFORM);
    if (!codec) return 0;
    tj3Set(codec, TJPARAM_MAXPIXELS, 100000000);
    tj3Set(codec, TJPARAM_STOPONWARNING, 1);
    // An EXIF reflection reverses the sense of a rotation in display space.
    if (tag == 2 || tag == 4 || tag == 5 || tag == 7) turns = 4-turns;
    tjtransform transform{};
    transform.op = turns == 1 ? TJXOP_ROT90 : turns == 2 ? TJXOP_ROT180 : TJXOP_ROT270;
    transform.options = TJXOPT_PERFECT;
    *dst = nullptr;
    *size = 0;
    int result = tj3Transform(codec, src, len, 1, dst, size, &transform);
    tj3Destroy(codec);
    if (result != 0 && *dst) { tj3Free(*dst); *dst = nullptr; }
    return result == 0;
}
API void FreeJpeg(unsigned char* data) noexcept { tj3Free(data); }
