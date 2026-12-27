using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace SkyVoice {
    // Only the default multimedia playback device is eligible. The volume
    // interfaces below belong to individual app sessions, never the endpoint.
    // A separate, short-lived worker owns all changes. If Voice dies, the
    // worker detects its exit and restores the sessions without a disk journal.
    internal sealed class Ducking:IDisposable {
        const string Mode="--voice-duck";
        const string Prefix=@"Local\SkydiveVoicePortable_Duck_v1_";
        EventWaitHandle stop;
        Process child;
        Ducking(){}
        internal static Ducking Acquire(){
            var handle=new Ducking();
            try{
                // Test hosts and libraries must not recursively launch themselves.
                var entry=typeof(Ducking).Assembly.EntryPoint;
                if(entry==null || entry.DeclaringType.FullName!="SkyVoice.Program")return null;
                string token=Guid.NewGuid().ToString("N");
                handle.stop=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+token+"Stop");
                using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+token+"Ready"))
                using(var self=Process.GetCurrentProcess()){
                    handle.child=Process.Start(new ProcessStartInfo {
                        FileName=self.MainModule.FileName,Arguments=Mode+" "+self.Id+" "+token,
                        CreateNoWindow=true,UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden
                    });
                    if(handle.child!=null && ready.WaitOne(350))return handle;
                }
            }catch(Exception){} // Losing ducking must never prevent speech.
            handle.Dispose();return null;
        }
        public void Dispose(){
            if(stop!=null){
                try{stop.Set();}catch(Exception){}
                stop.Dispose();stop=null;
            }
            if(child!=null){
                // Never kill the worker while it may still be restoring levels.
                try{child.WaitForExit(120);}catch(Exception){}
                child.Dispose();child=null;
            }
        }
        // Called before the app's single-instance gate or any UI initialization.
        internal static bool RunWorker(string[] args){
            if(args.Length==0 || args[0]!=Mode)return false;
            try{
                var prefs=new Preferences(PortableSettings.OptionsPath);
                if(!prefs.Configured || !prefs.Ducking)return true;
            }catch(Exception){return true;}
            int pid;Guid token;
            if(args.Length!=3 || !Int32.TryParse(args[1],out pid) || pid<=0 ||
               !Guid.TryParseExact(args[2],"N",out token))return true;
            var thread=new Thread(new ThreadStart(delegate{
                try{Serve(pid,Prefix+token.ToString("N"));}catch(Exception){}
            }));
            thread.SetApartmentState(ApartmentState.MTA);thread.Start();thread.Join();
            return true;
        }
        static void Serve(int pid,string name){
            using(var stop=EventWaitHandle.OpenExisting(name+"Stop"))
            using(var ready=EventWaitHandle.OpenExisting(name+"Ready"))
            using(var self=Process.GetCurrentProcess())
            using(var owner=Process.GetProcessById(pid))
            using(var gate=new Mutex(false,Prefix+"Exclusive")){
                if(pid==self.Id || owner.SessionId!=self.SessionId ||
                   !String.Equals(owner.MainModule.FileName,self.MainModule.FileName,StringComparison.OrdinalIgnoreCase))return;
                try{if(!gate.WaitOne(120))return;}catch(AbandonedMutexException){}
                var held=new List<Lease>();
                var seen=new HashSet<string>(StringComparer.Ordinal);
                var elapsed=Stopwatch.StartNew();
                long nextScan=0;
                try{
                    while(!stop.WaitOne(0) && !owner.HasExited && elapsed.ElapsedMilliseconds<53000){
                        if(elapsed.ElapsedMilliseconds>=nextScan){
                            VisitActive(pid,delegate(int app,string key,ISession session){
                                if(!seen.Add(key) || stop.WaitOne(0))return false;
                                var lease=new Lease(session);
                                if(!lease.Reduce())return false;
                                held.Add(lease);return true;
                            });
                            if(nextScan==0)ready.Set();
                            nextScan=elapsed.ElapsedMilliseconds+1000;
                        }
                        if(stop.WaitOne(100))break;
                    }
                }finally{
                    foreach(var item in held)item.Dispose();
                    gate.ReleaseMutex();
                }
            }
        }

        internal interface ISession:IDisposable {
            bool Muted {get;}
            float Level {get;}
            bool Set(float level);
        }
        // Restore only if the current value still belongs to this lease. Never
        // write mute state. A user's independent mixer adjustment takes priority.
        internal sealed class Lease:IDisposable {
            readonly ISession session;
            float before,applied;
            bool changed,disposed;
            internal Lease(ISession value){session=value;}
            internal bool Reduce(){
                if(disposed || changed || session.Muted)return false;
                before=session.Level;
                if(!(before>0.001f && before<=1f))return false;
                applied=before*0.10f;
                if(session.Level!=before || session.Muted)return false;
                changed=session.Set(applied);
                return changed;
            }
            public void Dispose(){
                if(disposed)return;
                disposed=true;
                try{
                    if(changed && Math.Abs(session.Level-applied)<0.00001f)session.Set(before);
                }catch(Exception){} // A disconnected device is never replaced.
                finally{try{session.Dispose();}catch(Exception){}}
            }
        }
        sealed class Mixer:ISession {
            object source;
            readonly ISimpleVolume volume;
            Guid context=Guid.NewGuid();
            public Mixer(object control){source=control;volume=(ISimpleVolume)control;}
            public bool Muted{get{int value;Require(volume.GetMute(out value));return value!=0;}}
            public float Level{get{float value;Require(volume.GetLevel(out value));return value;}}
            public bool Set(float level){return volume.SetLevel(level,ref context)==0;}
            public void Dispose(){Free(source);source=null;}
        }
        static void Require(int hr){if(hr!=0)throw new COMException("Unknown playback session",hr);}
        static void Free(object obj){if(obj!=null)try{Marshal.ReleaseComObject(obj);}catch(Exception){}}
        internal static bool Eligible(int state,int owner,int pid,int pidStatus,int systemStatus){
            // Reject ambiguous multi-process sessions and the Windows sounds session.
            return state==1 && pid>0 && pid!=owner && pidStatus==0 && systemStatus==1;
        }
        internal static void VisitActive(int owner,Func<int,string,ISession,bool> retain){
            IDevices devices=null;IDevice endpoint=null;object manager=null;ISessions sessions=null;
            try{
                devices=(IDevices)new MMDevices();
                Require(devices.GetDefaultAudioEndpoint(0,1,out endpoint));
                Guid iid=typeof(IManager).GUID;
                Require(endpoint.Activate(ref iid,23,IntPtr.Zero,out manager));
                Require(((IManager)manager).GetSessionEnumerator(out sessions));
                int count;Require(sessions.GetCount(out count));
                for(int i=0;i<count;i++){
                    object control=null;
                    try{
                        Require(sessions.GetSession(i,out control));
                        var ctl=(IControl)control;
                        int state,pid;Require(ctl.GetState(out state));
                        int result=ctl.GetProcessId(out pid);
                        if(!Eligible(state,owner,pid,result,ctl.IsSystemSoundsSession()))continue;
                        string id;Require(ctl.GetSessionInstanceIdentifier(out id));
                        if(!String.IsNullOrEmpty(id) && retain(pid,id,new Mixer(control)))control=null;
                    }catch(Exception){}finally{Free(control);}
                }
            }finally{Free(sessions);Free(manager);Free(endpoint);Free(devices);}
        }
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDevices {}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices {
            void EnumAudioEndpoints();
            [PreserveSig]int GetDefaultAudioEndpoint(int flow,int role,out IDevice device);
        }
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice {
            [PreserveSig]int Activate(ref Guid iid,int clsctx,IntPtr options,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
        }
        [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IManager {
            void GetAudioSessionControl();void GetSimpleAudioVolume();
            [PreserveSig]int GetSessionEnumerator(out ISessions items);
        }
        [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISessions {
            [PreserveSig]int GetCount(out int count);
            [PreserveSig]int GetSession(int index,[MarshalAs(UnmanagedType.IUnknown)]out object control);
        }
        [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IControl {
            [PreserveSig]int GetState(out int state);
            void GetDisplayName();void SetDisplayName();void GetIconPath();void SetIconPath();
            void GetGroupingParam();void SetGroupingParam();
            void RegisterAudioSessionNotification();void UnregisterAudioSessionNotification();
            void GetSessionIdentifier();
            [PreserveSig]int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)]out string value);
            [PreserveSig]int GetProcessId(out int pid);
            [PreserveSig]int IsSystemSoundsSession();
        }
        [ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISimpleVolume {
            [PreserveSig]int SetLevel(float value,ref Guid context);
            [PreserveSig]int GetLevel(out float value);
            void SetMute();
            [PreserveSig]int GetMute(out int value);
        }
    }
}
