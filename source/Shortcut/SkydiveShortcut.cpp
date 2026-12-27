#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <algorithm>
#include <appmodel.h>
#include <tlhelp32.h>
#include <objbase.h>
#include <shellapi.h>
#include <shobjidl.h>
#include <strsafe.h>
#include "Gesture.h"

namespace {
constexpr wchar_t AppID[]=L"OpenAI.Codex_2p2nqsd0c76g0!Skydive";
constexpr wchar_t Family[]=L"OpenAI.Codex_2p2nqsd0c76g0";
constexpr wchar_t ClassName[]=L"SkydiveVoicePortable.MiddleClick.v1";
constexpr wchar_t MutexName[]=L"Local\\SkydiveVoicePortable.MiddleClick.v1";
// Check this name only for a conflict with the original listener. Never
// create, signal, stop, or otherwise control an existing installation.
constexpr wchar_t LegacyMutex[]=L"Local\\NDS.Skydive.MiddleClick.1";
constexpr wchar_t ConflictText[]=L"Another Skyweave shortcut listener may be active. "
    L"Only one listener can use Ctrl + middle-click. Portable Shortcut will not take over.";
#ifdef SHORTCUT_TEST
// Tests populate process-private names and never touch the installed companion.
wchar_t VoiceReady[128]{},VoiceClosed[128]{};
#else
constexpr wchar_t VoiceReady[]=L"Local\\SkydiveVoicePortable_Ready_v1";
constexpr wchar_t VoiceClosed[]=L"Local\\SkydiveVoicePortable_Closed_v1";
#endif
constexpr UINT ToggleMsg=WM_APP+1, Finished=WM_APP+2, TrayMsg=WM_APP+3, Status=WM_APP+4, VoiceWarning=WM_APP+5;
constexpr UINT_PTR HoldTimer=1;
HWND host=nullptr;
HHOOK hook=nullptr;
Gesture gesture;
bool paused=false, working=false, shortcutPending=false;
ULONGLONG lastSwitch=0;
UINT taskbarCreated=0;
NOTIFYICONDATAW tray{};
HICON icon=nullptr;
enum ActionResult { ok,launchFailed,closeFailed,ambiguous,dialogOpen,starting,voiceUnavailable,listenerConflict,voiceMissing,setupNeeded,declined,windowConflict,windowScanFailed,workerFailed };

struct Handle {
    HANDLE value=nullptr;
    explicit Handle(HANDLE h=nullptr):value(h){}
    Handle(const Handle&)=delete;
    Handle& operator=(const Handle&)=delete;
    ~Handle(){if(value && value!=INVALID_HANDLE_VALUE)CloseHandle(value);}
};
bool legacyConflict(){
    Handle legacy(OpenMutexW(SYNCHRONIZE,FALSE,LegacyMutex));
    return legacy.value!=nullptr || GetLastError()!=ERROR_FILE_NOT_FOUND;
}
// Only a local, adjacent portable executable is eligible. Never consult
// the current working directory, PATH, a profile or an installed companion.
struct CompanionPath {
    wchar_t dir[2048]{},file[2048]{};
    bool resolve(){
        DWORD len=GetModuleFileNameW(nullptr,dir,ARRAYSIZE(dir));
        if(len<4 || len>=ARRAYSIZE(dir) || dir[1]!=L':' || dir[2]!=L'\\')return false;
        wchar_t root[]={dir[0],L':',L'\\',L'\0'};
        UINT type=GetDriveTypeW(root);
        if(type!=DRIVE_FIXED && type!=DRIVE_REMOVABLE)return false;
        wchar_t *slash=wcsrchr(dir,L'\\');
        if(!slash)return false;
        slash[1]=L'\0';
        if(FAILED(StringCchPrintfW(file,ARRAYSIZE(file),L"%sSkydive Voice.exe",dir)))return false;
        DWORD attr=GetFileAttributesW(file);
        return attr!=INVALID_FILE_ATTRIBUTES &&
            !(attr&(FILE_ATTRIBUTE_DIRECTORY|FILE_ATTRIBUTE_REPARSE_POINT|FILE_ATTRIBUTE_OFFLINE));
    }
    bool configured() const {
        wchar_t args[2100]{};
        if(FAILED(StringCchPrintfW(args,ARRAYSIZE(args),L"\"%s\" --check-setup",file)))return false;
        STARTUPINFOW si{};si.cb=sizeof(si);
        PROCESS_INFORMATION pi{};
        if(!CreateProcessW(file,args,nullptr,nullptr,FALSE,CREATE_NO_WINDOW,nullptr,dir,&si,&pi))return false;
        Handle child(pi.hProcess),thread(pi.hThread);
        DWORD code=1;
        return WaitForSingleObject(child.value,5000)==WAIT_OBJECT_0 &&
               GetExitCodeProcess(child.value,&code) && code==0;
    }
};
bool sameSession(DWORD pid){
    DWORD a=0,b=0;
    return ProcessIdToSessionId(pid,&a) && ProcessIdToSessionId(GetCurrentProcessId(),&b) && a==b;
}
bool targetName(const wchar_t *filename,const wchar_t *family) {
    return !_wcsicmp(filename,L"Skydive.exe") && !_wcsicmp(family,Family);
}
bool verified(HANDLE h){
    if(!h || WaitForSingleObject(h,0)!=WAIT_TIMEOUT || !sameSession(GetProcessId(h)))return false;
    wchar_t family[PACKAGE_FAMILY_NAME_MAX_LENGTH+1]{};
    UINT32 len=ARRAYSIZE(family);
    wchar_t path[2048]{}; DWORD chars=ARRAYSIZE(path);
    if(GetPackageFamilyName(h,&len,family)!=ERROR_SUCCESS ||
       !QueryFullProcessImageNameW(h,0,path,&chars))return false;
    const wchar_t* slash=wcsrchr(path,L'\\');
    return slash && targetName(slash+1,family);
}
// The launcher may return ChatGPT's process ID. Never use it as the close
// target. Re-discover the independent Skydive process in this desktop session.
ActionResult locate(Handle& app){
    Handle snapshot(CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS,0));
    if(snapshot.value==INVALID_HANDLE_VALUE)return ambiguous;
    PROCESSENTRY32W row{}; row.dwSize=sizeof(row);
    if(!Process32FirstW(snapshot.value,&row))return ambiguous;
    do {
        if(_wcsicmp(row.szExeFile,L"Skydive.exe"))continue;
        DWORD candidateSession=0,ourSession=0;
        if(!ProcessIdToSessionId(row.th32ProcessID,&candidateSession) ||
           !ProcessIdToSessionId(GetCurrentProcessId(),&ourSession))return ambiguous;
        if(candidateSession!=ourSession)continue;
        Handle candidate(OpenProcess(SYNCHRONIZE|PROCESS_QUERY_LIMITED_INFORMATION,FALSE,row.th32ProcessID));
        if(!verified(candidate.value) || app.value)return ambiguous;
        app.value=candidate.value; candidate.value=nullptr;
    }while(Process32NextW(snapshot.value,&row));
    return GetLastError()==ERROR_NO_MORE_FILES?ok:ambiguous;
}

