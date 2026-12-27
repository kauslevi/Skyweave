using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace SkyVoice {
    // The tray process is opt-in and transient. Only Show and StartTimer cross
    // the private pipe. File and process choices stay inside the watch window.
    internal static class JobMonitor {
        const string Worker="--voice-watch-worker", Launch="--voice-watches", FileName="Skydive Watches.exe";
        const string Failed="Could not reach the local watch window. Please try again.";
        const int MaxSeconds=7*24*3600, MaxJobs=16;
        static readonly SecurityIdentifier User=UserId();
        static readonly int Session=SessionId();
        static readonly string Channel="SkydiveVoicePortable.Watches.v1."+User.Value+"."+Session;
        static SecurityIdentifier UserId(){using(var me=WindowsIdentity.GetCurrent())return me.User;}
        static int SessionId(){using(var me=Process.GetCurrentProcess())return me.SessionId;}
        static string Beside(string name){return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath),name);}
        static string Helper {get{string path=Beside(FileName);return File.Exists(path)?path:Application.ExecutablePath;}}
        [DllImport("kernel32.dll")]static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out int pid);
        [DllImport("kernel32.dll")]static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out int pid);
        [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(int pid);
        static bool Peer(PipeStream pipe,bool server){
            int pid;
            if(!(server?GetNamedPipeClientProcessId(pipe.SafePipeHandle,out pid):GetNamedPipeServerProcessId(pipe.SafePipeHandle,out pid)))return false;
            using(var proc=Process.GetProcessById(pid)){
                if(proc.SessionId!=Session)return false;
                string path=proc.MainModule.FileName;
                if(!String.Equals(path,Helper,StringComparison.OrdinalIgnoreCase) &&
                   !(server && (String.Equals(path,Beside("Skydive Voice.exe"),StringComparison.OrdinalIgnoreCase) ||
                                String.Equals(path,Beside("Skydive Tools.exe"),StringComparison.OrdinalIgnoreCase))))return false;
                if(!server)AllowSetForegroundWindow(pid);
                return true;
            }
        }
        internal static bool RunWorker(string[] args){
            if(args.Length==1 && args[0]==Launch || args.Length==0 &&
                String.Equals(Path.GetFileName(Application.ExecutablePath),FileName,StringComparison.OrdinalIgnoreCase)){
                if(!PortableSettings.IsConfigured()){
                    MessageBox.Show("Open Skydive Voice.exe and complete portable setup before using Watches.","Skyweave Portable");
                    return true;
                }
                Open(null);return true;
            }
            if(args.Length!=1 || args[0]!=Worker)return false;
            if(!PortableSettings.IsConfigured())return true;
            bool first;
            using(var gate=new Mutex(false,@"Local\"+Channel,out first)){
                if(!first)return true;
                SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                try{
                    using(var window=new Desk()){
                        IntPtr handle=window.Handle;
                        var server=new Thread(window.Listen){IsBackground=true};
                        server.Start();
                        Application.Run();
                    }
                }catch(Exception){/* A failed startup reports an error to the requester. */}
            }
            return true;
        }
        public static void Open(IWin32Window owner){
            string error=Request(0,"");
            if(error!=null)MessageBox.Show(owner,error,"Skyweave Watches",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
        public static string StartTimer(int seconds,string label){
            if(seconds<1 || seconds>MaxSeconds)return "Choose between one second and seven days.";
            return Request(seconds,LabelText(label));
        }
        internal static string LabelText(string value){
            var name=new StringBuilder();
            if(value!=null)foreach(char c in value){
                if(name.Length>=64)break;
                if(!Char.IsControl(c) && !Char.IsSurrogate(c) && Char.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.Format)name.Append(c);
            }
            string result=name.ToString().Trim();
            return result==""?"Timer":result;
        }
        static string Request(int seconds,string label){
            try{
                for(int attempt=0;attempt<2;attempt++){
                    if(attempt>0){
                        using(var child=Process.Start(new ProcessStartInfo{
                            FileName=Helper,Arguments=Worker,WorkingDirectory=Path.GetDirectoryName(Helper),
                            UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
                        })){}
                    }
                    using(var pipe=new NamedPipeClientStream(".",Channel,PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification)){
                        try{pipe.Connect(attempt==0?85:2600);}catch(TimeoutException){continue;}
                        if(!Peer(pipe,false))return Failed;
                        byte[] msg=new byte[208];
                        Buffer.BlockCopy(BitConverter.GetBytes(seconds),0,msg,0,4);
                        Encoding.UTF8.GetBytes(label,0,label.Length,msg,4);
                        pipe.Write(msg,0,msg.Length);
                        var result=new byte[1];
                        if(!Read(pipe,result))return "Check the Watches tray icon to confirm whether the request arrived.";
                        if(result[0]==1)return null;
                        return result[0]==2?"You already have 16 active watches. Cancel one first.":Failed;
                    }
                }
            }catch(Exception){}
            return Failed;
        }
        static bool Read(PipeStream pipe,byte[] bytes){
            int pos=0;
            var elapsed=Stopwatch.StartNew();
            while(pos<bytes.Length){
                var operation=pipe.BeginRead(bytes,pos,bytes.Length-pos,null,null);
                int timeout=2000-(int)elapsed.ElapsedMilliseconds;
                using(var wait=operation.AsyncWaitHandle){
                    if(timeout<=0 || !wait.WaitOne(timeout))return false;
                    int got=pipe.EndRead(operation);if(got<1)return false;pos+=got;
                }
            }
            return true;
        }

        internal enum Kind { File, Folder, Process, Timer }
        internal enum Result { Waiting, Ready, Timeout, Unavailable }
        internal static string Remaining(long ms){
            long s=Math.Max(0,(ms+999)/1000);
            return String.Format("{0}:{1:00}:{2:00}",s/3600,s/60%60,s%60);
        }
        internal static string FinalPath(string path){
            foreach(string suffix in new[]{".crdownload",".part",".partial",".download",".filepart",".opdownload",".tmp"})
                if(path.EndsWith(suffix,StringComparison.OrdinalIgnoreCase) && Path.GetFileName(path).Length>suffix.Length)
                    return path.Substring(0,path.Length-suffix.Length);
            return path;
        }
        // Limit watching to explicitly selected local files. Reject UNC, web,
        // stream, remote-drive and reparse paths before opening a candidate.
        internal static bool LocalFolder(string folder){
            if(String.IsNullOrEmpty(folder) || folder.Length<3 || folder[1]!=':' || folder[2]!='\\' || folder.IndexOf(':',2)>=0)return false;
            try{
                var drive=new DriveInfo(folder.Substring(0,3));
                if(drive.DriveType!=DriveType.Fixed && drive.DriveType!=DriveType.Removable)return false;
                string full=Path.GetFullPath(folder);
                for(int i=3;i<=full.Length;i++){
                    if(i!=full.Length && full[i]!='\\')continue;
                    var flags=File.GetAttributes(full.Substring(0,i));
                    if((flags&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=FileAttributes.Directory)return false;
                }
                return true;
            }catch(Exception){return false;}
        }
        internal sealed class Candidate {
            internal readonly string PathName;
            long changedAt,size=-1,write,created;
            bool changed;
            internal const long QuietMs=8000;
            internal Candidate(string path,long now,bool newArrival){
                PathName=path;
                Sample(now,true);
                changed=newArrival;
            }
            internal bool Sample(long now,bool first=false){
                try{
                    var info=new FileInfo(PathName);
                    if(!info.Exists || (info.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Directory))!=0){
                        size=-1;changedAt=now;return false;
                    }
                    long len=info.Length,tick=info.LastWriteTimeUtc.Ticks,born=info.CreationTimeUtc.Ticks;
                    if(size!=len || write!=tick || created!=born){
                        changedAt=now;size=len;write=tick;created=born;changed=!first;
                    }
                    if(!changed || size==0 || now-changedAt<QuietMs)return false;
                    // Reject an active writer without reading file contents.
                    using(var file=new FileStream(PathName,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                        info.Refresh();
                        return file.Length==size && info.LastWriteTimeUtc.Ticks==write && info.CreationTimeUtc.Ticks==created;
                    }
                }catch(IOException){changedAt=now;return false;}
                catch(UnauthorizedAccessException){changedAt=now;return false;}
            }
        }
        [DllImport("kernel32.dll")]static extern SafeWaitHandle OpenProcess(uint rights,bool inherit,int pid);
        [DllImport("kernel32.dll")]static extern bool GetProcessTimes(SafeWaitHandle handle,out long born,out long end,out long kernel,out long user);
        [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(SafeWaitHandle handle,uint ms);
        internal sealed class Target {
            internal readonly string Name,App;
            readonly int pid;
            readonly long created;
            internal Target(int id,string name){
                if(DesktopData.AppDenied(name))throw new InvalidOperationException();
                App=name;
                pid=id;Name=name+"  ·  "+id;
                using(var h=OpenProcess(0x101000,false,id)){
                    long end,kernel,user;
                    if(h.IsInvalid || !GetProcessTimes(h,out created,out end,out kernel,out user))throw new InvalidOperationException();
                }
            }
            internal SafeWaitHandle Pin(){
                if(DesktopData.AppDenied(App))throw new InvalidOperationException();
                var h=OpenProcess(0x101000,false,pid);
                long born,end,kernel,user;
                if(!h.IsInvalid && GetProcessTimes(h,out born,out end,out kernel,out user) && born==created &&
                    WaitForSingleObject(h,0)==258)return h;
                h.Dispose();throw new InvalidOperationException();
            }
            public override string ToString(){return Name;}
        }
        internal sealed class Job:IDisposable {
            internal readonly Kind Mode;
            internal readonly long Deadline;
            internal string Name,Folder;
            internal string Detail;
            readonly Dictionary<string,Candidate> files=new Dictionary<string,Candidate>(StringComparer.OrdinalIgnoreCase);
            SafeWaitHandle process;
            string watchedApp;
            FileSystemWatcher changes;
            readonly object gate=new object();
            readonly HashSet<string> pending=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool disposed,failed;
            internal Job(Kind mode,string value,Target target,int seconds,long now){
                if(seconds<1 || seconds>MaxSeconds)throw new ArgumentOutOfRangeException();
                Mode=mode;Deadline=now+seconds*1000L;
                if(mode==Kind.Timer){Name=LabelText(value);Detail="Timer";return;}
                if(mode==Kind.Process){
                    Name=target.Name;watchedApp=target.App;Detail="Process exit";process=target.Pin();return;
                }
                if(String.IsNullOrWhiteSpace(value) || value.Length<3 || value[1]!=':' || value[2]!='\\' ||
                    value.IndexOf(':',2)>=0)throw new ArgumentException();
                string path=Path.GetFullPath(value);
                Folder=mode==Kind.Folder?path:Path.GetDirectoryName(path);
                if(DesktopData.Denied(Folder) || DesktopData.Denied(path) || !LocalFolder(Folder))throw new ArgumentException();
                if(mode==Kind.File){
                    path=FinalPath(path);
                    if(DesktopData.Denied(path) || Directory.Exists(path) || String.IsNullOrWhiteSpace(Path.GetFileName(path)) ||
                       Path.GetFileName(path).IndexOfAny(Path.GetInvalidFileNameChars())>=0)throw new ArgumentException();
                    Name=Path.GetFileName(path);Detail="File ready";
                    files.Add(path,new Candidate(path,now,false));return;
                }
                Name=new DirectoryInfo(Folder).Name;Detail="Next file";
                try{
                    changes=new FileSystemWatcher(Folder){NotifyFilter=NotifyFilters.FileName,IncludeSubdirectories=false};
                    changes.Created+=Incoming;changes.Renamed+=Incoming;
                    changes.Error+=(s,e)=>{lock(gate)failed=true;};
                    changes.EnableRaisingEvents=true;
                }catch{Dispose();throw;}
            }
            void Incoming(object sender,FileSystemEventArgs e){
                lock(gate){
                    if(disposed || failed || e.FullPath!=FinalPath(e.FullPath) || e.Name==null || e.Name.StartsWith("~$"))return;
                    if(pending.Count>=128){failed=true;return;}
                    pending.Add(e.FullPath);
                }
            }
            internal Result Poll(long now){
                if(disposed)return Result.Unavailable;
                if(Mode==Kind.Timer)return now>=Deadline?Result.Ready:Result.Waiting;
                if(Mode==Kind.Process){
                    if(DesktopData.AppDenied(watchedApp)){Name="Watch stopped";return Result.Unavailable;}
                    if(now>=Deadline)return Result.Timeout;
                    uint state=WaitForSingleObject(process,0);
                    return state==0?Result.Ready:state==258?Result.Waiting:Result.Unavailable;
                }
                try{
                    if(DesktopData.Denied(Folder) || !LocalFolder(Folder)){
                        Name="Watch stopped";return Result.Unavailable;
                    }
                    if(now>=Deadline)return Result.Timeout;
                    if(Mode==Kind.Folder){
                        string[] names;
                        lock(gate){
                            if(failed)return Result.Unavailable;
                            names=new string[pending.Count];pending.CopyTo(names);pending.Clear();
                        }
                        foreach(var name in names){
                            if(DesktopData.Denied(name) || !File.Exists(name))continue;
                            files[name]=new Candidate(name,now,true);
                            if(files.Count>128)return Result.Unavailable;
                        }
                    }
                    List<string> gone=null;
                    foreach(var pair in files){
                        if(DesktopData.Denied(pair.Key)){Name="Watch stopped";return Result.Unavailable;}
                        if(pair.Value.Sample(now)){
                            Name=Path.GetFileName(pair.Key);
                            return Result.Ready;
                        }
                        if(Mode==Kind.Folder && !File.Exists(pair.Key)){
                            if(gone==null)gone=new List<string>();
                            gone.Add(pair.Key);
                        }
                    }
                    if(gone!=null)foreach(var name in gone)files.Remove(name);
                    return Result.Waiting;
                }catch(Exception){return Result.Unavailable;}
            }
            public void Dispose(){
                lock(gate){if(disposed)return;disposed=true;pending.Clear();}
                if(changes!=null)changes.Dispose();
                if(process!=null)process.Dispose();
                files.Clear();
            }
        }

        static readonly Color Carbon=Color.FromArgb(24,24,26),Surface=Color.FromArgb(37,37,39),
            ButtonFill=Color.FromArgb(48,48,50),Line=Color.FromArgb(57,57,60),
            Ink=Color.FromArgb(23,23,25),Light=Color.FromArgb(245,245,245),Gray=Color.FromArgb(180,180,185),
            Done=Color.FromArgb(140,219,186),Danger=Color.FromArgb(255,156,151);
        static GraphicsPath Round(Rectangle box,int radius){
            int d=Math.Max(1,Math.Min(Math.Min(box.Width,box.Height),radius*2));
            var path=new GraphicsPath();
            path.AddArc(box.Left,box.Top,d,d,180,90);
            path.AddArc(box.Right-d,box.Top,d,d,270,90);
            path.AddArc(box.Right-d,box.Bottom-d,d,d,0,90);
            path.AddArc(box.Left,box.Bottom-d,d,d,90,90);
            path.CloseFigure();return path;
        }

        // A silent notification with no shell actions or links. Also retain
        // recent results in the tray window when notifications are suppressed.
        sealed class Notice:Form {
            readonly Label heading=new Label(),body=new Label();
            readonly Action show;
            internal Notice(Action onClick,int width,int height,float scale){
                show=onClick;TopMost=true;ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;
                StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;BackColor=Surface;
                Cursor=Cursors.Hand;ClientSize=new Size(width,height);AccessibleRole=AccessibleRole.Alert;
                using(var rounded=Round(ClientRectangle,(int)(14*scale)))Region=new Region(rounded);
                heading.ForeColor=Gray;body.ForeColor=Light;
                heading.Font=new Font("Segoe UI Semibold",13*scale,GraphicsUnit.Pixel);
                body.Font=new Font("Segoe UI",14*scale,GraphicsUnit.Pixel);
                int pad=(int)(17*scale);
                heading.SetBounds(pad,pad/2,width-2*pad,(int)(23*scale));
                body.SetBounds(pad,(int)(31*scale),width-2*pad,(int)(25*scale));
                foreach(var label in new[]{heading,body}){
                    label.UseMnemonic=false;label.AutoEllipsis=true;label.Click+=Pressed;Controls.Add(label);
                }
                Click+=Pressed;
            }
            protected override bool ShowWithoutActivation{get{return true;}}
            protected override CreateParams CreateParams{
                get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}
            }
            protected override void OnPaint(PaintEventArgs e){
                base.OnPaint(e);
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                using(var pen=new Pen(Line,2))
                using(var edge=Round(new Rectangle(0,0,Width-1,Height-1),(int)(Height*.215f)))
                    e.Graphics.DrawPath(pen,edge);
            }
            void Pressed(object sender,EventArgs args){Hide();show();}
            internal void Announce(string name,string result,int pad){
                var r=Screen.PrimaryScreen.WorkingArea;
                Location=new Point(r.Right-Width-pad,r.Bottom-Height-pad);
                heading.Text="Skyweave Watches    ·    "+result;body.Text=name;
                if(!Visible)Show();
            }
        }
        sealed class Row {
            internal Job Current;
            internal string Name,Detail,Time;
            internal bool Success;
            internal Row(Job job){Current=job;Name=job.Name;Detail=job.Detail;Time="";}
            public override string ToString(){return Name+" · "+Detail+" · "+Time;}
        }
        sealed class Desk:Form {
            [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr handle);
            [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr handle,int command);
            [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr handle);
            readonly Stopwatch wall=Stopwatch.StartNew();
            readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer{Interval=1000};
            readonly NotifyIcon tray=new NotifyIcon();
            readonly ContextMenuStrip menu=new ContextMenuStrip();
            readonly ComboBox mode=new ChatCombo(),targets=new ChatCombo();
            readonly TextBox path=new TextBox();
            readonly Button browse=new ChatButton(),start=new ChatButton(),cancel=new ChatButton(),hide=new ChatButton(),clear=new ChatButton();
            readonly NumericUpDown minutes=new NumericUpDown();
            readonly Label hint=new Label(),message=new Label(),duration=new Label(),title=new Label(),empty=new Label();
            readonly ListBox rows=new ListBox();
            readonly Font regular,bold,small;
            readonly Notice notice;
            readonly Icon watchIcon;
            readonly float scale;
            volatile bool exiting;
            bool cleaned;
            long quitAt=9000,hideNoticeAt;
            int S(int v){return (int)Math.Round(v*scale);}
            Kind Mode{get{return (Kind)Math.Max(0,mode.SelectedIndex);}}
            internal Desk(){
                Text="Skyweave Watches";AutoScaleMode=AutoScaleMode.None;BackColor=Carbon;ForeColor=Light;
                FormBorderStyle=FormBorderStyle.None;MaximizeBox=false;StartPosition=FormStartPosition.Manual;DoubleBuffered=true;
                using(var g=CreateGraphics())scale=Math.Max(1f,g.DpiX/96f);
                ClientSize=new Size(S(552),S(472));
                regular=new Font("Segoe UI",13.5f*scale,GraphicsUnit.Pixel);
                bold=new Font("Segoe UI Semibold",13*scale,GraphicsUnit.Pixel);
                small=new Font("Segoe UI",12*scale,GraphicsUnit.Pixel);
                Font=regular;
                var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
                Location=new Point(screen.Left+Math.Max(0,(screen.Width-Width)/2),screen.Top+Math.Max(0,(screen.Height-Height)/2));
                var head=new Label{Text="Watches",Font=new Font("Segoe UI Semibold",22*scale,GraphicsUnit.Pixel)};
                Add(head,22,18,140,34);
                Add(new Label{Text="Watches keep running when you close Skydive.",ForeColor=Gray,Font=small},23,52,506,23);
                mode.AccessibleName="Watch type";targets.AccessibleName="Running process";
                mode.DropDownStyle=targets.DropDownStyle=ComboBoxStyle.DropDownList;
                mode.Items.AddRange(new object[]{"File ready","Next file in folder","Process exit","Timer"});
                mode.SelectedIndexChanged+=(s,e)=>Setup();
                path.BorderStyle=BorderStyle.None;
                foreach(Control c in new Control[]{mode,path,targets,minutes}){c.ForeColor=Light;c.BackColor=Surface;}
                Add(mode,23,84,154,32);Add(path,197,84,224,32);Add(targets,187,84,244,32);
                mode.Top=S(100)-mode.Height/2;targets.Top=S(100)-targets.Height/2;path.Top=S(100)-path.Height/2;
                path.Enter+=(s,e)=>Invalidate();path.Leave+=(s,e)=>Invalidate();
                AddButton(browse,"Browse",441,84,88,32,false);
                browse.Click+=(s,e)=>Choose();
                hint.ForeColor=Gray;hint.Font=small;Add(hint,23,121,508,24);
                Add(duration,23,157,136,23);
                minutes.Minimum=1;minutes.Maximum=MaxSeconds/60;minutes.Value=120;minutes.BorderStyle=BorderStyle.None;
                minutes.AccessibleName="Minutes";minutes.TextAlign=HorizontalAlignment.Center;
                var number=new Panel{BackColor=Surface};
                Add(number,198,152,56,28);
                number.Controls.Add(minutes);
                minutes.SetBounds(0,0,number.Width+SystemInformation.VerticalScrollBarWidth,number.Height);
                minutes.Top=(number.Height-minutes.Height)/2;
                var less=new ChatButton{AccessibleName="Decrease minutes"};
                var more=new ChatButton{AccessibleName="Increase minutes"};
                AddButton(less,"−",164,151,31,31,false);less.Click+=(s,e)=>minutes.DownButton();
                AddButton(more,"+",257,151,31,31,false);more.Click+=(s,e)=>minutes.UpButton();
                Add(new Label{Text="minutes",ForeColor=Gray},296,157,84,24);
                AddButton(start,"Start watch",388,150,141,33,true);AcceptButton=start;
                start.Click+=(s,e)=>StartJob();
                Add(message,23,190,505,20);message.Font=small;message.ForeColor=Gray;message.AutoEllipsis=true;message.UseMnemonic=false;
                title.ForeColor=Light;title.Font=bold;Add(title,23,226,236,22);
                AddButton(clear,"Clear finished",406,218,123,29,false);clear.Click+=(s,e)=>ClearFinished();
                rows.BackColor=Carbon;rows.ForeColor=Light;rows.BorderStyle=BorderStyle.None;rows.IntegralHeight=false;
                rows.ItemHeight=S(50);rows.DrawMode=DrawMode.OwnerDrawFixed;rows.DrawItem+=DrawRow;
                rows.AccessibleName="Watches and recent results";
                rows.SelectedIndexChanged+=(s,e)=>UpdateButtons();
                Add(rows,23,255,506,150);
                empty.Text="Choose a file, folder, process or timer to start.";
                empty.ForeColor=Gray;empty.TextAlign=ContentAlignment.MiddleCenter;
                Add(empty,23,255,506,150);empty.BringToFront();
                AddButton(cancel,"Cancel selected",23,419,152,32,false);cancel.Click+=(s,e)=>CancelSelected();
                cancel.ForeColor=Danger;
                AddButton(hide,"Hide in tray",393,419,136,32,false);hide.Click+=(s,e)=>HideWindow();
                watchIcon=MakeIcon();Icon=watchIcon;
                notice=new Notice(Reveal,S(334),S(65),scale);
                tray.Icon=watchIcon;tray.Text="Skyweave Watches";tray.ContextMenuStrip=menu;
                tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)Reveal();};
                menu.Items.Add("Show watches",null,(s,e)=>Reveal());
                menu.Items.Add("Exit and cancel watches",null,(s,e)=>{if(Count()==0 ||
                    MessageBox.Show("Stop all watches and exit? Your files and apps stay untouched.","Skyweave Watches",
                    MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)Shutdown();});
                ChatStyle.Menu(menu);ChatStyle.Window(this);
                mode.SelectedIndex=0;UpdateButtons();tick.Tick+=(s,e)=>Poll();tick.Start();
            }
            protected override void OnPaint(PaintEventArgs e){
                base.OnPaint(e);
                if(scale<=0)return;
                var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var pen=new Pen(Line))g.DrawLine(pen,S(23),S(212),S(529),S(212));
                using(var fill=new SolidBrush(Surface)){
                    using(var shape=Round(new Rectangle(S(164),S(151),S(124),S(31)),S(16)))g.FillPath(fill,shape);
                    if(Mode!=Kind.Process){
                        using(var shape=Round(new Rectangle(S(187),S(84),S(Mode==Kind.Timer?342:244),S(32)),S(10))){
                            g.FillPath(fill,shape);
                            using(var pen=new Pen(path.Focused?Gray:Line))g.DrawPath(pen,shape);
                        }
                    }
                }
            }
            Icon MakeIcon(){
                using(var b=new Bitmap(48,48))using(var g=Graphics.FromImage(b)){
                    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using(var fill=new SolidBrush(Carbon))g.FillEllipse(fill,2,2,43,43);
                    using(var p=new Pen(Light,4)){
                        g.DrawEllipse(p,3,3,41,41);g.DrawLines(p,new[]{new Point(23,10),new Point(23,24),new Point(34,30)});
                    }
                    IntPtr icon=b.GetHicon();try{using(var original=Icon.FromHandle(icon))return (Icon)original.Clone();}
                    finally{DestroyIcon(icon);}
                }
            }
            void Add(Control c,int x,int y,int w,int h){c.SetBounds(S(x),S(y),S(w),S(h));Controls.Add(c);}
            void AddButton(Button b,string text,int x,int y,int width,int height,bool primary){
                b.Text=text;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;b.Cursor=Cursors.Hand;
                b.ForeColor=primary?Ink:Light;b.BackColor=primary?Light:ButtonFill;b.Font=bold;
                Add(b,x,y,width,height);
            }
            void DrawRow(object sender,DrawItemEventArgs e){
                if(e.Index<0 || e.Index>=rows.Items.Count)return;
                var row=(Row)rows.Items[e.Index];var r=e.Bounds;
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                using(var canvas=new SolidBrush(Carbon))e.Graphics.FillRectangle(canvas,r);
                if((e.State&DrawItemState.Selected)!=0)
                    using(var fill=new SolidBrush(Surface))
                    using(var pill=Round(r,S(10)))e.Graphics.FillPath(fill,pill);
                var f=TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter;
                TextRenderer.DrawText(e.Graphics,row.Name,bold,new Rectangle(r.X+S(8),r.Y+S(4),r.Width-S(123),S(21)),Light,f);
                TextRenderer.DrawText(e.Graphics,row.Time,regular,new Rectangle(r.Right-S(109),r.Y+S(5),S(100),S(21)),Gray,f|TextFormatFlags.Right);
                TextRenderer.DrawText(e.Graphics,row.Detail,small,new Rectangle(r.X+S(8),r.Y+S(24),r.Width-S(16),S(19)),
                    row.Current!=null?Gray:row.Success?Done:Danger,f);
            }
            void Setup(){
                message.Text="";path.Clear();targets.Items.Clear();
                targets.Visible=Mode==Kind.Process;path.Visible=!targets.Visible;
                browse.Visible=Mode!=Kind.Timer;browse.Text=Mode==Kind.Process?"Refresh":"Browse";
                path.Width=S(Mode==Kind.Timer?322:224);path.AccessibleName=Mode==Kind.Timer?"Optional timer name":"Local path";Invalidate();
                duration.Text=Mode==Kind.Timer?"Notify me in":"Stop watching after";
                minutes.Value=Mode==Kind.Timer?5:120;
                hint.Text=new[]{
                    "Choose an existing or future file. Notify after a change and 8 quiet seconds.",
                    "Watch new files in this folder only. Ignore temporary downloads.",
                    "Notify when this process exits, even if it exits with an error.",
                    "Add an optional name. Timers run until sign-out or restart."
                }[(int)Mode];
                if(Mode==Kind.Process)RefreshProcesses();
            }
            void RefreshProcesses(){
                targets.Items.Clear();var candidates=new List<Target>();int own;
                using(var self=Process.GetCurrentProcess())own=self.Id;
                foreach(var p in Process.GetProcesses())using(p){
                    try{if(p.Id!=own && p.SessionId==Session)candidates.Add(new Target(p.Id,p.ProcessName));}catch(Exception){}
                }
                candidates.Sort((a,b)=>StringComparer.CurrentCultureIgnoreCase.Compare(a.Name,b.Name));
                foreach(var entry in candidates)targets.Items.Add(entry);
            }
            void Choose(){
                if(Mode==Kind.Process){RefreshProcesses();return;}
                if(Mode==Kind.File){
                    using(var picker=new OpenFileDialog{CheckFileExists=false,CheckPathExists=true,RestoreDirectory=true,
                        Title="Choose the output file or enter its expected name",Filter="All files|*.*"}){
                        if(picker.ShowDialog(this)==DialogResult.OK)path.Text=picker.FileName;
                    }
                }else if(Mode==Kind.Folder){
                    using(var picker=new FolderBrowserDialog{Description="Watch for a new finished file",ShowNewFolderButton=false}){
                        if(picker.ShowDialog(this)==DialogResult.OK)path.Text=picker.SelectedPath;
                    }
                }
            }
            void StartJob(){
                if(Count()>=MaxJobs){message.Text="Cancel a watch before adding another.";return;}
                if(Mode==Kind.Process && targets.SelectedIndex<0){message.Text="Select a process first.";return;}
                try{
                    var job=new Job(Mode,path.Text.Trim().Trim('"'),targets.SelectedItem as Target,
                        (int)minutes.Value*60,wall.ElapsedMilliseconds);
                    AddJob(job);message.Text="Watching. Hide this window to work in the background.";
                }catch(Exception){
                    message.Text=Mode==Kind.Process?"Refresh and select a running process.":"Choose a local path in an accessible folder.";
                }
            }
            void AddJob(Job job){
                var row=new Row(job){Time=Remaining(job.Deadline-wall.ElapsedMilliseconds)};
                rows.Items.Insert(0,row);rows.SelectedIndex=0;UpdateButtons();tray.Visible=true;
            }
            int Count(){
                int n=0;foreach(Row r in rows.Items)if(r.Current!=null)n++;return n;
            }
            void UpdateButtons(){
                int count=Count();var selected=rows.SelectedItem as Row;
                title.Text="Active watches   "+count;empty.Visible=rows.Items.Count==0;
                cancel.Enabled=selected!=null && selected.Current!=null;
                clear.Enabled=rows.Items.Count>count;
                tray.Text="Skyweave Watches   ·   "+count+" active";
                hide.Text=rows.Items.Count==0?"Close":"Hide in tray";
            }
            void ClearFinished(){
                for(int i=rows.Items.Count-1;i>=0;i--)if(((Row)rows.Items[i]).Current==null)rows.Items.RemoveAt(i);
                UpdateButtons();message.Text="";
            }
            void CancelSelected(){
                var row=rows.SelectedItem as Row;
                if(row==null || row.Current==null)return;
                row.Current.Dispose();rows.Items.Remove(row);message.Text="Watch cancelled.";UpdateButtons();
            }
            void Reveal(){
                if(exiting)return;
                notice.Hide();Show();ShowWindow(Handle,9);Activate();SetForegroundWindow(Handle);tray.Visible=true;
            }
            void HideWindow(){
                if(Count()==0){Shutdown();return;}
                Hide();
            }
            void Poll(){
                long now=wall.ElapsedMilliseconds;
                if(notice.Visible && now>=hideNoticeAt)notice.Hide();
                bool refresh=false;
                foreach(Row row in rows.Items){
                    var job=row.Current;
                    if(job==null)continue;
                    var result=job.Poll(now);
                    if(result==Result.Waiting){row.Time=Remaining(job.Deadline-now);continue;}
                    row.Success=result==Result.Ready;row.Name=job.Name;row.Time=DateTime.Now.ToShortTimeString();
                    row.Detail=result==Result.Timeout?"Timed out":result==Result.Unavailable?"Watch unavailable":
                        job.Mode==Kind.Timer?"Timer finished":job.Mode==Kind.Process?"Process exited":"File settled";
                    row.Current=null;job.Dispose();refresh=true;
                    notice.Announce(row.Name,row.Detail,S(18));hideNoticeAt=now+12000;
                    quitAt=now+120000;
                }
                if(refresh){
                    int finished=0;
                    for(int i=0;i<rows.Items.Count;i++)if(((Row)rows.Items[i]).Current==null && ++finished>16)rows.Items.RemoveAt(i--);
                    UpdateButtons();message.Text="Finished items are kept here until you close the window.";
                }
                if(Visible)rows.Invalidate();
                if(!Visible && Count()==0 && now>=quitAt)Shutdown();
            }
            protected override void OnFormClosing(FormClosingEventArgs e){
                if(!exiting && e.CloseReason==CloseReason.UserClosing && Count()>0){Hide();e.Cancel=true;return;}
                base.OnFormClosing(e);if(!exiting)Shutdown();
            }
            void Shutdown(){
                if(exiting)return;exiting=true;tick.Stop();tray.Visible=false;Application.ExitThread();
            }
            protected override void Dispose(bool disposing){
                if(disposing && !cleaned){
                    cleaned=true;
                    exiting=true;tick.Dispose();tray.Dispose();menu.Dispose();notice.Dispose();
                    foreach(Row r in rows.Items)if(r.Current!=null)r.Current.Dispose();
                    watchIcon.Dispose();regular.Dispose();bold.Dispose();small.Dispose();
                }
                base.Dispose(disposing);
            }
            byte Receive(int seconds,string label){
                if(exiting)return 0;
                if(seconds==0){Reveal();return 1;}
                if(seconds<0 || seconds>MaxSeconds)return 0;
                if(Count()>=MaxJobs)return 2;
                AddJob(new Job(Kind.Timer,label,null,seconds,wall.ElapsedMilliseconds));return 1;
            }
            internal void Listen(){
                var security=new PipeSecurity();
                security.SetAccessRuleProtection(true,false);
                security.AddAccessRule(new PipeAccessRule(User,PipeAccessRights.FullControl,AccessControlType.Allow));
                while(!exiting){
                    try{
                        using(var pipe=new NamedPipeServerStream(Channel,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                                PipeOptions.Asynchronous,256,256,security)){
                            pipe.WaitForConnection();
                            if(!Peer(pipe,true))continue;
                            var data=new byte[208];if(!Read(pipe,data))continue;
                            var seconds=BitConverter.ToInt32(data,0);
                            string label=Encoding.UTF8.GetString(data,4,data.Length-4).TrimEnd('\0');
                            var result=(byte)Invoke(new Func<byte>(()=>Receive(seconds,label)));
                            pipe.WriteByte(result);
                        }
                    }catch(Exception){Thread.Sleep(40);}
                }
            }
        }
    }
}
