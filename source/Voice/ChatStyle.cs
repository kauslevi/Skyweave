using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SkyVoice {
    internal static class ChatStyle {
        internal static readonly Color Base=Color.FromArgb(24,24,26),Side=Color.FromArgb(20,20,22),
            Line=Color.FromArgb(48,48,50),Well=Color.FromArgb(37,37,39),Hover=Color.FromArgb(47,47,50),
            White=Color.FromArgb(245,245,245),Muted=Color.FromArgb(176,176,182),Tint=Color.FromArgb(166,211,255);
        internal static GraphicsPath Round(Rectangle r,int radius){
            var p=new GraphicsPath();
            if(r.Width<1 || r.Height<1)return p;
            int d=Math.Min(Math.Min(r.Width,r.Height),Math.Max(1,radius*2));
            p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);
            p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
        }
        internal static void Clip(Control c,int radius){
            if(c.Width<2 || c.Height<2)return;
            using(var path=Round(new Rectangle(0,0,c.Width+1,c.Height+1),radius))c.Region=new Region(path);
        }
        internal static void Field(Control control){
            var text=control as TextBox;if(text!=null)text.BorderStyle=BorderStyle.None;
            var list=control as ListBox;if(list!=null)list.BorderStyle=BorderStyle.None;
            int radius;using(var g=control.CreateGraphics())radius=(int)Math.Round(8*g.DpiX/96);
            control.Resize+=(s,e)=>Clip(control,radius);Clip(control,radius);
        }
        internal static void Window(Form form){
            float z;using(var g=form.CreateGraphics())z=g.DpiX/96f;
            int r=(int)(z*13);
            form.FormBorderStyle=FormBorderStyle.None;
            Clip(form,r);
            form.SizeChanged+=(s,e)=>{if(form.WindowState==FormWindowState.Normal)Clip(form,r);};
            form.Paint+=(s,e)=>{
                if(form.Width<=2 || form.Height<=2)return;
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                using(var p=new Pen(Color.FromArgb(69,69,73),1))
                using(var path=Round(new Rectangle(0,0,form.Width-1,form.Height-1),r))e.Graphics.DrawPath(p,path);
            };
            bool moving=false;Point origin=Point.Empty;
            Action<Control> drag=c=>{
                c.MouseDown+=(s,e)=>{
                    if(e.Button!=MouseButtons.Left)return;
                    moving=true;origin=Point.Subtract(Cursor.Position,new Size(form.Location));c.Capture=true;
                };
                c.MouseMove+=(s,e)=>{if(moving && c.Capture)form.Location=Point.Subtract(Cursor.Position,new Size(origin));};
                c.MouseUp+=(s,e)=>{moving=false;c.Capture=false;};
                c.MouseCaptureChanged+=(s,e)=>{if(!c.Capture)moving=false;};
            };
            drag(form);
            foreach(Control c in form.Controls)if(c is Label && c.Top<50*z)drag(c);
            int side=(int)(z*30);
            for(int i=0;i<2;i++){
                bool exit=i==1;
                if(!exit && !form.MinimizeBox)continue;
                var b=new ChatButton{Glyph=exit?"close":"minimize",AccessibleName=exit?"Close":"Minimize",
                    TabStop=false,ForeColor=Muted,BackColor=form.BackColor,Bounds=new Rectangle(form.ClientSize.Width-
                        (int)(z*(exit?38:73)),(int)(5*z),side,side),Anchor=AnchorStyles.Top|AnchorStyles.Right};
                b.Click+=(s,e)=>{if(exit)form.Close();else form.WindowState=FormWindowState.Minimized;};
                form.Controls.Add(b);b.BringToFront();
            }
        }
        internal static void Symbol(Graphics g,string name,Rectangle rect,Color color){
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(rect.Left,rect.Top);g.ScaleTransform(rect.Width/24f,rect.Height/24f);
            using(var p=new Pen(color,1.65f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
            using(var b=new SolidBrush(color)){
                Action<int,int,int,int> line=(x,y,u,v)=>g.DrawLine(p,x,y,u,v);
                Action<int,int,int,int,int> box=(x,y,w,h,r)=>{using(var q=Round(new Rectangle(x,y,w,h),r))g.DrawPath(p,q);};
                switch(name){
                    case "Overview":box(3,3,7,7,2);box(14,3,7,7,2);box(3,14,7,7,2);box(14,14,7,7,2);break;
                    case "Local commands":box(2,4,20,16,4);line(6,9,9,12);line(9,12,6,15);line(12,15,17,15);break;
                    case "Memory":box(5,3,15,18,3);line(9,9,16,9);line(9,13,14,13);line(3,8,6,8);line(3,16,6,16);break;
                    case "Recovery":g.DrawArc(p,3,3,18,18,212,305);line(3,4,3,9);line(3,9,8,9);line(12,7,12,12);line(12,12,16,14);break;
                    case "Selection":line(3,8,3,4);line(3,4,8,4);line(15,4,20,4);line(20,4,20,8);
                        line(3,15,3,20);line(3,20,8,20);g.DrawPolygon(p,new[]{new Point(11,11),new Point(21,15),new Point(17,17),new Point(15,21)});break;
                    case "Protected files":g.DrawLines(p,new[]{new Point(5,20),new Point(5,3),new Point(14,3),new Point(19,8),new Point(19,10)});
                        line(14,3,14,8);line(14,8,19,8);line(5,20,9,20);box(12,15,9,6,2);g.DrawArc(p,14,11,5,6,180,180);break;
                    case "Privacy & safety":g.DrawLines(p,new[]{new Point(12,2),new Point(20,5),new Point(20,11)});
                        g.DrawBezier(p,20,11,20,17,15,20,12,22);g.DrawBezier(p,12,22,9,20,4,17,4,11);line(4,11,4,5);line(4,5,12,2);line(9,12,11,14);line(11,14,15,10);break;
                    case "Open watches":g.DrawEllipse(p,4,5,16,16);line(12,13,15,10);line(10,2,14,2);line(19,7,21,5);break;
                    case "Private":box(5,10,14,11,3);g.DrawArc(p,8,3,8,9,180,180);line(8,8,8,10);line(16,8,16,10);line(12,14,12,16);break;
                    case "close":line(6,6,18,18);line(18,6,6,18);break;
                    case "minimize":line(5,12,19,12);break;
                    case "down":line(7,10,12,15);line(12,15,17,10);break;
                    case "right":line(10,7,15,12);line(15,12,10,17);break;
                    case "pause":box(6,5,3,14,1);box(15,5,3,14,1);break;
                    case "stop":using(var q=Round(new Rectangle(5,5,14,14),3))g.FillPath(b,q);break;
                    case "sidebar":box(2,4,20,16,4);line(9,4,9,20);break;
                    case "active":g.FillEllipse(b,7,7,10,10);break;
                }
            }
            g.Restore(state);
        }
        internal static void Menu(ContextMenuStrip menu){
            menu.Renderer=new ChatRenderer();
            menu.BackColor=Well;menu.ForeColor=White;
            menu.Font=new Font("Segoe UI",10f);
        }
        sealed class ChatRenderer:ToolStripProfessionalRenderer {
            public ChatRenderer(){RoundedEdges=false;}
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Well);}
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
                using(var pen=new Pen(Color.FromArgb(67,67,70)))e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
            }
            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
                if(e.Item.Selected && e.Item.Enabled)using(var b=new SolidBrush(Color.FromArgb(60,60,63)))
                    using(var p=Round(new Rectangle(2,1,e.Item.Width-4,e.Item.Height-2),7))e.Graphics.FillPath(b,p);
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
                e.TextColor=e.Item.Enabled?White:Muted;base.OnRenderItemText(e);
            }
            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){e.ArrowColor=Muted;base.OnRenderArrow(e);}
            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
                using(var p=new Pen(Color.FromArgb(65,65,68)))e.Graphics.DrawLine(p,7,e.Item.Height/2,e.Item.Width-7,e.Item.Height/2);
            }
        }
    }
    internal sealed class ChatSurface:Panel {
        internal int Radius;
        internal ChatSurface(){DoubleBuffered=true;}
        protected override void OnPaintBackground(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var baseFill=new SolidBrush(Parent==null?ChatStyle.Base:Parent.BackColor))g.FillRectangle(baseFill,ClientRectangle);
            using(var path=ChatStyle.Round(ClientRectangle,Radius))using(var fill=new SolidBrush(BackColor))g.FillPath(fill,path);
        }
    }
    internal class ChatButton:Button {
        internal string Glyph="";
        internal bool Sidebar;
        bool hover,down;
        public ChatButton(){
            DoubleBuffered=true;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;
            UseVisualStyleBackColor=false;UseMnemonic=false;
        }
        protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hover=down=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){down=true;Invalidate();base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;float z=g.DpiX/96f;
            int gap=(int)(10*z),sz=(int)(18*z);
            using(var brush=new SolidBrush(Parent==null?ChatStyle.Base:Parent.BackColor))g.FillRectangle(brush,ClientRectangle);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            bool bright=BackColor.GetBrightness()>.6f;
            var fg=Enabled?ForeColor:Color.FromArgb(126,126,132);
            var fill=!Enabled?ChatStyle.Well:!hover && !down?BackColor:
                Glyph=="close"?Color.FromArgb(162,47,57):bright?Color.FromArgb(220,220,222):down?Color.FromArgb(72,72,75):Color.FromArgb(58,58,62);
            var area=ClientRectangle;
            using(var p=ChatStyle.Round(new Rectangle(0,0,Width-1,Height-1),Sidebar?gap:Height/2)){
                using(var b=new SolidBrush(fill))g.FillPath(b,p);
                if(Focused && ShowFocusCues)using(var pen=new Pen(ChatStyle.Tint,1.3f))g.DrawPath(pen,p);
            }
            if(Glyph.Length>0){
                var left=String.IsNullOrEmpty(Text)?(Width-sz)/2:gap;
                ChatStyle.Symbol(g,Glyph,new Rectangle(left,(Height-sz)/2,sz,sz),fg);
                area.X=left+sz+(int)(9*z);area.Width=Width-area.X-3;
            }
            if(String.IsNullOrEmpty(Text))return;
            TextRenderer.DrawText(g,Text,Font,area,fg,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|
                TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding|(Sidebar || Glyph.Length>0?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter));
        }
    }
    internal sealed class ChatSwitch:CheckBox {
        public ChatSwitch(){DoubleBuffered=true;Cursor=Cursors.Hand;}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;float z=g.DpiX/96f;
            int h=(int)(18*z),w=(int)(32*z),m=(int)(2*z);
            int x=Width-w-2,y=(Height-h)/2;
            g.Clear(Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var p=ChatStyle.Round(new Rectangle(x,y,w,h),h/2))
            using(var b=new SolidBrush(Checked?ChatStyle.White:Color.FromArgb(76,76,79)))
            using(var knob=new SolidBrush(Checked?ChatStyle.Base:ChatStyle.White)){
                g.FillPath(b,p);g.FillEllipse(knob,x+m+(Checked?w-h:0),y+m,h-2*m,h-2*m);
            }
            TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,x-9,Height),ForeColor,TextFormatFlags.VerticalCenter|
                TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle);
        }
    }
    internal sealed class ChatCombo:ComboBox {
        public ChatCombo(){
            DropDownStyle=ComboBoxStyle.DropDownList;DrawMode=DrawMode.OwnerDrawFixed;FlatStyle=FlatStyle.Flat;
            BackColor=ChatStyle.Well;ForeColor=ChatStyle.White;
            using(var g=CreateGraphics())ItemHeight=(int)(g.DpiX/96f*24);
        }
        protected override void OnDrawItem(DrawItemEventArgs e){
            if(e.Index<0 || e.Index>=Items.Count)return;
            using(var b=new SolidBrush((e.State&DrawItemState.Selected)!=0?Color.FromArgb(59,59,62):BackColor))e.Graphics.FillRectangle(b,e.Bounds);
            var r=e.Bounds;r.Inflate(-7,0);
            TextRenderer.DrawText(e.Graphics,GetItemText(Items[e.Index]),Font,r,ForeColor,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
        }
        void DrawTop(Graphics g){
            if(Width<10 || Height<10)return;
            float z=g.DpiX/96f;int sz=(int)(17*z);
            using(var brush=new SolidBrush(Parent==null?ChatStyle.Base:Parent.BackColor))g.FillRectangle(brush,ClientRectangle);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var p=ChatStyle.Round(new Rectangle(0,0,Width-1,Height-1),(int)(9*z))){
                using(var b=new SolidBrush(BackColor))g.FillPath(b,p);
                if(Focused && ShowFocusCues)using(var pen=new Pen(ChatStyle.Muted))g.DrawPath(pen,p);
            }
            ChatStyle.Symbol(g,"down",new Rectangle(Width-sz-(int)(8*z),(Height-sz)/2,sz,sz),ChatStyle.Muted);
            TextRenderer.DrawText(g,Text,Font,new Rectangle((int)(9*z),0,Math.Max(1,Width-(int)(40*z)),Height),
                Enabled?ForeColor:ChatStyle.Muted,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
        }
        protected override void WndProc(ref Message m){
            base.WndProc(ref m);
            if(IsDisposed || !IsHandleCreated)return;
            if(m.Msg==15){using(var g=CreateGraphics())DrawTop(g);}
            else if((m.Msg==0x317 || m.Msg==0x318) && m.WParam!=IntPtr.Zero)using(var g=Graphics.FromHdc(m.WParam))DrawTop(g);
        }
    }
}
