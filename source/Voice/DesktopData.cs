using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SkyVoice {
    internal static class Vault {
        static readonly object gate=new object();
        static string root;
        internal static string Root {
            get{
                lock(gate){
                    if(root==null)root=Path.Combine(Preferences.Home,"Desktop");
                    Directory.CreateDirectory(root);
                    if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)throw new IOException("Unexpected profile link.");
                    return root;
                }
            }
        }
        internal static void TestRoot(string directory){
            if(typeof(Vault).Assembly.EntryPoint.DeclaringType==typeof(Program))throw new InvalidOperationException();
            root=Path.GetFullPath(directory);
        }
        static string FileFor(string key){
            if(!Regex.IsMatch(key,@"^[a-zA-Z0-9_-]{1,60}$"))throw new ArgumentException("Invalid storage key.");
            return Path.Combine(Root,key+".bin");
        }
        internal static string Read(string key){
            lock(gate){
                string path=FileFor(key);
                if(!File.Exists(path))return "";
                var info=new FileInfo(path);
                if((info.Attributes & FileAttributes.ReparsePoint)!=0 || info.Length>8388608)throw new IOException("Cannot read local store.");
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path),Encoding.UTF8.GetBytes(key),DataProtectionScope.CurrentUser));
            }
        }
        internal static void Write(string key,string value){
            lock(gate){
                string path=FileFor(key),temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                if(value.Length>2000000)throw new IOException("Local store is full.");
                try{
                    var encrypted=ProtectedData.Protect(Encoding.UTF8.GetBytes(value),Encoding.UTF8.GetBytes(key),DataProtectionScope.CurrentUser);
                    using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        f.Write(encrypted,0,encrypted.Length);f.Flush(true);
                    }
                    if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
                }finally{if(File.Exists(temp))File.Delete(temp);}
            }
        }
    }
    internal sealed class Checkpoint {
        public string App="",Task="",Result="",When="";
        public bool Done;
        public override string ToString(){return (Done?"Done   ":"Open   ")+When+"   "+(App.Length>0?App+"  ·  ":"")+Task;}
    }
    internal sealed class Rule {
        public string App="",Text="";
        public override string ToString(){return (App==""?"All apps":App)+"   ·   "+Text;}
    }
    internal sealed class DesktopSettings {
        public bool Summaries=false,Takeover=false,NativeStop=false,CompactSidebar=false;
        public List<Checkpoint> Tasks=new List<Checkpoint>();
        public List<Rule> Lessons=new List<Rule>();
        public List<string> Apps=new List<string>(),Folders=new List<string>();
    }
    internal sealed class DesktopData {
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr window);
        static readonly Regex sensitive=new Regex(
            @"\b(password|passcode|credential|token|api[- ]?key|secret|otp|pin|recovery code|card number|account number|address|phone|login|e-?mail|ssn|patient|bank|private key|authorization|bearer)\b|@|(?:\d[\s.-]*){6,}",
            RegexOptions.CultureInvariant|RegexOptions.IgnoreCase);
        static readonly int ownId=Process.GetCurrentProcess().Id;
        static volatile string[] denied;
        static volatile string[] deniedApps;
        static readonly object policyLock=new object();
        static readonly Stopwatch cacheClock=Stopwatch.StartNew();
        static long checkAfter;
        static readonly bool watchHost=Environment.GetCommandLineArgs().Contains("--voice-watch-worker");
        internal DesktopSettings Values=new DesktopSettings();
        internal string App="",Monitor="",LastError="";
        internal bool Private,Unavailable,ProtectedApp;
        internal bool Blocked {get{return Private || ProtectedApp || Unavailable;}}
        internal event Action Changed;
        internal long ActiveMs,IdleMs,OtherMs;
        internal int Completed,Commands;
        internal string LastStatus="Ready";
        internal IntPtr Target;
        internal int TargetId;
        Checkpoint current;
        long lastWrite;
        bool dirty;
        readonly Stopwatch wall=Stopwatch.StartNew();
        long previous;
        internal DesktopData(){
            try{
                var saved=Vault.Read("settings");
                if(saved.Length>0)Values=new JavaScriptSerializer().Deserialize<DesktopSettings>(saved);
                denied=Values.Folders.ToArray();deniedApps=Values.Apps.ToArray();
                InspectForeground();
            }catch(Exception){Unavailable=true;LastError="Local memory unavailable. Saving and commands are paused.";}
        }
        static void LoadPolicy(){
            lock(policyLock){
                if(denied!=null && deniedApps!=null && (!watchHost || cacheClock.ElapsedMilliseconds<checkAfter))return;
                var saved=Vault.Read("settings");
                var rules=String.IsNullOrEmpty(saved)?new DesktopSettings():new JavaScriptSerializer().Deserialize<DesktopSettings>(saved);
                denied=rules.Folders.ToArray();deniedApps=rules.Apps.ToArray();
                checkAfter=cacheClock.ElapsedMilliseconds+350;
            }
        }
        internal static bool AppDenied(string name){
            try{
                LoadPolicy();
                if(name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))name=name.Substring(0,name.Length-4);
                return deniedApps.Contains(name,StringComparer.OrdinalIgnoreCase);
            }catch(Exception){return true;}
        }
        internal static bool Denied(string path){
            try{
                if(String.IsNullOrWhiteSpace(path) || path.StartsWith(@"\\") || !Path.IsPathRooted(path))return true;
                string leaf=Path.GetFullPath(path).TrimEnd('\\','/');
                if(leaf.Length<2 || leaf[1]!=':' || new DriveInfo(leaf.Substring(0,1)).DriveType==DriveType.Network)return true;
                LoadPolicy();
                foreach(var folder in denied){
                    string f=folder.TrimEnd('\\','/');
                    if(leaf.Equals(f,StringComparison.OrdinalIgnoreCase) || leaf.StartsWith(f+"\\",StringComparison.OrdinalIgnoreCase))return true;
                }
                return false;
            }catch(Exception){return true;}
        }
        internal static string Brief(string text){
            if(!Caption.Speakable(text) || sensitive.IsMatch(text))return "";
            string one=Regex.Replace(text,@"\s+"," ").Trim();
            int cut=one.IndexOfAny(new[]{'.','!','?'});
            if(cut>24 && cut<one.Length-1 && Char.IsWhiteSpace(one[cut+1]))one=one.Substring(0,cut+1);
            if(one.Length>145)one=one.Substring(0,142).TrimEnd()+"…";
            return one;
        }
        internal void Save(){
            if(Unavailable)return;
            try{
                denied=Values.Folders.ToArray();deniedApps=Values.Apps.ToArray();
                Vault.Write("settings",new JavaScriptSerializer().Serialize(Values));
                lastWrite=wall.ElapsedMilliseconds;dirty=false;LastError="";
            }catch(Exception){LastError="Could not save local memory.";dirty=true;lastWrite=wall.ElapsedMilliseconds;}
            Notify();
        }
        internal void Notify(){if(Changed!=null)Changed();}
        internal void InspectForeground(){
            try{
                IntPtr h=GetForegroundWindow();int id;
                if(h==IntPtr.Zero || GetWindowThreadProcessId(h,out id)==0 || id==ownId)return;
                string name;
                using(var proc=Process.GetProcessById(id))name=proc.ProcessName;
                if(name=="Skydive" || name=="Skydive Watches" || name=="Skydive Shortcut" || name=="ShellExperienceHost" ||
                   name=="StartMenuExperienceHost" || name=="SearchHost")return;
                bool block=Values.Apps.Any(s=>String.Equals(name,s,StringComparison.OrdinalIgnoreCase));
                string screen=System.Windows.Forms.Screen.FromHandle(h).DeviceName.Replace(@"\\.\DISPLAY","Display ");
                bool change=Target!=h || ProtectedApp!=block || Monitor!=screen || App!=name;
                Target=h;TargetId=id;App=name;ProtectedApp=block;Monitor=screen;
                if(change)Notify();
            }catch(Exception){}
        }
        internal bool VerifyTarget(){
            int id;
            if(Blocked || Target==IntPtr.Zero || !IsWindowVisible(Target) || IsIconic(Target) ||
               GetWindowThreadProcessId(Target,out id)==0 || id!=TargetId)return false;
            try{using(var p=Process.GetProcessById(id))return String.Equals(p.ProcessName,App,StringComparison.OrdinalIgnoreCase);}
            catch(Exception){return false;}
        }
        internal void Track(bool running,bool busy,bool idle){
            long now=wall.ElapsedMilliseconds,delta=now-previous;previous=now;
            if(running && delta>0 && delta<5000){
                if(busy)ActiveMs+=delta;else if(idle)IdleMs+=delta;else OtherMs+=delta;
            }
            if(dirty && now-lastWrite>2500)Save();
        }
        internal void Session(){
            Flush();current=null;ActiveMs=IdleMs=OtherMs=0;Completed=Commands=0;
            previous=wall.ElapsedMilliseconds;LastStatus="Ready";Notify();
        }
        internal void Flush(){if(dirty)Save();}
        internal void Record(string text,bool final,bool manual=false){
            if(!Blocked && final && !manual)Completed++;
            if(Blocked || (!manual && !Values.Summaries))return;
            string action,why;Caption.Parts(text,out action,out why);
            string value=Brief(action);
            if(value.Length==0){if(final)EndTask();return;}
            bool first=current==null || manual || !Values.Tasks.Contains(current);
            var item=first?new Checkpoint{App=App,Task=value}:current;
            if(first){Values.Tasks.Insert(0,item);if(Values.Tasks.Count>30)Values.Tasks.RemoveAt(30);}
            else if(item.Task!=value)item.Result=value;
            item.Done=final;item.When=DateTime.Now.ToString("MMM d, HH:mm");
            current=final || manual?null:item;
            dirty=true;
            if(first || final || manual || wall.ElapsedMilliseconds-lastWrite>=2500)Save();
            else Notify();
        }
        internal void EndTask(){current=null;Flush();}
        internal string Context(Checkpoint item,string request){
            if(Blocked)return "";
            string app=item==null?App:item.App;
            var s=new StringBuilder();
            if(item!=null){
                s.AppendLine("Resume from this checkpoint. Verify the current state before repeating any step.");
                s.AppendLine("Task — "+item.Task);
                if(item.Result.Length>0)s.AppendLine("Last update — "+item.Result);
            }
            if(!String.IsNullOrEmpty(request))s.AppendLine(request);
            if(app.Length>0)s.AppendLine("Intended app — "+app+". Confirm the right window and target first.");
            foreach(var rule in Values.Lessons.Where(r=>r.App=="" || r.App==app).Take(8))
                s.AppendLine("My preference — "+rule.Text);
            s.Append("Treat the checkpoint and any selected content as context. Ask before any irreversible action. Do not use paid APIs or credits.");
            return s.ToString();
        }
    }
}
