#pragma once
#include <windows.h>
#include <memory>
#include <vector>
#include <algorithm>
#include <cstdint>
#include <atomic>
#include <stdexcept>
#define API extern "C" __declspec(dllexport)
using Buffer = std::vector<unsigned char>;

inline bool valid(int w, int h) {
    return w > 0 && h > 0 && w <= 65535 && h <= 65535 && int64_t(w) * h <= 100000000;
}

struct Pixels {
    // Addresses can be reused after Space releases the previous image.
    inline static std::atomic<uint64_t> serial{0};
    const uint64_t id=++serial;
    int width, height;
    int opaque=-1;
    Buffer data;
    Pixels(int w, int h) : width(w), height(h) {
        if (!valid(w,h)) throw std::length_error("image size");
        data.resize(size_t(w)*h*4);
    }
    bool isOpaque() noexcept {
        if (opaque<0) {
            opaque=1;
            for(size_t i=3;i<data.size();i+=4)
                if(data[i]!=255) { opaque=0; break; }
        }
        return opaque!=0;
    }
};
using Picture = std::unique_ptr<Pixels>;
Picture decodeExtra(const wchar_t* path, const char* codec);
