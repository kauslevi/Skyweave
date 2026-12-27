using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace SkyVoice {
    // Only the dedicated local editor feeds this grammar. No transcript,
    // shell command, URL or selected file is executable.
    internal enum LocalKind { App,Folder,Find,Clock,Wait,Voice }
    internal sealed class LocalStep {
        internal LocalKind Kind;
        internal string Action,Query,Original;
        internal int Value;
        internal LocalStep(LocalKind kind,string action,int value=0,string query=null){
            Kind=kind;Action=action;Value=value;Query=query;
        }
    }
    internal static class LocalParser {
        internal const int MaxSteps=20,MaxLength=3600;
        static readonly Regex Volume=new Regex(@"^(?:set )?(?:(?:voice|speech) )?volume(?: to)? ([0-9]{1,3})(?: ?%| percent)?$");
        static readonly Regex Delay=new Regex(@"^(timer|set (?:a )?timer|wait)(?: for)? ([0-9]{1,6}) ?(seconds?|secs?|s|minutes?|mins?|m|hours?|hrs?|h)$");
        static readonly Regex Folder=new Regex(@"^(?:open|show) (?:my |the )?(desktop|documents|pictures|downloads|videos|music)(?: folder)?$");
        static readonly Regex Find=new Regex(@"^(?:find|search(?: for)?) (?:files? (?:named |called )?)?(.+?)(?: in (?:my |the )?(desktop|documents|pictures|downloads|videos|music)(?: folder)?)?$");
        static LocalStep Parse(string original){
            if(original.Length>170 || original.Any(c=>Char.IsControl(c) || Char.GetUnicodeCategory(c)==UnicodeCategory.Format))
                throw new InvalidOperationException("Use a single line of up to 170 characters per command.");
            string s=Regex.Replace(original.Trim(),@" +"," ").ToLowerInvariant();
            if(s.StartsWith("please ",StringComparison.Ordinal))s=s.Substring(7);
            switch(s){
                case "open notepad":case "launch notepad":return new LocalStep(LocalKind.App,"Notepad");
                case "open calculator":case "open calc":case "launch calculator":return new LocalStep(LocalKind.App,"Calculator");
                case "open paint":case "launch paint":return new LocalStep(LocalKind.App,"Paint");
                case "open file explorer":case "open explorer":return new LocalStep(LocalKind.App,"File Explorer");
                case "mute":case "mute voice":case "mute speech":case "voice off":return new LocalStep(LocalKind.Voice,"mute");
                case "unmute":case "unmute voice":case "unmute speech":case "voice on":return new LocalStep(LocalKind.Voice,"unmute");
                case "replay":case "replay last reply":case "repeat":case "repeat last reply":return new LocalStep(LocalKind.Voice,"replay");
                case "stop speech":case "stop speaking":case "stop reply":return new LocalStep(LocalKind.Voice,"stop");
                case "time":case "what time is it":case "what time is it?":return new LocalStep(LocalKind.Clock,"time");
                case "date":case "what is today's date":case "what is today's date?":case "today":return new LocalStep(LocalKind.Clock,"date");
            }
            Match match=Volume.Match(s);
            if(match.Success){
                int volume=Int32.Parse(match.Groups[1].Value,CultureInfo.InvariantCulture);
                if(volume>100)throw new InvalidOperationException("Choose a Voice volume from 0 to 100%.");
                return new LocalStep(LocalKind.Voice,"volume",volume);
            }
            match=Delay.Match(s);
            if(match.Success){
                bool wait=match.Groups[1].Value=="wait";
                char unit=match.Groups[3].Value[0];
                long duration=Int64.Parse(match.Groups[2].Value,CultureInfo.InvariantCulture)*(unit=='h'?3600:unit=='m'?60:1);
                if(duration<1 || duration>(wait?600:604800))throw new InvalidOperationException(wait?
                    "Wait between one second and ten minutes.":"Set a timer between one second and one week.");
                return new LocalStep(wait?LocalKind.Wait:LocalKind.Voice,wait?"wait":"timer",(int)duration);
            }
            match=Folder.Match(s);
            if(match.Success)return new LocalStep(LocalKind.Folder,match.Groups[1].Value);
            match=Find.Match(s);
            if(match.Success){
                string term=match.Groups[1].Value.Trim();
                if(term.StartsWith("*.",StringComparison.Ordinal))term=term.Substring(1);
                if(term.Length==0 || term.Length>90 || term.Trim('.',' ').Length==0 || term.Contains("..") ||
                    term.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || term.IndexOfAny(new[]{';','&','|','%',(char)96})>=0)
                    throw new InvalidOperationException("Enter part of a filename, such as report or .pdf.");
                return new LocalStep(LocalKind.Find,match.Groups[2].Value,0,term);
            }
            throw new InvalidOperationException("Choose Examples for supported commands.");
        }
        internal static List<LocalStep> Plan(string text){
            if(String.IsNullOrWhiteSpace(text))throw new InvalidOperationException("Enter a local command first.");
            if(text.Length>MaxLength)throw new InvalidOperationException("Shorten this queue to 3,600 characters.");
            var plan=new List<LocalStep>();
            int line=0,waiting=0;
            foreach(string row in text.Replace("\r\n","\n").Split('\n')){
                line++;if(String.IsNullOrWhiteSpace(row))continue;
                if(plan.Count==MaxSteps)throw new InvalidOperationException("Use up to 20 steps in a queue.");
                LocalStep step;
                try{step=Parse(row);}catch(InvalidOperationException ex){throw new InvalidOperationException("Line "+line+" · "+ex.Message);}
                step.Original=row.Trim();
                if(step.Kind==LocalKind.Wait)waiting+=step.Value;
                if(waiting>1800)throw new InvalidOperationException("Use up to 30 minutes of waits in one queue.");
                plan.Add(step);
            }
            return plan;
        }
    }

    internal sealed class LocalMatches {
        internal readonly List<string> Paths=new List<string>();
        internal bool Limited;
        internal int Inspected;
    }
    internal static class LocalFiles {
        [DllImport("shell32.dll")]static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr user,out IntPtr value);
        static readonly string[] Restricted=new[]{
            Environment.SpecialFolder.Windows,Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.CommonApplicationData,Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolder.ApplicationData
        }.Select(f=>Environment.GetFolderPath(f,Environment.SpecialFolderOption.DoNotVerify)).Where(p=>p.Length>0).ToArray();
        internal static string Special(string name){
            var flag=Environment.SpecialFolderOption.DoNotVerify;
            switch(name){
                case "downloads":
                    var key=new Guid("374DE290-123F-4565-9164-39C4925E467B");IntPtr value;
                    int result=SHGetKnownFolderPath(ref key,0x4000,IntPtr.Zero,out value);
                    try{return result==0?Marshal.PtrToStringUni(value):null;}finally{if(value!=IntPtr.Zero)Marshal.FreeCoTaskMem(value);}
                case "documents":return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments,flag);
                case "desktop":return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory,flag);
                case "pictures":return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures,flag);
                case "videos":return Environment.GetFolderPath(Environment.SpecialFolder.MyVideos,flag);
                case "music":return Environment.GetFolderPath(Environment.SpecialFolder.MyMusic,flag);
                default:throw new InvalidOperationException("Choose a supported local folder.");
            }
        }
        static bool Denied(string path,Func<string,bool> deny){
            if(deny!=null && deny(path))return true;
            foreach(string root in Restricted)
                if(path.Equals(root,StringComparison.OrdinalIgnoreCase) || path.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))return true;
            return false;
        }
        const FileAttributes Skip=FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint|FileAttributes.Offline;
        internal static string CheckFolder(string path,Func<string,bool> deny){
            if(String.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path,@"^[A-Za-z]:\\[^\\]") ||
                path.Substring(2).IndexOf(':')>=0 || path.IndexOfAny(new[]{'"','/','\r','\n','\0'})>=0)
                throw new InvalidOperationException("Choose a folder on a local drive.");
            path=path.TrimEnd('\\');
            string full=Path.GetFullPath(path);
            if(!String.Equals(path,full,StringComparison.OrdinalIgnoreCase) || Denied(full,deny))
                throw new InvalidOperationException("Choose a direct folder path outside protected folders.");
            var type=new DriveInfo(Path.GetPathRoot(full)).DriveType;
            if(type!=DriveType.Fixed && type!=DriveType.Removable)throw new InvalidOperationException("Select a local drive.");
            string cur=Path.GetPathRoot(full);
            foreach(string part in full.Substring(cur.Length).Split('\\')){
                cur=Path.Combine(cur,part);
                if(part.StartsWith(".",StringComparison.Ordinal) || Regex.IsMatch(part,@"~[0-9]+($|\.)") || Denied(cur,deny))
                    throw new InvalidOperationException("Choose a direct, visible folder outside protected folders.");
                var attr=File.GetAttributes(cur);
                if((attr&FileAttributes.Directory)==0 || (attr&Skip)!=0)
                    throw new InvalidOperationException("Choose a visible local folder without links or offline placeholders.");
            }
            return full;
        }
        internal static LocalMatches Search(string root,string query,Func<string,bool> deny,CancellationToken token,ManualResetEventSlim gate){
            token.ThrowIfCancellationRequested();
            var clock=Stopwatch.StartNew();
            root=CheckFolder(root,deny);
            var result=new LocalMatches();
            var todo=new Queue<KeyValuePair<string,int>>();
            todo.Enqueue(new KeyValuePair<string,int>(root,0));
            while(todo.Count>0){
                token.ThrowIfCancellationRequested();
                var dir=todo.Dequeue();
                try{
                    CheckFolder(dir.Key,deny);
                    foreach(var path in Directory.EnumerateFileSystemEntries(dir.Key)){
                        token.ThrowIfCancellationRequested();
                        if(gate!=null && !gate.IsSet){clock.Stop();gate.Wait(token);clock.Start();}
                        if(++result.Inspected>15000 || clock.ElapsedMilliseconds>5000){result.Limited=true;return result;}
                        if(Path.GetFileName(path).StartsWith(".",StringComparison.Ordinal) || Denied(path,deny))continue;
                        FileAttributes attr;
                        try{attr=File.GetAttributes(path);}
                        catch(UnauthorizedAccessException){result.Limited=true;continue;}
                        catch(IOException){result.Limited=true;continue;}
                        if((attr&Skip)!=0)continue;
                        if((attr&FileAttributes.Directory)!=0){
                            if(dir.Value<6 && todo.Count<2000)todo.Enqueue(new KeyValuePair<string,int>(path,dir.Value+1));
                            else result.Limited=true;
                        }else if(Path.GetFileName(path).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0){
                            result.Paths.Add(path);
                            if(result.Paths.Count>=40){result.Limited=true;return result;}
                        }
                    }
                }catch(UnauthorizedAccessException){if(dir.Value==0)throw;result.Limited=true;}
                catch(IOException){if(dir.Value==0)throw;result.Limited=true;}
                catch(InvalidOperationException){if(dir.Value==0)throw;result.Limited=true;}
            }
            return result;
        }
        internal static ProcessStartInfo LaunchInfo(string name,string folder,Func<string,bool> deny){
            string path,arguments="";
            string system=Environment.SystemDirectory;
            switch(name){
                case "Notepad":path=Path.Combine(system,"notepad.exe");break;
                case "Calculator":path=Path.Combine(system,"calc.exe");break;
                case "Paint":path=Path.Combine(system,"mspaint.exe");break;
                case "File Explorer":
                    path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                    if(folder!=null)arguments="\""+CheckFolder(folder,deny)+"\"";
                    break;
                default:throw new InvalidOperationException("Choose a supported Windows app.");
            }
            if(!Path.IsPathRooted(path) || !File.Exists(path))throw new InvalidOperationException(name+" is unavailable here.");
            return new ProcessStartInfo(path,arguments){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)};
        }
    }

    internal sealed class LocalCommands : UserControl {
        internal Func<string,int,string> VoiceAction {get;set;}
        internal Action QueueStarted {get;set;}
        internal Action QueueFinished {get;set;}
        internal Func<bool> IsPaused {get;set;}
        internal Func<bool> Blocked {get;set;}
        internal Func<string,bool> DenyPath {get;set;}
        internal Action<string> StatusChanged {get;set;}
        internal bool Running {get;private set;}
        internal bool Waiting {get;private set;}
        internal bool Teaching {get{return teaching;}}
        internal sealed class Workflow {
            public string Name {get;set;}
            public string Text {get;set;}
            public string Scope {get;set;}
            public override string ToString(){return Name;}
        }
        sealed class Result {
            public string Text,FilePath;
            public override string ToString(){return Text;}
        }
        static readonly Color Base=Color.FromArgb(24,24,26),Surface=Color.FromArgb(37,37,39),
            Accent=Color.FromArgb(245,245,245),Light=Color.FromArgb(245,245,245),Danger=Color.FromArgb(255,152,152),
            Soft=Color.FromArgb(180,180,185),ButtonFill=Color.FromArgb(48,48,50);
        readonly TextBox editor=new TextBox();
        readonly ListBox results=new ListBox();
        readonly ComboBox saved=new ChatCombo();
        readonly Label hint=new Label(),notice=new Label(),scopeLabel=new Label(),empty=new Label();
        readonly Button create,save,forget,teach,run,stop,examples,folder,reveal;
        readonly ToolTip tip=new ToolTip();
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=200000,RecursionLimit=8};
        readonly List<string> recorded=new List<string>();
        readonly float zoom;
        readonly Font regular,small,strong;
        List<Workflow> workflows=new List<Workflow>();
        string scope="",beforeText="",beforeScope="";
        bool teaching,loading,storeOK;
        CancellationTokenSource cancellation;
        int S(int value){return (int)Math.Round(value*zoom);}
        bool Private{get{return Blocked!=null && Blocked();}}
        bool Paused{get{return IsPaused!=null && IsPaused();}}
        static string Error(Exception ex){
            if(ex is OperationCanceledException)return "Stopped. Completed steps remain in effect.";
            if(ex is UnauthorizedAccessException)return "Access denied. Choose another folder.";
            if(ex is IOException)return "The file or folder is unavailable.";
            if(ex is InvalidOperationException)return ex.Message;
            return "That action could not finish. Check the app or folder.";
        }
        void Report(string text,bool fail=false){
            if(IsDisposed || Disposing)return;
            notice.ForeColor=fail?Danger:Soft;notice.Text=text;tip.SetToolTip(notice,text);
        }
        void Log(string text,string path=null){
            if(results.Items.Count>=180)results.Items.RemoveAt(0);
            int index=results.Items.Add(new Result{Text=text,FilePath=path});
            results.TopIndex=Math.Max(0,index-Math.Max(1,results.ClientSize.Height/results.ItemHeight)+1);
        }
        Button Make(string name,string label,Action act,bool primary=false){
            var b=new ChatButton{Text=label,Name=name,AccessibleName=label,BackColor=primary?Accent:ButtonFill,ForeColor=primary?Base:Light,
                Font=strong,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,UseVisualStyleBackColor=false,UseMnemonic=false};
            b.FlatAppearance.BorderSize=0;
            b.Click+=(s,e)=>{try{act();}catch(Exception ex){Report(Error(ex),true);}};
            Controls.Add(b);return b;
        }
        internal LocalCommands():this(null){}
        internal LocalCommands(Func<string,int,string> voiceAction){
            VoiceAction=voiceAction;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
            using(var g=CreateGraphics())zoom=Math.Max(1f,g.DpiX/96f);
            regular=new Font("Segoe UI",13.5f*zoom,FontStyle.Regular,GraphicsUnit.Pixel);
            small=new Font("Segoe UI",12.5f*zoom,FontStyle.Regular,GraphicsUnit.Pixel);
            strong=new Font("Segoe UI Semibold",12.5f*zoom,FontStyle.Regular,GraphicsUnit.Pixel);
            BackColor=Base;ForeColor=Light;Font=regular;Dock=DockStyle.Fill;
            Name="LocalCommands";AccessibleName="Local commands";AutoScroll=true;
            AutoScrollMinSize=new Size(S(520),S(390));
            foreach(var label in new[]{hint,notice,scopeLabel,empty}){
                label.AutoSize=false;label.UseMnemonic=false;label.AutoEllipsis=true;label.ForeColor=Soft;label.Font=small;
                label.TextAlign=ContentAlignment.MiddleLeft;Controls.Add(label);
            }
            saved.Name="Workflows";saved.AccessibleName="Named workflows";saved.BackColor=Surface;saved.ForeColor=Light;
            saved.DropDownStyle=ComboBoxStyle.DropDownList;saved.Font=regular;
            saved.SelectionChangeCommitted+=(s,e)=>{if(!loading && !Running && !teaching)LoadSelected();};
            Controls.Add(saved);
            create=Make("NewQueue","New",NewQueue);
            save=Make("SaveQueue","Save",SaveQueue);
            forget=Make("DeleteQueue","Delete",DeleteQueue);forget.ForeColor=Danger;
            teach=Make("TeachQueue","Teach",ToggleTeacher);
            editor.Name="LocalCommandInput";editor.AccessibleName="Local command queue";
            editor.AcceptsReturn=true;editor.Multiline=true;editor.MaxLength=LocalParser.MaxLength;
            editor.TextAlign=HorizontalAlignment.Left;editor.WordWrap=false;
            editor.ScrollBars=ScrollBars.None;editor.BackColor=Surface;editor.ForeColor=Light;editor.BorderStyle=BorderStyle.None;
            editor.GotFocus+=(s,e)=>Invalidate();editor.LostFocus+=(s,e)=>Invalidate();
            editor.Font=regular;editor.TabIndex=0;
            editor.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter && e.Control){e.SuppressKeyPress=true;RunQueue();}};
            editor.TextChanged+=(s,e)=>{
                var lines=editor.Lines;
                var bars=lines.Length>4 || lines.Any(a=>a.Length>=63)?ScrollBars.Both:ScrollBars.None;
                if(editor.ScrollBars!=bars)editor.ScrollBars=bars;
                Sync();
            };
            Controls.Add(editor);
            run=Make("RunLocal","Run",RunQueue,true);
            stop=Make("CancelLocal","Stop",Cancel);stop.ForeColor=Danger;
            ChatStyle.Menu(menu);menu.ShowImageMargin=false;
            examples=Make("Examples","Examples",()=>menu.Show(examples,new Point(0,examples.Height)));
            folder=Make("SearchScope","Find in…",PickFolder);
            reveal=Make("RevealFolder","Show folder",Reveal);
            results.BackColor=Surface;results.ForeColor=Light;results.Font=small;
            results.BorderStyle=BorderStyle.None;results.IntegralHeight=false;results.Name="LocalResults";results.AccessibleName="Local results";
            results.HorizontalScrollbar=true;results.SelectionMode=SelectionMode.One;
            results.SelectedIndexChanged+=(s,e)=>Sync();
            results.DoubleClick+=(s,e)=>{if(reveal.Enabled)reveal.PerformClick();};
            Controls.Add(results);
            empty.BackColor=Surface;
            empty.Text="Try a local command\r\n\r\nOpen calculator     ·     Open downloads     ·     Find invoice in Documents\r\n"+
                "Volume 40%     ·     Mute voice     ·     Replay     ·     Stop speech\r\n"+
                "Time     ·     Date     ·     Timer 10 minutes     ·     Wait 5 seconds";
            empty.TextAlign=ContentAlignment.MiddleCenter;
            empty.BringToFront();
            AddExamples("Open","Open Notepad","Open Calculator","Open Paint","Open File Explorer","Open Documents","Open Downloads","Open Desktop","Open Pictures","Open Music","Open Videos");
            AddExamples("Find files","Find report","Find .pdf in Documents","Find .png in Downloads");
            AddExamples("Voice","Volume 40%","Mute voice","Unmute voice","Replay","Stop speech");
            AddExamples("Time","Time","Date","Timer 5 minutes","Wait 3 seconds");
            tip.SetToolTip(teach,"Teach records only the local commands you run here. Finish to review before saving.");
            tip.SetToolTip(folder,"Select a folder to search by filename. A named folder in the command overrides this choice.");
            tip.SetToolTip(editor,"One command per line. Review all steps and press Ctrl+Enter to run.");
            Resize+=(s,e)=>LayoutPanel();LayoutPanel();RefreshSaved();
            Report(storeOK?"Try an example or select a saved workflow.":"Could not load saved workflows.",!storeOK);
        }
        void LayoutPanel(){
            int w=Math.Max(S(520),ClientSize.Width)-S(8),h=Math.Max(S(390),ClientSize.Height);
            int x=S(1),r=x+w;
            saved.SetBounds(x,S(5),w-S(284),S(32));
            create.SetBounds(r-S(276),S(5),S(64),S(32));save.SetBounds(r-S(206),S(5),S(59),S(32));
            forget.SetBounds(r-S(141),S(5),S(67),S(32));teach.SetBounds(r-S(68),S(5),S(68),S(32));
            hint.SetBounds(x,S(44),w,S(23));
            int editHeight=Math.Min(S(160),S(90)+Math.Max(0,(h-S(410))/3));
            editor.SetBounds(x+S(12),S(81),w-S(24),editHeight);
            int y=editor.Bottom+S(20);
            run.SetBounds(x,y,S(88),S(32));stop.SetBounds(x+S(95),y,S(65),S(32));examples.SetBounds(x+S(167),y,S(86),S(32));
            folder.SetBounds(x+S(265),y,S(73),S(32));scopeLabel.SetBounds(x+S(347),y,w-S(347),S(32));
            notice.SetBounds(x,y+S(39),w-S(110),S(27));reveal.SetBounds(r-S(99),y+S(39),S(99),S(27));
            results.SetBounds(x+S(12),y+S(83),w-S(24),h-y-S(98));empty.Bounds=results.Bounds;
            Invalidate();
        }
        static void Field(Graphics g,Rectangle rect,int radius,bool focused){
            if(rect.Width<2 || rect.Height<2)return;
            using(var path=ChatStyle.Round(rect,radius)){
                using(var brush=new SolidBrush(Surface))g.FillPath(brush,path);
                if(focused)using(var pen=new Pen(Color.FromArgb(94,94,97)))g.DrawPath(pen,path);
            }
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(editor==null || results==null || zoom<=0)return;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            Field(e.Graphics,Rectangle.Inflate(editor.Bounds,S(12),S(10)),S(12),editor.Focused);
            Field(e.Graphics,Rectangle.Inflate(results.Bounds,S(12),S(10)),S(12),false);
        }
        void AddExamples(string heading,params string[] samples){
            var group=new ToolStripMenuItem(heading){ForeColor=Light};menu.Items.Add(group);
            group.DropDown.Renderer=menu.Renderer;group.DropDown.BackColor=Surface;
            group.DropDown.ForeColor=Light;group.DropDown.Font=regular;
            var dropdown=group.DropDown as ToolStripDropDownMenu;if(dropdown!=null)dropdown.ShowImageMargin=false;
            foreach(string sample in samples){
                string value=sample;
                group.DropDownItems.Add(value,null,(s,e)=>{
                    if(Running || Private)return;
                    string draft=editor.Text.TrimEnd();
                    editor.Text=(draft.Length==0 || teaching?"":draft+Environment.NewLine)+value;
                    FocusCommand();
                }).ForeColor=Light;
            }
        }
        internal void FocusCommand(){
            editor.Focus();editor.SelectionStart=editor.TextLength;editor.SelectionLength=0;editor.ScrollToCaret();
        }
        internal void SetDraft(string text){
            if(Running || teaching || Private)return;
            saved.SelectedIndex=0;scope="";editor.Text=text??"";Sync();FocusCommand();
        }
        internal bool ImportSelected(string text){
            if(Running || teaching || Private || Paused){Report("Finish or resume local work before loading a selection.");return false;}
            var steps=LocalParser.Plan(text);
            if(editor.TextLength>0 && !Confirm("Replace the current local draft with the selected commands?"))return false;
            if(Running || teaching || Private || Paused)return false;
            SetDraft(String.Join(Environment.NewLine,steps.Select(step=>step.Original)));
            results.Items.Clear();Report("Review the selected steps. Only Run will execute them.");return true;
        }
        internal void RefreshSaved(){
            if(Running || teaching)return;
            try{
                string data=Vault.Read("workflows");
                var list=String.IsNullOrWhiteSpace(data)?new List<Workflow>():json.Deserialize<List<Workflow>>(data);
                if(list==null || list.Count>30 || list.Any(w=>w==null || !ValidName(w.Name) ||
                    String.IsNullOrWhiteSpace(w.Text) || w.Text.Length>LocalParser.MaxLength || (w.Scope??"").Length>260))
                    throw new InvalidDataException();
                workflows=list;storeOK=true;
            }catch(Exception){workflows.Clear();storeOK=false;}
            SetOptions(null);
        }
        static bool ValidName(string name){return !String.IsNullOrWhiteSpace(name) && name.Length<=48 && !name.Any(Char.IsControl);}
        void SetOptions(Workflow selected){
            loading=true;
            try{
                saved.Items.Clear();saved.Items.Add("New local queue");
                foreach(var w in workflows.OrderBy(v=>v.Name,StringComparer.CurrentCultureIgnoreCase))saved.Items.Add(w);
                saved.SelectedIndex=selected==null?0:saved.Items.IndexOf(selected);
            }finally{loading=false;}
            Sync();
        }
        void LoadSelected(){
            var item=saved.SelectedItem as Workflow;
            if(Private){Report("Switch off privacy mode to use local commands.",true);return;}
            if(item==null){NewQueue();return;}
            editor.Text=item.Text;scope=item.Scope??"";results.Items.Clear();Sync();
            Report("Review the steps, then choose Run.");
        }
        void NewQueue(){
            if(Running)return;
            if(teaching){teaching=false;recorded.Clear();editor.Text=beforeText;scope=beforeScope;Report("Teaching canceled.");}
            else{saved.SelectedIndex=0;editor.Clear();scope="";Report("Ready for a local command.");}
            beforeText=beforeScope="";results.Items.Clear();Sync();FocusCommand();
        }
        void ToggleTeacher(){
            if(Running || Private)return;
            if(teaching){
                if(recorded.Count==0){NewQueue();return;}
                teaching=false;saved.SelectedIndex=0;editor.Text=String.Join(Environment.NewLine,recorded);
                recorded.Clear();beforeText=beforeScope="";
                Report("Review or edit the steps. Choose Save to keep them.");
            }else{
                beforeText=editor.Text;beforeScope=scope;editor.Clear();teaching=true;recorded.Clear();
                results.Items.Clear();Report("Only successful commands run here are collected.");
            }
            Sync();FocusCommand();
        }
        void Sync(){
            if(loading || IsDisposed || Disposing || run==null || reveal==null)return;
            saved.Enabled=!Running && !teaching;
            save.Enabled=storeOK && !Running && !teaching && editor.TextLength>0;
            forget.Enabled=storeOK && saved.SelectedIndex>0 && !Running && !teaching;
            create.Enabled=teach.Enabled=examples.Enabled=!Running;
            folder.Enabled=!Running && (!teaching || recorded.Count==0);
            editor.ReadOnly=Running;run.Enabled=!Running && !String.IsNullOrWhiteSpace(editor.Text);
            stop.Enabled=Running;reveal.Enabled=!Running && results.SelectedItem is Result && ((Result)results.SelectedItem).FilePath!=null;
            teach.Text=teaching?"Finish":"Teach";create.Text=teaching?"Cancel":"New";
            teach.BackColor=teaching?Accent:ButtonFill;teach.ForeColor=teaching?Base:Light;
            hint.Text=teaching?"Teaching · "+recorded.Count+" learned   /   Run one command at a time, then Finish.":
                "One local command per line. Press Ctrl + Enter to run in order.";
            scopeLabel.Text=String.IsNullOrEmpty(scope)?"Downloads":Path.GetFileName(scope);
            tip.SetToolTip(scopeLabel,String.IsNullOrEmpty(scope)?"Downloads":scope);
            empty.Visible=results.Items.Count==0;results.Visible=results.Items.Count!=0;
        }
        bool Confirm(string text){
            return MessageBox.Show(this,text,"Local commands",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2)==DialogResult.Yes;
        }
        string AskName(string current){
            using(var dialog=new Form{Text="Save quick command",StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.None,
                ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false,BackColor=Base,ForeColor=Light,Font=regular,AutoScaleMode=AutoScaleMode.None,ClientSize=new Size(S(390),S(192))}){
                var heading=new Label{Text="Save quick command",ForeColor=Light,Font=strong,TextAlign=ContentAlignment.MiddleLeft,
                    Bounds=new Rectangle(S(20),S(8),S(270),S(27))};
                var label=new Label{Text="Give these steps a name to reuse them on this PC.",ForeColor=Soft,Font=small,
                    Bounds=new Rectangle(S(20),S(47),S(350),S(23))};
                var name=new TextBox{Text=current,MaxLength=48,AccessibleName="Quick command name",BackColor=Surface,ForeColor=Light,BorderStyle=BorderStyle.None,
                    Bounds=new Rectangle(S(32),S(85),S(326),S(24))};
                dialog.Paint+=(s,e)=>{e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                    Field(e.Graphics,new Rectangle(S(20),S(76),S(350),S(38)),S(11),true);};
                var saveName=new ChatButton{Text="Save",DialogResult=DialogResult.OK,BackColor=Accent,ForeColor=Base,FlatStyle=FlatStyle.Flat,
                    Font=strong,Cursor=Cursors.Hand,Bounds=new Rectangle(S(280),S(138),S(90),S(34))};
                var cancelName=new ChatButton{Text="Cancel",DialogResult=DialogResult.Cancel,BackColor=ButtonFill,ForeColor=Light,FlatStyle=FlatStyle.Flat,
                    Font=strong,Cursor=Cursors.Hand,Bounds=new Rectangle(S(180),S(138),S(90),S(34))};
                dialog.Controls.AddRange(new Control[]{name,heading,label,saveName,cancelName});dialog.AcceptButton=saveName;dialog.CancelButton=cancelName;
                ChatStyle.Window(dialog);dialog.ActiveControl=name;
                return dialog.ShowDialog(this)==DialogResult.OK?name.Text.Trim():null;
            }
        }
        void Store(List<Workflow> next,Workflow select){
            if(Private || !storeOK)throw new InvalidOperationException("Saving is currently unavailable.");
            Vault.Write("workflows",json.Serialize(next));workflows=next;SetOptions(select);
        }
        void SaveQueue(){
            if(Private || teaching || Running || !storeOK)return;
            var plan=LocalParser.Plan(editor.Text);
            bool custom=scope.Length>0 && plan.Any(step=>step.Kind==LocalKind.Find && step.Action.Length==0);
            if(custom){LocalFiles.CheckFolder(scope,DenyPath);if(!Confirm("Include the selected search folder with these saved steps?"))return;}
            var selected=saved.SelectedItem as Workflow;
            string name=AskName(selected==null?"":selected.Name);
            if(name==null)return;
            if(!ValidName(name)){Report("Give your quick command a name.",true);return;}
            var prior=workflows.Find(w=>String.Equals(name,w.Name,StringComparison.OrdinalIgnoreCase));
            if(prior!=null && !Confirm("Replace the saved steps for “"+prior.Name+"”?"))return;
            if(prior==null && workflows.Count>=30){Report("Delete an unused workflow before adding another.",true);return;}
            var updated=new Workflow{Name=name,Text=String.Join(Environment.NewLine,plan.Select(s=>s.Original)),Scope=custom?scope:""};
            var next=new List<Workflow>(workflows);next.Remove(prior);next.Add(updated);
            Store(next,updated);Report("Saved on this PC. Select the name to review and run.");
        }
        void DeleteQueue(){
            var selected=saved.SelectedItem as Workflow;
            if(selected==null || Private || Running || !Confirm("Delete the saved workflow “"+selected.Name+"”?"))return;
            var next=new List<Workflow>(workflows);next.Remove(selected);
            Store(next,null);NewQueue();Report("Saved workflow deleted.");
        }
        void PickFolder(){
            if(Running || Private)return;
            using(var picker=new FolderBrowserDialog{Description="Choose a local folder for filename searches",ShowNewFolderButton=false}){
                if(picker.ShowDialog(this)!=DialogResult.OK || Private)return;
                scope=LocalFiles.CheckFolder(picker.SelectedPath,DenyPath);
                results.Items.Clear();Sync();Report("Search folder changed. Choose New to reset.");
            }
        }
        void Reveal(){
            if(Private || Paused || Running)return;
            var item=results.SelectedItem as Result;
            if(item==null || item.FilePath==null || (DenyPath!=null && DenyPath(item.FilePath)))return;
            var info=LocalFiles.LaunchInfo("File Explorer",Path.GetDirectoryName(item.FilePath),DenyPath);
            if(Private || Paused)return;
            VerifyTarget(info);
            using(var p=Process.Start(info))Report(p==null?"Could not start Explorer.":"Requested the containing folder.",p==null);
        }
        static void VerifyTarget(ProcessStartInfo info){
            string exe=Path.GetFileNameWithoutExtension(info.FileName);
            if(DesktopData.AppDenied(exe) || (exe=="calc" && (DesktopData.AppDenied("calculator") || DesktopData.AppDenied("calculatorapp"))))
                throw new InvalidOperationException("That application is protected.");
        }
        internal void Cancel(){
            if(cancellation!=null)cancellation.Cancel();
            if(Private && !IsDisposed && !Disposing){
                recorded.Clear();teaching=false;editor.Clear();results.Items.Clear();
                beforeText=beforeScope=scope="";saved.SelectedIndex=0;Sync();
                Report("Privacy mode is on. Local actions are blocked.");
            }
        }
        void Guard(CancellationToken token){
            token.ThrowIfCancellationRequested();
            if(IsDisposed || Disposing || Private)throw new OperationCanceledException();
        }
        async Task Gate(CancellationToken token){
            Guard(token);
            if(!Paused)return;
            Report("Queue paused. Resume when you are ready.");
            while(Paused){await Task.Delay(120,token);Guard(token);}
            Report("Queue resumed.");
        }
        async Task Delay(int ms,CancellationToken token){
            while(ms>0){
                await Gate(token);
                int part=Math.Min(ms,125);await Task.Delay(part,token);ms-=part;
            }
            await Gate(token);
        }
        async Task<LocalMatches> Search(string root,string term,CancellationToken token){
            int attempts=0;
            while(true){
                await Gate(token);attempts++;
                int delay;
                try{
                    using(var gate=new ManualResetEventSlim(true))
                    using(var local=CancellationTokenSource.CreateLinkedTokenSource(token)){
                        var scan=Task.Run(()=>LocalFiles.Search(root,term,DenyPath,local.Token,gate));
                        while(!scan.IsCompleted){
                            await Task.WhenAny(scan,Task.Delay(100));
                            if(IsDisposed || Disposing || Private || token.IsCancellationRequested){local.Cancel();gate.Set();break;}
                            if(Paused){gate.Reset();Report("Search paused. Resume when you are ready.");}
                            else gate.Set();
                        }
                        var matches=await scan;await Gate(token);
                        return matches;
                    }
                }catch(IOException ex){
                    int code=ex.HResult&65535;
                    if(!TaskGuard.RetryAllowed(true,code==32 || code==33,attempts,out delay))throw;
                }
                await Delay(delay,token);
            }
        }
        async Task<string> Step(LocalStep step,CancellationToken token){
            await Gate(token);
            switch(step.Kind){
                case LocalKind.Clock:return DateTime.Now.ToString(step.Action=="date"?"D":"T",CultureInfo.CurrentCulture);
                case LocalKind.Wait:
                    string duration=step.Value+(step.Value==1?" second":" seconds");
                    Report("Waiting "+duration+". Use Stop to cancel.");
                    Waiting=true;
                    try{await Delay(step.Value*1000,token);return "Waited "+duration;}
                    finally{Waiting=false;}
                case LocalKind.Voice:
                    if(VoiceAction==null)throw new InvalidOperationException("Voice controls are unavailable.");
                    var result=VoiceAction(step.Action,step.Value);
                    if(String.IsNullOrEmpty(result))throw new InvalidOperationException("Action could not be confirmed.");
                    return result;
                case LocalKind.Find:
                    string root=step.Action.Length>0?LocalFiles.Special(step.Action):scope.Length>0?scope:LocalFiles.Special("downloads");
                    var matches=await Search(root,step.Query,token);await Gate(token);
                    int count=0;
                    foreach(var path in matches.Paths){
                        if(DenyPath!=null && DenyPath(path))continue;
                        count++;Log(Path.GetFileName(path)+"    ·    "+Path.GetDirectoryName(path),path);
                    }
                    if(count==0)throw new InvalidOperationException(matches.Limited?"No matches in the folders checked.":"No matching files found.");
                    return count+(count==1?" matching file":" matching files")+(matches.Limited?" · Partial search":"");
                case LocalKind.App:case LocalKind.Folder:
                    string target=step.Kind==LocalKind.Folder?LocalFiles.Special(step.Action):null;
                    if(step.Kind==LocalKind.Folder && String.IsNullOrEmpty(target))throw new InvalidOperationException("Folder unavailable.");
                    var info=LocalFiles.LaunchInfo(target==null?step.Action:"File Explorer",target,DenyPath);
                    await Gate(token);
                    VerifyTarget(info);
                    if(target!=null)LocalFiles.CheckFolder(target,DenyPath);
                    using(var app=Process.Start(info)){
                        if(app==null)throw new InvalidOperationException("Windows could not start that app.");
                        await Task.Delay(220,token);
                        if(app.HasExited && app.ExitCode!=0)throw new InvalidOperationException("Windows reported an unsuccessful launch.");
                        return "Windows accepted the launch of "+step.Action+".";
                    }
                default:throw new InvalidOperationException("Unknown action.");
            }
        }
        async void RunQueue(){
            if(Running || IsDisposed)return;
            if(Private){Report("Local commands are blocked by privacy settings.",true);return;}
            if(Paused){Report("Resume before starting another queue.",true);return;}
            List<LocalStep> plan;
            try{
                plan=LocalParser.Plan(editor.Text);
                if(teaching){
                    if(plan.Count!=1)throw new InvalidOperationException("Teach one command at a time.");
                    LocalParser.Plan(String.Join(Environment.NewLine,recorded.Concat(new[]{plan[0].Original})));
                }
            }catch(Exception ex){Report(Error(ex),true);return;}
            if(!teaching)results.Items.Clear();
            int step=0;
            Running=true;cancellation=new CancellationTokenSource();Sync();
            var token=cancellation.Token;
            try{
                if(QueueStarted!=null)QueueStarted();
                foreach(var action in plan){
                    step++;await Gate(token);
                    string summary="Local step "+step+" of "+plan.Count;
                    Report(summary);if(StatusChanged!=null)StatusChanged(summary);
                    string answer=await Step(action,token);
                    Guard(token);
                    Log((teaching?recorded.Count+1:step)+"    "+answer);Sync();
                    if(teaching){recorded.Add(action.Original);editor.Clear();}
                    if(step<plan.Count)await Delay(220,token);
                }
                Report(teaching?"Learned. Enter another step or choose Finish.":"Completed "+step+(step==1?" step.":" steps."));
            }catch(Exception ex){
                if(!IsDisposed && !Disposing){
                    if(Private)Cancel();
                    else Report("Step "+step+" · "+Error(ex),true);
                }
            }finally{
                Running=false;cancellation.Dispose();cancellation=null;
                if(!IsDisposed && !Disposing){
                    Sync();
                    if(QueueFinished!=null)QueueFinished();
                    if(teaching && !Private && ContainsFocus)FocusCommand();
                }
            }
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
            if(Running && keyData==Keys.Escape){Cancel();return true;}
            return base.ProcessCmdKey(ref msg,keyData);
        }
        protected override void Dispose(bool disposing){
            if(disposing){
                if(cancellation!=null)cancellation.Cancel();
                menu.Dispose();tip.Dispose();
            }
            base.Dispose(disposing);
            if(disposing){regular.Dispose();small.Dispose();strong.Dispose();}
        }
    }
}