bool voiceReady(){
    // Release immediately so we cannot keep an old owner's event alive.
    Handle ready(OpenEventW(SYNCHRONIZE,FALSE,VoiceReady));
    return ready.value && WaitForSingleObject(ready.value,0)==WAIT_OBJECT_0;
}
void notifyClosed(ActionResult result,ActionResult scan,bool present){
    if(result!=ok || scan!=ok || present)return;
    // Voice rechecks on its UI thread and disposes its own audio worker.
    Handle closed(OpenEventW(EVENT_MODIFY_STATE,FALSE,VoiceClosed));
    if(closed.value)SetEvent(closed.value);
}
struct VoiceLink {
    HANDLE app;
    bool alive() const {return verified(app);}
    void pause() const {WaitForSingleObject(app,125);}
    void start() const {
        CompanionPath companion;
        wchar_t args[2100]{};
        if(legacyConflict() || !companion.resolve() ||
           FAILED(StringCchPrintfW(args,ARRAYSIZE(args),L"\"%s\" --with-skydive",companion.file)))return;
        Handle current;
        if(locate(current)!=ok || !current.value || GetProcessId(current.value)!=GetProcessId(app) ||
           !alive() || voiceReady())return;
        // The linked GUI starts hidden and shows its own panel after attachment.
        // Do not override its first ShowWindow call with SW_HIDE.
        STARTUPINFOW si{};si.cb=sizeof(si);
        PROCESS_INFORMATION pi{};
        if(CreateProcessW(companion.file,args,nullptr,nullptr,FALSE,CREATE_NO_WINDOW,nullptr,companion.dir,&si,&pi)){
            CloseHandle(pi.hThread);CloseHandle(pi.hProcess);
        }
    }
};
template<class Link>
ActionResult ensureVoice(const Link& link){
    // Allow a running portable Voice one second to attach, then request one
    // launch beside this executable. Stop if the verified session has ended.
    for(int i=0;i<48;++i){
        if(voiceReady() || !link.alive())return ok;
        if(i==8)link.start();
        link.pause();
    }
    return voiceReady() || !link.alive()?ok:voiceUnavailable;
}

