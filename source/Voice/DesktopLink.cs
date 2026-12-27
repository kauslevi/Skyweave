using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;

namespace SkyVoice {
    sealed partial class Companion {
        DesktopData desktop;
        DesktopTools tools;
        TaskGuard guard;
        EventWaitHandle toolsSignal;
        SelectArea picker;
        bool toolsOnly,lastPrivate,stopping;
        long nextBackup;
        long idleSince=-1;
        string pauseLabel="";
        bool Private {get{return desktop!=null && desktop.Blocked;}}

        void ConnectTools(EventWaitHandle signal,bool standalone){
            toolsSignal=signal;toolsOnly=standalone;
            desktop=new DesktopData();
            guard=new TaskGuard{TakeoverEnabled=desktop.Values.Takeover};
            guard.PauseRequested+=Paused;
            guard.Arm();
            tools=new DesktopTools(desktop,guard,VoiceCommand);
            tools.Commands.DenyPath=DesktopData.Denied;
            tools.Commands.IsPaused=()=>guard.Paused;
            tools.Commands.Blocked=()=>Private;
            tools.Commands.QueueStarted=()=>{guard.Start();watch.Touch();desktop.Commands++;};
            tools.Commands.QueueFinished=()=>{guard.Complete();watch.Touch();};
            tools.Commands.StatusChanged=label=>{guard.Progress(label);tools.Notice(label);};
            tools.Files.Blocked=()=>Private || guard.Paused;
            tools.Files.Report=tools.Notice;
            tools.ResumeRequested+=Resume;
            tools.StopRequested+=guard.EmergencyPause;
            tools.ClosedByUser+=()=>{
                if(toolsOnly && active.Count==0 && !cleaned)panel.BeginInvoke(new Action(()=>{
                    if(cleaned || !toolsOnly || active.Count!=0 || tools.Visible)return;
                    if(show.WaitOne(0)){ShowVoice();return;}
                    if(!panel.Visible)ExitThread();
                }));
            };
            tools.AreaRequested+=PickArea;
            desktop.Changed+=PrivacyChanged;
            panel.ToolsRequested+=()=>OpenTools(0);
            panel.ResumeRequested+=Resume;
            panel.PickArea+=PickArea;panel.PickText+=PickSelection;panel.ArmTools();
            PrivacyChanged();
        }
        void ResetDesktop(){
            if(tools.Commands.Running)tools.Commands.Cancel();
            guard.Reset();pauseLabel="";tools.ClearDrafts();desktop.Session();
            panel.GuardState(false,Private,"");
        }
        void PrivacyChanged(){
            if(cleaned || Private==lastPrivate)return;
            lastPrivate=Private;
            if(Private){
                desktop.EndTask();
                tools.Commands.Cancel();
                if(guard.Active)guard.Pause();
                speech.Cancel();speech.Release();history.Clear();replaying=null;
                if(picker!=null && !picker.IsDisposed)picker.Close();
            }else lastCaption=active.Count==1?NativeTitle.Current(active):null;
            panel.GuardState(guard.Paused,Private,pauseLabel);tools.Sync();
        }
        void PollTools(long now){
            if(toolsSignal.WaitOne(0))OpenTools(0);
            desktop.InspectForeground();PrivacyChanged();
            bool working=active.Count>0 && !Private && watchEnabled && watch.Summary=="Skydive is working";
            guard.Tick(working,tools.Commands.Waiting);
            if(!Private && watchEnabled && watch.ConfirmedIdle && !tools.Commands.Running){
                if(idleSince<0)idleSince=now;
                if(now-idleSince>=3500 && guard.Active){guard.Complete();desktop.EndTask();}
            }else idleSince=-1;
            if(now>=nextBackup){nextBackup=now+1000;tools.Files.Poll();}
            desktop.Track(active.Count>0,!Private && !guard.Paused && (guard.Active || working),
                !Private && watchEnabled && watch.ConfirmedIdle);
            tools.RefreshStatus(active.Count!=0,SessionTime(),Private?"Private · Auto-quit paused":watchEnabled?watch.Summary:"Auto-quit off");
        }
        void Observe(string text,bool final){
            if(Private || guard.Paused)return;
            if(!tools.Commands.Running){
                if(final)guard.Complete();else guard.Progress(text);
            }
            desktop.Record(text,final);
        }
        async void Paused(string reason){
            if(cleaned)return;
            bool emergency=reason=="Emergency stop";
            if(emergency && tools.Commands.Running)tools.Commands.Cancel();
            speech.Cancel();replaying=null;
            pauseLabel=reason;
            panel.GuardState(true,Private,pauseLabel);tools.Sync();
            bool request=emergency || (desktop.Values.NativeStop && reason!="Paused by you" && !Private && !tools.Commands.Running);
            if(!request || active.Count!=1 || unknown || stopping)return;
            stopping=true;
            try{
                var target=active;
                bool sent=await TaskGuard.TryStopSkydiveAsync(new HashSet<int>(target));
                if(cleaned || active!=target || !guard.Paused)return;
                pauseLabel=sent?"Native Stop requested · Verify it stopped":"Check Skydive · Use its Stop button";
                panel.GuardState(true,Private,pauseLabel);tools.Notice(pauseLabel);
                if(!panel.Visible)tray.ShowBalloonTip(4500,"Skyweave",pauseLabel,ToolTipIcon.Info);
            }catch(Exception){if(!cleaned)tools.Notice("Stop was not confirmed. Use Skydive’s Stop button.");}
            finally{stopping=false;}
        }
        void Resume(){
            if(Private){OpenTools(6);return;}
            if(stopping){tools.Notice("Waiting for the stop request to finish.");return;}
            guard.Resume();pauseLabel="";panel.GuardState(false,false,"");watch.Touch();
            tools.Notice("Local controls resumed. Native tasks need a fresh request.");tools.Sync();
        }
        string VoiceCommand(string command,int value){
            if(Private || guard.Paused)throw new InvalidOperationException("Local commands paused.");
            switch(command){
                case "timer":
                    string failure=JobMonitor.StartTimer(value,"Local timer");
                    if(failure!=null)throw new InvalidOperationException(failure);
                    return "Timer started. It will run independently of Skydive.";
                case "volume":SetVolume(VoiceGain.Clamp(value));panel.SetVolume(prefs.Volume);
                    return "Voice volume is "+prefs.Volume+"%.";
                case "mute":
                    if(prefs.Enabled)SetEnabled(false);
                    return "Voice muted.";
                case "unmute":
                    if(!speech.HasVoice)throw new InvalidOperationException(SilentStatus);
                    if(!prefs.Enabled)SetEnabled(true);return "Voice enabled.";
                case "stop":speech.Cancel();Update();return "Speech stopped.";
                case "replay":
                    if(history.Last==null || !VoiceOn || prefs.Volume==0 || unknown)
                        throw new InvalidOperationException("No available spoken reply, or Voice is muted.");
                    PlayAgain(history.Last);return "Replay requested.";
                default:throw new InvalidOperationException("Unknown local command.");
            }
        }
        void OpenTools(int index){
            if(tools==null || cleaned)return;
            desktop.InspectForeground();tools.Open(index);
            if(!guard.ShortcutAvailable || !panel.ToolsKey || !panel.AreaKey || !panel.TextKey)
                tools.Notice("A shortcut is in use by another app. Use the Skyweave menu instead.");
        }
        async void PickSelection(){
            desktop.InspectForeground();
            if(Private){OpenTools(6);return;}
            IntPtr target=desktop.Target;int pid=desktop.TargetId;
            var text=await PickText.Capture(target,pid);
            if(cleaned || Private || target!=desktop.Target || pid!=desktop.TargetId)return;
            OpenTools(4);tools.SetSelection(text);
        }
        void PickArea(){
            if(picker!=null && !picker.IsDisposed){picker.Close();return;}
            desktop.InspectForeground();
            if(Private){OpenTools(6);return;}
            if(tools.Visible)tools.Hide();
            var display=Screen.FromPoint(Cursor.Position);
            picker=new SelectArea(display,r=>{
                if(cleaned || Private)return;
                tray.ShowBalloonTip(4000,"Area marked for 30 seconds",
                    "Ask Skydive about the pink outline. Nothing was copied or sent.",ToolTipIcon.Info);
            },()=>!Private);
            picker.FormClosed+=(s,e)=>{if(!cleaned && toolsOnly && active.Count==0)OpenTools(4);};
            picker.Show();picker.Activate();
        }
        void AddToolsMenu(){
            Add(menu.Items,"Desktop tools",()=>OpenTools(0)).ShortcutKeyDisplayString=panel.ToolsKey?"Ctrl + Alt + Shift + L":"";
            Add(menu.Items,"Local commands and workflows",()=>OpenTools(1));
            Add(menu.Items,"Watches and timers",tools.OpenWatches).Enabled=!Private;
            Add(menu.Items,"Outline an area",PickArea).Enabled=!Private;
            Add(menu.Items,guard.Paused?"Resume local work":"Pause local work",()=>{if(guard.Paused)Resume();else guard.Pause();});
            Add(menu.Items,"Stop task",guard.EmergencyPause).ShortcutKeyDisplayString=guard.ShortcutAvailable?TaskGuard.Shortcut:"";
            menu.Items.Add(new ToolStripSeparator());
        }
        void DisconnectTools(){
            if(desktop==null)return;
            desktop.Changed-=PrivacyChanged;
            if(picker!=null && !picker.IsDisposed)picker.Close();
            guard.Dispose();desktop.Flush();
            tools.AllowExit=true;tools.Dispose();
        }
    }
}
