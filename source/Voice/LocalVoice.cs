using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace SkyVoice {
    // One private, offline process per active speaker. Never pass captions on the command line.
    sealed class LocalVoice : IDisposable {
        public static readonly string Dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"LocalSpeech");
        static readonly string Python=Path.Combine(Dir,@"runtime\Scripts\python.exe");
        static readonly string Script=Path.Combine(Dir,"render.py");
        static readonly string[] Labels={"Heart (US)","Bella (US)","Michael (US)","Fenrir (US)","Emma (UK)","George (UK)"};
        static readonly string[] Keys={"af_heart","af_bella","am_michael","am_fenrir","bf_emma","bm_george"};
        // A presence check only. Do not load a model or start Python during first run.
        // Reject network roots, redirected paths and files requiring cloud hydration.
        public static bool OfflineFilesPresent {
            get {
                try {
                    string root=Path.GetPathRoot(Dir);
                    if(String.IsNullOrEmpty(root) || root.Length!=3 || root[1]!=':')return false;
                    var drive=new DriveInfo(root);
                    if(drive.DriveType!=DriveType.Fixed && drive.DriveType!=DriveType.Removable)return false;
                    string folder=root;
                    foreach(string part in Path.GetDirectoryName(Python).Substring(root.Length).Split('\\')){
                        if(part.Length==0)continue;
                        folder=Path.Combine(folder,part);
                        if(!LocalEntry(folder,true))return false;
                    }
                    foreach(string path in new[]{Python,Script,Path.Combine(Dir,"kokoro-v1.0.onnx"),Path.Combine(Dir,"voices-v1.0.bin")})
                        if(!LocalEntry(path,false) || new FileInfo(path).Length==0)return false;
                    return true;
                }catch(Exception){return false;}
            }
        }
        static bool LocalEntry(string path,bool directory){
            var flags=File.GetAttributes(path);
            const FileAttributes excluded=FileAttributes.ReparsePoint|FileAttributes.Offline|
                (FileAttributes)0x00040000|(FileAttributes)0x00400000; // RECALL_ON_OPEN, RECALL_ON_DATA_ACCESS
            return (flags&excluded)==0 && ((flags&FileAttributes.Directory)!=0)==directory;
        }
        public static string[] Available(){
            return PortableSettings.AllowKokoro && OfflineFilesPresent ? (string[])Labels.Clone() : new string[0];
        }
        internal static string[] SetupChoices(){
            return OfflineFilesPresent ? (string[])Labels.Clone() : new string[0];
        }
        public static bool Knows(string name){return Array.IndexOf(Labels,name)>=0;}
        readonly string prefix;
        Process proc;
        StreamWriter input;
        BinaryReader output;
        bool disposed;
        readonly object serial=new object();
        public LocalVoice(string name,int rate){
            prefix=Keys[Array.IndexOf(Labels,name)]+" "+rate.ToString(System.Globalization.CultureInfo.InvariantCulture)+" ";
        }
        public void Warm(){
            if(disposed || proc!=null)return;
            if(!PortableSettings.AllowKokoro || !OfflineFilesPresent)
                throw new InvalidOperationException("Offline speech is disabled or its local files are missing.");
            var start=new ProcessStartInfo {
                FileName=Python, Arguments="-I -B -u \""+Script+"\"", WorkingDirectory=Dir, CreateNoWindow=true,
                UseShellExecute=false, RedirectStandardInput=true, RedirectStandardOutput=true, RedirectStandardError=true
            };
            var child=Process.Start(start);
            proc=child;
            child.ErrorDataReceived+=(sender,e)=>{};
            child.BeginErrorReadLine();
            input=child.StandardInput;
            output=new BinaryReader(child.StandardOutput.BaseStream);
        }
        public Task<byte[]> Render(string text){
            if(disposed)throw new ObjectDisposedException("Speech worker");
            Warm();
            var request=prefix+Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
            return Task.Run<byte[]>(()=>{
                lock(serial) {
                    try {
                        if(disposed)return null;
                        input.WriteLine(request);input.Flush();
                        return RendererWave.ReadFrame(output);
                    }catch(Exception){return null;}
                }
            });
        }
        public void Dispose(){
            if(disposed)return;
            disposed=true;
            var active=proc;
            if(active==null)return;
            // Closing the parent ends the pipe as well, so an abandoned worker exits on EOF.
            try{active.StandardInput.Close();}catch(Exception){}
            Task.Run(()=>{
                try { if(!active.WaitForExit(3000))active.Kill(); }catch(Exception){}
                try { if(output!=null)output.Dispose();active.Dispose(); }catch(Exception){}
            });
        }
    }
}
