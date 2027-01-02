// Per-user, visible in Task Manager. No overlay or game code runs in this process.
#define WIN32_LEAN_AND_MEAN
#define UNICODE
#define _UNICODE
#include <windows.h>
#include <tlhelp32.h>

namespace {
constexpr DWORD interval = 2000;
constexpr wchar_t stopName[] = L"Local\\LOLHextechAssistant.LeagueLink.Stop.v2";
constexpr wchar_t guardName[] = L"Local\\LOLHextechAssistant.LeagueLink.v2";
constexpr wchar_t desktopName[] = L"Local\\LOLHextechAssistant.Desktop.v1";
constexpr wchar_t managedName[] = L"Local\\LOLHextechAssistant.LeagueManaged.v1";
constexpr wchar_t prefKey[] = L"Software\\LOLHextechAssistant\\LeagueIntegration";
constexpr wchar_t program[] = L"海克斯符文助手.exe";
constexpr wchar_t client[] = L"LeagueClient.exe";
wchar_t self[32768], target[32768], folder[32768], actual[32768], known[32768];

struct Handle {
    HANDLE value;
    explicit Handle(HANDLE h) : value(h) {}
    Handle(const Handle&) = delete;
    ~Handle() { if (value && value != INVALID_HANDLE_VALUE) CloseHandle(value); }
};

bool same(const wchar_t* a, const wchar_t* b) {
    return CompareStringOrdinal(a,-1,b,-1,TRUE)==CSTR_EQUAL;
}
bool setting(const wchar_t* name, wchar_t* buf) {
    DWORD bytes = sizeof(known);
    return RegGetValueW(HKEY_CURRENT_USER, prefKey, name, RRF_RT_REG_SZ, nullptr, buf, &bytes)==ERROR_SUCCESS && *buf;
}
bool enabled() {
    DWORD value=0, bytes=sizeof(value);
    return RegGetValueW(HKEY_CURRENT_USER,prefKey,L"LaunchWithLeague",RRF_RT_REG_DWORD,nullptr,&value,&bytes)==ERROR_SUCCESS
        && value==1 && setting(L"LinkExecutable",known) && same(known,self);
}
bool present(const wchar_t* name) {
    Handle mutex(OpenMutexW(SYNCHRONIZE,FALSE,name));
    return mutex.value || GetLastError()==ERROR_ACCESS_DENIED;
}
bool prepare() {
    DWORD len=GetModuleFileNameW(nullptr,self,_countof(self));
    if (!len || len>=_countof(self)) return false;
    while (len && self[len-1]!=L'\\') --len;
    if (!len || len+_countof(program)>_countof(target)) return false;
    lstrcpynW(folder,self,len+1);
    lstrcpyW(target,folder);
    lstrcatW(target,program);
    return GetFileAttributesW(target)!=INVALID_FILE_ATTRIBUTES;
}
bool launch(DWORD pid) {
    if (present(desktopName) && !present(managedName)) return true;
    wchar_t args[96]=L"\"海克斯符文助手.exe\" --league-client ";
    wchar_t digits[12];
    int n=0;
    do { digits[n++]=wchar_t('0'+pid%10); pid/=10; } while(pid);
    int j=lstrlenW(args);
    while(n>0) args[j++]=digits[--n];
    args[j]=0;
    STARTUPINFOW si={};
    si.cb=sizeof(si);
    PROCESS_INFORMATION p={};
    // Always launch the installed sibling using its absolute path, never a path
    // supplied by a client process, registry value or command line.
    if(!CreateProcessW(target,args,nullptr,nullptr,FALSE,0,nullptr,folder,&si,&p)) return false;
    CloseHandle(p.hThread);
    CloseHandle(p.hProcess);
    return true;
}
HANDLE findClient(DWORD session,DWORD &pid) {
    Handle snapshot(CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS,0));
    if(snapshot.value==INVALID_HANDLE_VALUE) return nullptr;
    PROCESSENTRY32W entry;
    entry.dwSize=sizeof(entry);
    if(!Process32FirstW(snapshot.value,&entry)) return nullptr;
    do {
        if(!same(entry.szExeFile,client)) continue;
        DWORD owner;
        if(!ProcessIdToSessionId(entry.th32ProcessID,&owner) || owner!=session) continue;
        HANDLE h=OpenProcess(SYNCHRONIZE|PROCESS_QUERY_LIMITED_INFORMATION,FALSE,entry.th32ProcessID);
        if(!h) continue;
        DWORD size=_countof(actual);
        if(QueryFullProcessImageNameW(h,0,actual,&size) && WaitForSingleObject(h,0)==WAIT_TIMEOUT) {
            // A moved installation is revalidated by the desktop before startup.
            if(!setting(L"LinkClientImage",known) || same(actual,known) ||
               GetFileAttributesW(known)==INVALID_FILE_ATTRIBUTES) {
                pid=entry.th32ProcessID;
                return h;
            }
        }
        CloseHandle(h);
    } while(Process32NextW(snapshot.value,&entry));
    return nullptr;
}

