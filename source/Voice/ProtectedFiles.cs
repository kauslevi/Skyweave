using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace SkyVoice {
    // Only exact file selections are tracked. All disk access runs on a worker.
    internal sealed class FileProtectionStore {
        internal const int MaxFiles=6, MaxVersions=5, MaxBytes=16*1024*1024;
        const string Key="protected-files";
        const long Capacity=512L*1024*1024;
        readonly Func<bool> blocked;
        readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=200000,RecursionLimit=8};
        readonly Dictionary<string,Change> changes=new Dictionary<string,Change>(StringComparer.OrdinalIgnoreCase);
        static readonly StringComparer Same=StringComparer.OrdinalIgnoreCase;
        sealed class Change {
            internal long size,write,since,retry;
            internal bool saved;
        }
        internal sealed class Version {
            public string Id,Hash;
            public long Time;
            public int Length;
            public override string ToString(){
                return new DateTime(Time,DateTimeKind.Utc).ToLocalTime().ToString("MMM d, yyyy   HH:mm:ss")+
                    "       "+(Length>=1024*1024?(Length/1048576.0).ToString("0.00")+" MiB":Length.ToString("N0")+" bytes")+
                    "       "+Hash.Substring(0,10);
            }
        }
        internal sealed class Track {
            public string Path;
            public List<Version> Versions=new List<Version>();
            public override string ToString(){return System.IO.Path.GetFileName(Path)+"     ·     "+Path;}
        }
        internal List<Track> Files {get;private set;}
        internal FileProtectionStore(Func<bool> privacy){blocked=privacy;}
        internal void Load(){
            Check(null);
            if(Files!=null)return;
            string value=Vault.Read(Key);
            var saved=value.Length==0?new List<Track>():json.Deserialize<List<Track>>(value);
            var names=new HashSet<string>(Same);var ids=new HashSet<string>(Same);
            if(saved==null || saved.Count>MaxFiles)throw new InvalidDataException();
            foreach(var row in saved){
                if(row==null || !Local(row.Path) || !names.Add(row.Path) || row.Versions==null ||
                    row.Versions.Count<1 || row.Versions.Count>MaxVersions)throw new InvalidDataException();
                foreach(var v in row.Versions){
                    Guid id;
                    if(v==null || !Guid.TryParseExact(v.Id,"N",out id) || !ids.Add(v.Id) ||
                        v.Hash==null || v.Hash.Length!=64 || v.Length<0 || v.Length>MaxBytes ||
                        v.Time<=0 || v.Time>DateTime.MaxValue.Ticks)throw new InvalidDataException();
                }
            }
            Files=saved;
        }
        static bool Local(string path){
            return !String.IsNullOrWhiteSpace(path) && path.Length>3 && path.Length<249 &&
                path[1]==':' && path[2]=='\\' && path.IndexOf(':',2)<0 && Same.Equals(Path.GetFullPath(path),path);
        }
        void Check(string path){
            if(blocked!=null && blocked())throw new OperationCanceledException();
            if(path!=null && (!Local(path) || DesktopData.Denied(path)))
                throw new InvalidOperationException("This location is private or unavailable.");
        }
        static bool Below(string path,string folder){
            return !String.IsNullOrWhiteSpace(folder) && path.StartsWith(folder.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
        }
        static void CheckFolders(string folder){
            for(var dir=new DirectoryInfo(folder);dir!=null;dir=dir.Parent)
                if(!dir.Exists || (dir.Attributes&FileAttributes.ReparsePoint)!=0)
                    throw new InvalidOperationException("Choose a local folder without links.");
        }
        FileInfo Validate(string path){
            Check(path);
            if(new DriveInfo(path.Substring(0,3)).DriveType!=DriveType.Fixed ||
                Below(path,Vault.Root) || Below(path,Preferences.Home) ||
                Below(path,Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ||
                Below(path,Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)) ||
                Below(path,Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)) ||
                Below(path,Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)))
                throw new InvalidOperationException("Choose a local document outside system and companion folders.");
            CheckFolders(Path.GetDirectoryName(path));
            var file=new FileInfo(path);
            if(!file.Exists)throw new FileNotFoundException();
            if((file.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.System|FileAttributes.Directory))!=0)
                throw new InvalidOperationException("Links, cloud placeholders and system files are excluded.");
            if(file.Length>MaxBytes)throw new InvalidOperationException("This file exceeds the 16 MiB limit.");
            return file;
        }
        [StructLayout(LayoutKind.Sequential)]struct Info{
            internal uint attributes,c1,c2,a1,a2,w1,w2,serial,size1,size2,links,index1,index2;
        }
        [DllImport("kernel32.dll")]static extern bool GetFileInformationByHandle(SafeFileHandle file,out Info info);
        static void SingleFile(FileStream stream){
            Info info;
            if(!GetFileInformationByHandle(stream.SafeFileHandle,out info) || info.links!=1 ||
                (info.attributes&(uint)FileAttributes.ReparsePoint)!=0)
                throw new InvalidOperationException("Only regular, unlinked files can be protected.");
        }
        static byte[] Read(FileStream stream,int limit){
            SingleFile(stream);
            long length=stream.Length;
            if(length>limit)throw new InvalidDataException();
            var bytes=new byte[(int)length];int offset=0;
            while(offset<bytes.Length){
                int n=stream.Read(bytes,offset,bytes.Length-offset);
                if(n==0)throw new EndOfStreamException();offset+=n;
            }
            if(stream.Length!=length)throw new IOException();
            return bytes;
        }
        byte[] Current(string path){
            Validate(path);
            using(var f=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))return Read(f,MaxBytes);
        }
        static string Digest(byte[] bytes){
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
        }
        static string Folder(){
            string dir=Path.Combine(Vault.Root,"Revisions");
            Directory.CreateDirectory(dir);CheckFolders(dir);return dir;
        }
        static string FileFor(Version version){return Path.Combine(Folder(),version.Id+".dat");}
        static byte[] Entropy(Version version){return Encoding.UTF8.GetBytes("Skydive Voice revision "+version.Id);}
        static byte[] Verified(Version v){
            string file=FileFor(v);
            if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
            byte[] encrypted;
            using(var f=File.OpenRead(file))encrypted=Read(f,MaxBytes+65536);
            byte[] bytes=ProtectedData.Unprotect(encrypted,Entropy(v),DataProtectionScope.CurrentUser);
            if(bytes.Length!=v.Length || Digest(bytes)!=v.Hash)throw new InvalidDataException();
            return bytes;
        }
        static void WriteNew(string path,byte[] data){
            bool own=false;
            try{
                using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    own=true;f.Write(data,0,data.Length);f.Flush(true);
                }
            }catch{
                if(own)try{File.Delete(path);}catch(Exception){}
                throw;
            }
        }
        static void RemoveRevision(Version v){
            string path=FileFor(v);
            if(File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)File.Delete(path);
        }
        Track Find(string path){return Files.FirstOrDefault(t=>Same.Equals(path,t.Path));}
        Version Selected(string path,string id){
            Check(path);
            var track=Find(path);
            var v=track==null?null:track.Versions.FirstOrDefault(x=>x.Id==id);
            if(v==null)throw new InvalidOperationException("Select a saved version again.");
            return v;
        }
        // Commit the protected bytes first, reopen and verify them, then publish
        // the encrypted index. Expire an old copy only after the commit.
        bool Commit(string path,byte[] data,string retain){
            Check(path);
            var row=Find(path);string hash=Digest(data);
            if(row==null && Files.Count>=MaxFiles)throw new InvalidOperationException("Already protecting six files.");
            if(row!=null && row.Versions[0].Hash==hash){
                var checkedBytes=Verified(row.Versions[0]);
                Array.Clear(checkedBytes,0,checkedBytes.Length);return false;
            }
            var version=new Version{Id=Guid.NewGuid().ToString("N"),Hash=hash,Time=DateTime.UtcNow.Ticks,Length=data.Length};
            byte[] encrypted=ProtectedData.Protect(data,Entropy(version),DataProtectionScope.CurrentUser);
            long total=encrypted.Length;
            foreach(var f in new DirectoryInfo(Folder()).EnumerateFiles("*.dat")){
                total+=f.Length;
                if(total>Capacity)throw new InvalidOperationException("The encrypted revision store is full.");
            }
            var updated=new Track{Path=path};
            updated.Versions.Add(version);
            if(row!=null)updated.Versions.AddRange(row.Versions);
            Version expired=null;
            if(updated.Versions.Count>MaxVersions){
                expired=updated.Versions.Last(x=>x.Id!=retain);updated.Versions.Remove(expired);
            }
            var next=new List<Track>(Files);
            if(row==null)next.Add(updated);else next[next.IndexOf(row)]=updated;
            bool created=false;
            try{
                Check(path);
                WriteNew(FileFor(version),encrypted);created=true;
                var checkedBytes=Verified(version);Array.Clear(checkedBytes,0,checkedBytes.Length);
                Check(path);
                Vault.Write(Key,json.Serialize(next));Files=next;
            }catch{
                if(created)try{RemoveRevision(version);}catch(Exception){}
                throw;
            }
            if(expired!=null)RemoveRevision(expired);
            return true;
        }
        internal bool Save(string path){
            Load();var file=Validate(path);long stamp=file.LastWriteTimeUtc.Ticks;
            byte[] data=Current(path);
            try{
                var saved=Commit(path,data,null);
                changes[path]=new Change{size=data.Length,write=stamp,saved=true};return saved;
            }finally{Array.Clear(data,0,data.Length);}
        }
        internal void Forget(string path){
            Load();Check(path);
            var track=Find(path);
            if(track==null)return;
            var next=new List<Track>(Files);next.Remove(track);
            Vault.Write(Key,json.Serialize(next));Files=next;changes.Remove(path);
            bool failed=false;
            foreach(var revision in track.Versions)try{RemoveRevision(revision);}catch(Exception){failed=true;}
            if(failed)throw new InvalidOperationException("Monitoring stopped. Some encrypted copies could not be removed.");
        }
        internal string Preview(string path,string id){
            Load();var version=Selected(path,id);
            byte[] restored=Verified(version);Array.Clear(restored,0,restored.Length);
            byte[] data=Current(path);
            try{
                var digest=Digest(data);
                if(digest==version.Hash)throw new InvalidOperationException("This version already matches the current file.");
                return digest;
            }finally{Array.Clear(data,0,data.Length);}
        }
        internal void Restore(string path,string id,string expectedHash){
            Load();var version=Selected(path,id);
            if(expectedHash==version.Hash)throw new InvalidOperationException("File already matches that version.");
            var current=Current(path);byte[] target=null;
            string nonce=Guid.NewGuid().ToString("N");
            string sibling=Path.Combine(Path.GetDirectoryName(path),".voice-"+nonce);
            string staged=sibling+".tmp",rescue=sibling+".recovery";
            bool written=false,replaced=false,confirmed=false;
            try{
                if(Digest(current)!=expectedHash)throw new InvalidOperationException("The file changed. Review it before restoring.");
                target=Verified(version);
                Commit(path,current,id);
                Validate(path);WriteNew(staged,target);written=true;
                using(var verify=File.OpenRead(staged))using(var sha=SHA256.Create()){
                    if(!sha.ComputeHash(verify).SequenceEqual(sha.ComputeHash(target)))throw new InvalidDataException();
                }
                Validate(path);
                using(var guard=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
                using(var sha=SHA256.Create()){
                    SingleFile(guard);
                    if(guard.Length!=current.Length || !sha.ComputeHash(guard).SequenceEqual(sha.ComputeHash(current)))
                        throw new InvalidOperationException("Another save was detected. Restore canceled.");
                    Check(path);
                    File.Replace(staged,path,rescue);replaced=true;
                }
                // Keep the displaced file as a local recovery copy if unexpected
                // changes race the swap or verification cannot be completed.
                using(var old=File.OpenRead(rescue))using(var fresh=File.OpenRead(path))using(var sha=SHA256.Create()){
                    SingleFile(old);SingleFile(fresh);
                    if(old.Length!=current.Length || fresh.Length!=target.Length ||
                       !sha.ComputeHash(old).SequenceEqual(sha.ComputeHash(current)) ||
                       !sha.ComputeHash(fresh).SequenceEqual(sha.ComputeHash(target)))throw new InvalidDataException();
                }
                File.Delete(rescue);confirmed=true;
                Check(path);Commit(path,target,null);changes.Remove(path);
            }catch{
                if(confirmed)throw new InvalidOperationException("Restored and verified. Refresh the checkpoint before undoing.");
                if(replaced || File.Exists(rescue))throw new InvalidOperationException("Check the restored file and its .voice-*.recovery copy beside it.");
                throw;
            }finally{
                Array.Clear(current,0,current.Length);
                if(target!=null)Array.Clear(target,0,target.Length);
                if(written && !replaced && File.Exists(staged))File.Delete(staged);
            }
        }
        internal string Poll(long now){
            Load();string message=null;
            foreach(var row in Files.ToArray()){
                Check(null);var path=row.Path;
                if(DesktopData.Denied(path)){changes.Remove(path);continue;}
                Change state;
                if(!changes.TryGetValue(path,out state))changes[path]=state=new Change{size=-1};
                if(now<state.retry)continue;
                try{
                    var file=Validate(path);
                    if(state.size!=file.Length || state.write!=file.LastWriteTimeUtc.Ticks || now<state.since){
                        state.size=file.Length;state.write=file.LastWriteTimeUtc.Ticks;state.since=now;state.saved=false;continue;
                    }
                    if(state.saved || now-state.since<3000)continue;
                    if(Save(path))return "Saved and verified a changed file.";
                }catch(OperationCanceledException){throw;}
                catch(Exception){state.retry=now+15000;state.saved=false;message="One protected file is unavailable. Voice will retry.";}
            }
            return message;
        }
    }

    internal sealed class ProtectedFiles:UserControl {
        internal Func<bool> Blocked {get;set;}
        internal Action<string> Report {get;set;}
        internal bool Busy{get;private set;}
        readonly FileProtectionStore store;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly ComboBox files=new ChatCombo();
        readonly ListBox revisions=new ListBox();
        readonly Label title=new Label(),hint=new Label(),versions=new Label(),path=new Label(),status=new Label(),empty=new Label();
        readonly Button choose,save,forget,restore,undo;
        readonly ToolTip tip=new ToolTip();
        readonly Font regular,small,strong,large;
        readonly float zoom;
        readonly Color ink=Color.FromArgb(24,24,26),surface=Color.FromArgb(37,37,39),buttonFill=Color.FromArgb(48,48,50),
            danger=Color.FromArgb(255,152,152),snow=Color.FromArgb(245,245,245),soft=Color.FromArgb(180,180,185);
        volatile bool closed;
        bool refreshing,privacy,dialogOpen;
        long next;
        FileProtectionStore.Track[] allowed=new FileProtectionStore.Track[0];
        int S(int n){return (int)Math.Round(n*zoom);}
        bool Private{get{return closed || Blocked==null || Blocked();}}
        FileProtectionStore.Track Current{get{return files.SelectedItem as FileProtectionStore.Track;}}
        internal ProtectedFiles(){
            store=new FileProtectionStore(()=>Private);
            AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
            using(var g=CreateGraphics())zoom=Math.Max(1f,g.DpiX/96f);
            regular=new Font("Segoe UI",13.5f*zoom,FontStyle.Regular,GraphicsUnit.Pixel);
            small=new Font("Segoe UI",12.5f*zoom,FontStyle.Regular,GraphicsUnit.Pixel);
            strong=new Font("Segoe UI Semibold",12.5f*zoom,FontStyle.Regular,GraphicsUnit.Pixel);
            large=new Font("Segoe UI Semibold",18*zoom,FontStyle.Regular,GraphicsUnit.Pixel);
            BackColor=ink;ForeColor=snow;Font=regular;Dock=DockStyle.Fill;
            title.Text="Automatic backups";title.Font=large;
            hint.Text="Choose up to 6 local files of 16 MiB each. Voice keeps the 5 most recent versions of each file on this PC.";
            versions.Text="Verified versions   ·   Newest first";versions.Font=strong;versions.ForeColor=snow;
            foreach(var l in new[]{title,hint,versions,path,status}){
                l.AutoSize=false;l.TextAlign=ContentAlignment.MiddleLeft;l.UseMnemonic=false;l.AutoEllipsis=true;
                if(l==hint || l==path || l==status){l.Font=small;l.ForeColor=soft;}
                Controls.Add(l);
            }
            files.Name="ProtectedFiles";files.AccessibleName="Protected files";files.DropDownStyle=ComboBoxStyle.DropDownList;
            files.BackColor=surface;files.ForeColor=snow;files.Font=regular;files.TabIndex=1;
            files.SelectedIndexChanged+=(s,e)=>{if(!refreshing)ShowVersions(null);};
            revisions.Name="ProtectedVersions";revisions.AccessibleName="Saved versions, newest first";
            revisions.BackColor=surface;revisions.ForeColor=snow;revisions.IntegralHeight=false;
            revisions.BorderStyle=BorderStyle.None;revisions.DrawMode=DrawMode.OwnerDrawFixed;
            revisions.ItemHeight=S(28);revisions.TabIndex=4;
            revisions.SelectedIndexChanged+=(s,e)=>{if(!refreshing)EnableActions();};
            revisions.DrawItem+=(s,e)=>{
                if(e.Index<0 || e.Index>=revisions.Items.Count)return;
                bool selected=(e.State&DrawItemState.Selected)!=0;
                using(var b=new SolidBrush(selected?Color.FromArgb(58,58,61):surface))e.Graphics.FillRectangle(b,e.Bounds);
                var box=Rectangle.Inflate(e.Bounds,-S(10),0);
                TextRenderer.DrawText(e.Graphics,revisions.Items[e.Index].ToString(),regular,box,selected?snow:soft,
                    TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|
                    TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
                if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
            };
            Controls.Add(files);Controls.Add(revisions);
            ChatStyle.Field(revisions);
            empty.Font=regular;empty.Text="No saved versions yet";empty.ForeColor=soft;empty.BackColor=surface;
            empty.TextAlign=ContentAlignment.MiddleCenter;empty.AutoEllipsis=true;Controls.Add(empty);empty.BringToFront();
            choose=Make("Protect file…",0,Pick,true);
            save=Make("Save checkpoint",2,Checkpoint,false);
            forget=Make("Remove…",3,Forget,false);forget.ForeColor=danger;
            restore=Make("Restore selected…",5,()=>Restore(false),true);
            undo=Make("Undo latest…",6,()=>Restore(true),false);
            tip.SetToolTip(undo,"Restore the previous saved version. Unsaved edits inside other apps are unaffected.");
            tip.SetToolTip(save,"Save changed bytes and check the encrypted copy using SHA-256.");
            tip.SetToolTip(restore,"Check the selected version and save the current file before replacing it.");
            tip.SetToolTip(versions,"Date, file size and first ten digits of the SHA-256 checksum.");
            status.Text="Choose a document to save its first encrypted checkpoint.";
            Resize+=(s,e)=>Arrange();
            VisibleChanged+=(s,e)=>{if(Visible && !closed)Poll();};
            Arrange();EnableActions();
        }
        Button Make(string caption,int index,Action callback,bool primary){
            var button=new ChatButton{Text=caption,AccessibleName=caption,UseMnemonic=false,TabIndex=index,Font=strong,
                BackColor=primary?snow:buttonFill,ForeColor=primary?ink:snow,FlatStyle=FlatStyle.Flat,
                Cursor=Cursors.Hand,UseVisualStyleBackColor=false};
            button.FlatAppearance.BorderSize=0;
            button.Click+=(s,e)=>{if(Busy || Private)return;try{callback();}catch(Exception ex){Notice(Error(ex),true);}};
            Controls.Add(button);return button;
        }
        void Arrange(){
            int p=S(1),w=Math.Max(S(350),ClientSize.Width-S(8)),bottom=Math.Max(S(265),ClientSize.Height-S(85));
            title.SetBounds(p,0,w,S(29));hint.SetBounds(p,S(30),w,S(40));
            choose.SetBounds(p,S(78),S(122),S(33));files.SetBounds(p+S(132),S(78),w-S(132),S(32));
            path.SetBounds(p,S(113),w,S(23));
            save.SetBounds(p,S(140),S(140),S(31));forget.SetBounds(p+S(148),S(140),S(102),S(31));
            versions.SetBounds(p,S(179),w,S(24));
            revisions.SetBounds(p,S(207),w,bottom-S(218));
            empty.Bounds=Rectangle.Inflate(revisions.Bounds,-S(12),-S(10));
            restore.SetBounds(p,bottom,S(156),S(33));undo.SetBounds(p+S(164),bottom,S(125),S(33));
            status.SetBounds(p,bottom+S(36),w,S(46));
        }
        void EnableActions(){
            bool ready=!Private && !Busy && store.Files!=null;
            empty.Visible=revisions.Items.Count==0;
            choose.Enabled=ready && store.Files.Count<FileProtectionStore.MaxFiles;
            files.Enabled=ready && files.Items.Count>0;
            revisions.Enabled=save.Enabled=forget.Enabled=ready && Current!=null;
            restore.Enabled=ready && Current!=null && revisions.SelectedIndex>=0;
            undo.Enabled=ready && Current!=null && revisions.Items.Count>1;
        }
        void Notice(string text,bool error=false,bool report=false){
            if(closed)return;
            if(Private){text="Protection paused for privacy.";report=false;}
            status.Text=text;status.ForeColor=error?danger:soft;tip.SetToolTip(status,text);
            if(report && Report!=null)Report(text);
        }
        static string Error(Exception error){
            if(error is OperationCanceledException)return "Protection paused for privacy.";
            if(error is InvalidOperationException)return error.Message;
            if(error is InvalidDataException || error is CryptographicException)return "Verification failed. Check the original file before continuing.";
            if(error is FileNotFoundException || error is DirectoryNotFoundException)return "File unavailable. Check that it still exists.";
            if(error is UnauthorizedAccessException)return "Access denied. Check that the document is writable.";
            return "Cannot finish this action. Close the document in other apps and check available disk space.";
        }
        void RefreshRows(string select){
            var list=Private || store.Files==null?new FileProtectionStore.Track[0]:
                store.Files.Where(v=>!DesktopData.Denied(v.Path)).ToArray();
            if(allowed.SequenceEqual(list) && select==null)return;
            string previous=Current==null?null:Current.Path;
            string target=select??previous;
            refreshing=true;
            try{
                files.Items.Clear();allowed=list;files.Items.AddRange(list);
                int index=Array.FindIndex(list,v=>String.Equals(v.Path,target,StringComparison.OrdinalIgnoreCase));
                if(list.Length>0)files.SelectedIndex=index<0?0:index;
            }finally{refreshing=false;}
            ShowVersions(null);
        }
        void ShowVersions(string id){
            var row=Current;
            refreshing=true;
            try{
                revisions.Items.Clear();
                path.Text=row==null?"":row.Path;tip.SetToolTip(path,path.Text);
                if(row!=null){
                    revisions.Items.AddRange(row.Versions.ToArray());
                    int index=row.Versions.FindIndex(x=>x.Id==id);
                    revisions.SelectedIndex=index<0?Math.Min(1,row.Versions.Count-1):index;
                }
            }finally{refreshing=false;}
            EnableActions();
        }
        internal void Poll(){
            if(closed)return;
            if(Private){
                if(!privacy){privacy=true;RefreshRows(null);Notice("Protection paused for privacy.");EnableActions();}
                return;
            }
            if(privacy){
                privacy=false;next=0;
                if(!Busy){RefreshRows(null);EnableActions();Notice("Protection resumed.");}
            }
            if(Busy || dialogOpen || clock.ElapsedMilliseconds<next)return;
            if(store.Files!=null && store.Files.Count==0)return;
            next=clock.ElapsedMilliseconds+850;
            Perform(null,null);
        }
        // One in-flight operation at a time. The UI continues to pump while
        // checksums and DPAPI operations run, including during automatic saves.
        async void Perform(Func<string> operation,string select){
            if(closed || Busy || Private)return;
            bool automatic=operation==null;
            Busy=true;
            if(!automatic){EnableActions();Notice("Checking the file and its saved versions…");}
            try{
                bool first=store.Files==null;
                string result=await Task.Run(()=>automatic?store.Poll(clock.ElapsedMilliseconds):operation());
                if(closed)return;
                RefreshRows(select);
                if(result!=null)Notice(result,false,!automatic);
                else if(first && files.Items.Count>0)Notice("Protection is active while Voice runs. Select a version below to restore it.");
            }catch(Exception ex){
                if(!closed){next=clock.ElapsedMilliseconds+10000;RefreshRows(null);Notice(Error(ex),true);}
            }finally{Busy=false;if(!closed)EnableActions();}
        }
        void Pick(){
            using(var picker=new OpenFileDialog{CheckFileExists=true,CheckPathExists=true,Multiselect=false,
                DereferenceLinks=false,RestoreDirectory=true,Title="Protect one local document",Filter="Local files|*.*"}){
                dialogOpen=true;
                try{if(picker.ShowDialog(this)!=DialogResult.OK || Private)return;}
                finally{dialogOpen=false;}
                string chosen=picker.FileName;
                Perform(()=>store.Save(chosen)?"Saved and verified the encrypted checkpoint.":"This file already matches its latest checkpoint.",chosen);
            }
        }
        void Checkpoint(){
            if(Current==null)return;
            string chosen=Current.Path;
            Perform(()=>store.Save(chosen)?"New checkpoint saved and verified.":"SHA-256 verified. The latest checkpoint matches this file.",chosen);
        }
        void Forget(){
            if(Current==null)return;
            string chosen=Current.Path;
            dialogOpen=true;
            try{
                if(MessageBox.Show(this,"Stop protecting this file and remove its encrypted copies?\r\n\r\n"+chosen+
                    "\r\n\r\nThe original document will remain unchanged.","Remove protection",MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            }finally{dialogOpen=false;}
            Perform(()=>{store.Forget(chosen);return "Removed protection and encrypted copies. The document is unchanged.";},null);
        }
        async void Restore(bool previous){
            if(closed || Busy || Private || Current==null)return;
            string chosen=Current.Path;
            var selected=previous?Current.Versions.Skip(1).FirstOrDefault():revisions.SelectedItem as FileProtectionStore.Version;
            if(selected==null)return;
            Busy=true;EnableActions();Notice("Verifying the selected checkpoint…");
            try{
                string expected=await Task.Run(()=>store.Preview(chosen,selected.Id));
                if(Private || DesktopData.Denied(chosen))throw new OperationCanceledException();
                var answer=MessageBox.Show(this,"Replace this document with the saved version?\r\n\r\n"+chosen+"\r\n"+
                    selected.ToString()+"\r\n\r\nClose the document in other apps first. Voice will save the current file for undo.",
                    previous?"Undo latest change":"Restore selected version",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if(answer!=DialogResult.Yes){Notice("Restore canceled.");return;}
                Notice("Saving the current version and verifying the restore…");
                await Task.Run(()=>store.Restore(chosen,selected.Id,expected));
                if(!closed)Notice("Restored and verified. Choose Undo latest to return to the previous file.",false,true);
            }catch(Exception ex){if(!closed)Notice(Error(ex),true);}
            finally{Busy=false;if(!closed){RefreshRows(chosen);EnableActions();}}
        }
        protected override void Dispose(bool disposing){
            if(disposing && !closed){closed=true;tip.Dispose();regular.Dispose();small.Dispose();strong.Dispose();large.Dispose();}
            base.Dispose(disposing);
        }
    }
}
