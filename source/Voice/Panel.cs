using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SkyVoice {
    static class Art {
        public static readonly Color Ink=Color.FromArgb(41,41,43),Snow=Color.FromArgb(244,244,245),
            Soft=Color.FromArgb(188,188,191),Rose=Color.FromArgb(255,157,163),
            Edge=Color.FromArgb(72,72,75),Gold=Color.FromArgb(255,210,135),
            Raised=Color.FromArgb(57,57,60),Hover=Color.FromArgb(70,70,73);
        public static GraphicsPath Round(Rectangle r,int radius){
            var p=new GraphicsPath();int d=Math.Min(Math.Min(r.Height,r.Width),radius*2);
            p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
            p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            p.CloseFigure();return p;
        }
        public static void Sound(Graphics g,Color color,bool on){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var pen=new Pen(color,1.65f)){
                pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                g.DrawPolygon(pen,new[]{new PointF(2.6f,9),new PointF(6.3f,9),new PointF(11.5f,4.7f),
                    new PointF(11.5f,19.3f),new PointF(6.3f,15),new PointF(2.6f,15)});
                if(on){
                    g.DrawArc(pen,6.5f,6,11,12,-44,88);
                    g.DrawArc(pen,2,2,19.5f,20,-43,86);
                }else{
                    g.DrawLine(pen,16,9.5f,21,14.5f);g.DrawLine(pen,21,9.5f,16,14.5f);
                }
            }
        }
        [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr handle);
        public static Icon Tray(bool on){
            using(var b=new Bitmap(48,48))using(var g=Graphics.FromImage(b)){
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var fill=new SolidBrush(Edge))g.FillEllipse(fill,0,0,47,47);
                using(var fill=new SolidBrush(Ink))g.FillEllipse(fill,2,2,43,43);
                g.TranslateTransform(7,7);g.ScaleTransform(1.38f,1.38f);Sound(g,on?Snow:Rose,on);
                IntPtr icon=b.GetHicon();
                try{using(var temp=Icon.FromHandle(icon))return (Icon)temp.Clone();}
                finally{DestroyIcon(icon);}
            }
        }
    }

    sealed class Glyph:Button {
        public bool On,Speaking;
        internal int Frame;
        internal event Action SpeakerClick;
        bool pressed;
        protected override void WndProc(ref Message m){
            if(Kind=="speaker"){
                if(m.Msg==0x201 || m.Msg==0x203){Focus();Capture=true;pressed=true;return;}
                if(m.Msg==0x202 && pressed){
                    pressed=false;Capture=false;
                    if(ClientRectangle.Contains(PointToClient(Cursor.Position)) && SpeakerClick!=null)SpeakerClick();
                    return;
                }
                if(m.Msg==0x215)pressed=false;
            }
            base.WndProc(ref m);
        }
        public string Kind;
        bool hover;
        public Glyph(string kind,string title,int index){
            Kind=kind;AccessibleName=title;TabIndex=index;
            DoubleBuffered=true;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            Cursor=Cursors.Hand;UseVisualStyleBackColor=false;BackColor=Art.Ink;
        }
        protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Art.Ink);g.SmoothingMode=SmoothingMode.AntiAlias;
            bool bright=hover || (Focused && ShowFocusCues);
            float unit=Height/28f;
            g.TranslateTransform(Width/2f-12*unit,Height/2f-12*unit);
            g.ScaleTransform(unit,unit);
            if(bright)using(var b=new SolidBrush(Art.Hover))g.FillEllipse(b,-.5f,-.5f,25,25);
            Color c=bright?Art.Snow:Art.Soft;
            if(Kind=="speaker"){
                if(Speaking){
                    if(bright){
                        using(var fill=new SolidBrush(Art.Snow))
                        using(var path=Art.Round(new Rectangle(7,7,10,10),2))g.FillPath(fill,path);
                    }else using(var pen=new Pen(Art.Snow,2.15f)){
                        pen.StartCap=pen.EndCap=LineCap.Round;
                        for(int i=0;i<5;i++){
                            float h=1.4f+(float)(.5+.5*Math.Sin(Frame*.48+i*1.63))*(6-Math.Abs(i-2)*1.4f);
                            g.DrawLine(pen,4+i*4,12-h,4+i*4,12+h);
                        }
                    }
                    return;
                }
                g.TranslateTransform(2.25f,2.25f);g.ScaleTransform(.81f,.81f);
                Art.Sound(g,On?Art.Snow:Art.Rose,On);return;
            }
            using(var brush=new SolidBrush(c)){
                if(Kind=="more"){
                    for(int n=0;n<3;n++)g.FillEllipse(brush,5.6f+5*n,10.6f,2.8f,2.8f);
                }else using(var pen=new Pen(c,1.5f)){
                    pen.StartCap=pen.EndCap=LineCap.Round;
                    if(Kind=="close"){
                        g.DrawLine(pen,7,7,17,17);g.DrawLine(pen,17,7,7,17);
                    }else{
                        for(int j=0;j<3;j++){
                            int y=7+j*5,x=j==1?15:9;
                            g.DrawLine(pen,5,y,x-2,y);g.DrawLine(pen,x+2,y,19,y);
                            g.DrawEllipse(pen,x-1.7f,y-1.7f,3.4f,3.4f);
                        }
                    }
                }
            }
        }
    }
    // Keep a real edit control in the small pill so a spoken answer does not
    // depend on hovering, opening a menu, or changing the mute state.
    sealed class ReplyBox:TextBox {
        internal bool Expanded;
        protected override void WndProc(ref Message m){
            base.WndProc(ref m);
            if((m.Msg!=15 && m.Msg!=0x0318) || TextLength!=0 || (Focused && !ReadOnly) || !IsHandleCreated)return;
            using(var g=m.Msg==0x0318 && m.WParam!=IntPtr.Zero?Graphics.FromHdc(m.WParam):CreateGraphics()){
                TextRenderer.DrawText(g,Expanded?(ReadOnly?"  Private · Read only":"Type a reply"):ReplyLayout.Title,
                    Font,ClientRectangle,Art.Snow,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            }
        }
    }

    // A regular Label can wrap the last glyph at fractional display scales.
    // Measure and draw the same single line without WinForms word wrapping.
    sealed class ReplyFieldLabel:Label {
        internal const TextFormatFlags FieldFlags=TextFormatFlags.SingleLine|
            TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding;
        protected override void OnPaint(PaintEventArgs e){
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,ForeColor,FieldFlags);
        }
    }

    sealed class Floating:Form {
        [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
        [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        public event Action Toggle,More,ResetIdle;
        internal event Action Interrupt;
        internal event Action ToolsRequested,ResumeRequested,PickArea,PickText;
        internal bool ToolsKey,AreaKey,TextKey;
        readonly Choice tools;
        readonly Label guardMessage;
        bool held,restricted;
        string holdText="";
        internal event Action<string> Replay;
        internal event Action<NarrationMode> ModeChanged;
        public event Action<Caption.DirectReply> Submitted;
        public event Action<int> VolumeChanged;
        public event Action<Point> Moved;
        public bool Registered,AllowExit;
        public bool HasDraft {get{return line.TextLength>0;}}
        public bool HasReply {get{return note!=null;}}
        const int Bar=ReplyLayout.Bar,Card=ReplyLayout.Card;
        readonly int titlePixels,fieldPixels;
        readonly Label replyTitle,replyField;
        readonly Button send;
        Rectangle inputFrame;
        readonly ReplyBox line;
        readonly Glyph voice,menu,settings;
        readonly VolumeSlider slider;
        readonly Label noteHeading,noteLead,noteDetail,reminder;
        readonly Button expandNote;
        StatusNote note;
        bool expandedNote,titleUpdate;
        readonly Label details,summary,modeLabel,hint;
        readonly Choice[] levels=new Choice[3];
        readonly Choice recent,repeat,erase;
        readonly HistoryView list;
        readonly RecentSpeech history;
        readonly Avoidance avoidance=new Avoidance();
        readonly SkyVoice.Dock.Transition dockTransition=new SkyVoice.Dock.Transition();
        readonly System.Diagnostics.Stopwatch uptime=System.Diagnostics.Stopwatch.StartNew();
        readonly Timer waves=new Timer{Interval=65},single=new Timer();
        long hovering=-1;
        bool reviewing,showInfo,canInterrupt,stopClicked;
        public bool AutoMove,MenuOpen;
        internal bool Reviewing{get{return reviewing;}}
        readonly ToolTip tip=new ToolTip{InitialDelay=550,ReshowDelay=250};
        readonly System.Windows.Forms.Timer dismiss=new System.Windows.Forms.Timer();
        readonly List<Rectangle> shapes=new List<Rectangle>();
        readonly float zoom;
        Rim rim;
        Point down,origin;
        Rectangle anchor,lastWorkArea;
        bool editing,drawer,dragging,laying;
        int countdown=-1;
        bool shortWarning,checkingActivity;
        string status="";
        bool voiceAvailable=true;
        int S(int v){return (int)Math.Round(v*zoom);}
        public Floating(Preferences prefs):this(prefs,new RecentSpeech()){}
        internal Floating(Preferences prefs,RecentSpeech memory){
            history=memory;AutoMove=prefs.AutoMove;
            Text="Skyweave";Name="SkydiveVoice";BackColor=Art.Ink;
            AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;ShowInTaskbar=true;TopMost=true;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            DoubleBuffered=true;KeyPreview=true;
            using(var g=CreateGraphics())zoom=Math.Max(1f,g.DpiX/96f);
            voice=new Glyph("speaker","Toggle speech",0){Name="VoiceToggle"};
            menu=new Glyph("more","Volume and voice options",3){Name="VoiceMore"};
            settings=new Glyph("settings","Skyweave settings",5){Name="VoiceSettings"};
            replyTitle=SmallText(14,Art.Snow);
            replyTitle.Name="VoiceReplyTitle";replyTitle.Text=replyTitle.AccessibleName=ReplyLayout.Title;
            replyTitle.Cursor=Cursors.IBeam;
            replyTitle.Click+=(s,e)=>{if(!restricted)line.Focus();};
            replyField=new ReplyFieldLabel{Visible=false,AutoSize=false,TextAlign=ContentAlignment.MiddleLeft,
                UseMnemonic=false,BackColor=Art.Ink,ForeColor=Art.Snow,
                Font=new Font("Segoe UI Semibold",13*zoom,FontStyle.Regular,GraphicsUnit.Pixel)};
            Controls.Add(replyField);
            replyField.Name="VoiceReplyLabel";replyField.Text=replyField.AccessibleName=ReplyLayout.Field;
            replyField.Click+=(s,e)=>{if(!restricted)line.Focus();};
            using(var g=CreateGraphics())fieldPixels=TextRenderer.MeasureText(g,replyField.Text,
                replyField.Font,new Size(32767,32767),ReplyFieldLabel.FieldFlags).Width;
            send=new Button{Name="Speak",AccessibleName="Say reply",Text=ReplyLayout.Submit,TabIndex=2,
                AccessibleDescription="Send this Skyweave Voice reply using the current voice settings.",
                BackColor=Art.Snow,ForeColor=Art.Ink,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
                UseMnemonic=false,UseVisualStyleBackColor=false,Visible=false,
                Font=new Font("Segoe UI Semibold",13*zoom,FontStyle.Regular,GraphicsUnit.Pixel)};
            send.FlatAppearance.BorderSize=0;
            send.FlatAppearance.MouseOverBackColor=Art.Soft;
            send.FlatAppearance.MouseDownBackColor=Art.Soft;
            send.GotFocus+=(s,e)=>{send.BackColor=Art.Gold;Invalidate();};
            send.LostFocus+=(s,e)=>{send.BackColor=Art.Snow;Invalidate();};
            // Existing Skydive instructions address this field by its original UI Automation name.
            line=new ReplyBox{AccessibleName="Skydive Voice reply",Name="VoiceReply",TabIndex=1,
                Font=new Font("Segoe UI Semibold",14*zoom,FontStyle.Regular,GraphicsUnit.Pixel),
                ForeColor=Art.Snow,BackColor=Art.Ink,BorderStyle=BorderStyle.None,MaxLength=360};
            titlePixels=TextRenderer.MeasureText(ReplyLayout.Title,line.Font).Width;
            slider=new VolumeSlider(zoom,prefs.Volume){TabIndex=4};
            tools=new Choice("DesktopTools","Tools",zoom,15);
            tools.Click+=(s,e)=>{drawer=reviewing=false;Arrange();if(ToolsRequested!=null)ToolsRequested();};
            Controls.Add(tools);
            guardMessage=SmallText(12,Art.Gold);guardMessage.Cursor=Cursors.Hand;
            guardMessage.TextAlign=ContentAlignment.MiddleCenter;
            guardMessage.Click+=(s,e)=>{
                if(restricted){if(ToolsRequested!=null)ToolsRequested();}
                else if(ResumeRequested!=null)ResumeRequested();
            };
            Controls.AddRange(new Control[]{voice,line,send,menu,slider,settings});
            details=SmallText(12,Art.Snow);details.TextAlign=ContentAlignment.MiddleLeft;
            summary=SmallText(11,Art.Soft);summary.TextAlign=ContentAlignment.MiddleLeft;
            hint=SmallText(11,Art.Soft);
            modeLabel=SmallText(12,Art.Snow);modeLabel.Text="Narration";
            for(int i=0;i<3;i++){
                var value=(NarrationMode)i;
                levels[i]=new Choice("Narration"+i,new[]{"Full","Important","Final only"}[i],zoom,6+i);
                levels[i].Click+=(s,e)=>{ChooseMode(value);if(ModeChanged!=null)ModeChanged(value);};
                tip.SetToolTip(levels[i],new[]{"Speak all progress and answers","Speak issues, milestones and answers","Speak answers only"}[i]);
                Controls.Add(levels[i]);
            }
            ChooseMode(prefs.Narration);
            recent=new Choice("RecentSpeech","Recent speech",zoom,9);
            repeat=new Choice("ReplaySpeech","Replay",zoom,10);
            erase=new Choice("ClearSpeech","Clear",zoom,11);
            list=new HistoryView(zoom){TabIndex=12};
            Controls.AddRange(new Control[]{recent,repeat,erase,list});
            recent.Click+=(s,e)=>{reviewing=!reviewing;Arrange();};
            repeat.Click+=(s,e)=>{if(canInterrupt)StopOne();else Play(history.Last);};
            erase.Click+=(s,e)=>history.Clear();
            list.Play+=Play;
            history.Changed+=HistoryChanged;
            waves.Tick+=(s,e)=>{voice.Frame++;voice.Invalidate();};
            single.Interval=SystemInformation.DoubleClickTime;
            single.Tick+=(s,e)=>{single.Stop();if(!stopClicked && Toggle!=null)Toggle();stopClicked=false;};
            voice.SpeakerClick+=SpeakerClick;
            noteHeading=MakeLabel("StatusKind",12,Art.Soft,true);
            noteLead=MakeLabel("StatusMessage",16,Art.Snow,true);
            noteDetail=MakeLabel("StatusContext",14,Art.Soft,false);
            expandNote=new Button{Name="ExpandStatus",FlatStyle=FlatStyle.Flat,TabIndex=16,
                TextAlign=ContentAlignment.MiddleLeft,Cursor=Cursors.Hand,Visible=false,UseMnemonic=false,
                BackColor=Art.Ink,ForeColor=Art.Snow,UseVisualStyleBackColor=false,
                Font=new Font("Segoe UI Semibold",12*zoom,FontStyle.Regular,GraphicsUnit.Pixel)};
            expandNote.FlatAppearance.BorderSize=0;
            expandNote.FlatAppearance.MouseOverBackColor=Art.Hover;
            expandNote.Click+=(s,e)=>{
                if(restricted || !HasReply || !note.CanExpand)return;
                expandedNote=!expandedNote;RefreshNote();
                dismiss.Stop();dismiss.Start();
            };
            Controls.Add(expandNote);
            reminder=new Label{AutoSize=false,Visible=false,BackColor=Art.Ink,ForeColor=Art.Gold,
                TextAlign=ContentAlignment.MiddleCenter,Cursor=Cursors.Hand,UseMnemonic=false,
                Font=new Font("Segoe UI Semibold",S(13),FontStyle.Regular,GraphicsUnit.Pixel)};
            Controls.Add(reminder);
            reminder.Click+=(s,e)=>{if(ResetIdle!=null)ResetIdle();};
            slider.Changed+=v=>{if(VolumeChanged!=null)VolumeChanged(v);};
            voice.Click+=(s,e)=>{if(canInterrupt)StopOne();else if(Toggle!=null)Toggle();};
            voice.MouseWheel+=(s,e)=>slider.Value+=5*Math.Sign(e.Delta);
            menu.Click+=(s,e)=>{drawer=!drawer;reviewing=false;editing=HasDraft;Arrange();};
            settings.Click+=(s,e)=>{if(More!=null)More();};
            send.Click+=(s,e)=>Submit();
            line.Enter+=(s,e)=>{if(!editing){editing=true;Arrange();}};
            line.GotFocus+=(s,e)=>Invalidate();
            line.LostFocus+=(s,e)=>Invalidate();
            line.TextChanged+=(s,e)=>{if(HasDraft && !editing){editing=true;Arrange();}};
            line.KeyDown+=(s,e)=>{
                if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Submit();}
            };
            KeyDown+=(s,e)=>{
                if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;
                    if(reviewing){reviewing=false;Arrange();return;}
                    if(canInterrupt){StopOne();return;}
                    line.Clear();ActiveControl=null;editing=drawer=false;DismissNote();}
            };
            Deactivate+=(s,e)=>{
                if(IsDisposed || Disposing || !Visible)return;
                if(!HasDraft){ActiveControl=null;editing=false;}
                drawer=reviewing=false;Arrange();
            };
            foreach(Control c in new Control[]{voice,menu,line,settings,send}){
                c.MouseUp+=(s,e)=>{if(e.Button==MouseButtons.Right && More!=null)More();};
            }
            menu.AccessibleDescription="Volume, narration and recent speech. Right-click for all options.";
            tip.SetToolTip(settings,"Voice, speed and other options");
            tip.SetToolTip(slider,"Drag or use the arrow keys. Volume is saved automatically.");
            tip.SetToolTip(send,"Send reply (Enter)");
            line.AccessibleDescription=ReplyLayout.Title+". Type a reply, then press Enter or choose Send.";
            foreach(var l in new[]{noteHeading,noteLead,noteDetail})tip.SetToolTip(l,"Dismiss note");
            dismiss.Tick+=(s,e)=>{if(!Bounds.Contains(Cursor.Position))DismissNote();};
            var r=Screen.PrimaryScreen.WorkingArea;
            Location=new Point(r.Left+r.Width/2+S(128),r.Top+S(18));
            if(prefs.X!=int.MinValue && prefs.Y!=int.MinValue){
                var saved=new Rectangle(prefs.X,prefs.Y,ReplyMetrics().Width,S(Bar));
                foreach(var screen in Screen.AllScreens)if(screen.WorkingArea.Contains(saved)){Location=saved.Location;break;}
            }
            Arrange();UpdateState(prefs.Enabled,"Ready for Skydive");
        }
        Label SmallText(int font,Color color){
            var display=new Label{Visible=false,AutoSize=false,TextAlign=ContentAlignment.MiddleLeft,
                UseMnemonic=false,BackColor=Art.Ink,ForeColor=color,
                Font=new Font("Segoe UI Semibold",font*zoom,FontStyle.Regular,GraphicsUnit.Pixel)};
            Controls.Add(display);return display;
        }
        internal void ChooseMode(NarrationMode mode){
            for(int i=0;i<levels.Length;i++){
                levels[i].Selected=i==(int)mode;
                levels[i].AccessibleDescription=levels[i].Selected?"Selected narration mode":"Choose narration mode";
                levels[i].Invalidate();
            }
        }
        void HistoryChanged(){
            if(history.Count==0)reviewing=false;
            if(history.Count==0 && list.Controls.Count>0)list.LoadItems(history);
            if(Visible && drawer)Arrange();
        }
        internal void OpenHistory(){
            if(history.Count==0)return;
            drawer=reviewing=true;editing=HasDraft;Arrange();Show();Activate();recent.Focus();
        }
        internal void Play(string text){
            if(voice.On && slider.Value>0 && text!=null && Replay!=null)Replay(text);
        }
        void StopOne(){if(Interrupt!=null)Interrupt();}
        internal void SpeakerClick(){
            if(single.Enabled){
                single.Stop();stopClicked=false;Play(history.Last);return;
            }
            // Interrupt on the first click. Defer mute until Windows' double
            // click interval ends so replay cannot accidentally mute Voice.
            stopClicked=canInterrupt;
            if(canInterrupt)StopOne();
            single.Start();
        }
        internal void Playback(bool busy,bool playing){
            if(voice.Speaking==playing && busy==canInterrupt)return;
            canInterrupt=busy;voice.Speaking=playing;voice.Frame=0;
            waves.Enabled=playing && Visible;voice.Invalidate();
            PlaybackLabels();
        }
        void PlaybackLabels(){
            voice.AccessibleName=!voiceAvailable?"Captions only":canInterrupt?"Stop this reply":voice.On?"Voice on. Click to mute.":"Voice off. Click to enable.";
            voice.AccessibleDescription=voiceAvailable?status+" · Double-click to replay.":status;
            repeat.Text=canInterrupt?"Stop":"Replay";
            repeat.AccessibleName=canInterrupt?"Stop this reply":"Replay last spoken reply";
            repeat.Enabled=canInterrupt || (history.Count>0 && voice.On && slider.Value>0);
            if(list.Enabled!=(voice.On && slider.Value>0))list.Enabled=voice.On && slider.Value>0;
        }
        internal void UpdateSession(string elapsed,string idle){
            bool over=Visible && shapes.Count>0 && shapes[0].Contains(PointToClient(Cursor.Position));
            bool available=over && !drawer && !MenuOpen && !editing && countdown<0 && !HasReply;
            long now=uptime.ElapsedMilliseconds;
            if(!available)hovering=-1;
            else if(hovering<0)hovering=now;
            bool next=available && now-hovering>=450;
            details.Text=(elapsed==null?"Voice preview":("Session  "+elapsed))+"     ·     "+(!voiceAvailable?"Captions only":voice.On?("Volume "+slider.Value+"%"):"Muted");
            summary.Text=idle;
            hint.Text=!voiceAvailable?status:canInterrupt?"Click to stop this reply":!voice.On?"Click the speaker to unmute":
                slider.Value==0?"Raise the volume to hear replies":
                status.Contains("Mic in use") || status.Contains("audio output") || status.Contains("fallback") ? status :
                history.Count==0?"Click the speaker to mute":"Double-click the speaker to replay";
            if(next!=showInfo){showInfo=next;Arrange();}
        }
        bool Frozen {get{return dragging || drawer || editing || MenuOpen || slider.Capture || line.Capture || voice.Capture || single.Enabled;}}
        Point DockPoint(Rectangle work,Size size){
            return avoidance.Place(anchor,work,size,S(Bar),S(8),S(Card),Cursor.Position,uptime.ElapsedMilliseconds,Frozen,AutoMove);
        }
        internal void MoveAside(){
            if(anchor.IsEmpty)return;
            drawer=reviewing=MenuOpen=false;
            avoidance.MoveAside(uptime.ElapsedMilliseconds);Arrange();
        }
        internal void Follow(HashSet<int> apps){
            if(apps==null || apps.Count==0){anchor=Rectangle.Empty;avoidance.Reset();dockTransition.Reset();return;}
            if(dragging || slider.Capture || line.Capture)return;
            var next=SkyVoice.Dock.Anchor(SkyVoice.Dock.Windows(apps),zoom);
            if(next.IsEmpty){
                if(!anchor.IsEmpty)next=anchor;
                else{
                    var r=Screen.PrimaryScreen.WorkingArea;
                    next=new Rectangle(r.Left+r.Width/2-S(120),r.Top+S(18),S(240),S(Bar));
                }
            }
            next=dockTransition.Resolve(anchor,next,uptime.ElapsedMilliseconds);
            bool change=next!=anchor;
            anchor=next;
            Rectangle work=Screen.FromRectangle(next).WorkingArea;
            if(change || work!=lastWorkArea || DockPoint(work,Size)!=Location)Arrange();
        }
        internal void OpenVolume(){
            drawer=true;reviewing=false;editing=HasDraft;Arrange();Show();Activate();slider.Focus();
        }
        internal void SetVolume(int value){slider.Value=value;PlaybackLabels();}
        internal void GuardState(bool paused,bool privacy,string reason){
            string notice=privacy?"Private mode · Local work suspended\nOpen Tools for privacy settings":
                paused?reason+"\nLocal work paused · Click to resume":"";
            if(held==paused && restricted==privacy && holdText==notice)return;
            held=paused;restricted=privacy;holdText=notice;guardMessage.Text=notice;
            if(privacy){line.Clear();ClearCard();}
            else if(paused)DismissTitleUpdate();
            line.ReadOnly=privacy;
            line.AccessibleDescription=privacy?"Private mode. Read only. Sending is disabled.":
                ReplyLayout.Title+". Type a reply, then press Enter or choose Send.";
            line.Cursor=privacy?Cursors.Default:Cursors.IBeam;
            replyTitle.Cursor=line.Cursor;
            Arrange();
        }
        protected override void OnVisibleChanged(EventArgs e){
            base.OnVisibleChanged(e);
            if(!Visible && !Disposing && !IsDisposed)DismissTitleUpdate();
            waves.Enabled=Visible && voice!=null && voice.Speaking;
            if(Visible && shapes.Count>0)Arrange();
            else if(rim!=null)rim.Hide();
        }
        void RefreshRim(){
            if(!Visible || Disposing || IsDisposed || !IsHandleCreated)return;
            try{
                if(rim==null)rim=new Rim(this,zoom);
                rim.Draw(Bounds,shapes);
            }catch(System.ComponentModel.Win32Exception){if(rim!=null)rim.Dispose();rim=null;}
        }
        protected override void OnLocationChanged(EventArgs e){
            base.OnLocationChanged(e);
            if(!laying && rim!=null && Visible)rim.Move(Location);
        }
        Label MakeLabel(string name,int size,Color color,bool semibold){
            var item=new Label{Name=name,AutoSize=false,BackColor=Art.Ink,ForeColor=color,
                UseMnemonic=false,TextAlign=ContentAlignment.TopLeft,Visible=false,Cursor=Cursors.Hand,
                Font=new Font(semibold?"Segoe UI Semibold":"Segoe UI",size*zoom,FontStyle.Regular,GraphicsUnit.Pixel)};
            item.Click+=(s,e)=>DismissNote();Controls.Add(item);return item;
        }
        int Place(Label label,int y,int width){
            if(String.IsNullOrEmpty(label.Text)){label.Visible=false;return y;}
            var size=TextRenderer.MeasureText(label.Text,label.Font,new Size(width-S(37),10000),
                TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl);
            label.SetBounds(S(14),y,width-S(28),size.Height+S(3));
            label.Visible=true;return label.Bottom;
        }
        ReplyLayout ReplyMetrics(){
            return new ReplyLayout(zoom,titlePixels,fieldPixels,editing,restricted,line.Focused);
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(!editing || inputFrame.IsEmpty)return;
            bool focused=ReplyMetrics().InputFocus;
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Art.Round(inputFrame,S(7)))
            using(var pen=new Pen(focused?(restricted?Art.Snow:Art.Gold):Art.Soft,focused?S(2):S(1))){
                if(restricted)pen.DashStyle=DashStyle.Dash;
                g.DrawPath(pen,path);
            }
            if(send.Focused){
                var frame=Rectangle.Inflate(send.Bounds,S(3),S(3));
                using(var pen=new Pen(Art.Gold,S(2)))g.DrawRectangle(pen,frame);
            }
        }
        void Arrange(){
            if(laying || Disposing || IsDisposed)return;
            laying=true;SuspendLayout();
            try{
                var row=ReplyMetrics();
                int bar=S(Bar),width=row.Width,gap=S(7);
                if(drawer || editing || countdown>=0 || HasReply || MenuOpen || held || restricted)showInfo=false;
                int full=HasReply || countdown>=0 || drawer || showInfo || held || restricted?Math.Max(width,S(Card)):width;
                bool left=false;
                Rectangle work=Screen.FromRectangle(anchor.IsEmpty?Bounds:anchor).WorkingArea;
                if(!anchor.IsEmpty){
                    var dock=DockPoint(work,new Size(full,Math.Max(Height,bar)));
                    left=dock.X+full<=anchor.Left;
                }
                int start=left?full-width:0;
                // Use the same available strip as final placement. Keep a full
                // countdown when the warning and all primary controls fit.
                int room=anchor.IsEmpty?work.Height-S(10):ReplyLayout.FitHeight(
                    anchor.Left,anchor.Top,anchor.Right,SkyVoice.Dock.SafeBottom(anchor,bar),
                    work.Left,work.Top,work.Right,work.Bottom,full,work.Height,S(8));
                int guardHeight=held || restricted?gap+S(56):0;
                shortWarning=countdown>=0 && room<row.Height+guardHeight+gap+S(60);
                int warningHeight=shortWarning?S(30):S(60);
                int warningGap=shortWarning?S(5):gap;
                int warningSpan=warningHeight+warningGap;
                // If even a single line won't fit after the editor, reserve it
                // first without clearing the draft or changing focus.
                int offset=shortWarning && room<row.Height+warningSpan?warningSpan:0;
                shapes.Clear();shapes.Add(new Rectangle(start,offset,width,bar));
                voice.SetBounds(start+S(5),offset+S(4),S(28),S(28));
                menu.SetBounds(start+width-S(33),offset+S(4),S(28),S(28));
                // The same edit control stays available in the compact pill.
                // Expanding it leaves a real heading in the speaker row.
                line.Expanded=row.Expanded;
                replyTitle.Visible=replyField.Visible=send.Visible=row.Expanded;
                send.Enabled=row.CanSend;
                inputFrame=Rectangle.Empty;
                int editHeight=line.PreferredHeight;
                if(row.Expanded){
                    replyTitle.SetBounds(start+row.TitleLeft,offset,row.TitleWidth,bar);
                    int top=offset+row.EditorTop,h=row.Height-row.EditorTop;
                    shapes.Add(new Rectangle(start,top,width,h));
                    replyField.SetBounds(start+row.FieldLeft,top,row.FieldWidth,h);
                    line.SetBounds(start+row.InputLeft,top+(h-editHeight)/2,row.InputWidth,editHeight);
                    send.SetBounds(start+row.SendLeft,top+S(8),row.SendWidth,h-S(16));
                    inputFrame=new Rectangle(line.Left-S(6),send.Top,line.Width+S(12),send.Height);
                }else{
                    line.SetBounds(start+row.TitleLeft,offset+(bar-editHeight)/2,row.TitleWidth,editHeight);
                }
                line.Invalidate();
                menu.Kind=drawer?"close":"more";menu.Invalidate();
                int y=offset+row.Height;
                bool warningAhead=shortWarning && room<row.Height+guardHeight+warningSpan;
                if(countdown>=0){
                    int top=offset>0?0:y+(warningAhead?0:guardHeight)+warningGap;
                    reminder.SetBounds(S(7),top+S(4),full-S(14),warningHeight-2*S(4));
                    shapes.Add(new Rectangle(0,top,full,warningHeight));
                    if(offset==0 && warningAhead)y+=warningSpan;
                    RefreshWarning();
                }
                guardMessage.Visible=held || restricted;
                if(held || restricted){
                    y+=gap;guardMessage.SetBounds(S(8),y+S(4),full-S(16),S(48));
                    shapes.Add(new Rectangle(0,y,full,S(56)));y+=S(56);
                }
                if(countdown>=0 && offset==0 && !warningAhead)y+=warningSpan;
                reminder.Visible=countdown>=0;
                slider.Visible=settings.Visible=drawer;
                tools.Visible=modeLabel.Visible=recent.Visible=repeat.Visible=drawer;
                foreach(var level in levels)level.Visible=drawer;
                list.Visible=erase.Visible=drawer && reviewing;
                repeat.Visible=drawer && !reviewing;
                details.Visible=summary.Visible=hint.Visible=showInfo;
                if(showInfo){
                    y+=gap;
                    details.SetBounds(S(14),y+S(5),full-S(28),S(20));
                    summary.SetBounds(S(14),y+S(25),full-S(28),S(19));
                    hint.SetBounds(S(14),y+S(44),full-S(28),S(19));
                    shapes.Add(new Rectangle(0,y,full,S(71)));y+=S(71);
                }
                if(drawer){
                    y+=gap;int top=y;
                    slider.SetBounds(S(10),y+S(5),S(232),S(33));
                    settings.SetBounds(S(249),y+S(7),S(28),S(28));
                    modeLabel.SetBounds(S(15),y+S(40),S(164),S(17));
                    levels[0].SetBounds(S(12),y+S(62),S(64),S(28));
                    levels[1].SetBounds(S(81),y+S(62),S(99),S(28));
                    levels[2].SetBounds(S(185),y+S(62),S(93),S(28));
                    recent.SetBounds(S(12),y+S(99),S(106),S(28));
                    recent.Enabled=history.Count>0;
                    recent.Text=reviewing?"Hide history":"History  ·  "+history.Count;
                    recent.AccessibleName=recent.Text;
                    repeat.SetBounds(S(123),y+S(99),S(79),S(28));
                    tools.SetBounds(S(207),y+S(99),S(71),S(28));
                    PlaybackLabels();
                    y+=S(138);
                    if(reviewing){
                        erase.SetBounds(S(123),top+S(99),S(79),S(28));
                        int historyRoom=Math.Max(S(85),Math.Min(S(206),work.Height-y-S(100)));
                        list.SetBounds(S(13),y,full-S(26),historyRoom);
                        list.LoadItems(history);
                        int height=Math.Min(historyRoom,list.AutoScrollMinSize.Height);
                        list.Height=height;y+=height+S(10);
                    }
                    shapes.Add(new Rectangle(0,top,full,y-top));
                }
                bool showNote=HasReply && !reviewing && !restricted;
                expandNote.Visible=showNote && note.CanExpand;
                if(showNote){
                    y+=gap;int top=y;
                    y=Place(noteHeading,y+S(10),full);
                    y=Place(noteLead,y+S(2),full);
                    y=Place(noteDetail,y+(noteDetail.Text.Length>0?S(4):0),full);
                    if(note.CanExpand){
                        expandNote.SetBounds(S(10),y+S(4),S(132),S(28));
                        y=expandNote.Bottom;
                    }
                    y+=S(10);shapes.Add(new Rectangle(0,top,full,y-top));
                }else noteHeading.Visible=noteLead.Visible=noteDetail.Visible=false;
                int visibleHeight=anchor.IsEmpty?y:ReplyLayout.FitHeight(
                    anchor.Left,anchor.Top,anchor.Right,SkyVoice.Dock.SafeBottom(anchor,bar),
                    work.Left,work.Top,work.Right,work.Bottom,full,y,S(8));
                var dest=new Size(full,visibleHeight);
                Point at=anchor.IsEmpty?Location:DockPoint(work,dest);
                if(anchor.IsEmpty){
                    at.X=ReplyLayout.Clamp(at.X,work.Left+S(5),work.Right-full-S(5));
                    at.Y=ReplyLayout.Clamp(at.Y,work.Top+S(5),work.Bottom-y-S(5));
                }
                var clip=new Region();clip.MakeEmpty();
                for(int i=0;i<shapes.Count;i++){
                    var rect=shapes[i];
                    int pad=Math.Max(1,S(1));
                    rect.Inflate(-pad,-pad);
                    using(var p=Art.Round(rect,(i==0?bar/2:S(14))-pad))clip.Union(p);
                }
                if(visibleHeight<y)clip.Intersect(new Rectangle(Point.Empty,dest));
                lastWorkArea=work;
                Bounds=new Rectangle(at,dest);
                var old=Region;Region=clip;if(old!=null)old.Dispose();
                Invalidate();
            }finally{ResumeLayout();laying=false;}
            RefreshRim();
        }
        void RefreshWarning(){
            var time=String.Format("{0}:{1:00}",countdown/60,countdown%60);
            if(shortWarning){
                string brief=checkingActivity?"Checking activity":countdown==0?"Checking idle":"Closing in "+time;
                reminder.Text=brief+" · Move mouse to stay";
            }else{
                string title=checkingActivity?"Checking Skydive activity":countdown==0?"Confirming Skydive is idle":"Closing Skydive in "+time;
                reminder.Text=title+"\nMove the mouse or press a key to stay.";
            }
        }
        internal void Countdown(int seconds,bool paused){
            bool changed=(seconds<0)!=(countdown<0);
            countdown=seconds;checkingActivity=paused;
            if(changed)Arrange();
            else if(seconds>=0)RefreshWarning();
        }
        internal void DismissNote(){
            dismiss.Stop();note=null;expandedNote=titleUpdate=false;
            foreach(var l in new[]{noteHeading,noteLead,noteDetail}){l.Text="";l.Visible=false;}
            expandNote.Visible=false;
            Arrange();
        }
        internal void DismissTitleUpdate(){
            if(titleUpdate)DismissNote();
        }
        void RefreshNote(){
            noteHeading.Text=note.Heading;
            noteHeading.ForeColor=note.Attention?Art.Gold:Art.Soft;
            noteLead.Text=expandedNote?note.Lead:note.PreviewLead;
            noteDetail.Text=expandedNote?note.Detail:note.PreviewDetail;
            expandNote.AccessibleName=expandNote.Text=expandedNote?"Show less":"Show more";
            Arrange();
        }
        void PresentNote(StatusNote value,bool fromTitle,int length){
            note=value;titleUpdate=fromTitle;expandedNote=false;
            RefreshNote();
            dismiss.Stop();dismiss.Interval=Math.Max(12000,Math.Min(45000,4000+length*120));dismiss.Start();
        }
        internal void ShowTitleUpdate(string action,string reason){
            // Passive display only. Never open the panel, edit the draft, submit
            // another reply or signal activity from a title notification.
            if(restricted || held || !Visible || Frozen || HasDraft || reviewing || countdown>=0 ||
               expandedNote || (HasReply && !titleUpdate) ||
               String.IsNullOrWhiteSpace(action) || String.IsNullOrWhiteSpace(reason))return;
            PresentNote(StatusNote.Progress(action,reason),true,action.Length+reason.Length);
        }
        internal void ClearCard(){
            single.Stop();line.Clear();editing=drawer=reviewing=showInfo=false;ActiveControl=null;DismissNote();
        }
        void Submit(){
            if(restricted){line.Clear();return;}
            string t=line.Text.Trim();line.Clear();
            if(t.Length==0)return;
            ActiveControl=voice;editing=false;drawer=reviewing=false;
            var reply=Caption.ParseDirect(t);
            PresentNote(StatusNote.FromDirect(reply),false,t.Length);
            if(Submitted!=null)Submitted(reply);
        }
        public void Arm(){Registered=RegisterHotKey(Handle,18521,0x4007,(uint)Keys.V);}
        internal void ArmTools(){
            ToolsKey=RegisterHotKey(Handle,18523,0x4007,(uint)Keys.L);
            AreaKey=RegisterHotKey(Handle,18524,0x4007,(uint)Keys.S);
            TextKey=RegisterHotKey(Handle,18525,0x4007,(uint)Keys.T);
        }
        public void Disarm(){
            if(Registered){UnregisterHotKey(Handle,18521);Registered=false;}
            if(ToolsKey)UnregisterHotKey(Handle,18523);
            if(AreaKey)UnregisterHotKey(Handle,18524);
            if(TextKey)UnregisterHotKey(Handle,18525);
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x312 && m.WParam.ToInt32()==18523){if(ToolsRequested!=null)ToolsRequested();return;}
            if(m.Msg==0x312 && m.WParam.ToInt32()==18524){if(PickArea!=null)PickArea();return;}
            if(m.Msg==0x312 && m.WParam.ToInt32()==18525){if(PickText!=null)PickText();return;}
            if(m.Msg==0x312 && m.WParam.ToInt32()==18521){if(Toggle!=null)Toggle();return;}
            base.WndProc(ref m);
        }
        protected override void OnFormClosing(FormClosingEventArgs e){
            if(!AllowExit && e.CloseReason==CloseReason.UserClosing){Hide();e.Cancel=true;}
            base.OnFormClosing(e);
        }
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button==MouseButtons.Left && anchor.IsEmpty){down=Cursor.Position;origin=Location;dragging=Capture=true;}
            if(e.Button==MouseButtons.Right && More!=null)More();
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e){
            if(dragging && Capture && e.Button==MouseButtons.Left){
                var p=Cursor.Position;var r=Screen.FromPoint(p).WorkingArea;
                Location=new Point(Math.Max(r.Left,Math.Min(r.Right-Width,origin.X+p.X-down.X)),
                    Math.Max(r.Top,Math.Min(r.Bottom-Height,origin.Y+p.Y-down.Y)));
            }
            Cursor=anchor.IsEmpty?Cursors.SizeAll:Cursors.Default;base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e){
            if(dragging && e.Button==MouseButtons.Left){dragging=Capture=false;if(Moved!=null)Moved(Location);}
            base.OnMouseUp(e);
        }
        public void UpdateState(bool enabled,string sub,bool available=true){
            if(voice.On==enabled && status==sub && voiceAvailable==available)return;
            voiceAvailable=available;
            status=sub;voice.On=enabled;PlaybackLabels();voice.Invalidate();
        }
        protected override void Dispose(bool disposing){
            if(disposing){
                if(rim!=null){rim.Dispose();rim=null;}
                history.Changed-=HistoryChanged;single.Dispose();waves.Dispose();dismiss.Dispose();tip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
