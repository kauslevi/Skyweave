using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SkyVoice {
    // The packaged application permits limited queries and a wait. On .NET
    // Framework, Process.HasExited requests broader access and can throw even
    // for a running Skydive. Never interpret a failed query as an empty scan.
    internal static class SkydiveProcess {
        const uint Limited=0x1000, Synchronize=0x100000;
        const int NoPackage=15700;
        const string Family="OpenAI.Codex_2p2nqsd0c76g0";
        enum Match { Unknown, Other, Verified }
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern SafeWaitHandle OpenProcess(uint access,bool inherit,int pid);
        [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(SafeWaitHandle h,uint time);
        [DllImport("kernel32.dll")]static extern bool ProcessIdToSessionId(int pid,out int session);
        [DllImport("kernel32.dll")]static extern bool GetProcessTimes(SafeWaitHandle h,out long created,out long ended,out long kernel,out long user);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int GetPackageFamilyName(SafeWaitHandle h,ref uint length,StringBuilder family);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(SafeWaitHandle h,int flags,StringBuilder path,ref uint length);
        [DllImport("user32.dll")]static extern int GetWindowThreadProcessId(IntPtr window,out int pid);
        [DllImport("user32.dll")]static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr window,uint message,IntPtr w,IntPtr l);
        static readonly int Session=CurrentSession();
        static int CurrentSession(){using(var self=Process.GetCurrentProcess())return self.SessionId;}

        static SafeWaitHandle Open(int pid){
            return OpenProcess(Limited|Synchronize,false,pid);
        }
        static Match Check(SafeWaitHandle h,int pid,out long created){
            created=0;
            int session;
            if(!ProcessIdToSessionId(pid,out session))return Match.Unknown;
            if(session!=Session)return Match.Other;
            if(h==null || h.IsInvalid)return Match.Unknown;
            uint wait=WaitForSingleObject(h,0);
            if(wait==0)return Match.Other;
            if(wait!=258)return Match.Unknown;
            var family=new StringBuilder(256);
            uint count=(uint)family.Capacity;
            int result=GetPackageFamilyName(h,ref count,family);
            if(result==NoPackage)return Match.Other;
            if(result!=0)return Match.Unknown;
            if(!String.Equals(family.ToString(),Family,StringComparison.OrdinalIgnoreCase))return Match.Other;
            var path=new StringBuilder(2048);
            count=(uint)path.Capacity;
            if(!QueryFullProcessImageName(h,0,path,ref count))return Match.Unknown;
            if(!String.Equals(Path.GetFileName(path.ToString()),"Skydive.exe",StringComparison.OrdinalIgnoreCase))return Match.Other;
            long ended,kernel,user;
            if(!GetProcessTimes(h,out created,out ended,out kernel,out user) || created<=0)return Match.Unknown;
            return WaitForSingleObject(h,0)==258 ? Match.Verified : Match.Unknown;
        }
        internal static HashSet<int> Running(){
            try{
                var ids=new HashSet<int>();
                var apps=Process.GetProcessesByName("Skydive");
                try{
                    foreach(var app in apps){
                        using(var h=Open(app.Id)){
                            long created;
                            var state=Check(h,app.Id,out created);
                            if(state==Match.Unknown)return null;
                            if(state==Match.Verified)ids.Add(app.Id);
                        }
                    }
                }finally{foreach(var app in apps)app.Dispose();}
                return ids;
            }catch(Exception){return null;}
        }
        internal static bool TryIdentify(int pid,out long created){
            created=0;
            try{using(var h=Open(pid))return Check(h,pid,out created)==Match.Verified;}
            catch(Exception){return false;}
        }
        internal static bool Matches(int pid,long created){
            long stamp;
            return TryIdentify(pid,out stamp) && stamp==created;
        }
        internal static bool Close(int pid,long created,uint lastInput){
            try{
                // Never transfer a stale idle decision to a different session or PID.
                var apps=Running();
                if(apps==null || apps.Count!=1 || !apps.Contains(pid))return false;
                using(var h=Open(pid)){
                    long stamp;
                    if(Check(h,pid,out stamp)!=Match.Verified || stamp!=created)return false;
                    IntPtr window;
                    using(var app=Process.GetProcessById(pid))window=app.MainWindowHandle;
                    int owner;
                    if(window==IntPtr.Zero || !IsWindowEnabled(window) ||
                       GetWindowThreadProcessId(window,out owner)==0 || owner!=pid)return false;
                    uint fresh;
                    if(!IdleWatch.TryInput(out fresh) || fresh!=lastInput || WaitForSingleObject(h,0)!=258)return false;
                    return PostMessage(window,0x0010,IntPtr.Zero,IntPtr.Zero);
                }
            }catch(Exception){return false;}
        }
    }
}
