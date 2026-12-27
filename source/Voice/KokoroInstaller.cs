using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SkyVoice {
    internal static class KokoroInstaller {
        const string Scripts=@"runtime\Scripts";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        const FileAttributes Bad=FileAttributes.Offline|FileAttributes.ReparsePoint|
            (FileAttributes)0x40000|(FileAttributes)0x400000;
        static bool Ordinary(string path,bool directory){
            var attr=File.GetAttributes(path);
            return (attr&Bad)==0 && ((attr&FileAttributes.Directory)!=0)==directory;
        }
        static void CheckPath(string path){
            string root=Path.GetPathRoot(path);
            if(String.IsNullOrEmpty(root) || root.Length!=3 || root[1]!=':' ||
               !String.Equals(Path.GetFullPath(path),path,StringComparison.OrdinalIgnoreCase))
                throw new IOException();
            DriveType kind=new DriveInfo(root).DriveType;
            if(kind!=DriveType.Fixed && kind!=DriveType.Removable)throw new IOException();
            string part=root;
            foreach(string leaf in path.Substring(root.Length).Split('\\')){
                if(leaf.Length==0)continue;
                part=Path.Combine(part,leaf);
                if(!Ordinary(part,true))throw new IOException();
            }
        }
        static void CreateFresh(string folder){
            CheckPath(Path.GetDirectoryName(folder));
            if(Directory.Exists(folder) || File.Exists(folder))throw new IOException();
            Directory.CreateDirectory(folder);
            CheckPath(folder);
        }
        // This is called only on our own randomly named staging directory.
        // Never traverse a link or remove a pre-existing voice directory.
        static void CleanStage(string path){
            try{
                CheckPath(path);
                foreach(string child in Directory.GetFileSystemEntries(path)){
                    if(Ordinary(child,true))CleanStage(child);
                    else if(Ordinary(child,false))File.Delete(child);
                }
                Directory.Delete(path,false);
            }catch(Exception){/* A locked or linked item is safer left for manual cleanup. */}
        }
        internal static string MemberPath(string folder,string name){
            if(String.IsNullOrEmpty(name) || name.StartsWith("/") || name.Contains("\\") ||
               name.Contains(":") || name.IndexOf('\0')>=0)throw new InvalidDataException();
            string path=folder;
            foreach(string segment in name.TrimEnd('/').Split('/')){
                if(segment=="" || segment=="." || segment==".." || segment.EndsWith(".") ||
                   segment.EndsWith(" ") || segment.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                    throw new InvalidDataException();
                string leaf=segment.Split('.')[0].ToUpperInvariant();
                if(leaf=="CON" || leaf=="PRN" || leaf=="AUX" || leaf=="NUL" ||
                   (leaf.Length==4 && (leaf.StartsWith("COM") || leaf.StartsWith("LPT")) && Char.IsDigit(leaf[3])))
                    throw new InvalidDataException();
                path=Path.Combine(path,segment);
            }
            if(!Path.GetFullPath(path).StartsWith(folder+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
            return path;
        }
        static void Pump(Stream input,Stream output,long bytes,CancellationToken token){
            var buffer=new byte[131072];
            int n;
            while((n=input.Read(buffer,0,buffer.Length))>0){
                token.ThrowIfCancellationRequested();
                if(n>bytes)throw new InvalidDataException();
                output.Write(buffer,0,n);
                bytes-=n;
            }
            if(bytes!=0)throw new InvalidDataException();
        }
        static void Unpack(Stream input,string folder,bool python,CancellationToken token){
            using(var zip=new ZipArchive(input,ZipArchiveMode.Read,true)){
                long remaining=350000000;
                if(zip.Entries.Count==0 || zip.Entries.Count>10000)throw new InvalidDataException();
                foreach(var entry in zip.Entries){
                    token.ThrowIfCancellationRequested();
                    string rel=entry.FullName;
                    if(((entry.ExternalAttributes>>16)&0xf000)==0xa000 ||
                       (entry.ExternalAttributes&(int)FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
                    var path=MemberPath(folder,rel);
                    if(rel.EndsWith("/"))continue;
                    if(python && rel=="python313._pth")continue; // write a closed import path below
                    if(rel.EndsWith(".pth",StringComparison.OrdinalIgnoreCase) ||
                       rel.EndsWith("._pth",StringComparison.OrdinalIgnoreCase) ||
                       rel.Contains(".data/") || entry.Length<0 || entry.Length>remaining)throw new InvalidDataException();
                    remaining-=entry.Length;
                    string parent=Path.GetDirectoryName(path);
                    Directory.CreateDirectory(parent);
                    CheckPath(parent);
                    using(var source=entry.Open())
                    using(var dest=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        Pump(source,dest,entry.Length,token);
                }
            }
        }
        static void TextFile(string file,string contents){
            using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(stream,Utf8))writer.Write(contents);
        }

        // Consume only the pinned files. Recheck on the same read handle used to extract them.
        internal static void Prepare(string cache,string payload,CancellationToken token,IProgress<Tuple<int,string>> progress){
            CheckPath(cache);
            CreateFresh(payload);
            var runtime=Path.Combine(payload,Scripts);
            var lib=Path.Combine(runtime,"Lib");
            Directory.CreateDirectory(lib);
            CheckPath(lib);
            int count=0;
            foreach(var asset in KokoroFiles.All){
                token.ThrowIfCancellationRequested();
                progress.Report(Tuple.Create(76+14*count++/KokoroFiles.All.Length,"Verifying and unpacking voice files"));
                string path=Path.Combine(cache,asset.Name);
                if(!Ordinary(path,false))throw new IOException();
                using(var bytes=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    KokoroFiles.Verify(asset,bytes);
                    if(asset.Name.EndsWith(".zip"))Unpack(bytes,runtime,true,token);
                    else if(asset.Name.EndsWith(".whl"))Unpack(bytes,lib,false,token);
                    else using(var dest=new FileStream(Path.Combine(payload,asset.Name),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        Pump(bytes,dest,asset.Size,token);
                }
            }
            TextFile(Path.Combine(runtime,"python313._pth"),"python313.zip\r\n.\r\nLib\r\n");
            TextFile(Path.Combine(payload,"render.py"),KokoroAdapter.Source);
        }

        internal static void Probe(string payload,CancellationToken token){
            token.ThrowIfCancellationRequested();
            var python=Path.Combine(payload,Scripts,"python.exe");
            CheckPath(Path.GetDirectoryName(python));
            if(!Ordinary(python,false))throw new IOException();
            var info=new ProcessStartInfo{
                FileName=python,Arguments="-I -B -u render.py",WorkingDirectory=payload,
                UseShellExecute=false, CreateNoWindow=true,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true
            };
            info.EnvironmentVariables.Clear();
            string windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            info.EnvironmentVariables["SystemRoot"]=windows;
            info.EnvironmentVariables["WINDIR"]=windows;
            info.EnvironmentVariables["PATH"]=Path.Combine(windows,"System32")+";"+windows;
            foreach(var variable in new[]{"TEMP","TMP","USERPROFILE","HOME","APPDATA","LOCALAPPDATA"})
                info.EnvironmentVariables[variable]=payload;
            info.EnvironmentVariables["PYTHONNOUSERSITE"]="1";
            using(var process=Process.Start(info)){
                try{
                    process.ErrorDataReceived+=(sender,args)=>{};
                    process.BeginErrorReadLine();
                    var output=Task.Run(()=>RendererWave.ReadFrame(new BinaryReader(process.StandardOutput.BaseStream)));
                    process.StandardInput.WriteLine("af_heart 0 U2t5d2VhdmUgaXMgcmVhZHku");
                    process.StandardInput.Close();
                    var time=Stopwatch.StartNew();
                    while(!process.WaitForExit(150)){
                        token.ThrowIfCancellationRequested();
                        if(time.Elapsed.TotalSeconds>120)throw new IOException();
                    }
                    token.ThrowIfCancellationRequested();
                    if(process.ExitCode!=0 || !output.Wait(2000) || output.Result==null)throw new IOException();
                }finally{
                    if(!process.HasExited){process.Kill();process.WaitForExit(3000);}
                }
            }
        }
        internal static void Install(string target,CancellationToken token,IProgress<Tuple<int,string>> progress){
            string owned=null;
            string error="Choose a short, writable local folder without links or cloud files for Skyweave.";
            try{
                token.ThrowIfCancellationRequested();
                string parent=Path.GetDirectoryName(target);
                if(Path.GetFileName(target)!="LocalSpeech")throw new IOException();
                CheckPath(parent);
                if(Directory.Exists(target) || File.Exists(target))
                    throw new InvalidOperationException("LocalSpeech already exists. Nothing was replaced. Keep your current files or install in a clean app folder.");
                if(parent.Length>114)throw new IOException();
                if(new DriveInfo(Path.GetPathRoot(parent)).AvailableFreeSpace<1300000000)
                    throw new InvalidOperationException("Free at least 1.3 GB on this drive, then try again.");
                var staging=Path.Combine(parent,".sw-"+Guid.NewGuid().ToString("N").Substring(0,12));
                CreateFresh(staging);
                owned=staging;
                var cache=Path.Combine(staging,"input");
                var payload=Path.Combine(staging,"data");
                CreateFresh(cache);
                error="Download failed. Check your internet connection and access to Python.org, PyPI and GitHub, then try again.";
                KokoroFiles.Download(cache,token,progress);
                error="Could not prepare the runtime. Check disk space and use a shorter local folder.";
                Prepare(cache,payload,token,progress);
                progress.Report(Tuple.Create(92,"Checking offline speech without playing audio"));
                error="Kokoro could not create a test reply. Check your x64 Visual C++ runtime. Windows speech is still available.";
                Probe(payload,token);
                token.ThrowIfCancellationRequested();
                error="Could not finalize the voice folder. Check for an existing LocalSpeech folder or a folder permission problem.";
                CheckPath(payload);
                Directory.Move(payload,target);
                progress.Report(Tuple.Create(100,"Kokoro is ready"));
            }catch(Exception ex){
                token.ThrowIfCancellationRequested();
                if(ex is InvalidDataException)error="Voice files failed verification. Installation stopped without using the unverified files.";
                if(ex is InvalidOperationException && (ex.Message.StartsWith("LocalSpeech already") || ex.Message.StartsWith("Free at least")))throw;
                throw new InvalidOperationException(error);
            }finally{if(owned!=null)CleanStage(owned);}
        }
    }
}
