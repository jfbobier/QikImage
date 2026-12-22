#include "probe.h"

struct App { const char* name; fs::path exe; };
const App apps[]={
    {}, // Slot 0 is unused in this comparison.
    {"QikImage 0.4.0",L"v04/QikImage.exe"},
    {"QikImage 0.3.0",L"v03/QikImage.exe"}
};
const char* formats[]={"small-jpeg","small-heic","large-jpeg","large-heic"};
const int orders[6][3]={{0,1,2},{1,2,0},{2,0,1},{2,1,0},{1,0,2},{0,2,1}};
bool marker(COLORREF c) {
    return c!=CLR_INVALID && GetRValue(c)>165 && GetGValue(c)<90 && GetBValue(c)<90;
}
double cpu(FILETIME t) { return (double(t.dwHighDateTime)*4294967296.0+t.dwLowDateTime)/10000.0; }
bool run(std::ofstream& csv,int round,int slot,int app,int format) {
    const auto& mod=apps[app];
    auto dir=fs::absolute(fs::path(L"startup")/formats[format]);
    auto img=dir/((format%2) ? L"photo.heic":L"photo.jpg");
    auto exe=fs::absolute(mod.exe);
    auto cwd=exe.parent_path();
    if(!fs::exists(exe) || !fs::exists(img) || std::distance(fs::directory_iterator(dir),fs::directory_iterator{})!=1) {
        std::printf("Missing executable or invalid input folder %s\n",formats[format]);return false;
    }
    auto command=L"\""+exe.wstring()+L"\" \""+img.wstring()+L"\"";
    STARTUPINFOW si{};si.cb=sizeof(si);si.dwFlags=STARTF_USESHOWWINDOW;si.wShowWindow=SW_SHOWNOACTIVATE;
    PROCESS_INFORMATION pi{};
    Clock clock;
    clock.start();
    if(!CreateProcessW(exe.c_str(),command.data(),nullptr,nullptr,FALSE,0,nullptr,cwd.c_str(),&si,&pi)){
        std::printf("CreateProcess failed with %lu\n",GetLastError()); return false;
    }
    const double created=clock.ms();
    CloseHandle(pi.hThread);
    double visible=-1,frame=-1;
    unsigned polls=0;
    HWND root=nullptr;
    RECT size{};COLORREF color=CLR_INVALID;
    while(clock.ms()<30000 && WaitForSingleObject(pi.hProcess,0)==WAIT_TIMEOUT) {
        ++polls;
        if(!root || !IsWindowVisible(root) || owner(root)!=pi.dwProcessId || polls%25==0) {
            Window w{pi.dwProcessId}; EnumWindows(findWindow,reinterpret_cast<LPARAM>(&w));root=w.root;
        }
        if(root) {
            if(visible<0)visible=clock.ms();
            color=pixel(surface(root,pi.dwProcessId),pi.dwProcessId,size);
            if(marker(color)){frame=clock.ms();break;}
        }
        Sleep(1);
    }
    FILETIME t0{},t1{},kernel{},user{};
    GetProcessTimes(pi.hProcess,&t0,&t1,&kernel,&user);
    PROCESS_MEMORY_COUNTERS memory{};memory.cb=sizeof(memory);
    GetProcessMemoryInfo(pi.hProcess,&memory,sizeof(memory));
    Sleep(70);
    RECT confirm{};
    bool ok=frame>=0 && root && owner(root)==pi.dwProcessId &&
        marker(pixel(surface(root,pi.dwProcessId),pi.dwProcessId,confirm));
    if(root && owner(root)==pi.dwProcessId)PostMessageW(root,WM_CLOSE,0,0);
    if(WaitForSingleObject(pi.hProcess,3000)==WAIT_TIMEOUT){
        // Limit cleanup to the fresh test process returned by CreateProcessW.
        TerminateProcess(pi.hProcess,3); WaitForSingleObject(pi.hProcess,2000);
        ok=false;
    }
    CloseHandle(pi.hProcess);
    csv<<round<<','<<slot<<','<<mod.name<<','<<formats[format]<<','<<pi.dwProcessId<<','
       <<created<<','<<visible<<','<<frame<<','<<cpu(kernel)+cpu(user)<<','<<memory.WorkingSetSize/1048576.0<<','
       <<size.right<<','<<size.bottom<<','<<polls<<','<<unsigned(GetRValue(color))<<','
       <<unsigned(GetGValue(color))<<','<<unsigned(GetBValue(color))<<','<<ok<<std::endl;
    if(!round || !ok)std::printf("%s %s window %.1f pixels %.1f (%ldx%ld) %s\n",mod.name,formats[format],visible,frame,size.right,size.bottom,ok?"ok":"FAILED");
    std::fflush(stdout);
    Sleep(100);
    return ok;
}
int main(int argc,char** argv) {
    if(argc!=2 || (string(argv[1])!="first" && string(argv[1])!="repeat"))return 2;
    SetProcessDPIAware();
    timeBeginPeriod(1); SetThreadExecutionState(ES_CONTINUOUS|ES_DISPLAY_REQUIRED|ES_SYSTEM_REQUIRED);
    bool first=string(argv[1])=="first";
    std::ofstream csv(first?"startup/v4-first.csv":"startup/v4-repeat.csv");
    csv<<"round,slot,viewer,case,pid,created_ms,visible_ms,frame_ms,cpu_ms,working_mib,width,height,polls,red,green,blue,confirmed\n";
    csv<<std::fixed<<std::setprecision(3);
    bool ok=bool(csv);
    for(int i=first?0:1;ok && i<=(first?0:6);++i) {
        for(int j=0;ok && j<4;j++) {
            int format=first?j:((j+i-1)%4);
            for(int k=0;ok && k<3;k++) {
                int app=first?k:orders[(i-1+format)%6][k];
                if(app!=0 && (format==0 || format==2 || format==3))ok=run(csv,i,k+1,app,format);
            }
        }
        if(ok)std::printf("Round %d complete\n",i);
        std::fflush(stdout);
    }
    SetThreadExecutionState(ES_CONTINUOUS); timeEndPeriod(1);
    return ok?0:1;
}
