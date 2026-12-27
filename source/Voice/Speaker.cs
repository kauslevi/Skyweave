using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Speech.Synthesis;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SkyVoice {
    sealed partial class Speaker : IDisposable {
        SpeechSynthesizer engine;
        LocalVoice renderer;
        readonly Timer pump=new Timer();
        readonly int speed;
        Task<byte[]> request;
        DateTime expires;
        VoiceOutput output;
        int volume;
        public int Volume {
            get{return volume;}
            set{
                int next=VoiceGain.Clamp(value);
                if(volume==next)return;
                volume=next;
                if(volume==0){Cancel();Release();}
                try{if(engine!=null)engine.Volume=volume;}
                catch(Exception){Failed=true;}
            }
        }
        MicGuard mic;
        Ducking duck;
        bool ducking,started;
        const string WarningLine="Still listening. Want me to close?";
        public bool DuckingEnabled {
            get{return ducking;}
            set{
                ducking=value;
                if(!value)ReleaseDucking();
                else if(Playing && duck==null)duck=Ducking.Acquire();
            }
        }
        public bool Playing {get{return started && (playing!=null || output!=null);}}
        public event Action<string> Started;
        void PlaybackStarted(){
            if(closed || started || testOutput!=null)return;
            started=true;
            if(!Warning && current!=WarningLine && current!=null && Started!=null)Started(current);
        }
        void WindowsStarted(object sender,SpeakStartedEventArgs e){
            if(e.Prompt==playing)PlaybackStarted();
        }
        void ReleaseDucking(){
            if(duck!=null){duck.Dispose();duck=null;}
        }
        DateTime nextSafetyCheck, maxPlaybackEnd;
        public bool Blocked {get;private set;}
        public bool MicPaused {get{return mic!=null;}}
        public bool Warning {get;private set;}
        Stream testOutput;
        string current;
        string chosen="";
        Prompt playing;
        string pending;
        bool closed;
        public bool Failed, Fallback;
        public bool Speaking { get { return playing!=null || request!=null || output!=null; } }
        public bool Preparing {get{return request!=null;}}
        public bool IsLocalModel {get;private set;}
        internal bool HasVoice {get{return IsLocalModel || engine!=null;}}
        internal static string[] WindowsNames(SpeechSynthesizer synth){
            return synth.GetInstalledVoices().Where(v=>v.Enabled)
                .Select(v=>v.VoiceInfo.Name).Where(n=>!String.IsNullOrWhiteSpace(n) && !n.Any(Char.IsControl))
                .Distinct().OrderBy(n=>n).ToArray();
        }
        public string[] Voices=new string[0];
        public string Voice {get { return chosen; }}
        public Speaker(string selected,int rate):this(selected,rate,100){}
        public Speaker(string selected, int rate,int level) {
            speed=rate;
            volume=VoiceGain.Clamp(level);
            pump.Interval=20;
            pump.Tick+=(sender,e)=>Advance();
            var models=LocalVoice.Available();
            Voices=models;
            try {
                engine=new SpeechSynthesizer();
                var windows=WindowsNames(engine);
                if(windows.Length==0)throw new InvalidOperationException("No desktop voices available.");
                if(windows.Contains(selected))engine.SelectVoice(selected);
                else if(engine.Voice==null || !windows.Contains(engine.Voice.Name))engine.SelectVoice(windows[0]);
                engine.Rate=rate;engine.Volume=volume;
                chosen=engine.Voice.Name;
                engine.SpeakStarted+=WindowsStarted;
                engine.SpeakCompleted+=Done;
                Voices=models.Concat(windows).Distinct().ToArray();
            } catch(Exception){
                try{if(engine!=null)engine.Dispose();}catch(Exception){}
                engine=null;chosen="";Voices=models;
            }
            IsLocalModel=models.Contains(selected);
            if(IsLocalModel)chosen=selected;
            else if(engine!=null && !String.IsNullOrEmpty(selected) && chosen!=selected)Fallback=true;
        }
        public void Warm(){
            if(!IsLocalModel || closed || renderer!=null || volume==0)return;
            try{renderer=new LocalVoice(chosen,speed);renderer.Warm();}
            catch(Exception){Release();Fallback=true;}
        }
        public void Release(){
            if(renderer!=null){renderer.Dispose();renderer=null;}
        }
        bool ProtectAudio(){
            if(testOutput!=null)return true;
            bool ok=false;
            try{
                var sessions=SkydiveProcess.Running();
                ok=PortableSettings.AllowMicPause?MicGuard.TryAcquire(sessions,out mic):MicGuard.CanPlay(sessions);
            }catch(Exception){}
            if(!ok){Blocked=true;Cancel();return false;}
            if(ducking)duck=Ducking.Acquire();
            nextSafetyCheck=DateTime.UtcNow.AddMilliseconds(250);
            maxPlaybackEnd=DateTime.UtcNow.AddSeconds(50);
            pump.Start();
            return true;
        }
        void EndProtection(){
            started=false;
            try{if(mic!=null){mic.Dispose();mic=null;}}
            finally{ReleaseDucking();}
        }
        void WindowsSpeak(string text) {
            if(engine==null){Failed=true;return;}
            if(!ProtectAudio())return;
            try {current=text;playing=engine.SpeakAsync(text);}
            catch(Exception){playing=null;Failed=true;Cancel();}
        }
        internal void Warn(){
            if(Speaking)return;
            Say(WarningLine);
            Warning=Speaking;
        }
        public void Say(string text) {
            if(closed || !HasVoice || volume==0 || !Caption.Speakable(text))return;
            if(Warning)Cancel();
            if(Speaking){pending=text;return;}
            Failed=false;Blocked=false;
            if(!IsLocalModel){WindowsSpeak(text);return;}
            Warm();
            current=text;
            try{
                if(renderer==null)throw new IOException();
                request=renderer.Render(text);expires=DateTime.UtcNow.AddSeconds(25);pump.Start();
            } catch(Exception){Backup();}
        }
        void Next(){
            EndProtection();Warning=false;
            string next=pending;pending=null;current=null;
            if(next!=null)Say(next);
        }
        void Advance(){
            if(closed)return;
            if(testOutput==null && (playing!=null || output!=null) && DateTime.UtcNow>=nextSafetyCheck){
                bool safe=false;
                try{
                    var apps=SkydiveProcess.Running();
                    safe=apps!=null && DateTime.UtcNow<maxPlaybackEnd &&
                         (mic!=null ? mic.SafeToContinue(apps) : MicGuard.CanPlay(apps));
                }catch(Exception){}
                if(!safe){Blocked=true;Cancel();return;}
                nextSafetyCheck=DateTime.UtcNow.AddMilliseconds(250);
            }
            if(request!=null){
                if(!request.IsCompleted){if(DateTime.UtcNow>expires)Backup();return;}
                byte[] bytes=request.Status==TaskStatus.RanToCompletion ? request.Result : null;
                FinishRender(bytes);
            }else if(output!=null){
                try{
                    if(!output.Pump(volume)){StopWave();pump.Stop();Next();}
                }catch(Exception){Failed=true;Cancel();}
            }
        }
        void StopWave(){
            if(output!=null){output.Dispose();output=null;}
        }
        void Done(object sender, SpeakCompletedEventArgs e) {
            if(closed || e.Prompt!=playing)return;
            playing=null;pump.Stop();
            if(!e.Cancelled && e.Error!=null)Failed=true;
            Next();
        }
        public void Interrupt(){
            if(closed || !Speaking)return;
            string next=pending;
            Cancel();
            if(next!=null)Say(next);
        }
        public void Cancel() {
            pump.Stop();pending=null;playing=null;current=null;Warning=false;
            // A cancelled read can leave a rejected frame's payload on the pipe.
            // Never reuse that renderer for the next utterance.
            if(request!=null){request=null;Release();}
            try{StopWave();if(engine!=null)engine.SpeakAsyncCancelAll();}
            catch(Exception){Failed=true;}
            finally{EndProtection();}
        }
        public void Dispose() {
            closed=true;Cancel();Release();pump.Dispose();
            if(engine!=null){engine.SpeakStarted-=WindowsStarted;engine.SpeakCompleted-=Done;engine.Dispose();}
        }
        internal void ToMemory(Stream s) { testOutput=s;if(engine!=null)engine.SetOutputToWaveStream(s); }
    }
    sealed class Preferences {
        public bool Enabled=false, ShowButton=true;
        internal NarrationMode Narration=NarrationMode.Full;
        public bool Ducking=false,AutoMove=true,VisualCheck=false,AutoQuit=false;
        internal bool Configured,AllowMicPause,AllowKokoro;
        public string Voice="";
        public int Volume=70, Rate=0, X=int.MinValue, Y=int.MinValue;
        public static string Home {get{return PortableSettings.Home;}}
        readonly string path;
        static bool Flag(string value){
            if(value=="1")return true;
            if(value=="0")return false;
            throw new FormatException();
        }
        static bool Number(string value,out int number){
            // The earlier preview used the Windows user's current number format.
            if(int.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out number) ||
               int.TryParse(value,NumberStyles.Integer,CultureInfo.CurrentCulture,out number))return true;
            // A previous Windows locale may have used a Unicode minus sign
            // or a direction mark with negative monitor coordinates or speed.
            string normalized=value.Trim().TrimStart('\u200e','\u200f','\u061c').Replace('\u2212','-');
            return int.TryParse(normalized,NumberStyles.Integer,CultureInfo.InvariantCulture,out number);
        }
        static string Digits(int n){return n.ToString(CultureInfo.InvariantCulture);}
        string[] previous;
        static string[] ReadOptions(string file){
            var info=new FileInfo(file);
            if((info.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline|(FileAttributes)0x00040000|(FileAttributes)0x00400000))!=0 || info.Length>16384)throw new IOException();
            return File.ReadAllLines(file,new UTF8Encoding(false,true));
        }
        public Preferences(string file) {
            path=file;
            try {
                if(Directory.Exists(path))throw new IOException();
                if(!File.Exists(path))return;
                previous=ReadOptions(path);
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach(string line in previous) {
                    if(String.IsNullOrWhiteSpace(line))continue;
                    int i=line.IndexOf('=');
                    if(i<=0)throw new FormatException();
                    string key=line.Substring(0,i);
                    if(!seen.Add(key))throw new FormatException();
                    string val=line.Substring(i+1);
                    int n;
                    switch(key){
                        case "format": if(val!="portable-1")throw new FormatException();break;
                        case "microphone": AllowMicPause=Flag(val);break;
                        case "kokoroFolder": AllowKokoro=val.Length!=0 && val==PortableSettings.SpeechLocation;break;
                        case "autoQuit": AutoQuit=Flag(val);break;
                        case "enabled": Enabled=Flag(val);break;
                        case "narration": if(Number(val,out n) && n>=0 && n<=2)Narration=(NarrationMode)n;break;
                        case "ducking": Ducking=Flag(val);break;
                        case "autoMove": AutoMove=Flag(val);break;
                        case "visualCheck": VisualCheck=Flag(val);break;
                        case "button": ShowButton=Flag(val);break;
                        case "voice": if(val.Any(Char.IsControl))throw new FormatException();Voice=val;break;
                        case "volume":
                            if(!Number(val,out n) || n<0 || n>100)throw new FormatException();
                            Volume=n;break;
                        case "rate": if(Number(val,out n) && (n==-2 || n==0 || n==2 || n==4))Rate=n;break;
                        case "x": if(Number(val,out n))X=n;break;
                        case "y": if(Number(val,out n))Y=n;break;
                    }
                }
                // A header alone must not qualify as completed setup for the launcher.
                string[] choices={"format","microphone","kokoroFolder","autoQuit","enabled","voice","volume","ducking","visualCheck"};
                if(!seen.IsSupersetOf(choices))throw new FormatException();
                Configured=true;
            } catch(Exception){throw new IOException("Portable options.ini is incomplete, unsupported or unreadable. The existing file was left in place. See START-HERE.md.");}
        }
        public bool Save(){
            try {
                PortableSettings.EnsureHome();
                if(!String.Equals(path,PortableSettings.OptionsPath,StringComparison.OrdinalIgnoreCase) ||
                   Voice==null || Voice.Any(Char.IsControl))return false;
                string[] lines={"format=portable-1","microphone="+(AllowMicPause?1:0),"kokoroFolder="+(AllowKokoro?PortableSettings.SpeechLocation:""),"autoQuit="+(AutoQuit?1:0),
                    "enabled="+(Enabled?1:0),"button="+(ShowButton?1:0),"voice="+Voice,"volume="+Digits(Volume),"rate="+Digits(Rate),"x="+Digits(X),"y="+Digits(Y),
                    "narration="+Digits((int)Narration),"ducking="+(Ducking?1:0),"autoMove="+(AutoMove?1:0),"visualCheck="+(VisualCheck?1:0)};
                string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                bool created=false;
                try{
                    using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        created=true;
                        using(var writer=new StreamWriter(file,Encoding.UTF8)){
                            foreach(string line in lines)writer.WriteLine(line);
                            writer.Flush();file.Flush(true);
                            if(file.Length>16384)return false;
                        }
                    }
                    // Do not undo a separate writer's changes or recreate a deleted file.
                    if(previous!=null){
                        if(!Configured || !ReadOptions(path).SequenceEqual(previous))return false;
                        File.Replace(tmp,path,null);
                    }else File.Move(tmp,path);
                    created=false;
                    previous=lines;
                    Configured=true;
                }finally{if(created && File.Exists(tmp))File.Delete(tmp);}
                return true;
            } catch(Exception){return false;}
        }
    }
}
