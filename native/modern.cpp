#include "core.h"
#include <fstream>
#include <string>
#include <cstring>

// ImageMagick 7 is optional. Only load the registered machine installation,
// never look for a DLL next to a photo or run filenames through a shell.
namespace {
struct Api {
    HMODULE lib{};
    using Wand = void*;
    void (*genesis)(){};
    Wand (*create)(){};
    Wand (*destroy)(Wand){};
    int (*setFormat)(Wand,const char*){};
    int (*read)(Wand,const void*,size_t){};
    int (*orient)(Wand){};
    void (*first)(Wand){};
    int (*limit)(int,unsigned long long){};
    size_t (*width)(Wand){};
    size_t (*height)(Wand){};
    int (*pixels)(Wand,ptrdiff_t,ptrdiff_t,size_t,size_t,const char*,int,void*){};
    int (*make)(Wand,size_t,size_t,const char*,int,const void*){};
    int (*format)(Wand,const char*){};
    int (*quality)(Wand,size_t){};
    unsigned char* (*blob)(Wand,size_t*){};
    void* (*freeBlock)(void*){};
    bool ready = false;
    template<typename T> bool bind(T& f, const char* name) {
        auto proc = GetProcAddress(lib,name);
        static_assert(sizeof(f)==sizeof(proc));
        std::memcpy(&f,&proc,sizeof(f));
        return proc != nullptr;
    }
    Api() {
        wchar_t path[1024]{};
        DWORD length = sizeof(path);
        if (RegGetValueW(HKEY_LOCAL_MACHINE,L"SOFTWARE\\ImageMagick\\Current",L"BinPath",
                         RRF_RT_REG_SZ,nullptr,path,&length) != ERROR_SUCCESS) return;
        const auto dll = std::wstring(path)+L"\\CORE_RL_MagickWand_.dll";
        lib = LoadLibraryExW(dll.c_str(),nullptr,LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
        if (!lib) return;
        ready = bind(genesis,"MagickWandGenesis") && bind(create,"NewMagickWand") &&
            bind(destroy,"DestroyMagickWand") && bind(setFormat,"MagickSetFormat") &&
            bind(read,"MagickReadImageBlob") && bind(orient,"MagickAutoOrientImage") &&
            bind(first,"MagickSetFirstIterator") && bind(limit,"MagickSetResourceLimit") &&
            bind(width,"MagickGetImageWidth") && bind(height,"MagickGetImageHeight") &&
            bind(pixels,"MagickExportImagePixels") && bind(make,"MagickConstituteImage") &&
            bind(format,"MagickSetImageFormat") && bind(quality,"MagickSetImageCompressionQuality") &&
            bind(blob,"MagickGetImageBlob") && bind(freeBlock,"MagickRelinquishMemory");
        if (!ready) return;
        genesis();
        // Match the viewer's own limits before any pixels are allocated. With no
        // disk cache, an image above the area limit fails instead of spilling
        // gigabytes into the temporary folder. A stricter policy.xml still wins.
        enum { AreaResource = 1, DiskResource = 2, HeightResource = 4, WidthResource = 10 }; // MagickCore 7
        limit(WidthResource,65535);
        limit(HeightResource,65535);
        limit(AreaResource,100000000);
        limit(DiskResource,0);
    }
};
Api& api() { static Api instance; return instance; }
struct Wand {
    void* handle = api().ready ? api().create() : nullptr;
    ~Wand() { if (handle) api().destroy(handle); }
};
constexpr int charPixel = 1;
bool matches(const std::string& fmt, const Buffer& b) {
    if (b.size()<12) return false;
    if (fmt=="JXL") return (b[0]==255 && b[1]==10) || !memcmp(b.data()+4,"JXL ",4);
    if (fmt=="WEBP") return !memcmp(b.data(),"RIFF",4) && !memcmp(b.data()+8,"WEBP",4);
    if (fmt=="HEIC" || fmt=="AVIF") {
        if (memcmp(b.data()+4,"ftyp",4)) return false;
        for (auto id : {"heic","heix","heim","heis","hevc","hevx","mif1","msf1","avif","avis"})
            if (!memcmp(b.data()+8,id,4)) return true;
    }
    if (fmt=="PSD") return !memcmp(b.data(),"8BPS",4);
    if (fmt=="JP2") return !memcmp(b.data()+4,"jP  ",4);
    if (fmt=="EXR") return !memcmp(b.data(),"\x76\x2f\x31\x01",4);
    if (fmt=="QOI") return !memcmp(b.data(),"qoif",4);
    return false;
}
}

Picture decodeExtra(const wchar_t* path, const char* codec) {
    std::ifstream input(path, std::ios::binary | std::ios::ate);
    std::streamoff len = input.tellg();
    if (len < 12 || len > 512*1024*1024) return {};
    Buffer b(static_cast<size_t>(len));
    input.seekg(0);
    if (!input.read(reinterpret_cast<char*>(b.data()),len) || !matches(codec,b)) return {};
    auto& m = api();
    Wand wand;
    auto w = wand.handle;
    if (!w || !m.setFormat(w,codec) || !m.read(w,b.data(),b.size())) return {};
    // Reading leaves the last image current. Show the first: for a Photoshop
    // file that is the flattened composite rather than the top layer.
    m.first(w);
    if (!m.orient(w)) return {};
    if (m.width(w)>65535 || m.height(w)>65535) return {};
    auto pic = std::make_unique<Pixels>(int(m.width(w)),int(m.height(w)));
    if (!m.pixels(w,0,0,pic->width,pic->height,"BGRA",charPixel,pic->data.data())) return {};
    return pic;
}

API int HasExtra() noexcept { try { return api().ready; } catch (...) { return 0; } }

API unsigned char* EncodeExtra(const unsigned char* data, int width, int height,
                         const char* codec, int quality, size_t* len) noexcept {
    try {
        if (!data || !valid(width,height) || !codec || (strcmp(codec,"WEBP") &&
            strcmp(codec,"JXL") && strcmp(codec,"AVIF"))) return nullptr;
        auto& m = api();
        Wand wand;
        auto w = wand.handle;
        if (!w || !m.make(w,width,height,"BGRA",charPixel,data) ||
            !m.format(w,codec) || !m.quality(w,quality)) return nullptr;
        return m.blob(w,len);
    } catch (...) { return nullptr; }
}
API void FreeExtra(void* data) noexcept { if (data) api().freeBlock(data); }
