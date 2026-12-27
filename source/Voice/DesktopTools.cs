using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Windows.Forms;

namespace SkyVoice {
    internal sealed class DesktopTools:Form {
        readonly DesktopData data;
        readonly TaskGuard guard;
        readonly float scale;
        readonly Color bg=ChatStyle.Base,surface=ChatStyle.Well,paper=ChatStyle.White,dim=ChatStyle.Muted;
        readonly Panel side=new Panel{BackColor=ChatStyle.Side};
        readonly List<Control> pages=new List<Control>();
        readonly List<Button> nav=new List<Button>();
        internal readonly LocalCommands Commands;
        internal readonly ProtectedFiles Files;
        internal event Action ClosedByUser,StopRequested,ResumeRequested,AreaRequested;
        internal bool AllowExit;
        Label headline,status,app,session,activity,idle,unknown,native,taskInfo,elapsedLabel,stats;
        TextBox correction,manual,output,query,appName;
        ListBox tasks,rules,exclusions;
        CheckBox all,summary,hand,stop;
        Button hold,privateMode,watches,stopTask;
        ChatButton fold;
        Label brand;
        bool compact;
        int Offset{get{return compact?134:0;}}
        string selection="";
        int tab;
        bool switching,privateState;
        readonly ToolTip tips=new ToolTip();
        int S(int v){return (int)Math.Round(v*scale);}
        Rectangle R(int x,int y,int w,int h){return new Rectangle(S(x),S(y),S(w),S(h));}
        Font Face(int size,bool bold=false){return new Font(bold?"Segoe UI Semibold":"Segoe UI",size*scale,FontStyle.Regular,GraphicsUnit.Pixel);}
        Label LabelAt(Control parent,string text,int x,int y,int w,int h,int font=13,bool bold=false){
            var l=new Label{Text=text,AutoSize=false,TextAlign=ContentAlignment.MiddleLeft,ForeColor=bold?paper:dim,Font=Face(font,bold),
                Bounds=R(x,y,w,h),BackColor=Color.Transparent,UseMnemonic=false,AutoEllipsis=true};
            parent.Controls.Add(l);return l;
        }
        Button Btn(Control parent,string text,int x,int y,int w,Action action,bool accent=false,int h=34){
            var btn=new ChatButton{Text=text,AccessibleName=text,BackColor=accent?paper:ChatStyle.Line,ForeColor=accent?bg:paper,
                Font=Face(13,true),Bounds=R(x,y,w,h)};
            btn.Click+=(s,e)=>Run(action);parent.Controls.Add(btn);return btn;
        }
        void Run(Action action){
            try{action();}
            catch(Exception){Notice("That action could not finish. Check the selection or permissions and retry.");}
        }
        internal void Notice(string text){if(status!=null && !IsDisposed && status.Text!=text){status.Text=text;tips.SetToolTip(status,text);}}
        Panel Well(Control p,int x,int y,int w,int h){
            var shell=new ChatSurface{BackColor=surface,Bounds=R(x,y,w,h),Radius=S(11)};
            p.Controls.Add(shell);return shell;
        }
        TextBox Box(Control p,string name,int x,int y,int w,int h,bool multi=false){
            var shell=Well(p,x,y,w,h);
            var box=new TextBox{AccessibleName=name,BackColor=surface,ForeColor=paper,Font=Face(14),
                BorderStyle=BorderStyle.None,Multiline=multi,ScrollBars=ScrollBars.None,MaxLength=multi?1600:240};
            shell.Controls.Add(box);
            box.Bounds=multi?R(11,8,w-22,h-16):new Rectangle(S(11),(shell.Height-box.PreferredHeight)/2,S(w-22),box.PreferredHeight);
            shell.Click+=(s,e)=>box.Focus();return box;
        }
        ListBox List(Control p,string name,int x,int y,int w,int h){
            var shell=Well(p,x,y,w,h);
            var list=new ListBox{AccessibleName=name,IntegralHeight=false,Bounds=R(7,6,w-14,h-12),BackColor=surface,ForeColor=paper,
                Font=Face(13),BorderStyle=BorderStyle.None,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=S(31)};
            list.DrawItem+=(s,e)=>{
                if(e.Index<0 || e.Index>=list.Items.Count)return;
                bool active=(e.State&DrawItemState.Selected)!=0;
                var r=e.Bounds;r.Inflate(0,-1);
                using(var path=ChatStyle.Round(r,S(7)))using(var fill=new SolidBrush(active?Color.FromArgb(56,56,59):surface)){
                    e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;e.Graphics.FillPath(fill,path);
                }
                r.Inflate(-S(8),0);
                TextRenderer.DrawText(e.Graphics,list.Items[e.Index].ToString(),list.Font,r,paper,TextFormatFlags.VerticalCenter|
                    TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
            };
            list.SelectedIndexChanged+=(s,e)=>tips.SetToolTip(list,list.SelectedItem==null?"":list.SelectedItem.ToString());
            shell.Controls.Add(list);return list;
        }
        CheckBox Option(Control p,string text,int y,bool value,Action<bool> set){
            var b=new ChatSwitch{Text=text,Bounds=R(0,y,582,26),Font=Face(13),ForeColor=paper,Checked=value,AutoSize=false,UseMnemonic=false};
            b.CheckedChanged+=(s,e)=>{if(!switching){set(b.Checked);data.Save();}};p.Controls.Add(b);return b;
        }
        Panel Page(string name){
            int index=pages.Count;
            var pnl=new Panel{Bounds=R(221,74,588,436),BackColor=bg,Visible=false,Name="Tab"+index};
            var b=(ChatButton)Btn(side,name,9,70+index*39,173,()=>ShowPage(index),false,36);
            b.Glyph=name;b.Sidebar=true;b.Font=Face(14);
            nav.Add(b);Controls.Add(pnl);pages.Add(pnl);return pnl;
        }
        void Title(Control p,string title,string detail){
            LabelAt(p,title,0,0,584,29,18,true);LabelAt(p,detail,0,31,584,40);
        }
        internal DesktopTools(DesktopData model,TaskGuard interlock,Func<string,int,string> voice){
            data=model;guard=interlock;
            Text="Skyweave Tools";Name="SkydiveTools";StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;MaximizeBox=false;
            BackColor=bg;ForeColor=paper;DoubleBuffered=true;
            using(var g=CreateGraphics())scale=Math.Max(1f,g.DpiX/96f);
            Font=Face(13);Icon=Art.Tray(true);ClientSize=new Size(S(836),S(568));
            side.Bounds=R(1,1,191,566);Controls.Add(side);
            side.Paint+=(s,e)=>{
                using(var pen=new Pen(ChatStyle.Line))e.Graphics.DrawLine(pen,S(17),S(456),side.Width-S(17),S(456));
            };
            brand=LabelAt(side,"Skyweave",19,13,121,33,19,true);
            fold=(ChatButton)Btn(side,"",144,13,34,()=>Sidebar(!compact,true),false,34);
            fold.Glyph="sidebar";fold.BackColor=ChatStyle.Side;fold.ForeColor=dim;
            headline=LabelAt(this,"Overview",221,12,310,39,21,true);
            hold=Btn(this,"Pause",542,15,92,()=>{if(guard.Paused){if(ResumeRequested!=null)ResumeRequested();}else guard.Pause();},false,32);
            ((ChatButton)hold).Glyph="pause";
            stopTask=Btn(this,"Stop task",642,15,106,()=>{if(StopRequested!=null)StopRequested();},false,32);
            ((ChatButton)stopTask).Glyph="stop";
            status=LabelAt(this,"Ready",221,518,585,38,12);
            privateMode=Btn(side,"Privacy off",9,509,173,()=>{data.Private=!data.Private;data.Notify();Sync();},false,37);
            ((ChatButton)privateMode).Glyph="Private";((ChatButton)privateMode).Sidebar=true;privateMode.BackColor=ChatStyle.Side;privateMode.Font=Face(14);
            tips.SetToolTip(privateMode,"Pause local capture, speech, commands and backup scans for this session.");
            BuildHome(Page("Overview"));
            var local=Page("Local commands");
            Commands=new LocalCommands(voice){Dock=DockStyle.Fill};
            local.Controls.Add(Commands);
            BuildMemory(Page("Memory"));
            BuildRecovery(Page("Recovery"));
            BuildSelection(Page("Selection"));
            var filePage=Page("Protected files");
            Files=new ProtectedFiles(){Dock=DockStyle.Fill};filePage.Controls.Add(Files);
            BuildSafety(Page("Privacy & safety"));
            watches=Btn(side,"Open watches",9,469,173,()=>OpenWatches(),false,37);
            ((ChatButton)watches).Sidebar=true;((ChatButton)watches).Glyph="Open watches";watches.BackColor=ChatStyle.Side;watches.Font=Face(14);
            ChatStyle.Window(this);
            Sidebar(data.Values.CompactSidebar,false);
            data.Changed+=Changed;
            ShowPage(0);Changed();
        }
        internal void Sidebar(bool value,bool remember){
            SuspendLayout();side.SuspendLayout();
            compact=value;
            ClientSize=new Size(S(836-Offset),S(568));
            side.Width=S(191-Offset);brand.Visible=!compact;
            fold.Left=S(compact?12:144);fold.AccessibleName=compact?"Expand sidebar":"Collapse sidebar";
            tips.SetToolTip(fold,fold.AccessibleName);
            foreach(Button button in nav.Concat(new[]{watches,privateMode})){
                button.Width=S(173-Offset);
                button.Text=compact?"":button.AccessibleName;
                tips.SetToolTip(button,compact?button.AccessibleName:"");
            }
            headline.Left=status.Left=S(221-Offset);
            hold.Left=S(542-Offset);stopTask.Left=S(642-Offset);
            foreach(var page in pages)page.Left=S(221-Offset);
            side.ResumeLayout();ResumeLayout();Invalidate(true);
            if(remember){
                var area=Screen.FromControl(this).WorkingArea;
                if(Right>area.Right)Left=Math.Max(area.Left,area.Right-Width);
                data.Values.CompactSidebar=compact;data.Save();
            }
        }
        void BuildHome(Control p){
            session=LabelAt(p,"Local tools only",0,0,584,32,16,true);
            app=LabelAt(p,"",0,32,584,28);
            elapsedLabel=LabelAt(p,"Session time",0,70,584,21,12);elapsedLabel.ForeColor=dim;
            activity=Metric(p,0,"Active work");idle=Metric(p,198,"Confirmed idle");unknown=Metric(p,396,"Other time");
            stats=LabelAt(p,"",0,196,580,29);
            LabelAt(p,"Session estimates only. Plan usage and billing are separate.",0,223,582,41,12);
            Btn(p,"Run local commands",0,274,182,()=>ShowPage(1),true);
            Btn(p,"Resume a task",192,274,173,()=>ShowPage(3));
            Btn(p,"Start a watch",375,274,204,()=>OpenWatches());
            native=LabelAt(p,"",0,319,580,61,13);
            LabelAt(p,"Ctrl + Alt + Shift + L   Tools       ·       Ctrl + Alt + Shift + X   Stop task",0,387,580,38,12,true);
        }
        Label Metric(Control p,int x,string name){
            var card=new ChatSurface{BackColor=surface,Bounds=R(x,100,184,90),Radius=S(12)};
            p.Controls.Add(card);LabelAt(card,name,14,8,156,26,13);
            return LabelAt(card,"00:00",14,32,164,48,23,true);
        }
        void BuildMemory(Control p){
            Title(p,"Preferences and corrections","Write a rule you want to reuse. Rules stay on this PC and can be included in a handoff after you review them.");
            correction=Box(p,"Preference or correction",0,81,580,70,true);
            correction.MaxLength=240;
            all=new ChatSwitch{Text="Use for all apps",Checked=true,Font=Face(13),Bounds=R(0,163,420,32),ForeColor=paper};
            p.Controls.Add(all);
            Btn(p,"Remember",449,160,131,()=>SaveRule(),true);
            rules=List(p,"Saved rules",0,207,580,153);
            rules.SelectedIndexChanged+=(s,e)=>{var r=rules.SelectedItem as Rule;if(!switching && !data.Blocked && tab==2 && r!=null)Notice(r.Text);};
            Btn(p,"Preview handoff",0,376,155,()=>Brief(null,"Use my saved preferences for this task."));
            Btn(p,"Edit",342,376,104,()=>{var r=rules.SelectedItem as Rule;if(r!=null){correction.Text=r.Text;all.Checked=r.App=="";correction.Tag=r;correction.Focus();}});
            Btn(p,"Forget rule",455,376,125,()=>{var r=rules.SelectedItem as Rule;if(r!=null){data.Values.Lessons.Remove(r);correction.Clear();correction.Tag=null;data.Save();}});
        }
        void SaveRule(){
            if(!CanUse())return;
            string text=correction.Text.Trim();
            if(text.Length<2 || DesktopData.Brief(text)==""){Notice("Write a short preference without credentials, addresses, code or links.");return;}
            var r=correction.Tag as Rule;
            string target=r!=null && r.App.Length>0?r.App:data.App;
            if(!all.Checked && target.Length==0){Notice("Focus the intended application first.");return;}
            if(r==null || !data.Values.Lessons.Contains(r)){
                if(data.Values.Lessons.Count>=50){Notice("Forget a preference before saving more.");return;}
                r=new Rule();data.Values.Lessons.Insert(0,r);
            }
            r.Text=text;r.App=all.Checked?"":target;correction.Clear();correction.Tag=null;
            data.Save();Notice("Saved locally. Preview the handoff to reuse it.");
        }
        void BuildRecovery(Control p){
            Title(p,"Recent checkpoints","An open checkpoint shows the first and latest update. Review it before continuing. Nothing is sent or repeated automatically.");
            tasks=List(p,"Saved tasks",0,75,580,124);
            taskInfo=LabelAt(p,"",0,205,580,76,13);
            tasks.SelectedIndexChanged+=(s,e)=>TaskSelected();
            Btn(p,"Prepare resume",0,291,152,()=>{var t=tasks.SelectedItem as Checkpoint;if(t!=null)Brief(t,"");},true);
            Btn(p,"Forget task",162,291,129,()=>{var t=tasks.SelectedItem as Checkpoint;if(t!=null){data.Values.Tasks.Remove(t);data.Save();}});
            Btn(p,"Clear all",470,291,110,()=>{
                if(data.Values.Tasks.Count>0 && MessageBox.Show(this,"Clear all saved task summaries on this PC?","Clear checkpoints",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes){
                    data.EndTask();data.Values.Tasks.Clear();data.Save();}});
            LabelAt(p,"Save a checkpoint manually",0,338,580,24,13,true);
            manual=Box(p,"New checkpoint",0,374,423,30);
            Btn(p,"Save checkpoint",435,369,145,()=>{
                if(!CanUse())return;
                if(DesktopData.Brief(manual.Text).Length==0){Notice("Enter a brief plain-language task without private details.");return;}
                data.Record(manual.Text,false,true);manual.Clear();Notice("Checkpoint saved.");});
        }
        void TaskSelected(){
            var t=tasks.SelectedItem as Checkpoint;
            taskInfo.Text=t==null?"No saved checkpoint selected.":t.Task+(t.Result==""?"":Environment.NewLine+"Last update — "+t.Result);
            tips.SetToolTip(taskInfo,taskInfo.Text);
        }
        void BuildSelection(Control p){
            Title(p,"Prepare a question or handoff","Select text in an app and press Ctrl + Alt + Shift + T. Use Ctrl + Alt + Shift + S to outline a region. Ask Skydive yourself after reviewing the context.");
            query=Box(p,"Your question",0,75,580,32);
            query.Text="Explain the selected content.";
            Btn(p,"Outline region",0,113,147,()=>{if(AreaRequested!=null)AreaRequested();});
            Btn(p,"Build question",158,113,158,()=>Brief(null,query.Text.Trim()+(selection.Length>0?"\r\nSelected content\r\n"+selection:"")),true);
            Btn(p,"Queue locally",327,113,135,()=>{
                if(!CanUse())return;
                try{
                    if(Commands.ImportSelected(selection.Length>0?selection:query.Text)){
                        ShowPage(1);Notice("Check these commands before running them.");
                    }else Notice("The local queue was left unchanged.");
                }catch(InvalidOperationException ex){Notice(ex.Message);}
            });
            Btn(p,"Clear",473,113,107,()=>{selection="";output.Clear();});
            output=Box(p,"Review the handoff before sharing",0,160,580,178,true);
            output.MaxLength=6000;
            Btn(p,"Copy for Skydive",0,351,161,()=>{
                if(!CanUse() || String.IsNullOrWhiteSpace(output.Text))return;
                Clipboard.SetText(output.Text);Notice("Copied to the Windows clipboard. Paste only into the intended Skydive session.");},true);
            LabelAt(p,"Copying replaces the clipboard. Nothing is submitted automatically.",172,345,411,50,12);
            LabelAt(p,"The draft clears when you close Tools or enter privacy mode.",0,400,580,22,12);
        }
        internal void SetSelection(string text){
            if(!CanUse())return;
            selection=text;Brief(null,query.Text.Trim()+(text.Length==0?"\r\nRefer to the highlighted text in the original app.":"\r\nSelected content\r\n"+text));
            if(text.Length==0)Notice("The app did not expose selected text. Check the selection before asking.");
        }
        internal void Brief(Checkpoint item,string request){
            if(!CanUse())return;
            if(item!=null)selection="";
            output.Text=data.Context(item,request);
            ShowPage(4);Notice("Local draft only. Review it before copying.");
        }
        void BuildSafety(Control p){
            Title(p,"Local safety controls","Exclusions apply to this companion. They cannot hide content from Skydive or other apps. Stop screen sharing in Skydive for private work.");
            summary=Option(p,"Save brief task summaries on this PC",74,data.Values.Summaries,v=>{data.Values.Summaries=v;if(!v)data.EndTask();});
            hand=Option(p,"Pause local workflows on keyboard activity",102,data.Values.Takeover,v=>{data.Values.Takeover=guard.TakeoverEnabled=v;});
            tips.SetToolTip(hand,"Mouse movements, clicks, scrolling and drags do not trigger a takeover pause.");
            stop=Option(p,"Request native Stop on keyboard takeover or stalled work",130,data.Values.NativeStop,v=>data.Values.NativeStop=v);
            tips.SetToolTip(stop,"Ends a native task only if the Stop control can be verified. Resume is manual.");
            LabelAt(p,"Exclude an app by process name or select a folder",0,165,580,27,13,true);
            appName=Box(p,"Process name, for example notepad",0,201,279,28);
            Btn(p,"Exclude app",291,196,123,()=>{
                string name=appName.Text.Trim();
                if(name.Length==0)name=data.App;
                if(name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))name=name.Substring(0,name.Length-4);
                if(!Regex.IsMatch(name,@"^[\p{L}\p{N}_.() -]{1,100}$")){Notice("Use an executable name or focus the app first.");return;}
                if(!data.Values.Apps.Contains(name,StringComparer.OrdinalIgnoreCase))data.Values.Apps.Add(name);
                appName.Clear();data.ProtectedApp=data.Values.Apps.Contains(data.App,StringComparer.OrdinalIgnoreCase);data.Save();Sync();
            });
            Btn(p,"Exclude folder",425,196,155,()=>{
                using(var dialog=new FolderBrowserDialog{ShowNewFolderButton=false,Description="Keep this folder out of local searches, new watches and backup scans."}){
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    if(!data.Values.Folders.Contains(dialog.SelectedPath,StringComparer.OrdinalIgnoreCase))data.Values.Folders.Add(dialog.SelectedPath);
                    data.Save();
                }});
            exclusions=List(p,"Excluded apps and folders",0,241,580,113);
            Btn(p,"Remove exclusion",415,366,165,()=>{
                int i=exclusions.SelectedIndex;if(i<0)return;
                int length=data.Values.Apps.Count;
                if(i<length)data.Values.Apps.RemoveAt(i);else data.Values.Folders.RemoveAt(i-length);
                data.ProtectedApp=data.Values.Apps.Contains(data.App,StringComparer.OrdinalIgnoreCase);data.Save();Sync();
            });
            LabelAt(p,"Private mode suspends new local work. Existing independent watches keep running.",0,360,403,53,12);
        }
        internal void OpenWatches(){if(CanUse())JobMonitor.Open(this);}
        bool CanUse(){
            if(!data.Blocked)return true;
            Notice("Private or excluded context. Return to an allowed application first.");return false;
        }
        internal void Open(int page){
            if(IsDisposed)return;
            if(!Visible){
                var work=Screen.FromPoint(Cursor.Position).WorkingArea;
                if(Width>work.Width && !compact)Sidebar(true,false);
                Location=new Point(Math.Max(work.Left,work.Left+(work.Width-Width)/2),Math.Max(work.Top,work.Top+(work.Height-Height)/2));
                Show();
            }
            if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
            Activate();ShowPage(page);
        }
        void ShowPage(int page){
            if(!data.Blocked && tab!=page)Notice("Ready");
            if(data.Blocked && page!=0 && page!=6){page=6;Notice("Private context. Only safety controls and status are available.");}
            tab=page;
            for(int i=0;i<pages.Count;i++){
                pages[i].Visible=i==tab;
                nav[i].BackColor=i==tab?ChatStyle.Hover:ChatStyle.Side;
                nav[i].ForeColor=i==tab?paper:Color.FromArgb(217,217,221);
            }
            // Collapsing the sidebar clears its button text, not the page name.
            headline.Text=nav[tab].AccessibleName;
            if(page==1)Commands.FocusCommand();
            if(page==4)query.Focus();
        }
        void Refill(ListBox list,object[] entries){
            object keep=list.SelectedItem;
            list.BeginUpdate();list.Items.Clear();list.Items.AddRange(entries);
            if(keep!=null && list.Items.Contains(keep))list.SelectedItem=keep;
            else if(entries.Length>0)list.SelectedIndex=0;
            list.EndUpdate();
        }
        void Changed(){
            if(IsDisposed)return;
            switching=true;
            try{
                Refill(tasks,data.Values.Tasks.Cast<object>().ToArray());TaskSelected();
                Refill(rules,data.Values.Lessons.Cast<object>().ToArray());
                Refill(exclusions,data.Values.Apps.Select(a=>(object)("App    "+a)).Concat(data.Values.Folders.Select(f=>(object)("Folder    "+f))).ToArray());
                all.Text=data.App.Length>0 && !data.Blocked?"All apps (uncheck for "+data.App+")":"Use for all apps";
            }finally{switching=false;}
            if(data.LastError.Length>0)Notice(data.LastError);
            Sync();
        }
        internal void ClearDrafts(){selection="";output.Clear();query.Text="Explain the selected content.";manual.Clear();correction.Clear();correction.Tag=null;}
        internal void Sync(){
            if(IsDisposed)return;
            string privacyLabel=data.Private?"Privacy on":"Privacy off";
            if(privateMode.AccessibleName!=privacyLabel){privateMode.AccessibleName=privacyLabel;tips.SetToolTip(privateMode,privacyLabel);}
            privateMode.Text=compact?"":privacyLabel;privateMode.ForeColor=data.Private?ChatStyle.Tint:paper;
            if(data.Blocked && !privateState){
                ClearDrafts();if(tab!=0 && tab!=6)ShowPage(6);
                Notice("Private context. Automatic speech, memory and local workflows are suspended.");
            }
            if(!data.Blocked && privateState)Notice("Back in an allowed context. Review any paused work.");
            privateState=data.Blocked;
            hold.Text=guard.Paused?"Resume":"Pause";hold.Enabled=!data.Blocked;
            ((ChatButton)hold).Glyph=guard.Paused?"":"pause";
            if(!Visible)return;
            if(guard.Paused)Notice(guard.Reason+" · Local work paused. Check native Skydive separately.");
            if(data.LastError.Length>0)Notice(data.LastError);
            if(tab!=0)return;
            app.Text=data.Blocked?"Local privacy protection is active":data.App.Length==0?"No foreground app selected":data.App+"    ·    "+data.Monitor+
                (data.VerifyTarget()?"    ·    Window verified":"    ·    Refocus to verify");
            activity.Text=Narration.Format(data.ActiveMs/1000);
            idle.Text=Narration.Format(data.IdleMs/1000);
            unknown.Text=Narration.Format(data.OtherMs/1000);
            stats.Text=data.Commands+(data.Commands==1?" local run":" local runs")+"    ·    "+data.Completed+
                (data.Completed==1?" reply":" replies")+"    ·    "+data.Values.Tasks.Count+(data.Values.Tasks.Count==1?" checkpoint":" checkpoints");
            native.Text=guard.Paused?guard.Reason+"  ·  Check native Skydive before resuming.":
                "For long waits, start a watch and close Skydive. A local notification will appear when the watch finishes.";
        }
        internal void RefreshStatus(bool connected,string time,string idleNote){
            if(!Visible)return;
            session.Text=connected?"Skydive connected   ·   "+time:"Local tools only";
            elapsedLabel.Text=connected?idleNote:"No Skydive session needed";
            Sync();
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            using(var pen=new Pen(ChatStyle.Line)){
                e.Graphics.DrawLine(pen,S(192-Offset),1,S(192-Offset),Height-1);
                e.Graphics.DrawLine(pen,S(192-Offset),S(61),Width-1,S(61));
                e.Graphics.DrawLine(pen,S(221-Offset),S(514),Width-S(27),S(514));
            }
        }
        protected override void OnFormClosing(FormClosingEventArgs e){
            if(!AllowExit && e.CloseReason==CloseReason.UserClosing){
                if(Commands.Running || Files.Busy){Notice("Finish or cancel the current local action first.");e.Cancel=true;return;}
                e.Cancel=true;ClearDrafts();Hide();if(ClosedByUser!=null)ClosedByUser();return;
            }
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing){
            if(disposing){data.Changed-=Changed;tips.Dispose();}
            base.Dispose(disposing);
        }
    }
}