// Dedicated mode. The desktop starts this instance through Windows consent.
// No startup, registry or update code in this branch. Only the state of the
// playbook shortcut can be returned; no text, arbitrary key, file or command.
bool sameUser(HANDLE proc) {
    HANDLE a=nullptr,b=nullptr;
    if(!OpenProcessToken(GetCurrentProcess(),TOKEN_QUERY,&a)) return false;
    Handle mine(a);
    if(!OpenProcessToken(proc,TOKEN_QUERY,&b)) return false;
    Handle theirs(b);
    alignas(TOKEN_USER) BYTE x[sizeof(TOKEN_USER)+SECURITY_MAX_SID_SIZE];
    alignas(TOKEN_USER) BYTE y[sizeof(TOKEN_USER)+SECURITY_MAX_SID_SIZE];
    DWORD n;
    return GetTokenInformation(a,TokenUser,x,sizeof(x),&n) &&
           GetTokenInformation(b,TokenUser,y,sizeof(y),&n) &&
           EqualSid(reinterpret_cast<TOKEN_USER*>(x)->User.Sid,
                    reinterpret_cast<TOKEN_USER*>(y)->User.Sid);
}
bool elevated(HANDLE process) {
    HANDLE token=nullptr;
    if(!OpenProcessToken(process,TOKEN_QUERY,&token)) return false;
    Handle owned(token);
    TOKEN_ELEVATION flag={};
    DWORD size=0;
    return GetTokenInformation(token,TokenElevation,&flag,sizeof(flag),&size) && flag.TokenIsElevated!=0;
}
bool imageOf(HANDLE h,const wchar_t* expected,bool suffix=false) {
    DWORD count=_countof(actual);
    if(!QueryFullProcessImageNameW(h,0,actual,&count)) return false;
    DWORD n=lstrlenW(expected);
    return suffix ? count>n && same(actual+count-n,expected) : same(actual,expected);
}
bool ownerIs(DWORD pid) {
    DWORD fg=0;
    HWND w=GetForegroundWindow();
    return w && GetWindowThreadProcessId(w,&fg) && fg==pid;
}
bool held(int vk) {return (GetAsyncKeyState(vk)&0x8000)!=0;}
bool bookRequest(const wchar_t* s, DWORD& pid, wchar_t* name) {
    constexpr wchar_t prefix[]=L"--playbook ";
    if(lstrlenW(s)<int(_countof(prefix)) ||
       CompareStringOrdinal(s,_countof(prefix)-1,prefix,_countof(prefix)-1,FALSE)!=CSTR_EQUAL) return false;
    s+=_countof(prefix)-1;
    pid=0;
    while(*s>=L'0' && *s<=L'9') {
        DWORD d=*s++-L'0';
        if(pid>(MAXDWORD-d)/10) return false;
        pid=pid*10+d;
    }
    if(!pid || *s!=L' ' || lstrlenW(++s)!=32) return false;
    for(int i=0;i<32;i++) if(!(s[i]>=L'0' && s[i]<=L'9') && !(s[i]>=L'a' && s[i]<=L'f')) return false;
    lstrcpyW(name,L"Local\\HaiDou.Playbook.");
    lstrcatW(name,s);
    return true;
}
int playbook(const wchar_t* command) {
    DWORD desktop=0,session=0,other=0;
    wchar_t name[80];
    if(!bookRequest(command,desktop,name) || !elevated(GetCurrentProcess()) || !prepare() ||
       !ProcessIdToSessionId(GetCurrentProcessId(),&session) ||
       !ProcessIdToSessionId(desktop,&other) || other!=session) return 2;
    Handle parent(OpenProcess(SYNCHRONIZE|PROCESS_QUERY_LIMITED_INFORMATION,FALSE,desktop));
    if(!parent.value || !imageOf(parent.value,target) || !sameUser(parent.value)) return 3;
    Handle channel(OpenFileMappingW(FILE_MAP_READ|FILE_MAP_WRITE,FALSE,name));
    lstrcatW(name,L".wake");
    Handle wake(OpenEventW(SYNCHRONIZE,FALSE,name));
    if(!channel.value || !wake.value) return 4;
    // Two aligned words in the parent's per-launch page. Request: game PID
    // and liveness. Reply: game PID, sample time and allowed hold/release.
    auto data=static_cast<volatile LONG64*>(MapViewOfFile(channel.value,FILE_MAP_READ|FILE_MAP_WRITE,0,0,24));
    if(!data) return 5;
    // Signal only after elevation, user/session and both IPC checks succeeded.
    // With an earlier parent the optional status event is absent.
    {
        lstrcatW(name,L".ready");
        Handle ready(OpenEventW(EVENT_MODIFY_STATE,FALSE,name));
        if(ready.value) SetEvent(ready.value);
    }
    HANDLE wait[]={parent.value,wake.value};
    DWORD pid=0,delay=INFINITE;
    HANDLE game=nullptr;
    bool blocked=false,down=false;
    unsigned sequence=0;
    for(;;) {
        DWORD reason=WaitForMultipleObjects(2,wait,FALSE,delay);
        if(reason!=WAIT_TIMEOUT && reason!=WAIT_OBJECT_0+1) break;
        ULONGLONG request=InterlockedCompareExchange64(data,0,0);
        DWORD wanted=DWORD(request>>32),now=GetTickCount();
        bool live=wanted && DWORD(now-DWORD(request))<=400 && ownerIs(wanted);
        if(game && (!live || pid!=wanted || WaitForSingleObject(game,0)!=WAIT_TIMEOUT)) {
            CloseHandle(game);game=nullptr;pid=0;
        }
        if(live && !game) {
            Handle check(OpenProcess(SYNCHRONIZE|PROCESS_QUERY_LIMITED_INFORMATION,FALSE,wanted));
            if(check.value && ProcessIdToSessionId(wanted,&other) && session==other &&
               imageOf(check.value,L"\\Game\\League of Legends.exe",true) && sameUser(check.value) && elevated(check.value)) {
                game=check.value;check.value=nullptr;pid=wanted;
            }
        }
        if(!live || !game || !ownerIs(pid)) {
            InterlockedExchange64(data+1,0);
            down=blocked=false;
            delay=INFINITE;
            continue;
        }
        // The desktop publishes one validated preference after saving settings.
        LONG key=*reinterpret_cast<volatile LONG*>(data+2);
        bool allowed=(key>=0x41 && key<=0x5A) || (key>=0x30 && key<=0x39) ||
            (key>=0x70 && key<=0x7B) || (key>=0xBA && key<=0xC0) ||
            (key>=0xDB && key<=0xDE) || key==0xE2;
        bool wave=allowed && held(key);
        if(!wave) blocked=false;
        else if(held(VK_CONTROL)||held(VK_MENU)||held(VK_LWIN)||held(VK_RWIN)||held(VK_ESCAPE)) blocked=true;
        bool current=wave && !blocked && ownerIs(pid);
        if(current && !down) sequence=(sequence+2)&14;
        down=current;
        ULONGLONG reply=(ULONGLONG(pid)<<32)|(now&~15u)|sequence|(current?1u:0u);
        InterlockedExchange64(data+1,LONG64(reply));
        delay=10;
    }
    InterlockedExchange64(data+1,0);
    if(game) CloseHandle(game);
    UnmapViewOfFile((const void*)data);
    return 0;
}
}

