using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

namespace SkyVoice {
    // This interlock belongs to the local companion. The separate, opt-in
    // emergency request can invoke a positively identified Stop control.
    internal sealed class TaskGuard : IDisposable {
        internal const string Shortcut="Ctrl + Alt + Shift + X";
        internal event Action<string> PauseRequested;
        internal bool Active {get;private set;}
        internal bool Paused {get;private set;}
        internal string Reason {get;private set;}
        internal bool ShortcutAvailable {get{return receiver!=null && receiver.ShortcutRegistered;}}
        internal bool InputAvailable {get{return receiver!=null && !receiver.InputFault;}}
        internal bool TakeoverEnabled {
            get{return takeover;}
            set{takeover=value;RefreshInput();}
        }

        readonly Func<long> clock;
        bool takeover=false,disposed,explicitTask,hasProgress;
        long begun,lastProgress,confirmedUntil;
        Receiver receiver;
        // Keep only a bounded sequence of process-local comparison tokens and
        // timestamps. Never retain the progress captions in this detector.
        struct Signature {
            public int Token,Length;
            public long Stamp;
            public bool Same(Signature b){return Token==b.Token && Length==b.Length;}
        }
        readonly List<Signature> recent=new List<Signature>(6);
        internal TaskGuard(){
            var timer=Stopwatch.StartNew();
            clock=()=>timer.ElapsedMilliseconds;Reason="";
        }
        // A clock without an input receiver supports isolated policy tests.
        internal TaskGuard(Func<long> now){clock=now;Reason="";}

        internal void Arm(){
            if(disposed || receiver!=null)return;
            var sink=new Receiver(this);
            try{sink.Open();receiver=sink;RefreshInput();}
            catch(Exception){sink.Dispose();receiver=null;}
        }
        void RefreshInput(){
            bool listen=takeover && Active && !Paused && !disposed;
            if(receiver!=null)receiver.Listen(listen);
        }
        void Begin(long now){
            if(Active)return;
            begun=lastProgress=now;Active=true;RefreshInput();
        }
        internal void Start(){
            if(disposed || Paused)return;
            explicitTask=true;Begin(clock());
        }
        internal void Complete(){
            Active=false;explicitTask=hasProgress=false;confirmedUntil=0;
            recent.Clear();RefreshInput();
        }
        internal void Reset(){
            Complete();Paused=false;Reason="";
        }
        internal void Pause(){Request("Paused by you");}
        internal void EmergencyPause(){Request("Emergency stop");}
        void Request(string reason){
            // Physical modifier presses may pause the task before WM_HOTKEY
            // arrives. Always allow escalation to an explicit emergency stop.
            if(disposed || (Paused && (reason!="Emergency stop" || Reason==reason)))return;
            Paused=true;Reason=reason;RefreshInput();
            var notify=PauseRequested;
            if(notify!=null)notify(reason);
        }
        internal void Resume(){
            if(disposed || !Paused)return;
            Paused=false;Reason="";recent.Clear();
            begun=lastProgress=clock();RefreshInput();
        }
        internal void Tick(bool definiteTaskActive,bool intentionalWait=false){
            if(disposed || Paused)return;
            long now=clock();
            if(intentionalWait && explicitTask)lastProgress=now;
            if(definiteTaskActive){
                Begin(now);confirmedUntil=now+1250;
            }
            if(!Active)return;
            if(!explicitTask && now>=confirmedUntil && (!hasProgress || now-lastProgress>=90000)){
                Complete();return;
            }
            if(now-lastProgress>=120000)Request("No progress for two minutes");
        }
        internal void Progress(string text){
            if(disposed || Paused || String.IsNullOrWhiteSpace(text))return;
            // Compare the action independent of changes in the explanation.
            // Preserve numbers so different percentages and steps count as progress.
            int limit=Math.Min(text.Length,512);
            var normalized=new StringBuilder(limit);
            bool space=false;
            for(int i=0;i<limit;i++){
                char c=text[i];if(c=='|')break;
                if(!Char.IsLetterOrDigit(c)){space=true;continue;}
                if(space && normalized.Length!=0)normalized.Append(' ');
                space=false;normalized.Append(Char.ToUpperInvariant(c));
            }
            if(normalized.Length==0)return;
            long now=clock();Begin(now);hasProgress=true;
            var next=new Signature{Token=normalized.ToString().GetHashCode(),Length=normalized.Length,Stamp=now};
            // A status arriving from both the panel and a caption in one
            // update must not count as an extra failed attempt.
            if(recent.Count>0 && next.Same(recent[recent.Count-1]) && now-lastProgress<700)return;
            lastProgress=now;
            if(recent.Count==6)recent.RemoveAt(0);
            recent.Add(next);
            int n=recent.Count;
            if(n>=3 && next.Same(recent[n-2]) && next.Same(recent[n-3]) && now-recent[n-3].Stamp<=45000){
                Request("Same step reported three times");return;
            }
            if(n==6 && now-recent[0].Stamp<=90000 && recent[0].Same(recent[2]) &&
                recent[2].Same(recent[4]) && recent[1].Same(recent[3]) && recent[3].Same(recent[5]))
                Request("Two steps keep repeating");
        }
        // Counts completed attempts including the initial operation. A caller
        // must also recheck Paused and the current task identity after any wait.
        internal static bool RetryAllowed(bool readOnly,bool transient,int attempts,out int delayMs){
            delayMs=0;
            if(!readOnly || !transient || attempts<1 || attempts>=3)return false;
            delayMs=attempts==1?500:1500;return true;
        }
        internal void DeviceActivity(bool keyboard){
            if(!keyboard || disposed || Paused || !takeover || !Active)return;
            long now=clock();
            // Ignore a key release immediately after starting or resuming.
            if(now-begun<180)return;
            Request("Keyboard activity detected");
        }
        public void Dispose(){
            if(disposed)return;
            disposed=true;Complete();
            if(receiver!=null){receiver.Dispose();receiver=null;}
            PauseRequested=null;
        }

