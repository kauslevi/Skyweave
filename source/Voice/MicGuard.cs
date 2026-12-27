using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SkyVoice {
    // Capture-session volume can be coupled to the entire Windows input endpoint.
    // Never mute a mic shared by another active recorder. No recording or audio buffers.
    // Acquire and dispose on the same thread. Poll SafeToContinue during playback.
    public sealed class MicGuard : IDisposable {
        const int Capture=1, Active=1, ClsctxAll=23;
        readonly HashSet<int> owners;
        readonly List<Hold> held=new List<Hold>();
        bool disposed;
        MicGuard(HashSet<int> ids){ owners=new HashSet<int>(ids); }

        // A null lease means no active Skydive capture needed muting. In this case
        // call CanPlay again during playback to detect a newly opened microphone.
        public static bool TryAcquire(HashSet<int> skyPids,out MicGuard lease){
            lease=null;
            if(skyPids==null)return false;
            if(skyPids.Count==0)return true;
            var candidate=new MicGuard(skyPids);
            try {
                candidate.Visit(delegate(IDevice mic,IVolume volume){
                    if(Muted(volume))return;
                    // Keep a separate COM reference so the enumerator can release its own.
                    var hold=new Hold(Open<IVolume>(mic));
                    candidate.held.Add(hold);
                    hold.Take();
                });
                if(candidate.held.Count==0)return true;
                if(!candidate.SafeToContinue())return false;
                lease=candidate;
                return true;
            }catch(Exception){return false;}
            finally{if(lease==null)candidate.Dispose();}
        }

        internal bool SafeToContinue(HashSet<int> current){
            return current!=null && owners.SetEquals(current) && SafeToContinue();
        }
        public bool SafeToContinue(){
            if(disposed)return false;
            try{
                foreach(var h in held)if(!h.Intact)return false;
                return CanPlay(owners);
            }catch(Exception){return false;}
        }

        // Read-only. Also catches a new unprotected mic or a second recorder.
        public static bool CanPlay(HashSet<int> skyPids){
            if(skyPids==null)return false;
            if(skyPids.Count==0)return true;
            try{
                bool safe=true;
                new MicGuard(skyPids).Visit(delegate(IDevice mic,IVolume volume){
                    if(!Muted(volume))safe=false;
                });
                return safe;
            }catch(Exception){return false;}
        }

        // A coarse peak, not speech recognition. Around -31 dBFS ignores low-level
        // background noise. Null means that activity could not be assessed safely.
        public static bool? HearingVoice(HashSet<int> skyPids){
            if(skyPids==null)return null;
            if(skyPids.Count==0)return false;
            try{
                bool significant=false;
                new MicGuard(skyPids).Visit(delegate(IDevice mic,IVolume volume){
                    if(Muted(volume))return;
                    var meter=Open<IMeter>(mic);
                    try{
                        float peak;Ok(meter.GetPeakValue(out peak));
                        if(!(peak>=0f && peak<=1f))throw new InvalidOperationException();
                        if(peak>=0.028f)significant=true;
                    }finally{Free(meter);}
                });
                return significant;
            }catch(Exception){return null;}
        }

        public void Dispose(){
            if(disposed)return;
            disposed=true;
            foreach(var h in held)h.Dispose();
            held.Clear();
        }

        static void Ok(int hr){if(hr!=0)throw new COMException("Uncertain capture state",hr);}
        static void Free(object obj){
            if(obj!=null)try{Marshal.ReleaseComObject(obj);}catch(Exception){}
        }
        static bool Muted(IVolume vol){
            int muted;Ok(vol.GetMute(out muted));return muted!=0;
        }
        static T Open<T>(IDevice mic) where T:class {
            Guid iid=typeof(T).GUID;
            object obj;Ok(mic.Activate(ref iid,ClsctxAll,IntPtr.Zero,out obj));
            try{return (T)obj;}catch{Free(obj);throw;}
        }
        void Visit(Action<IDevice,IVolume> visit){
            var enumerator=(IDevices)new MMDevices();
            ICollectionDevices collection=null;
            try{
                Ok(enumerator.EnumAudioEndpoints(Capture,Active,out collection));
                int count;Ok(collection.GetCount(out count));
                for(int i=0;i<count;i++){
                    IDevice mic=null;
                    try{
                        Ok(collection.Item(i,out mic));
                        if(!UsedBySkydive(mic))continue;
                        var level=Open<IVolume>(mic);
                        try{visit(mic,level);}finally{Free(level);}
                    }finally{Free(mic);}
                }
            }finally{Free(collection);Free(enumerator);}
        }
        bool UsedBySkydive(IDevice mic){
            var mgr=Open<IManager>(mic);
            ISessions sessions=null;
            bool sky=false,other=false;
            try{
                Ok(mgr.GetSessionEnumerator(out sessions));
                int count;Ok(sessions.GetCount(out count));
                for(int i=0;i<count;i++){
                    object ctl=null;
                    try{
                        Ok(sessions.GetSession(i,out ctl));
                        var session=(IControl)ctl;
                        int state;Ok(session.GetState(out state));
                        if(state!=Active)continue;
                        // Reject AUDCLNT_S_NO_SINGLE_PROCESS as ambiguous too.
                        int pid;Ok(session.GetProcessId(out pid));
                        if(pid<=0)throw new InvalidOperationException();
                        if(owners.Contains(pid))sky=true;else other=true;
                    }finally{Free(ctl);}
                }
                if(sky && other)throw new InvalidOperationException("Shared microphone");
                return sky;
            }finally{Free(sessions);Free(mgr);}
        }

        // A callback only sets a flag. An external unmute relinquishes ownership
        // permanently, including an unmute followed by a manual re-mute.
        [ComVisible(true),Guid("657804FA-D6AD-4496-8A60-352752AF4F89"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface INotify { [PreserveSig]int OnNotify(IntPtr data); }
        [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
        public sealed class Notification : INotify {
            internal Guid Context=Guid.NewGuid();
            internal volatile bool Lost;
            public int OnNotify(IntPtr data){
                try{
                    if(data==IntPtr.Zero){Lost=true;return 0;}
                    var source=(Guid)Marshal.PtrToStructure(data,typeof(Guid));
                    if(source!=Context && Marshal.ReadInt32(data,16)==0)Lost=true;
                }catch(Exception){Lost=true;}
                return 0;
            }
        }
        sealed class Hold : IDisposable {
            readonly Notification notify=new Notification();
            readonly IVolume volume;
            bool changed,registered;
            public Hold(IVolume v){volume=v;}
            public bool Intact {get{return !notify.Lost && Muted(volume);}}
            public void Take(){
                Ok(volume.RegisterControlChangeNotify(notify));registered=true;
                if(Muted(volume))return;
                if(notify.Lost)throw new InvalidOperationException();
                int hr=volume.SetMute(1,ref notify.Context);
                // S_FALSE means already muted; never undo another client's mute.
                changed=hr==0;
                if(hr!=1)Ok(hr);
                if(!Intact)throw new InvalidOperationException();
            }
            public void Dispose(){
                try{
                    if(changed && !notify.Lost && Muted(volume) && !notify.Lost)
                        volume.SetMute(0,ref notify.Context);
                }catch(Exception){} // A disconnected device must never be replaced by the new default.
                finally{
                    if(registered)try{volume.UnregisterControlChangeNotify(notify);}catch(Exception){}
                    Free(volume);
                }
            }
        }

        // Minimal Core Audio interfaces in the Windows SDK vtable order.
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDevices {}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices {
            [PreserveSig]int EnumAudioEndpoints(int flow,int states,out ICollectionDevices items);
        }
        [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICollectionDevices {
            [PreserveSig]int GetCount(out int count);
            [PreserveSig]int Item(int i,out IDevice device);
        }
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice {
            [PreserveSig]int Activate(ref Guid iid,int ctx,IntPtr options,[MarshalAs(UnmanagedType.IUnknown)]out object result);
        }
        [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IManager {
            void GetAudioSessionControl();void GetSimpleAudioVolume();
            [PreserveSig]int GetSessionEnumerator(out ISessions sessions);
        }
        [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISessions {
            [PreserveSig]int GetCount(out int count);
            [PreserveSig]int GetSession(int index,[MarshalAs(UnmanagedType.IUnknown)]out object ctl);
        }
        [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IControl {
            [PreserveSig]int GetState(out int state);
            void GetDisplayName();void SetDisplayName();void GetIconPath();void SetIconPath();
            void GetGroupingParam();void SetGroupingParam();
            void RegisterAudioSessionNotification();void UnregisterAudioSessionNotification();
            void GetSessionIdentifier();void GetSessionInstanceIdentifier();
            [PreserveSig]int GetProcessId(out int pid);
        }
        [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolume {
            [PreserveSig]int RegisterControlChangeNotify([MarshalAs(UnmanagedType.Interface)]INotify callback);
            [PreserveSig]int UnregisterControlChangeNotify([MarshalAs(UnmanagedType.Interface)]INotify callback);
            void GetChannelCount();void SetMasterVolumeLevel();void SetMasterVolumeLevelScalar();
            void GetMasterVolumeLevel();void GetMasterVolumeLevelScalar();
            void SetChannelVolumeLevel();void SetChannelVolumeLevelScalar();
            void GetChannelVolumeLevel();void GetChannelVolumeLevelScalar();
            [PreserveSig]int SetMute(int mute,ref Guid context);
            [PreserveSig]int GetMute(out int muted);
        }
        [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMeter {
            [PreserveSig]int GetPeakValue(out float level);
        }
    }
}
