using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace SkyVoice {
    public enum SkyActivity { Unknown, Busy, Idle }

    // Call from one background MTA worker. The caller must expire stale samples.
    // No clicks, capture, focus changes, text logging or access to other applications.
    public static class SkydiveState {
        delegate bool Visit(IntPtr hwnd, IntPtr context);
        [DllImport("user32.dll")] static extern bool EnumWindows(Visit visit, IntPtr context);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);

        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent,Visit visit,IntPtr context);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int bytes);

        static bool Belongs(IntPtr window, int expected) {
            int actual;
            return GetWindowThreadProcessId(window,out actual)!=0 && expected==actual;
        }

        static bool EmptyEditor(AutomationElement field) {
            object pattern;
            if(field.TryGetCurrentPattern(TextPattern.Pattern,out pattern)){
                // Read at most one character to establish emptiness. Never retain the draft.
                return ((TextPattern)pattern).DocumentRange.GetText(1)=="";
            }
            if(field.TryGetCurrentPattern(ValuePattern.Pattern,out pattern))
                return ((ValuePattern)pattern).Current.Value=="";
            return false;
        }

        static bool Listening(string label) {
            switch(label){
                case "Listening": case "Listening…": case "Listening...":
                case "Mute microphone": case "Unmute microphone":
                case "Voice paused": case "Microphone muted": case "Stop Voice":
                    return true;
                default:return false;
            }
        }

        // An idle voice connection can still have a Stop button. A task pill has
        // a separate title or activity indicator, so classify each window first.
        internal sealed class Signals {
            internal bool Composer, Voice, Stop, Busy, Unclear, Draft, NonPane, TaskMarker;
            internal int Controls;
            internal int OtherType;
            internal string Reason {
                get {
                    if(Draft)return "Draft or editor open";
                    if(Busy)return TaskMarker?"Skydive is working":"Skydive controls open";
                    if(Stop && !Voice)return "Task may be active";
                    if(Unclear)return "Unrecognized control";
                    if(!Composer && !Voice)return "Controls unavailable";
                    return "";
                }
            }
            internal SkyActivity Result {
                get {
                    if(Busy || Draft)return SkyActivity.Busy;
                    if(Unclear || (Stop && !Voice))return SkyActivity.Unknown;
                    return Composer || Voice ? SkyActivity.Idle : SkyActivity.Unknown;
                }
            }
        }

        // The managed and WinUI readers use identical evidence rules. Names
        // and draft contents are never returned from the probe.
        static void Inspect(ControlType type,string id,Func<string> nameOf,Func<bool> empty,Signals state) {
            state.Controls++;
            if(type!=ControlType.Pane && type!=ControlType.Group){
                state.OtherType=type==null?-1:type.Id;
                if(type!=ControlType.Custom)state.NonPane=true;
            }
            switch(id){
                case "WorkingTitle": case "TaskActivity":
                    state.TaskMarker=true;state.Busy=true;return;
                case "StartingVoice":
                case "SavedDraft": case "CommandHint": case "CommandSuffix":
                case "Safety": case "Verdict": case "Reason": case "Action":
                case "ActionTitle": case "ContextSettings": case "ContextOff":
                    state.Busy=true;return;
            }
            if(type==ControlType.Edit || type==ControlType.Document){
                if((id=="TaskText" || nameOf()=="Control computer")
                        && empty())state.Composer=true;
                else state.Draft=true;
                return;
            }
            if(type==ControlType.Menu || type==ControlType.MenuItem || type==ControlType.Window ||
               type==ControlType.ProgressBar || type==ControlType.ComboBox || type==ControlType.ListItem ||
               type==ControlType.CheckBox || type==ControlType.Hyperlink || type==ControlType.Slider){
                state.Busy=true;return;
            }
            if(type==ControlType.Button){
                string name=nameOf();
                if(id=="Stop" || name=="Stop Skydive"){state.Stop=true;return;}
                if(id=="Rest" && name=="Control computer"){state.Composer=true;return;}
                if(id=="Close" || id=="Reasoning" || name=="Reasoning" || name=="Stop and hide composer")return;
                if(Listening(name)){state.Voice=true;return;}
                if(id=="Orb" && String.IsNullOrEmpty(name)){state.Voice=true;return;}
                if(name=="Expand voice input" || id=="Expand"){
                    // Also used in a per-task pill. It cannot prove idle by itself.
                    return;
                }
                if(name=="Speak to Skydive, Share your screen" || name=="Speak to Skydive"){
                    return;
                }
                state.Unclear=true;return;
            }
            if(type==ControlType.Text || id=="Title"){
                if(id=="StopKeys" || id=="StopAction" || id=="ReasoningHelp")return;
                string name=nameOf();
                if(Listening(name)){state.Voice=true;return;}
                if(id=="Title"){state.Busy=true;return;}
                if(name=="Control computer" || name=="Reasoning" || name=="Speak to Skydive, Share your screen")return;
                if(!String.IsNullOrEmpty(name))state.Busy=true;
            }
        }

        static void Managed(IntPtr hwnd,int pid,Signals state) {
            var root=AutomationElement.FromHandle(hwnd);
            if(root==null || root.Current.ProcessId!=pid){state.Unclear=true;return;}
            object pattern;
            if(root.TryGetCurrentPattern(WindowPattern.Pattern,out pattern) &&
                    ((WindowPattern)pattern).Current.IsModal){state.Busy=true;return;}
            var request=new CacheRequest();
            request.TreeFilter=Automation.RawViewCondition;
            request.Add(AutomationElement.ProcessIdProperty);
            request.Add(AutomationElement.AutomationIdProperty);
            request.Add(AutomationElement.ControlTypeProperty);
            request.Add(AutomationElement.IsOffscreenProperty);
            AutomationElementCollection children;
            using(request.Activate())children=root.FindAll(TreeScope.Descendants,Automation.RawViewCondition);
            if(children.Count>500){state.Unclear=true;return;}
            foreach(AutomationElement child in children){
                var item=child.Cached;
                if(item.ProcessId!=pid){state.Unclear=true;return;}
                if(item.IsOffscreen){
                    if(item.ControlType==ControlType.Edit || item.ControlType==ControlType.Document ||
                        item.AutomationId=="SavedDraft" || item.AutomationId=="WorkingTitle" ||
                        item.AutomationId=="TaskActivity")state.Unclear=true;
                    continue;
                }
                Inspect(item.ControlType,item.AutomationId,()=>child.Current.Name,()=>EmptyEditor(child),state);
                if(state.Busy || state.Draft)return;
            }
        }

        // .NET Framework's older UIA client can expose only a pane for a
        // WinUI island. Read the modern UIA provider for that verified HWND,
        // including child HWNDs owned by the very same packaged process.
        // Interface slots below follow Windows SDK UIAutomationClient.h.
        [ComImport,Guid("e22ad333-b25f-460c-83d0-0581107395c9")]class Automation8 {}
        [ComImport,Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Client {
            void CompareElements();void CompareRuntimeIds();void GetRootElement();
            Element ElementFromHandle(IntPtr hwnd);
            void ElementFromPoint();void GetFocusedElement();void GetRootElementBuildCache();
            void ElementFromHandleBuildCache();void ElementFromPointBuildCache();void GetFocusedElementBuildCache();
            void CreateTreeWalker();void GetControlViewWalker();void GetContentViewWalker();void GetRawViewWalker();
            UiCondition RawViewCondition();
        }
        [ComImport,Guid("352ffba8-0973-437c-a61f-f64cafd81df9"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface UiCondition {}
        [ComImport,Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Element {
            void Unused0();void GetRuntimeId();void FindFirst();
            Elements FindAll(int scope,UiCondition condition);
            void FindFirstBuildCache();void FindAllBuildCache();void BuildUpdatedCache();
            [return:MarshalAs(UnmanagedType.Struct)]object Property(int id);
        }
        [ComImport,Guid("14314595-b4bc-4055-95f2-58f2e42c9855"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Elements {int Length();Element At(int index);}
        static void Free(object obj){if(obj!=null && Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
        static void Modern(IntPtr hwnd,int pid,Signals state) {
            Client client=null;Element root=null;UiCondition all=null;Elements children=null;
            try {
                client=(Client)new Automation8();
                root=client.ElementFromHandle(hwnd);
                if((int)root.Property(AutomationElement.ProcessIdProperty.Id)!=pid){state.Unclear=true;return;}
                if(Object.Equals(true,root.Property(WindowPattern.IsModalProperty.Id))){state.Busy=true;return;}
                all=client.RawViewCondition();
                children=root.FindAll((int)TreeScope.Descendants,all);
                int count=children.Length();
                if(count>500){state.Unclear=true;return;}
                for(int i=0;i<count;i++){
                    var el=children.At(i);
                    try{
                        if((int)el.Property(AutomationElement.ProcessIdProperty.Id)!=pid){state.Unclear=true;return;}
                        int type=(int)el.Property(AutomationElement.ControlTypeProperty.Id);
                        var id=el.Property(AutomationElement.AutomationIdProperty.Id) as string;
                        if((bool)el.Property(AutomationElement.IsOffscreenProperty.Id)){
                            if(type==ControlType.Edit.Id || type==ControlType.Document.Id ||
                                id=="SavedDraft" || id=="WorkingTitle" || id=="TaskActivity")state.Unclear=true;
                            continue;
                        }
                        Inspect(ControlType.LookupById(type),id,()=>el.Property(AutomationElement.NameProperty.Id) as string,
                            ()=>Object.Equals(el.Property(AutomationElement.IsValuePatternAvailableProperty.Id),true)
                                && String.Equals(el.Property(ValuePattern.ValueProperty.Id) as string,"",StringComparison.Ordinal),state);
                    }finally{Free(el);}
                    if(state.Busy || state.Draft)return;
                }
            }finally{Free(children);Free(all);Free(root);Free(client);}
        }

        static void Describe(Signals state,string method,Action<string> trace){
            if(trace!=null)trace(method+" controls="+state.Controls+" other="+state.OtherType+" editor="+state.Composer+
                " voice="+state.Voice+" stop="+state.Stop+" result="+state.Result+" "+state.Reason);
        }
        static void ReadWindow(IntPtr hwnd,int pid,Signals state,Action<string> trace) {
            if(!Belongs(hwnd,pid) || !IsWindowVisible(hwnd) || !IsWindowEnabled(hwnd) || IsIconic(hwnd)){
                state.Unclear=true;return;
            }
            Managed(hwnd,pid,state);Describe(state,"standard",trace);
            if(state.Result!=SkyActivity.Unknown || state.Unclear || state.Stop)return;
            Modern(hwnd,pid,state);Describe(state,"WinUI",trace);
            if(state.Result!=SkyActivity.Unknown || state.Unclear || state.Stop)return;
            var children=new List<IntPtr>();
            EnumChildWindows(hwnd,delegate(IntPtr h,IntPtr unused){
                if(IsWindowVisible(h) && Belongs(h,pid))children.Add(h);
                return children.Count<=16;
            },IntPtr.Zero);
            if(children.Count>16){state.Unclear=true;return;}
            foreach(var child in children){
                if(!Belongs(child,pid) || !IsWindowVisible(child)){state.Unclear=true;return;}
                Modern(child,pid,state);Describe(state,"child",trace);
                if(!Belongs(child,pid) || !IsWindowVisible(child)){state.Unclear=true;return;}
                if(state.Busy || state.Draft)return;
            }
        }
        static HashSet<IntPtr> Hosts(int pid,Action<string> trace=null){
            var result=new HashSet<IntPtr>();
            if(!EnumWindows(delegate(IntPtr h,IntPtr ignored){
                if(!Belongs(h,pid) || !IsWindowVisible(h))return true;
                var cls=new StringBuilder(256);
                if(GetClassName(h,cls,cls.Capacity)==0)return false;
                if(EmptyComposer.ParkedProxy(h,cls.ToString(),trace))return true;
                if(cls.ToString()!="OpenAI.Skydive.Overlay"){
                    int cloaked;
                    if(DwmGetWindowAttribute(h,14,out cloaked,4)!=0 || cloaked!=0)return false;
                    result.Add(h);
                }
                return result.Count<=16;
            },IntPtr.Zero))return null;
            return result;
        }
        public static SkyActivity Probe(int pid) {
            string reason;return Probe(pid,out reason,null);
        }
        internal static SkyActivity Probe(int pid,out string reason,Action<string> trace=null,bool allowVisual=false) {
            reason="Checking Skydive";
            if(pid<=0)return SkyActivity.Unknown;
            try{
                long created;
                if(!SkydiveProcess.TryIdentify(pid,out created))return SkyActivity.Unknown;
                reason="Desktop inactive";
                if(!EmptyComposer.DesktopReady(pid))return SkyActivity.Unknown;
                var hosts=Hosts(pid,trace);
                if(trace!=null)trace("hosts="+(hosts==null?-1:hosts.Count)+" visual="+allowVisual);
                reason="No visible controls";
                if(hosts==null || hosts.Count==0)return SkyActivity.Unknown;
                foreach(var hwnd in hosts){
                    var state=new Signals();
                    ReadWindow(hwnd,pid,state,trace);
                    if(state.Result!=SkyActivity.Idle){
                        reason=state.Reason;
                        if(trace!=null)trace("controls="+state.Controls+" unclear="+state.Unclear+" stop="+state.Stop+" nonpane="+state.NonPane);
                        if(state.Result!=SkyActivity.Unknown || state.Unclear || state.Stop || state.Controls==0)return state.Result;
                        if(!allowVisual){reason="Controls unavailable";return SkyActivity.Unknown;}
                        if(hosts.Count!=1){reason="Other Skydive windows";return SkyActivity.Unknown;}
                        if(state.NonPane){reason="Unrecognized control";return SkyActivity.Unknown;}
                        if(!EmptyComposer.Match(hwnd,pid,out reason,trace))return SkyActivity.Unknown;
                    }
                    reason="Window changed";
                    if(!Belongs(hwnd,pid) || !IsWindowEnabled(hwnd) || !IsWindowVisible(hwnd))return SkyActivity.Unknown;
                }
                var now=Hosts(pid);
                if(now==null || !hosts.SetEquals(now) || !SkydiveProcess.Matches(pid,created) ||
                   !EmptyComposer.DesktopReady(pid))return SkyActivity.Unknown;
                reason="";return SkyActivity.Idle;
            }catch(Exception ex){
                if(trace!=null)trace("Read failed "+ex.GetType().Name);
                reason="Cannot read controls";return SkyActivity.Unknown;
            }
        }
        // Some WinUI builds expose only blank panes. For this one measured
        // Windows layout, compare a few fixed points of the *empty* composer
        // against its shell, placeholder strokes, negative space and mic.
        // Only the selected color points reach the local comparison buffer.
        // No OCR, text extraction, file storage or screen recording.
        // Any disagreement or other overlay leaves the watchdog paused.
        internal static class EmptyComposer {
            [StructLayout(LayoutKind.Sequential)]struct Point {public int x,y;}
            [StructLayout(LayoutKind.Sequential)]struct Rect {public int l,t,r,b;}
            [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Rect rect);
            internal static bool IsProxy(string cls,int x,int y){
                const string prefix="OpenAI.Skydive.Taskbar.";
                Guid suffix;
                return x==-32000 && y==-32000 && cls!=null && cls.Length==prefix.Length+36 &&
                    cls.StartsWith(prefix,StringComparison.Ordinal) &&
                    Guid.TryParseExact(cls.Substring(prefix.Length),"D",out suffix);
            }
            internal static bool ParkedProxy(IntPtr h,string cls,Action<string> trace){
                Rect box;
                if(!GetWindowRect(h,out box))return false;
                bool proxy=IsProxy(cls,box.l,box.t);
                if(trace!=null)trace((proxy?"Parked taskbar proxy":cls)+" "+box.l+","+box.t+" "+(box.r-box.l)+"x"+(box.b-box.t)+" enabled="+IsWindowEnabled(h));
                return proxy;
            }
            [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point p);
            [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr h);
            [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr h,IntPtr dc);
            [DllImport("gdi32.dll")]static extern uint GetPixel(IntPtr dc,int x,int y);
            [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr src);
            [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleBitmap(IntPtr dc,int w,int h);
            [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr target,IntPtr obj);
            [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
            [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
            [DllImport("gdi32.dll")]static extern int SelectClipRgn(IntPtr dc,IntPtr region);
            [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int left,int top,int right,int bottom);
            [DllImport("gdi32.dll")]static extern int CombineRgn(IntPtr dest,IntPtr a,IntPtr b,int mode);
            [DllImport("gdi32.dll")]static extern bool BitBlt(IntPtr dst,int left,int top,int width,int height,IntPtr src,int x,int y,int op);
            [DllImport("user32.dll")]static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint rights);
            [DllImport("user32.dll",CharSet=CharSet.Unicode)]
            static extern bool GetUserObjectInformation(IntPtr obj,int index,StringBuilder name,int length,out int need);
            [DllImport("user32.dll")]static extern bool CloseDesktop(IntPtr h);
            [DllImport("kernel32.dll")]static extern bool ProcessIdToSessionId(int pid,out int session);
            [DllImport("wtsapi32.dll",CharSet=CharSet.Unicode)]
            static extern bool WTSQuerySessionInformation(IntPtr host,int id,int info,out IntPtr buffer,out int length);
            [DllImport("wtsapi32.dll")]static extern void WTSFreeMemory(IntPtr ptr);
            internal static bool DesktopReady(int pid){
                int session,length;IntPtr buffer;
                if(!ProcessIdToSessionId(pid,out session) ||
                    !WTSQuerySessionInformation(IntPtr.Zero,session,8,out buffer,out length))return false;
                try{if(length<4 || Marshal.ReadInt32(buffer)!=0)return false;}
                finally{WTSFreeMemory(buffer);}
                IntPtr desk=OpenInputDesktop(0,false,1);
                if(desk==IntPtr.Zero)return false;
                try{
                    var name=new StringBuilder(128);
                    return GetUserObjectInformation(desk,2,name,name.Capacity*2,out length) &&
                        String.Equals(name.ToString(),"Default",StringComparison.OrdinalIgnoreCase);
                }finally{CloseDesktop(desk);}
            }
            static bool Frame(IntPtr host,int pid,out IntPtr overlay,out Rect rect){
                overlay=IntPtr.Zero;rect=new Rect();
                var cls=new StringBuilder(160);
                Rect owner;
                if(!Belongs(host,pid) || !IsWindowEnabled(host) || !IsWindowVisible(host) ||
                    GetClassName(host,cls,cls.Capacity)==0 || cls.ToString()!="WinUIDesktopWin32WindowClass" ||
                    !GetWindowRect(host,out owner) || owner.b-owner.t!=360 || owner.r-owner.l<480)return false;
                IntPtr found=IntPtr.Zero;
                bool ok=EnumWindows(delegate(IntPtr h,IntPtr ignored){
                    if(!Belongs(h,pid) || !IsWindowVisible(h) || h==host)return true;
                    if(GetClassName(h,cls,cls.Capacity)==0)return false;
                    if(ParkedProxy(h,cls.ToString(),null))return true;
                    if(found!=IntPtr.Zero || cls.ToString()!="OpenAI.Skydive.Overlay" ||
                        IsIconic(h) || !IsWindowEnabled(h))return false;
                    found=h;return true;
                },IntPtr.Zero);
                overlay=found;
                int cloaked;
                return ok && overlay!=IntPtr.Zero && GetWindowRect(overlay,out rect) &&
                    DwmGetWindowAttribute(overlay,14,out cloaked,4)==0 && cloaked==0 &&
                    rect.r-rect.l==428 && rect.b-rect.t==122 && rect.t-owner.t==5 &&
                    Math.Abs((rect.l+rect.r)-(owner.l+owner.r))<=1;
            }
            // The sample points are inside a single 360x54 control, in physical
            // pixels. Do not scale or search elsewhere if the layout changes.
            static readonly int[] Border={37,1,162,1,323,1,1,27,358,27,64,52,294,52};
            static readonly int[] Hint={30,19,24,25,37,25,44,29,48,27,55,27,60,21,66,25,76,23,84,19,
                94,27,103,27,111,27,115,23,121,27,127,25,132,35,139,27,143,25,149,25,155,21,164,27,171,29};
            static readonly int[] Blank={15,24,27,27,40,27,52,27,63,27,69,27,76,27,90,27,99,27,107,27,118,27,
                135,27,146,27,157,27,175,27,183,24,201,27,220,25,239,29,258,25,277,27,299,29,318,25,333,23};
            static readonly int[] Mic={334,17,329,25,337,25,325,29,332,29,340,29,333,35};
            internal static bool Compare(Func<int,int,uint> read,out string stage){
                stage="border";
                if(!Colors(read,Border,214,132,139,8))return false;
                stage="microphone";
                if(!Colors(read,Mic,207,207,208,10))return false;
                stage="placeholder";
                if(!Colors(read,Hint,211,211,212,6))return false;
                stage="blank space";
                if(!Colors(read,Blank,61,62,64,5))return false;
                stage="verified";return true;
            }
            static bool Colors(Func<int,int,uint> read,int[] coords,int r,int g,int b,int tolerance){
                for(int i=0;i<coords.Length;i+=2){
                    var c=read(coords[i],coords[i+1]);
                    if(c==UInt32.MaxValue || Math.Abs((int)(c&255)-r)>tolerance ||
                        Math.Abs((int)((c>>8)&255)-g)>tolerance || Math.Abs((int)((c>>16)&255)-b)>tolerance)return false;
                }
                return true;
            }
            internal static bool CheckPoints(int left,int top,int pid,out string stage){
                stage="obscured";
                IntPtr source=IntPtr.Zero,target=IntPtr.Zero,bits=IntPtr.Zero,old=IntPtr.Zero;
                IntPtr mask=CreateRectRgn(0,0,0,0);
                if(mask==IntPtr.Zero)return false;
                try{
                    // A destination clipping region limits a single synchronized
                    // read to these points. No other pixels are copied.
                    var sets=new[]{Border,Mic,Hint,Blank};
                    foreach(int[] coords in sets)for(int i=0;i<coords.Length;i+=2){
                        int x=coords[i],y=coords[i+1];
                        if(!Belongs(WindowFromPoint(new Point{x=left+x,y=top+y}),pid))return false;
                        var dot=CreateRectRgn(x,y,x+1,y+1);
                        if(dot==IntPtr.Zero)return false;
                        try{if(CombineRgn(mask,mask,dot,2)==0)return false;}
                        finally{DeleteObject(dot);}
                    }
                    stage="color check unavailable";
                    source=GetDC(IntPtr.Zero);if(source==IntPtr.Zero)return false;
                    target=CreateCompatibleDC(source);if(target==IntPtr.Zero)return false;
                    bits=CreateCompatibleBitmap(source,360,54);if(bits==IntPtr.Zero)return false;
                    old=SelectObject(target,bits);if(old==IntPtr.Zero)return false;
                    if(SelectClipRgn(target,mask)!=3)return false;
                    if(!BitBlt(target,0,0,360,54,source,left,top,0x00CC0020))return false;
                    if(!Compare((x,y)=>GetPixel(target,x,y),out stage))return false;
                    foreach(int[] coords in sets)for(int i=0;i<coords.Length;i+=2){
                        if(!Belongs(WindowFromPoint(new Point{x=left+coords[i],y=top+coords[i+1]}),pid)){
                            stage="obscured";return false;
                        }
                    }
                    return true;
                }finally{
                    if(old!=IntPtr.Zero)SelectObject(target,old);
                    if(bits!=IntPtr.Zero)DeleteObject(bits);
                    if(target!=IntPtr.Zero)DeleteDC(target);
                    if(source!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,source);
                    DeleteObject(mask);
                }
            }
            internal static bool Match(IntPtr host,int pid,out string reason,Action<string> trace){
                IntPtr overlay;Rect rect;
                reason="Layout not recognized";
                if(!Frame(host,pid,out overlay,out rect)){if(trace!=null)trace("Window layout rejected");return false;}
                if(trace!=null)trace("Window layout confirmed");
                reason="Display unavailable";
                string stage;
                bool ok=CheckPoints(rect.l+34,rect.t+34,pid,out stage);
                if(trace!=null)trace("Composer check "+stage);
                reason=stage=="obscured"?"Composer obscured":"Empty field unconfirmed";
                if(!ok)return false;
                IntPtr current;Rect check;
                reason="Window changed";
                return Frame(host,pid,out current,out check) && current==overlay && check.l==rect.l && check.t==rect.t;
            }
        }
    }
}
