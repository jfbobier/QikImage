#include "core.h"
#include <cmath>
#include <ppl.h>

namespace {
constexpr double pi = 3.14159265358979323846;
double sinc(double x) { return std::abs(x)<1e-9 ? 1 : std::sin(pi*x)/(pi*x); }
struct Kernel {
    int first;
    std::vector<float> weights;
};
std::vector<Kernel> plan(int src, int dst) {
    std::vector<Kernel> table(dst);
    double ratio = double(src)/dst, radius = std::max(1., ratio);
    for (int i=0; i<dst; ++i) {
        double center = (i+0.5)*ratio-0.5;
        auto& k = table[i];
        k.first = std::max(0, int(std::ceil(center-3*radius)));
        int last = std::min(src-1, int(std::floor(center+3*radius)));
        double sum = 0;
        for (int j=k.first; j<=last; ++j) {
            double x = (j-center)/radius, w = sinc(x)*sinc(x/3);
            k.weights.push_back(float(w));
            sum += w;
        }
        for (auto& w : k.weights) w /= float(sum);
    }
    return table;
}
struct RGBA { float c[4]; };
unsigned char byteValue(float f) { return static_cast<unsigned char>(std::clamp(f+0.5f,0.f,255.f)); }
}

// Two separable, antialiased passes. Process strips so a 48 MP photo doesn't
// require a full second floating-point framebuffer. Filter premultiplied RGB.
API int Lanczos(const unsigned char* src, int sw, int sh, int stride,
                unsigned char* dst, int dw, int dh, int pitch) noexcept {
    if (!valid(sw,sh) || !valid(dw,dh) || !src || !dst) return 0;
    try {
        auto cols = plan(sw,dw), rows = plan(sh,dh);
        const int step = std::clamp(524288/sh, 4, 256);
        concurrency::parallel_for(0, (dw+step-1)/step, [&](int tile) {
            int x0 = tile*step, n = std::min(step, dw-x0);
            std::vector<RGBA> mid(size_t(n)*sh);
            for (int y=0; y<sh; ++y) {
                for (int x=0; x<n; ++x) {
                    const auto& k = cols[x0+x];
                    auto p = src + ptrdiff_t(y)*stride + 4*k.first;
                    RGBA t{};
                    for (float weight : k.weights) {
                        float a = weight*p[3];
                        for (int c=0; c<3; ++c) t.c[c] += p[c]*a;
                        t.c[3] += a;
                        p += 4;
                    }
                    mid[size_t(y)*n+x] = t;
                }
            }
            for (int y=0; y<dh; ++y) {
                auto out = dst + ptrdiff_t(y)*pitch + 4*x0;
                const auto& k = rows[y];
                for (int x=0; x<n; ++x) {
                    RGBA t{};
                    auto offset = size_t(k.first)*n+x;
                    for (float w : k.weights) {
                        for (int c=0; c<4; ++c) t.c[c] += mid[offset].c[c]*w;
                        offset += n;
                    }
                    out[3] = byteValue(t.c[3]);
                    for (int c=0; c<3; ++c) out[c] = out[3] ? byteValue(t.c[c]/t.c[3]) : 0;
                    out += 4;
                }
            }
        });
        return 1;
    } catch (...) { return 0; }
}
