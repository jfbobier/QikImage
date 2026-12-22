#include "core.h"
#pragma comment(lib,"gdi32.lib")

// Neither DIB operation blends alpha. Keep translucent content on GDI+.
static bool canPaint(Pixels* p,int width,int height) noexcept {
    if (!p || width<=0 || height<=0 || width>p->width || height>p->height) return false;
    if (p->opaque<0) {
        p->opaque=1;
        for(size_t i=3;i<p->data.size();i+=4)
            if(p->data[i]!=255) { p->opaque=0; break; }
    }
    return p->opaque!=0;
}

API int PaintFit(Pixels* p,HDC dc,int x,int y,int width,int height) noexcept {
    if (!dc || !canPaint(p,width,height)) return 0;
    BITMAPINFO info{};
    auto& h=info.bmiHeader;
    h.biSize=sizeof(h);
    h.biWidth=p->width;
    h.biHeight=-p->height;
    h.biPlanes=1;
    h.biBitCount=32;
    h.biCompression=BI_RGB;
    int state=SaveDC(dc);
    if (!state) return 0;
    int lines=0;
    if (width==p->width && height==p->height) {
        lines=SetDIBitsToDevice(dc,x,y,width,height,0,0,0,height,p->data.data(),&info,DIB_RGB_COLORS);
    } else if (SetStretchBltMode(dc,HALFTONE) && SetBrushOrgEx(dc,0,0,nullptr)) {
        lines=StretchDIBits(dc,x,y,width,height,0,0,p->width,p->height,p->data.data(),
                            &info,DIB_RGB_COLORS,SRCCOPY);
    }
    GdiFlush();
    RestoreDC(dc,state);
    return lines>0;
}
