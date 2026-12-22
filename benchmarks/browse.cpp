#include "probe.h"
#include <stdexcept>
using std::runtime_error;
namespace {
const char* names[]={"IrfanView 4.76","QikImage 0.4 CPU","QikImage 0.4 hybrid"};
const int IV=0, HYBRID=2;
struct Trial {
    PROCESS_INFORMATION pi{};
    HWND root=nullptr,canvas=nullptr;
    ~Trial(){
        if(!pi.hProcess)return;
        if(root && owner(root)==pi.dwProcessId)PostMessageW(root,WM_CLOSE,0,0);
        if(WaitForSingleObject(pi.hProcess,4000)==WAIT_TIMEOUT){
            TerminateProcess(pi.hProcess,3);
            WaitForSingleObject(pi.hProcess,2000);
        }
        CloseHandle(pi.hProcess);
    }
    void key(int vk,int scan){
        if(!root || owner(root)!=pi.dwProcessId ||
           !PostMessageW(root,WM_KEYDOWN,vk,1+(scan<<16)) ||
           !PostMessageW(root,WM_KEYUP,vk,0xc0000001u+(scan<<16)))throw runtime_error("key delivery");
    }
    int gpu()const{return int(INT_PTR(GetPropW(canvas,L"QikImage.GpuFrames")));}
    int read(RECT& size)const{
        auto c=pixel(canvas,pi.dwProcessId,size);
        if(c==CLR_INVALID)return -1;
        int mark=0;
        for(int i=0;i<3;i++){
            auto value=(c>>(8*i))&255;
            if(value>165)mark|=(1<<i);else if(value>90)return -1;
        }
        return mark;
    }
};
void runSpace(int app,const string& fmt,int gap,int pass,int total,std::ofstream& out){
    Trial trial;
    auto& pi=trial.pi;
    auto exe=fs::absolute(app==IV ?
        fs::path(LR"(C:\Program Files\IrfanView\i_view64.exe)") :
        fs::path(L"v04/QikImage.exe"));
    auto file=fs::absolute(fs::path(fmt)/(fmt=="JPEG"?"frame00.jpg":"frame00.heic"));
    auto cmd=L"\""+exe.wstring()+L"\" \""+file.wstring()+L"\"";
    if(app==IV)cmd+=L" /fs /ini=\""+fs::absolute("iv").wstring()+L"\"";
    SetEnvironmentVariableW(L"QIKIMAGE_GPU",app==HYBRID?L"1":L"0");
    SetEnvironmentVariableW(L"QIKIMAGE_RENDER_PROBE",L"1");
    STARTUPINFOW si{};si.cb=sizeof(si);si.dwFlags=STARTF_USESHOWWINDOW;si.wShowWindow=SW_SHOWNOACTIVATE;
    printf("%s %s %d ms pass %d ",names[app],fmt.c_str(),gap,pass);fflush(stdout);
    if(!CreateProcessW(exe.c_str(),cmd.data(),nullptr,nullptr,FALSE,0,nullptr,exe.parent_path().c_str(),&si,&pi))
        throw runtime_error("viewer launch");
    CloseHandle(pi.hThread);
    auto acquire=[&](bool full){
        Clock t;t.start();
        RECT size{};
        while(t.ms()<20000 && WaitForSingleObject(pi.hProcess,0)==WAIT_TIMEOUT){
            Window w{pi.dwProcessId};EnumWindows(findWindow,reinterpret_cast<LPARAM>(&w));
            if(w.root){
                trial.root=w.root;trial.canvas=surface(w.root,pi.dwProcessId);
                if(trial.read(size)==1 && (!full||(size.right==GetSystemMetrics(SM_CXSCREEN)&&size.bottom==GetSystemMetrics(SM_CYSCREEN))))return;
            }
            Sleep(20);
        }
        throw runtime_error("first marker or full-screen dimensions");
    };
    acquire(false);
    if(app!=IV){
        if(trial.gpu()!=0)throw runtime_error("first frame bypassed the CPU");
        Sleep(1050);
        trial.key(VK_RETURN,28);
    }
    Sleep(500);
    acquire(true);
    if(app==HYBRID){
        // Verify a completed hardware draw before any timed Space events.
        for(int retry=0;retry<12 && trial.gpu()==0;retry++){
            Sleep(250);
            if(owner(trial.canvas)!=pi.dwProcessId)throw runtime_error("surface lost");
            InvalidateRect(trial.canvas,nullptr,FALSE);
            Sleep(120);
        }
        if(!trial.gpu())throw runtime_error("no completed GPU paint");
    }
    int rendered=0;
    for(int i=1;i<=total;i++){
        if(i<=2 || gap) Sleep(i<=2?500:gap);
        RECT size{};
        if(trial.read(size)!=1+(i-1)%6)throw runtime_error("previous marker wrong");
        int before=trial.gpu();
        Clock c;c.start();trial.key(VK_SPACE,57);
        int mark,tries=0;
        do {
            mark=trial.read(size);++tries;
            if(mark==1+i%6)break;
            if(c.ms()>15000 || WaitForSingleObject(pi.hProcess,0)!=WAIT_TIMEOUT)
                throw runtime_error("marker timeout at frame "+std::to_string(i));
            Sleep(1);
        } while(true);
        double ms=c.ms();
        int after=trial.gpu();
        if((app==HYBRID && after<=before)||(app!=HYBRID && after!=0))throw runtime_error("unexpected renderer");
        if(after>before)rendered++;
        PROCESS_MEMORY_COUNTERS mem{};mem.cb=sizeof(mem);
        GetProcessMemoryInfo(pi.hProcess,&mem,sizeof(mem));
        out<<names[app]<<','<<fmt<<','<<pass<<','<<gap<<','<<i<<','<<(i>2)<<','<<size.right<<','<<size.bottom
           <<','<<ms<<','<<tries<<','<<mark<<','<<before<<','<<after<<','<<mem.WorkingSetSize/1048576.0<<std::endl;
    }
    printf("confirmed %d, GPU %d\n",total,rendered);fflush(stdout);
}
}
int main(int argc,char**argv){
    if(argc!=2)return 2;
    string action=argv[1];
    bool pilot=action=="pilot";
    if(!pilot && action!="JPEG" && action!="HEIC")return 2;
    SetProcessDPIAware();timeBeginPeriod(1);
    SetThreadExecutionState(ES_CONTINUOUS|ES_DISPLAY_REQUIRED|ES_SYSTEM_REQUIRED);
    int result=0;
    try{
        std::ofstream out("space4-"+action+".csv");
        if(!out)throw runtime_error("cannot create result CSV");
        out<<"viewer,format,pass,pause_ms,frame,included,width,height,latency_ms,polls,marker,gpu_before,gpu_after,working_mib\n";
        out<<std::fixed<<std::setprecision(3);
        if(pilot){
            for(auto f:{"JPEG","HEIC"})for(int a:{HYBRID,1,IV})runSpace(a,f,0,0,3,out);
        }else{
            for(int pass=1;pass<=2;pass++)for(int mode=0;mode<2;mode++){
                int gap=((pass+mode)%2)?350:0;
                int orders[4][3]={{0,1,2},{1,2,0},{0,2,1},{2,1,0}};
                for(int a:orders[(pass-1)*2+mode])runSpace(a,action,gap,pass,16,out);
            }
        }
    }catch(const std::exception& e){printf("ERROR: %s\n",e.what());result=1;}
    SetThreadExecutionState(ES_CONTINUOUS);timeEndPeriod(1);
    return result;
}