ActionResult launch(Handle& launched){
    const HRESULT init=CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED);
    if(FAILED(init))return launchFailed;
    IApplicationActivationManager *manager=nullptr;
    HRESULT hr=CoCreateInstance(CLSID_ApplicationActivationManager,nullptr,CLSCTX_LOCAL_SERVER,
                                IID_PPV_ARGS(&manager));
    if(SUCCEEDED(hr)){
        CoAllowSetForegroundWindow(manager,nullptr);
        DWORD launchOnly=0;
        hr=manager->ActivateApplication(AppID,nullptr,AO_NONE,&launchOnly);
        manager->Release();
    }
    CoUninitialize();
    if(FAILED(hr)) {
        SHELLEXECUTEINFOW shell{};
        shell.cbSize=sizeof(shell);shell.fMask=SEE_MASK_FLAG_NO_UI;
        shell.lpFile=L"shell:AppsFolder\\OpenAI.Codex_2p2nqsd0c76g0!Skydive";
        shell.nShow=SW_SHOWNORMAL;
        if(!ShellExecuteExW(&shell))return launchFailed;
    }
    for(int i=0;i<60;++i){
        Handle app;
        if(locate(app)==ok && app.value){
            launched.value=app.value;app.value=nullptr;return ok;
        }
        Sleep(125);
    }
    return starting;
}

// A single Skydive UI thread can have two top-level windows named Skydive.
// Only resolve the observed application + non-activating floating pair.
// Leave two application windows, different threads and unknown pairs ambiguous.
enum class RootKind { other,application,floating };
constexpr RootKind rootKind(LONG_PTR style,bool skydiveClass){
    if(style&WS_EX_APPWINDOW)return skydiveClass?RootKind::application:RootKind::other;
    constexpr LONG_PTR floatingStyle=WS_EX_TOPMOST|WS_EX_NOACTIVATE;
    return (style&floatingStyle)==floatingStyle?RootKind::floating:RootKind::other;
}
constexpr bool matchesPair(RootKind a,RootKind b,DWORD first,DWORD second){
    return first!=0 && first==second &&
        ((a==RootKind::application && b==RootKind::floating) ||
         (a==RootKind::floating && b==RootKind::application));
}
// The two extended styles observed on the running app, in either enumeration order.
static_assert(matchesPair(rootKind(0x08040100,true),rootKind(0x08000108,false),1,1));
static_assert(matchesPair(rootKind(0x08000108,false),rootKind(0x08040100,true),1,1));
static_assert(!matchesPair(RootKind::application,RootKind::application,1,1));
static_assert(!matchesPair(RootKind::application,RootKind::floating,1,2));
static_assert(!matchesPair(RootKind::application,RootKind::other,1,1));

