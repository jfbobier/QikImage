#include "core.h"
#pragma comment(lib,"gdi32.lib")

// Restrict GDI to the common, fully visible downscale case. StretchDIBits
// ignores the alpha byte, so translucent and edited images stay on GDI+.
API int PaintFit(Pixels* p,HDC dc,int x,int y,int width,int height) noexcept {
    if (!p || !dc || width<=0 || height<=0 || width>p->width || height>p->height) return 0;
    if (p->opaque<0) {
        p->opaque=1;
        for(size_t i=3;i<p->data.size();i+=4)
            if(p->data[i]!=255) { p->opaque=0; break; }
    }
    if (!p->opaque) return 0;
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
    if (SetStretchBltMode(dc,HALFTONE) && SetBrushOrgEx(dc,0,0,nullptr)) {
        lines=StretchDIBits(dc,x,y,width,height,0,0,p->width,p->height,p->data.data(),
                            &info,DIB_RGB_COLORS,SRCCOPY);
        GdiFlush();
    }
    RestoreDC(dc,state);
    return lines>0;
}