int WINAPI wWinMain(HINSTANCE,HINSTANCE,LPWSTR command,int) {
    if(command && *command) return playbook(command);
    if(!prepare() || !enabled()) return 0;
    Handle guard(CreateMutexW(nullptr,FALSE,guardName));
    if(!guard.value) return 1;
    if(GetLastError()==ERROR_ALREADY_EXISTS) return 0;
    Handle stop(CreateEventW(nullptr,TRUE,FALSE,stopName));
    DWORD session;
    if(!stop.value || !ProcessIdToSessionId(GetCurrentProcessId(),&session)) return 1;
    while(WaitForSingleObject(stop.value,0)==WAIT_TIMEOUT) {
        DWORD pid=0;
        Handle bound(findClient(session,pid));
        if(!bound.value) {
            if(WaitForSingleObject(stop.value,interval)!=WAIT_TIMEOUT) break;
            continue;
        }
        HANDLE wait[]={stop.value,bound.value};
        if(!enabled()) break;
        if(WaitForMultipleObjects(2,wait,FALSE,0)!=WAIT_TIMEOUT) continue;
        if(!launch(pid)) return 1;
        // Same session, same client. A user who exits the assistant is left alone.
        const DWORD result=WaitForMultipleObjects(2,wait,FALSE,INFINITE);
        if(result==WAIT_OBJECT_0) break;
        if(result!=WAIT_OBJECT_0+1) return 1;
    }
    return 0;
}