struct RootWindows {
    HWND chosen=nullptr;
    DWORD thread=0;
    RootKind kind=RootKind::other;
    bool paired=false,conflict=false;
    void add(HWND window,DWORD tid,RootKind role){
        if(!chosen){chosen=window;thread=tid;kind=role;return;}
        if(paired || !matchesPair(kind,role,thread,tid)){conflict=true;return;}
        paired=true;
        if(role==RootKind::application){chosen=window;kind=role;}
    }
};
struct WindowInfo {
    DWORD pid=0;
    RootWindows visibleRoots,hiddenRoots;
    HWND alternate=nullptr;
    bool dialog=false,uncertain=false,multipleOwned=false;
    bool conflict() const {
        return visibleRoots.conflict || multipleOwned ||
               (!visibleRoots.chosen && !alternate && hiddenRoots.conflict);
    }
    HWND target() const {
        return visibleRoots.chosen?visibleRoots.chosen:(alternate?alternate:hiddenRoots.chosen);
    }
};
BOOL CALLBACK findWindow(HWND window,LPARAM data){
    auto& info=*reinterpret_cast<WindowInfo*>(data);
    DWORD pid=0;
    const DWORD tid=GetWindowThreadProcessId(window,&pid);
    if(pid!=info.pid)return TRUE;
    wchar_t cls[128]{},title[128]{};
    if(!tid || !GetClassNameW(window,cls,ARRAYSIZE(cls))){info.uncertain=true;return TRUE;}
    if(!_wcsicmp(cls,L"OpenAI.Skydive.Overlay"))return TRUE;
    const bool visible=IsWindowVisible(window)!=FALSE;
    HWND owner=GetWindow(window,GW_OWNER);
    SetLastError(ERROR_SUCCESS);
    const LONG_PTR style=GetWindowLongPtrW(window,GWL_EXSTYLE);
    if(!style && GetLastError()!=ERROR_SUCCESS){info.uncertain=true;return TRUE;}
    if(visible && (!_wcsicmp(cls,L"#32770") || (style&WS_EX_DLGMODALFRAME) ||
                  (owner && !IsWindowEnabled(owner)))){
        info.dialog=true;return TRUE;
    }
    SetLastError(ERROR_SUCCESS);
    if(!GetWindowTextW(window,title,ARRAYSIZE(title)) && GetLastError()!=ERROR_SUCCESS){
        info.uncertain=true;return TRUE;
    }
    if(_wcsicmp(title,L"Skydive"))return TRUE;
    if(!IsWindowEnabled(window)){
        HWND popup=GetLastActivePopup(window);
        if(visible || (popup && popup!=window && IsWindowVisible(popup)))info.dialog=true;
        return TRUE;
    }
    if(!visible && owner)return TRUE;
    if(owner){
        if(info.alternate)info.multipleOwned=true;
        else info.alternate=window;
    }else{
        constexpr wchar_t prefix[]=L"OpenAI.Skydive.";
        auto& roots=visible?info.visibleRoots:info.hiddenRoots;
        roots.add(window,tid,rootKind(style,_wcsnicmp(cls,prefix,ARRAYSIZE(prefix)-1)==0));
    }
    return TRUE;
}
bool sameInstance(HANDLE original,HANDLE current){
    FILETIME first{},second{},end{},kernel{},user{};
    return verified(original) && verified(current) && GetProcessId(original)==GetProcessId(current) &&
           GetProcessTimes(original,&first,&end,&kernel,&user) &&
           GetProcessTimes(current,&second,&end,&kernel,&user) && CompareFileTime(&first,&second)==0;
}
ActionResult checkClose(HANDLE original,WindowInfo& info){
    if(legacyConflict())return listenerConflict;
    Handle current;
    if(locate(current)!=ok || !sameInstance(original,current.value))return ambiguous;
    info=WindowInfo{GetProcessId(original)};
    if(!EnumWindows(findWindow,reinterpret_cast<LPARAM>(&info)))return windowScanFailed;
    if(info.dialog)return dialogOpen;
    if(info.uncertain)return windowScanFailed;
    if(info.conflict())return windowConflict;
    if(!verified(original))return ambiguous;
    return ok;
}
ActionResult closeApp(HANDLE h,bool fromShortcut=false){
    WindowInfo info{};
    auto state=checkClose(h,info);
    if(state!=ok)return WaitForSingleObject(h,0)==WAIT_OBJECT_0?ok:state;
    // Retry discovery once during startup, but never post two successful closes.
    for(int attempt=0;attempt<2;++attempt){
        HWND target=info.target();
        bool posted=false;
        if(target){
            DWORD pid=0;
            GetWindowThreadProcessId(target,&pid);
            if(pid!=info.pid)return windowScanFailed;
            if(!verified(h))return ambiguous;
            posted=PostMessageW(target,WM_CLOSE,0,0)!=FALSE;
        }
        // Give a slow shutdown time to finish. A hidden logo does not prove exit.
        if(WaitForSingleObject(h,posted?4000:500)==WAIT_OBJECT_0)return ok;
        state=checkClose(h,info);
        if(WaitForSingleObject(h,0)==WAIT_OBJECT_0)return ok;
        if(state!=ok)return state;
        if(posted || !info.target())break;
    }
    if(!fromShortcut)return closeFailed;

    // A choice applies only to this click and this original process handle.
    const int answer=MessageBoxW(nullptr,
        L"Skydive is still running and may still be listening.\n\n"
        L"Force Skydive to quit? This can interrupt work and lose unsaved changes.\n\n"
        L"Choose No to leave it running.",
        L"Skyweave shortcut",MB_YESNO|MB_DEFBUTTON2|MB_ICONWARNING|MB_SETFOREGROUND|MB_TOPMOST);
    if(WaitForSingleObject(h,0)==WAIT_OBJECT_0)return ok;
    if(answer!=IDYES)return answer==IDNO?declined:closeFailed;

    // A dialog or replacement session may have appeared while the user decided.
    // Request termination rights only after Yes. Never act on a new process.
    Handle exact(OpenProcess(PROCESS_TERMINATE|PROCESS_QUERY_LIMITED_INFORMATION|SYNCHRONIZE,
                             FALSE,GetProcessId(h)));
    if(!exact.value)return WaitForSingleObject(h,0)==WAIT_OBJECT_0?ok:closeFailed;
    if(!sameInstance(h,exact.value))return WaitForSingleObject(h,0)==WAIT_OBJECT_0?ok:ambiguous;
    state=checkClose(h,info);
    if(WaitForSingleObject(h,0)==WAIT_OBJECT_0)return ok;
    if(state!=ok)return state;
    if(!TerminateProcess(exact.value,1))return WaitForSingleObject(h,0)==WAIT_OBJECT_0?ok:closeFailed;
    return WaitForSingleObject(h,4000)==WAIT_OBJECT_0?ok:closeFailed;
}
ActionResult checkSetup(){
    CompanionPath companion;
    if(!companion.resolve())return voiceMissing;
    return companion.configured()?ok:setupNeeded;
}
ActionResult toggle(Handle& launched,bool direct=false,bool fromShortcut=false){
    if(legacyConflict())return listenerConflict;
    Handle app;
    auto result=locate(app);
    if(result!=ok)return result;
    if(!app.value || direct){
        const auto setup=checkSetup();
        if(setup!=ok)return setup;
        Handle check;
        if(legacyConflict())return listenerConflict;
        if(locate(check)!=ok)return ambiguous;
        if(!app.value)return check.value?ambiguous:launch(launched);
        if(!check.value || GetProcessId(check.value)!=GetProcessId(app.value))return ambiguous;
    }
    result=closeApp(app.value,fromShortcut);
    if(result==ok){
        Handle current;
        auto scan=locate(current);
        notifyClosed(result,scan,current.value!=nullptr);
    }
    return result;
}
template<bool fromShortcut>
DWORD WINAPI work(void*){
    Handle launched;
    const auto result=toggle(launched,false,fromShortcut);
    // Allow another click to close Skydive even while Voice is starting.
    PostMessageW(host,Finished,static_cast<WPARAM>(result),0);
    if(launched.value && ensureVoice(VoiceLink{launched.value})==voiceUnavailable)
        PostMessageW(host,VoiceWarning,0,0);
    return 0;
}

