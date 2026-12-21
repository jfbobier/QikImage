#include "core.h"
#define SPNG_STATIC
#include <spng/spng.h>
#include <cstdlib>
#include <cstring>

namespace {
// This is the prefixed libspng already linked into our static TurboJPEG build.
using Context = std::unique_ptr<spng_ctx,decltype(&spng_ctx_free)>;

void checked(int status) {
    if (status) throw std::runtime_error("PNG");
}

bool singleFrame(const unsigned char* bytes, size_t size) {
    if (size<20) return false;
    size_t p=8;
    while (size-p>=12) {
        uint32_t length=0;
        for (int i=0;i<4;++i) length=length*256+bytes[p+i];
        if (length>size-p-12) return false;
        auto type=bytes+p+4;
        if (!memcmp(type,"acTL",4) || !memcmp(type,"fcTL",4) || !memcmp(type,"fdAT",4)) return false;
        if (!memcmp(type,"IEND",4)) return length==0 && p+12==size;
        p+=12+length;
    }
    return false;
}

template<class T>
void transfer(spng_ctx* in, spng_ctx* out, int (*get)(spng_ctx*,T*), int (*set)(spng_ctx*,T*)) {
    T t{};
    int rc=get(in,&t);
    if (rc!=SPNG_ECHUNKAVAIL) { checked(rc); checked(set(out,&t)); }
}

void turn(const unsigned char* src, unsigned char* dst, size_t w, size_t h, unsigned bits, int turns) {
    const size_t stride=(w*bits+7)/8, pitch=((turns==2?w:h)*bits+7)/8;
    // Small tiles keep writes to the transposed image in cache.
    for(size_t y0=0;y0<h;y0+=32) for(size_t x0=0;x0<w;x0+=32)
        for(size_t y=y0;y<std::min(h,y0+32);++y) for(size_t x=x0;x<std::min(w,x0+32);++x) {
            size_t u=turns==1?h-1-y:turns==2?w-1-x:y;
            size_t v=turns==1?x:turns==2?h-1-y:w-1-x;
            auto from=src+y*stride+(x*bits)/8;
            auto to=dst+v*pitch+(u*bits)/8;
            if (bits>=8) std::memcpy(to,from,bits/8);
            else {
                unsigned index=(*from>>(8-bits-((x*bits)%8))) & ((1u<<bits)-1);
                *to|=static_cast<unsigned char>(index<<(8-bits-((u*bits)%8)));
            }
        }
}
}

API unsigned char* RotatePng(const unsigned char* bytes,size_t len,int turns,size_t* outputSize) noexcept {
    if (!bytes || !outputSize || turns<1 || turns>3 || !singleFrame(bytes,len)) return nullptr;
    try {
        Context input(spng_ctx_new(0),spng_ctx_free),output(spng_ctx_new(SPNG_CTX_ENCODER),spng_ctx_free);
        auto in=input.get(),out=output.get();
        if (!in || !out) return nullptr;
        checked(spng_set_image_limits(in,65535,65535));
        checked(spng_set_chunk_limits(in,32u<<20,64u<<20));
        checked(spng_set_crc_action(in,SPNG_CRC_ERROR,SPNG_CRC_ERROR));
        checked(spng_set_png_buffer(in,bytes,len));
        spng_ihdr hdr{};
        checked(spng_get_ihdr(in,&hdr));
        size_t w=hdr.width,h=hdr.height;
        if(!valid(int(w),int(h))) return nullptr;
        unsigned channels=hdr.color_type==6?4:hdr.color_type==2?3:hdr.color_type==4?2:1;
        unsigned bits=channels*hdr.bit_depth;
        size_t n=0;
        checked(spng_decoded_image_size(in,SPNG_FMT_RAW,&n));
        if(n!=((w*bits+7)/8)*h) return nullptr;
        Buffer src(n);
        checked(spng_decode_image(in,src.data(),n,SPNG_FMT_RAW,0));
        checked(spng_decode_chunks(in));
        if(turns!=2) std::swap(hdr.width,hdr.height);
        Buffer dst(((size_t(hdr.width)*bits+7)/8)*hdr.height);
        turn(src.data(),dst.data(),w,h,bits,turns);
        Buffer().swap(src);
        checked(spng_set_option(out,SPNG_ENCODE_TO_BUFFER,1));
        checked(spng_set_ihdr(out,&hdr));
        transfer(in,out,spng_get_plte,spng_set_plte);
        transfer(in,out,spng_get_trns,spng_set_trns);
        transfer(in,out,spng_get_iccp,spng_set_iccp);
        uint8_t intent=0;
        if (!spng_get_srgb(in,&intent)) checked(spng_set_srgb(out,intent));
        uint32_t gamma=0;
        if (!spng_get_gama_int(in,&gamma)) checked(spng_set_gama_int(out,gamma));
        transfer(in,out,spng_get_chrm_int,spng_set_chrm_int);
        transfer(in,out,spng_get_sbit,spng_set_sbit);
        transfer(in,out,spng_get_bkgd,spng_set_bkgd);
        spng_phys density{};
        if (!spng_get_phys(in,&density)) {
            if(turns!=2) std::swap(density.ppu_x,density.ppu_y);
            checked(spng_set_phys(out,&density));
        }
        checked(spng_encode_image(out,dst.data(),dst.size(),SPNG_FMT_RAW,SPNG_ENCODE_FINALIZE));
        int status=0;
        auto data=static_cast<unsigned char*>(spng_get_png_buffer(out,outputSize,&status));
        if (status!=0) { std::free(data); return nullptr; }
        return data;
    } catch (...) { return nullptr; }
}
API void FreePng(void* bytes) noexcept { std::free(bytes); }
