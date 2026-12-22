#pragma once
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <psapi.h>
#include <timeapi.h>
#include <cstdio>
#include <string>
#include <filesystem>
#include <fstream>
#include <iomanip>
#include <algorithm>
#include <array>
#pragma comment(lib,"User32.lib")
#pragma comment(lib,"Gdi32.lib")
#pragma comment(lib,"Winmm.lib")
#pragma comment(lib,"Psapi.lib")
namespace fs = std::filesystem;
using std::string;
using std::wstring;

struct Clock {
    LARGE_INTEGER begin{},freq{};
    Clock(){ QueryPerformanceFrequency(&freq); }
    void start(){QueryPerformanceCounter(&begin);}
    double ms() const { LARGE_INTEGER now;QueryPerformanceCounter(&now);return 1000.0*(now.QuadPart-begin.QuadPart)/freq.QuadPart; }
};
DWORD owner(HWND hwnd) {DWORD id=0;GetWindowThreadProcessId(hwnd,&id);return id;}
struct Window { DWORD pid; HWND root=nullptr; long area=0; };
BOOL CALLBACK findWindow(HWND hwnd,LPARAM arg) {
    auto& w=*reinterpret_cast<Window*>(arg);
    if(owner(hwnd)!=w.pid || !IsWindowVisible(hwnd) || IsIconic(hwnd))return TRUE;
    RECT r{};
    if(GetClientRect(hwnd,&r) && r.right>=200 && r.bottom>=150 && r.right*r.bottom>w.area) {
        w.root=hwnd; w.area=r.right*r.bottom;
    }
    return TRUE;
}
HWND surface(HWND root,DWORD pid) {
    RECT r{};
    if(!GetClientRect(root,&r))return nullptr;
    auto panel=ChildWindowFromPointEx(root,{r.right/2,r.bottom/2},CWP_SKIPINVISIBLE|CWP_SKIPDISABLED|CWP_SKIPTRANSPARENT);
    return panel && owner(panel)==pid ? panel : root;
}
COLORREF pixel(HWND panel,DWORD pid,RECT& size) {
    if(!panel || owner(panel)!=pid || !GetClientRect(panel,&size) || size.right<128 || size.bottom<100)return CLR_INVALID;
    HDC dc=GetDC(panel); if(!dc)return CLR_INVALID;
    auto color=GetPixel(dc,size.right/2,size.bottom/2);
    ReleaseDC(panel,dc); return color;
}