// No keyboard hook. Check these modifiers only on the initial middle press.
bool down(int key){return (GetAsyncKeyState(key)&0x8000)!=0;}
void deliverMiddle(bool includeUp){
    INPUT events[2]{};
    events[0].type=events[1].type=INPUT_MOUSE;
    events[0].mi.dwFlags=MOUSEEVENTF_MIDDLEDOWN;
    events[1].mi.dwFlags=MOUSEEVENTF_MIDDLEUP;
    SendInput(includeUp?2:1,events,sizeof(INPUT));
}
LRESULT CALLBACK onMouse(int code,WPARAM msg,LPARAM param){
    if(code!=HC_ACTION || paused || (!gesture.pending && msg!=WM_MBUTTONDOWN))
        return CallNextHookEx(hook,code,msg,param);
    const auto& mouse=*reinterpret_cast<const MSLLHOOKSTRUCT*>(param);
    const bool injected=(mouse.flags&LLMHF_INJECTED)!=0;
    bool ctrl=false;
    if(msg==WM_MBUTTONDOWN && !injected){
        ctrl=shortcutModifiers(down(VK_CONTROL),down(VK_SHIFT),down(VK_MENU),down(VK_LWIN)||down(VK_RWIN));
    }
    const auto decision=gesture.input(static_cast<UINT>(msg),mouse.pt,mouse.time,ctrl,injected);
    if(decision==Result::block){
        SetTimer(host,HoldTimer,gesture.hold,nullptr);
        return 1;
    }
    if(decision==Result::toggle){
        KillTimer(host,HoldTimer);
        if(!shortcutPending)shortcutPending=PostMessageW(host,ToggleMsg,1,0)!=FALSE;
        return 1;
    }
    if(decision==Result::resumeDrag || decision==Result::finishDrag){
        KillTimer(host,HoldTimer);
        deliverMiddle(decision==Result::finishDrag);
        if(decision==Result::finishDrag)return 1;
    }
    return CallNextHookEx(hook,code,msg,param);
}

