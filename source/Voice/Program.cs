using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Reflection;

[assembly:AssemblyTitle("Skyweave Portable")]
[assembly:AssemblyInformationalVersion("5.1.2-source-preview")]
[assembly:AssemblyProduct("Skyweave")]
[assembly:AssemblyDescription("Independent local Windows speech companion for Skydive captions")]
[assembly:AssemblyVersion("5.1.2.0")]

namespace SkyVoice {
    sealed class Lifetime {
        readonly bool linked;
        bool wasRunning;
        int missing;
        public Lifetime(bool autoStarted){linked=autoStarted;}
        public bool ShouldExit(bool? running,bool closed=false){
            // The shortcut can confirm a very short session the panel never saw.
            // Always recheck for an immediate relaunch before doing any cleanup.
            if(closed)wasRunning=true;
            if(!running.HasValue){missing=0;return false;}
            if(running.Value){wasRunning=true;missing=0;return false;}
            // Wait through the Windows activation race. After a real session, confirm
            // two consecutive empty scans so that a quick relaunch keeps working.
            missing++;
            return wasRunning ? missing>=2 : linked && missing>=5;
        }
    }
    sealed partial class Companion:ApplicationContext {
        const string KeysName="Ctrl + Alt + Shift + V";
        const string PreviewLine="This is how your replies will sound.";
        readonly Preferences prefs;
        readonly NotifyIcon tray=new NotifyIcon();
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly Icon on=Art.Tray(true), off=Art.Tray(false);
        readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer layout=new System.Windows.Forms.Timer{Interval=90};
        readonly EventWaitHandle show,closed,ready;
        readonly Func<HashSet<int>> scan;
        readonly Floating panel;
        readonly RecentSpeech history=new RecentSpeech();
        string lastCaption;
        Speaker speech;
        bool VoiceOn {get{return prefs.Enabled && speech.HasVoice;}}
        string SilentStatus {get{return speech.Voices.Length>0?"Choose a voice · Captions only":"No voice available · Captions only";}}
        HashSet<int> active=new HashSet<int>();
        readonly System.Diagnostics.Stopwatch elapsed=System.Diagnostics.Stopwatch.StartNew();
        long nextScan,sessionStart;
        string replaying;
        bool saved=true,cleaned,unknown,installing;
        readonly Lifetime lifetime;
        readonly IdleWatch watch=new IdleWatch();
        bool warningPanel,watchEnabled;
        internal Companion(EventWaitHandle open,bool visible,Preferences preferences,
                EventWaitHandle closeNotice=null,EventWaitHandle readyNotice=null,Func<HashSet<int>> scanApps=null,
                EventWaitHandle toolsNotice=null,bool onlyTools=false) {
            prefs=preferences;
            watchEnabled=prefs.AutoQuit;
            watch.AllowVisualCheck=prefs.VisualCheck;
            show=open;
            closed=closeNotice;ready=readyNotice;scan=scanApps ?? SkydiveProcess.Running;
            if(ready!=null)ready.Reset();
            lifetime=new Lifetime(!visible && !onlyTools);
            panel=new Floating(prefs,history);
            panel.Arm();
            speech=CreateSpeaker();
            // A temporary fallback is not a change to the user's saved voice.
            panel.Toggle+=Toggle;
            panel.Interrupt+=Interrupt;
            panel.Replay+=PlayAgain;
            panel.ModeChanged+=SetNarration;
            panel.VolumeChanged+=SetVolume;
            panel.Submitted+=Reply;
            panel.ResetIdle+=()=>{watch.Touch();ResetWarning();};
            panel.More+=()=>menu.Show(Cursor.Position);
            panel.Moved+=p=>{prefs.X=p.X;prefs.Y=p.Y;Save();};
            ChatStyle.Menu(menu);menu.ShowImageMargin=false;menu.ShowCheckMargin=true;
            menu.Opening+=(s,e)=>{panel.MenuOpen=true;BuildMenu();e.Cancel=false;};
            menu.Closed+=(s,e)=>panel.MenuOpen=false;
            menu.Items.Add("Skyweave");
            tray.Icon=VoiceOn?on:off;
            tray.ContextMenuStrip=menu;
            tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)Toggle();};
            tray.Visible=true;
            if(toolsNotice!=null)ConnectTools(toolsNotice,onlyTools);
            Update();
            if(visible)panel.Show();
            clock.Interval=350;
            clock.Tick+=(s,e)=>Tick();
            layout.Tick+=(s,e)=>{if(!unknown && active.Count>0 && panel.Visible)panel.Follow(active);};
            layout.Start();
            clock.Start();
            Tick();
            if(onlyTools)OpenTools(0);
        }
        Speaker CreateSpeaker(){
            var next=new Speaker(prefs.Voice,prefs.Rate,prefs.Volume){DuckingEnabled=prefs.Ducking};
            next.Started+=line=>{
                if(cleaned || speech!=next)return;
                if(line!=PreviewLine && line!=replaying)history.Record(line,SessionTime());
                replaying=null;
                panel.Playback(next.Speaking,next.Playing);
            };
            return next;
        }
        string SessionTime(){return Narration.Format((elapsed.ElapsedMilliseconds-sessionStart)/1000);}
        void SetNarration(NarrationMode mode){
            if(mode==prefs.Narration)return;
            prefs.Narration=mode;panel.ChooseMode(mode);
            Save();
        }
        void Interrupt(){
            replaying=null;speech.Interrupt();watch.Touch();ResetWarning();Update();
        }
        void PlayAgain(string line){
            if(!VoiceOn || prefs.Volume<=0 || unknown || Private || !Caption.Speakable(line))return;
            watch.Touch();ResetWarning();speech.Cancel();replaying=line;speech.Say(line);Update();
        }
        void Narrate(string line,bool progress){
            if(!VoiceOn || Private || (guard!=null && guard.Paused) || unknown || !Narration.Allow(prefs.Narration,line,progress))return;
            if(!speech.Speaking)replaying=null;
            speech.Say(line);
        }
        void Save(){saved=prefs.Save();Update();}
        void SetVolume(int value){
            if(value==prefs.Volume)return;
            prefs.Volume=value;
            speech.Volume=value;
            Save();
        }
        void Update() {
            string sub=(!saved)?"Couldn't save choice":!speech.HasVoice?SilentStatus:speech.Failed?"Check audio output":
                unknown?"Checking Skydive · Timer paused":watch.Failed?"Could not close Skydive":
                speech.MicPaused?"Speaking · Mic paused":speech.Preparing?"Preparing voice…":speech.Speaking?speech.Fallback?"Windows fallback":"Speaking…":!prefs.Enabled?"Click to unmute":
                prefs.Volume==0?"Silent · Raise volume to hear":
                speech.Blocked?"Mic in use · Captions only":
                speech.Fallback?"Windows fallback":
                watchEnabled && watch.Paused?"Activity unclear · Timer paused":watch.SecondsLeft>=0?"Still listening?":
                active.Count==0?"Ready for Skydive":panel.HasReply?"Click the note to hide":"Ready for a reply";
            panel.UpdateState(VoiceOn,sub,speech.HasVoice);
            panel.Playback(speech.Speaking,speech.Playing);
            panel.UpdateSession(active.Count==0?null:SessionTime(),
                unknown?"Paused · Verifying Skydive":active.Count==0?"Waiting for Skydive":
                Private?"Private · Auto-quit paused":!watchEnabled?"Auto-quit off":watch.Summary);
            var desc=speech.HasVoice?"Skyweave Portable "+(VoiceOn?"on":"off")+" · "+prefs.Volume+"%"+(panel.Registered?"  ·  "+KeysName:"  ·  Click to toggle"):
                "Skyweave Portable · "+SilentStatus;
            if(tray.Text!=desc)tray.Text=desc;
        }
        void Reply(Caption.DirectReply reply){
            watch.Touch();ResetWarning();
            bool progress=reply.ProgressForMode;
            if(desktop!=null && active.Count>0 && !unknown && !Private)Observe(reply.Original,!progress);
            Narrate(reply.Speech,progress);
            Update();
        }
        void ResetWarning(){
            if(speech.Warning)speech.Cancel();
            panel.Countdown(-1,false);
            if(warningPanel){warningPanel=false;panel.Hide();}
        }
        void GuardIdle(){
            if(!watchEnabled){ResetWarning();return;}
            string reason=tools!=null && (tools.Commands.Running || tools.Files.Busy)?"Local action active":
                panel.HasDraft?"Reply draft":speech.Speaking && !speech.Warning?"Speaking":
                menu.Visible || panel.Reviewing?"Voice controls open":null;
            IdleAction result=watch.Poll(reason!=null,reason);
            if(watch.SecondsLeft<0){ResetWarning();return;}
            panel.Countdown(watch.SecondsLeft,watch.Paused);
            if(result==IdleAction.Warning){
                if(!panel.Visible){warningPanel=true;panel.Show();}
                if(VoiceOn && !Private)speech.Warn();
            }
        }
        void Toggle(){
            if(!speech.HasVoice){
                tray.ShowBalloonTip(4000,"Skyweave Portable",SilentStatus,ToolTipIcon.Info);
                return;
            }
            SetEnabled(!prefs.Enabled);
        }
        void SetEnabled(bool enabled){
            prefs.Enabled=enabled;
            if(!prefs.Enabled){replaying=null;speech.Cancel();speech.Release();}
            else if(active.Count>0 && !Private)speech.Warm();
            tray.Icon=VoiceOn?on:off;
            Save();
        }
        void ShowVoice(){
            // An explicit Voice launch takes ownership of the existing Tools process.
            toolsOnly=false;
            panel.Show();panel.BringToFront();
        }
        void Tick(){
            if(show.WaitOne(0))ShowVoice();
            bool wasClosed=closed!=null && closed.WaitOne(0);
            long now=elapsed.ElapsedMilliseconds;
            if(wasClosed || now>=nextScan){
                HashSet<int> apps=scan();
                nextScan=now+(wasClosed ? 300 : active.Count>0 ? 650 : 900);
                if(lifetime.ShouldExit(apps==null?(bool?)null:apps.Count>0,wasClosed) && !installing && !(tools!=null && tools.Files.Busy)){ExitThread();return;}
                if(apps==null){
                    unknown=true;
                    panel.DismissTitleUpdate();
                    if(ready!=null)ready.Reset();
                    speech.Cancel();watch.Touch();ResetWarning();Update();return;
                }
                bool retry=unknown;
                unknown=false;
                if(!active.SetEquals(apps)){
                    if(desktop!=null)ResetDesktop();
                    speech.Cancel();replaying=null;history.Clear();sessionStart=elapsed.ElapsedMilliseconds;
                    if(active.Count>0){speech.Release();panel.ClearCard();}
                    active=apps;
                    lastCaption=null;
                    long created;
                    if(active.Count==1 && SkydiveProcess.TryIdentify(active.First(),out created)){
                        long age=(DateTime.UtcNow.ToFileTimeUtc()-created)/TimeSpan.TicksPerMillisecond;
                        if(age>=0)sessionStart-=age;
                    }
                    panel.Follow(active);
                    watch.Start(active);ResetWarning();
                    if(active.Count>0 && VoiceOn && !Private)speech.Warm();
                    if(active.Count>0 && prefs.ShowButton)panel.Show();
                    if(active.Count==0)panel.Hide();
                }else if(retry && active.Count>0){
                    watch.Start(active);
                }
                if(ready!=null){if(active.Count>0)ready.Set();else ready.Reset();}
            }
            if(desktop!=null)PollTools(now);
            if(active.Count>0 && !unknown){
                if(Private){watch.Touch();ResetWarning();Update();return;}
                string action=null,reason=null;
                string line=active.Count==1?NativeTitle.Current(active,out action,out reason):null;
                if(line!=null && !String.Equals(line,lastCaption,StringComparison.OrdinalIgnoreCase)){
                    lastCaption=line;
                    watch.Touch();ResetWarning();
                    if(desktop!=null && !Private)Observe(line,false);
                    Narrate(line,true);
                    if(!Private && (guard==null || !guard.Paused))panel.ShowTitleUpdate(action,reason);
                }
                GuardIdle();
            }
            Update();
        }
        ToolStripMenuItem Add(ToolStripItemCollection items,string name,Action action,bool check=false){
            var i=new ToolStripMenuItem(name){Checked=check};i.Click+=(s,e)=>action();items.Add(i);return i;
        }
        void Sample(){
            if(Private || !speech.HasVoice)return;
            speech.Cancel();
            replaying=null;speech.Say(PreviewLine);
            Update();
        }
        void Select(string name,int rate){
            speech.Dispose();prefs.Voice=name;prefs.Rate=rate;
            replaying=null;speech=CreateSpeaker();
            tray.Icon=VoiceOn?on:off;
            if(active.Count>0 && VoiceOn && !Private)speech.Warm();
            Save();
        }
        // User action only. Never install on startup, update a manual runtime,
        // change microphone consent or unmute the user as a side effect.
        void GetKokoro(bool existing){
            if(cleaned || installing || Private || existing!=LocalVoice.OfflineFilesPresent)return;
            installing=true;
            try{
                if(existing){
                    if(MessageBox.Show("Kokoro runs a Python program from LocalSpeech. Enable it only if you trust every file there. Use the existing voices?",
                        "Enable local Kokoro voices",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                }else if(!KokoroProgress.Install(null))return;
                if(cleaned || Private || !LocalVoice.OfflineFilesPresent)return;
                var previous=prefs.Voice;
                bool consent=prefs.AllowKokoro;
                prefs.AllowKokoro=true;
                prefs.Voice=LocalVoice.Knows(previous)?previous:"Heart (US)";
                saved=prefs.Save();
                if(!saved){
                    prefs.AllowKokoro=consent;prefs.Voice=previous;
                    Update();
                    MessageBox.Show("Kokoro was installed. Your previous voice is still active because the preference could not be saved. Reopen setup to enable Kokoro.","Skyweave");
                    return;
                }
                PortableSettings.UseSavedKokoroChoice(prefs);
                speech.Dispose();replaying=null;
                speech=CreateSpeaker();
                tray.Icon=VoiceOn?on:off;
                Update();
                tray.ShowBalloonTip(4500,"Kokoro installed",
                    prefs.Enabled?"Choose any Kokoro voice in the Voice menu.":"Voice is muted. Click the speaker to hear replies.",ToolTipIcon.Info);
            }finally{installing=false;}
        }
        void BuildMenu(){
            while(menu.Items.Count>0){var t=menu.Items[0];menu.Items.RemoveAt(0);t.Dispose();}
            var heading=menu.Items.Add(PortableSettings.Product);heading.Enabled=false;
            if(tools!=null)AddToolsMenu();
            var toggle=Add(menu.Items,!speech.HasVoice?SilentStatus:VoiceOn?"Mute voice":"Turn voice on",Toggle);
            toggle.Enabled=speech.HasVoice;
            toggle.ShortcutKeyDisplayString=toggle.Enabled && panel.Registered?KeysName:"";
            Add(menu.Items,"Stop this reply",Interrupt).Enabled=speech.Speaking;
            Add(menu.Items,"Replay last reply",()=>PlayAgain(history.Last)).Enabled=VoiceOn && prefs.Volume>0 && history.Count>0;
            Add(menu.Items,"Recent speech ("+history.Count+")",panel.OpenHistory).Enabled=history.Count>0;
            var mode=new ToolStripMenuItem("Narration");menu.Items.Add(mode);
            Add(mode.DropDownItems,"Full commentary",()=>SetNarration(NarrationMode.Full),prefs.Narration==NarrationMode.Full);
            Add(mode.DropDownItems,"Important updates",()=>SetNarration(NarrationMode.Important),prefs.Narration==NarrationMode.Important);
            Add(mode.DropDownItems,"Final answers only",()=>SetNarration(NarrationMode.Final),prefs.Narration==NarrationMode.Final);
            Add(menu.Items,prefs.Volume==0?"Hear a sample (volume 0%)":"Hear a sample",Sample).Enabled=speech.HasVoice && prefs.Volume>0;
            Add(menu.Items,"Volume  "+prefs.Volume+"%...",panel.OpenVolume);
            var voices=new ToolStripMenuItem("Voice");menu.Items.Add(voices);
            bool firstWindows=true;
            foreach(string voice in speech.Voices){
                string v=voice;
                if(!LocalVoice.Knows(v) && firstWindows){firstWindows=false;if(voices.DropDownItems.Count>0)voices.DropDownItems.Add(new ToolStripSeparator());}
                Add(voices.DropDownItems,v.Replace(" Desktop",""),()=>Select(v,prefs.Rate),v==speech.Voice);
            }
            if(!Array.Exists(speech.Voices,LocalVoice.Knows)){
                bool existing=LocalVoice.OfflineFilesPresent;
                if(voices.DropDownItems.Count>0)voices.DropDownItems.Add(new ToolStripSeparator());
                var install=Add(voices.DropDownItems,existing?"Enable existing Kokoro voices…":"Install and select Kokoro · 405 MB",()=>GetKokoro(existing));
                install.Enabled=!Private && !installing;
                install.ToolTipText=existing?"Review the existing local voice setup.":"Downloads from Python.org, PyPI and GitHub. Checks the voice locally without playback. Keeps mute and microphone settings.";
            }
            voices.Enabled=voices.DropDownItems.Count>0;
            var rate=new ToolStripMenuItem("Speaking speed");menu.Items.Add(rate);
            foreach(var sub in new[]{mode,voices,rate}){
                sub.DropDown.Renderer=menu.Renderer;sub.DropDown.BackColor=menu.BackColor;
                sub.DropDown.Font=menu.Font;sub.DropDown.ForeColor=menu.ForeColor;
            }
            foreach(int value in new[]{-2,0,2,4}){
                int n=value;
                Add(rate.DropDownItems,n<0?"Slower":n==0?"Normal":n==2?"Faster":"Fastest",()=>Select(prefs.Voice,n),n==prefs.Rate);
            }
            menu.Items.Add(new ToolStripSeparator());
            Add(menu.Items,"Lower other apps while speaking",()=>{
                // The worker reads this preference when playback is already underway.
                prefs.Ducking=!prefs.Ducking;
                Save();
                if(!saved && prefs.Ducking)prefs.Ducking=false;
                speech.DuckingEnabled=prefs.Ducking;
            },prefs.Ducking);
            Add(menu.Items,"Move aside automatically",()=>{
                prefs.AutoMove=!prefs.AutoMove;panel.AutoMove=prefs.AutoMove;Save();
            },prefs.AutoMove);
            Add(menu.Items,"Move aside for 15 seconds",panel.MoveAside).Enabled=active.Count>0;
            Add(menu.Items,"Request close after 10 idle minutes",()=>{
                watchEnabled=prefs.AutoQuit=!watchEnabled;watch.Touch();ResetWarning();Save();
            },watchEnabled);
            Add(menu.Items,"Check empty composer pixels",()=>{
                prefs.VisualCheck=!prefs.VisualCheck;watch.AllowVisualCheck=prefs.VisualCheck;
                watch.Touch();ResetWarning();Save();
            },prefs.VisualCheck);
            Add(menu.Items,"Float button with Skydive",()=>{
                prefs.ShowButton=!prefs.ShowButton;
                if(prefs.ShowButton)ShowVoice();else panel.Hide();Save();
            },prefs.ShowButton);
            if(panel.Visible)Add(menu.Items,"Hide button for now",()=>panel.Hide());
            else Add(menu.Items,"Show button now",ShowVoice);
            menu.Items.Add(new ToolStripSeparator());
            Add(menu.Items,"Quit Skyweave",()=>{if(!installing && (tools==null || !tools.Files.Busy))ExitThread();}).Enabled=!installing && (tools==null || !tools.Files.Busy);
        }
        protected override void ExitThreadCore(){Cleanup();base.ExitThreadCore();}
        protected override void Dispose(bool disposing){if(disposing)Cleanup();base.Dispose(disposing);}
        void Cleanup(){
            if(cleaned)return;cleaned=true;
            if(ready!=null)ready.Reset();
            layout.Stop();layout.Dispose();clock.Stop();clock.Dispose();panel.Disarm();
            DisconnectTools();
            history.Clear();replaying=null;
            tray.Visible=false;tray.Dispose();menu.Dispose();speech.Dispose();
            panel.AllowExit=true;panel.Dispose();on.Dispose();off.Dispose();
        }
    }
    internal static class Program {
        [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
        [STAThread]static void Main(string[] args){
            // The optional listener checks for explicit first-run completion before
            // launching Skydive. No tools, desktop state, speech or hooks start here.
            if(args.Length==1 && args[0]=="--check-setup"){
                Environment.ExitCode=PortableSettings.IsConfigured() && !PortableSettings.LegacyVoicePresent()?0:3;
                return;
            }
            if(Ducking.RunWorker(args))return;
            if(JobMonitor.RunWorker(args))return;
            SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            bool owner;
            using(var gate=new Mutex(true,@"Local\SkydiveVoicePortable_v1",out owner))
            using(var tools=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\SkydiveVoicePortable_Tools_v1"))
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\SkydiveVoicePortable_Show_v1")){
                bool linked=args.Contains("--with-skydive") || args.Contains("--background");
                bool onlyTools=args.Contains("--tools") || String.Equals(
                    Path.GetFileName(Application.ExecutablePath),"Skydive Tools.exe",StringComparison.OrdinalIgnoreCase);
                bool configure=args.Contains("--configure");
                if(!owner){
                    if(configure){MessageBox.Show("Quit the running portable companion before reopening setup.","Skyweave Portable");return;}
                    if(onlyTools){tools.Set();return;}
                    if(!linked){signal.Set();return;}
                    // A relaunch can arrive while the previous instance is disposing.
                    try{if(!gate.WaitOne(1000))return;}catch(AbandonedMutexException){}
                }
                try{
                    if(PortableSettings.LegacyVoicePresent()){
                        if(!linked)MessageBox.Show("Skyweave Personal is already running or cannot be checked. Use only one companion at a time.","Skyweave Portable");
                        return;
                    }
                    var prefs=PortableSettings.Open(linked,configure);
                    if(prefs==null || configure)return;
                    using(var closed=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\SkydiveVoicePortable_Closed_v1"))
                    using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\SkydiveVoicePortable_Ready_v1"))
                    using(var app=new Companion(signal,!linked && !onlyTools,prefs,closed,ready,null,tools,onlyTools))
                        Application.Run(app);
                }
                catch(Exception err){
                    if(!linked)MessageBox.Show(err.Message,"Skyweave Portable");
                }
                finally{gate.ReleaseMutex();}
            }
        }
    }
}