        // Never infer a native stop request from ordinary input. The caller
        // invokes this only for an explicit emergency action or opt-in rule.
        // A true result means UIA accepted Invoke, not proof of task completion.
        static int stopping;
        internal static async Task<bool> TryStopSkydiveAsync(HashSet<int> verifiedPids){
            if(verifiedPids==null || verifiedPids.Count!=1)return false;
            int pid=0;foreach(int value in verifiedPids)pid=value;
            if(pid<=0 || Interlocked.CompareExchange(ref stopping,1,0)!=0)return false;
            var since=Stopwatch.StartNew();
            var request=Task.Run(delegate{
                try{return StopControl.Invoke(pid,since);}
                catch(Exception){return false;}
                finally{Interlocked.Exchange(ref stopping,0);}
            });
            var finished=await Task.WhenAny(request,Task.Delay(2000)).ConfigureAwait(false);
            return finished==request && request.Result;
        }
        internal static bool StopButton(string id,string name){
            // A voice-session Stop, Stop and hide, or untranslated unknown
            // button must never be mistaken for the task's stop action.
            if(id=="Stop")return String.IsNullOrEmpty(name) || name=="Stop" || name=="Stop Skydive";
            return String.IsNullOrEmpty(id) && name=="Stop Skydive";
        }
        internal static bool StopEvidence(int buttons,bool taskMarker,bool modalOrConflict){
            return buttons==1 && taskMarker && !modalOrConflict;
        }
        static class StopControl {
            delegate bool Visitor(IntPtr hwnd,IntPtr data);
            [DllImport("user32.dll")]static extern bool EnumWindows(Visitor callback,IntPtr data);
            [DllImport("user32.dll")]static extern int GetWindowThreadProcessId(IntPtr hwnd,out int pid);
            [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
            [DllImport("user32.dll")]static extern bool IsWindowEnabled(IntPtr hwnd);
            [DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
            [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,StringBuilder name,int length);
            [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attribute,out int result,int bytes);
            static bool Live(int pid,long created){
                var running=SkydiveProcess.Running();
                return running!=null && running.Count==1 && running.Contains(pid) &&
                    SkydiveProcess.Matches(pid,created) && SkydiveState.EmptyComposer.DesktopReady(pid);
            }
            static HashSet<IntPtr> Windows(int pid){
                var windows=new HashSet<IntPtr>();
                int hosts=0;
                bool all=EnumWindows(delegate(IntPtr window,IntPtr unused){
                    int owner,cloaked;
                    if(!IsWindowVisible(window) || GetWindowThreadProcessId(window,out owner)==0 || owner!=pid)return true;
                    var name=new StringBuilder(256);
                    if(GetClassName(window,name,name.Capacity)==0)return false;
                    string cls=name.ToString();
                    if(SkydiveState.EmptyComposer.ParkedProxy(window,cls,null))return true;
                    if(cls=="WinUIDesktopWin32WindowClass")hosts++;
                    else if(cls!="OpenAI.Skydive.Overlay")return false;
                    if(!IsWindowEnabled(window) || IsIconic(window) ||
                        DwmGetWindowAttribute(window,14,out cloaked,4)!=0 || cloaked!=0)return false;
                    windows.Add(window);return windows.Count<=2;
                },IntPtr.Zero);
                return all && hosts==1?windows:null;
            }
            static bool Modal(AutomationElement element){
                object window;
                return element.TryGetCurrentPattern(WindowPattern.Pattern,out window) &&
                    ((WindowPattern)window).Current.IsModal;
            }
            static AutomationElement Candidate(HashSet<IntPtr> windows,int pid,Stopwatch since){
                AutomationElement candidate=null;
                foreach(IntPtr hwnd in windows){
                    var root=AutomationElement.FromHandle(hwnd);
                    if(root==null || root.Current.ProcessId!=pid || Modal(root))return null;
                    var items=root.FindAll(TreeScope.Descendants,Automation.RawViewCondition);
                    if(items.Count>500)return null;
                    bool marker=false;
                    AutomationElement button=null;
                    foreach(AutomationElement child in items){
                        if(since.ElapsedMilliseconds>1500)return null;
                        var data=child.Current;
                        if(data.ProcessId!=pid)return null;
                        if(data.IsOffscreen)continue;
                        var type=data.ControlType;
                        var id=data.AutomationId;
                        if(type==ControlType.Window || type==ControlType.Menu || type==ControlType.MenuItem ||
                           id=="Safety" || id=="Verdict" || id=="ActionTitle" || id=="StartingVoice" ||
                           id=="SavedDraft" || id=="ContextSettings")return null;
                        if(id=="WorkingTitle" || id=="TaskActivity"){
                            if(!data.BoundingRectangle.IsEmpty)marker=true;
                        }
                        if(type!=ControlType.Button)continue;
                        string name=data.Name;
                        if(id!="Stop" && name!="Stop Skydive")continue;
                        if(button!=null || candidate!=null || !data.IsEnabled || !StopButton(id,name) ||
                           data.BoundingRectangle.IsEmpty || data.BoundingRectangle.Width<=0 || data.BoundingRectangle.Height<=0)
                            return null;
                        button=child;
                    }
                    if(button!=null){
                        if(!StopEvidence(1,marker,Modal(root)))return null;
                        candidate=button;
                    }else if(marker)return null;
                }
                return candidate;
            }
            internal static bool Invoke(int pid,Stopwatch since){
                long created;
                if(!SkydiveProcess.TryIdentify(pid,out created) || !Live(pid,created))return false;
                var windows=Windows(pid);
                if(windows==null)return false;
                var button=Candidate(windows,pid,since);
                if(button==null || since.ElapsedMilliseconds>1500)return false;
                object control;
                if(!button.TryGetCurrentPattern(InvokePattern.Pattern,out control))return false;
                var next=Candidate(windows,pid,since);
                if(next==null || !Automation.Compare(button,next))return false;
                var latest=Windows(pid);
                if(latest==null || !windows.SetEquals(latest) || !Live(pid,created))return false;
                var current=button.Current;
                if(current.ProcessId!=pid || !current.IsEnabled || current.IsOffscreen ||
                    current.ControlType!=ControlType.Button || !StopButton(current.AutomationId,current.Name) ||
                    since.ElapsedMilliseconds>1500)return false;
                ((InvokePattern)control).Invoke();
                return true;
            }
        }

        // Message-only receiver. Request only RID_HEADER. There is no keyboard
        // or mouse data buffer, key code, coordinate, input hook or input log.
        // Device-backed packets are a best-effort signal: remote hardware or
        // a virtual device can be indistinguishable from a physical one.
        sealed class Receiver:NativeWindow,IDisposable {
            const int Hotkey=18522,WM_HOTKEY=0x312,WM_INPUT=0x00FF;
            const uint RID_HEADER=0x10000005,INPUTSINK=0x100,REMOVE=1;
            [StructLayout(LayoutKind.Sequential)]struct Device {
                internal ushort Page,Usage;
                internal uint Flags;
                internal IntPtr Target;
            }
            [StructLayout(LayoutKind.Sequential)]struct Header {
                internal uint Type,Size;
                internal IntPtr Source,Message;
            }
            [DllImport("user32.dll")]static extern bool RegisterRawInputDevices([In]Device[] devices,uint count,uint stride);
            [DllImport("user32.dll")]static extern uint GetRawInputData(IntPtr input,uint what,out Header header,ref uint bytes,uint headerBytes);
            [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
            [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
            static readonly uint HeaderSize=(uint)Marshal.SizeOf(typeof(Header));
            readonly TaskGuard owner;
            internal bool ShortcutRegistered,InputFault;
            bool registered;
            internal Receiver(TaskGuard guard){owner=guard;}
            internal void Open(){
                CreateHandle(new CreateParams{Parent=new IntPtr(-3),Caption=""});
                ShortcutRegistered=RegisterHotKey(Handle,Hotkey,0x4007,(uint)Keys.X);
            }
            internal void Listen(bool on){
                if(registered==on || Handle==IntPtr.Zero)return;
                var target=on?Handle:IntPtr.Zero;uint mode=on?INPUTSINK:REMOVE;
                // Subscribe only to the keyboard. Mouse input can reset the separate
                // inactivity timer but must never trigger a local takeover pause.
                var devices=new[]{new Device{Page=1,Usage=6,Flags=mode,Target=target}};
                if(RegisterRawInputDevices(devices,(uint)devices.Length,(uint)Marshal.SizeOf(typeof(Device)))){
                    registered=on;InputFault=false;
                }else InputFault=true;
            }
            protected override void WndProc(ref Message message){
                if(message.Msg==WM_HOTKEY && message.WParam.ToInt32()==Hotkey){owner.EmergencyPause();return;}
                if(message.Msg==WM_INPUT && registered){
                    Header header;uint size=HeaderSize;
                    if(GetRawInputData(message.LParam,RID_HEADER,out header,ref size,HeaderSize)==HeaderSize &&
                       header.Source!=IntPtr.Zero && header.Type==1){
                        // Let Windows clean the input message up before callbacks.
                        base.WndProc(ref message);owner.DeviceActivity(true);return;
                    }
                }
                base.WndProc(ref message);
            }
            public void Dispose(){
                if(Handle==IntPtr.Zero)return;
                Listen(false);
                if(ShortcutRegistered)UnregisterHotKey(Handle,Hotkey);
                DestroyHandle();
            }
        }
    }
}