HICON makeIcon(){
    BITMAPV5HEADER header{};header.bV5Size=sizeof(header);header.bV5Width=32;header.bV5Height=-32;
    header.bV5Planes=1;header.bV5BitCount=32;header.bV5Compression=BI_BITFIELDS;
    header.bV5RedMask=0xff0000;header.bV5GreenMask=0xff00;header.bV5BlueMask=0xff;header.bV5AlphaMask=0xff000000;
    void *bits=nullptr;
    HBITMAP color=CreateDIBSection(nullptr,reinterpret_cast<BITMAPINFO*>(&header),DIB_RGB_COLORS,&bits,nullptr,0);
    BYTE zero[128]{};HBITMAP mask=CreateBitmap(32,32,1,1,zero);
    if(!color || !mask){if(color)DeleteObject(color);if(mask)DeleteObject(mask);return nullptr;}
    for(int y=0;y<32;++y)for(int x=0;x<32;++x){
        int cx=2*x-31,cy=y<11?2*y-22:y>20?2*y-40:0;
        int r=cx*cx+cy*cy;DWORD c=0;
        if(r<23*23)c=r>16*16?0xFF6CEEBF:0xFF141822;
        if(abs(cx)<=3 && y>=5 && y<15)c=0xFFFFFFFF;
        reinterpret_cast<DWORD*>(bits)[y*32+x]=c;
    }
    ICONINFO ii{TRUE,0,0,mask,color};
    HICON out=CreateIconIndirect(&ii);DeleteObject(mask);DeleteObject(color);return out;
}
void updateTray(bool add){
    tray.cbSize=sizeof(tray);tray.hWnd=host;tray.uID=1;tray.uCallbackMessage=TrayMsg;
    tray.uFlags=NIF_MESSAGE|NIF_ICON|NIF_TIP;tray.hIcon=icon;
    StringCchCopyW(tray.szTip,ARRAYSIZE(tray.szTip),paused?L"Skyweave Portable shortcut paused":L"Skyweave Portable shortcut  |  Ctrl + middle-click");
    Shell_NotifyIconW(add?NIM_ADD:NIM_MODIFY,&tray);
}
void warning(ActionResult res){
    if(res==ok || res==declined)return;
    tray.uFlags=NIF_INFO;tray.dwInfoFlags=NIIF_WARNING;
    StringCchCopyW(tray.szInfoTitle,ARRAYSIZE(tray.szInfoTitle),L"Skyweave shortcut");
    const wchar_t* text=res==launchFailed?L"Windows could not open Skydive. Check the ChatGPT installation.":
        res==closeFailed?L"Skydive may still be listening. Use Quit in Skydive to finish closing.":
        res==windowConflict?L"Several Skydive windows match. Use Quit in Skydive to choose what to close.":
        res==windowScanFailed?L"Could not verify the Skydive window. Check whether it is still open before trying again.":
        res==workerFailed?L"Windows could not start the shortcut action. Please try again.":
        res==dialogOpen?L"Please finish the open dialog in Skydive before closing.":
        res==starting?L"The launch was requested. Skydive has not appeared yet.":
        res==voiceUnavailable?L"Skyweave did not connect to Skydive. Run Skydive Voice.exe in the portable folder.":
        res==voiceMissing?L"Cannot find a local Skydive Voice.exe beside this shortcut. Skydive was not launched.":
        res==setupNeeded?L"Run portable Skydive Voice.exe first. Setup could not be verified or Skyweave is already running.":
        res==listenerConflict?ConflictText:
        L"Could not verify one Skydive process. Check whether Skydive is still open.";
    StringCchCopyW(tray.szInfo,ARRAYSIZE(tray.szInfo),text);Shell_NotifyIconW(NIM_MODIFY,&tray);
}
void popup(){
    HMENU menu=CreatePopupMenu();
    AppendMenuW(menu,MF_STRING|MF_DISABLED,0,L"Ctrl + middle-click");
    AppendMenuW(menu,MF_STRING|(working?MF_GRAYED:0),1,L"Open or close Skydive");
    AppendMenuW(menu,MF_STRING,2,paused?L"Resume shortcut":L"Pause shortcut");
    AppendMenuW(menu,MF_SEPARATOR,0,nullptr);
    AppendMenuW(menu,MF_STRING,3,L"Exit shortcut listener");
    POINT at{};GetCursorPos(&at);SetForegroundWindow(host);
    int cmd=TrackPopupMenu(menu,TPM_RETURNCMD|TPM_RIGHTBUTTON,at.x,at.y,0,host,nullptr);
    DestroyMenu(menu);PostMessageW(host,WM_NULL,0,0);
    if(cmd==1)PostMessageW(host,ToggleMsg,0,0);
    if(cmd==2){paused=!paused;gesture.clear();KillTimer(host,HoldTimer);updateTray(false);}
    if(cmd==3)DestroyWindow(host);
}
LRESULT CALLBACK windowProc(HWND window,UINT msg,WPARAM w,LPARAM l){
    if(taskbarCreated && msg==taskbarCreated){updateTray(true);return 0;}
    switch(msg){
        case Status:return hook?(paused?2:1):0;
        case ToggleMsg:
            // Only a completed physical shortcut may offer a forced quit.
            if(w==1){
                if(!shortcutPending)return 0;
                shortcutPending=false;
                if(paused)return 0;
            }
            if(switchAllowed(working,lastSwitch,GetTickCount64(),GetDoubleClickTime())){
                working=true;lastSwitch=GetTickCount64();
                const auto worker=w==1?work<true>:work<false>;
                Handle thread(CreateThread(nullptr,0,worker,nullptr,0,nullptr));
                if(!thread.value){working=false;warning(workerFailed);}
            }
            return 0;
        case Finished:
            working=false;
            if(w==listenerConflict){
                paused=true;
                gesture.clear();KillTimer(host,HoldTimer);updateTray(false);
            }
            warning(static_cast<ActionResult>(w));return 0;
        case VoiceWarning:if(!voiceReady())warning(voiceUnavailable);return 0;
        case WM_TIMER:
            if(w==HoldTimer){
                if(gesture.expire(GetTickCount())==Result::resumeDrag)deliverMiddle(false);
                if(!gesture.pending)KillTimer(window,HoldTimer);
            }
            return 0;
        case TrayMsg:
            if(l==WM_RBUTTONUP || l==WM_LBUTTONUP || l==WM_CONTEXTMENU)popup();
            return 0;
        case WM_DESTROY:PostQuitMessage(0);return 0;
    }
    return DefWindowProcW(window,msg,w,l);
}
}

#ifndef SHORTCUT_TEST
int WINAPI wWinMain(HINSTANCE instance,HINSTANCE,PWSTR args,int){
    SetProcessDPIAware();
    if(!_wcsicmp(args,L"--status")){
        DWORD_PTR status=0;HWND target=FindWindowW(ClassName,nullptr);
        return target && SendMessageTimeoutW(target,Status,0,0,SMTO_ABORTIFHUNG,1000,&status) && status==1?0:1;
    }
    if(legacyConflict()){
        MessageBoxW(nullptr,ConflictText,L"Skyweave Portable Shortcut",MB_OK|MB_ICONINFORMATION);
        return listenerConflict;
    }
    if(!_wcsicmp(args,L"--toggle")){
        Handle launched;
        auto result=toggle(launched,true);
        return static_cast<int>(launched.value?ensureVoice(VoiceLink{launched.value}):result);
    }
    paused=!_wcsicmp(args,L"--paused");
    if(*args && !paused)return ERROR_INVALID_PARAMETER;
    Handle mutex(CreateMutexW(nullptr,FALSE,MutexName));
    if(!mutex.value)return 3;
    if(GetLastError()==ERROR_ALREADY_EXISTS)return 0;
    // Check setup before registering a global shortcut, including when a
    // native session already exists. Leave --status free of side effects.
    const auto setup=checkSetup();
    if(setup!=ok){
        MessageBoxW(nullptr,setup==voiceMissing?
            L"Keep Skydive Voice.exe beside this listener. No shortcut was registered.":
            L"Finish or close portable setup in Skydive Voice.exe first. Check for another Skyweave instance. No shortcut was registered.",
            L"Skyweave Portable Shortcut",MB_OK|MB_ICONINFORMATION);
        return setup;
    }
    if(legacyConflict())return listenerConflict;
    WNDCLASSW wc{};wc.hInstance=instance;wc.lpfnWndProc=windowProc;wc.lpszClassName=ClassName;
    if(!RegisterClassW(&wc))return 4;
    host=CreateWindowExW(WS_EX_TOOLWINDOW,ClassName,L"Skyweave shortcut",WS_POPUP,0,0,0,0,nullptr,nullptr,instance,nullptr);
    if(!host)return 5;
    gesture.dx=std::max(5L,static_cast<LONG>(GetSystemMetrics(SM_CXDRAG)));
    gesture.dy=std::max(5L,static_cast<LONG>(GetSystemMetrics(SM_CYDRAG)));
    gesture.hold=GetDoubleClickTime()<550?550:GetDoubleClickTime();
    hook=SetWindowsHookExW(WH_MOUSE_LL,onMouse,instance,0);
    if(!hook)return 6;
    taskbarCreated=RegisterWindowMessageW(L"TaskbarCreated");
    icon=makeIcon();updateTray(true);
    MSG msg{};
    while(GetMessageW(&msg,nullptr,0,0)>0){TranslateMessage(&msg);DispatchMessageW(&msg);}
    UnhookWindowsHookEx(hook);Shell_NotifyIconW(NIM_DELETE,&tray);
    if(icon)DestroyIcon(icon);
    return 0;
}
#endif
