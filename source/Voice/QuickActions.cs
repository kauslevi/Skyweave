using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SkyVoice {
    // Native buttons retain keyboard focus, accessible names and click actions.
    sealed class Choice:Button {
        internal bool Selected;
        bool over;
        internal Choice(string name,string title,float zoom,int index){
            Name=name;Text=title;AccessibleName=title;TabIndex=index;
            Cursor=Cursors.Hand;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            BackColor=Art.Ink;DoubleBuffered=true;
            Font=new Font("Segoe UI",12.5f*zoom,FontStyle.Regular,GraphicsUnit.Pixel);
        }
        protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Art.Ink);g.SmoothingMode=SmoothingMode.AntiAlias;
            bool active=Enabled && (over || (Focused && ShowFocusCues));
            bool mode=Name.StartsWith("Narration",StringComparison.Ordinal);
            var fill=Selected?Art.Snow:active?Art.Hover:mode?Art.Raised:Art.Ink;
            using(var path=Art.Round(new Rectangle(1,1,Width-2,Height-2),Height/2)){
                using(var b=new SolidBrush(fill))g.FillPath(b,path);
                if(!mode || (Focused && ShowFocusCues)){
                    using(var pen=new Pen(Focused && ShowFocusCues?Art.Soft:Art.Edge,Math.Max(1f,Height/28f)))g.DrawPath(pen,path);
                }
            }
            var color=!Enabled?Color.FromArgb(144,144,148):Selected?Art.Ink:Art.Snow;
            var flags=TextFormatFlags.NoPadding|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;
            var bounds=ClientRectangle;
            if(!mode){
                float unit=Height/28f;
                int advance=(int)Math.Round(18*unit);
                int width=TextRenderer.MeasureText(g,Text,Font,Size.Empty,flags).Width;
                int left=(Width-advance-width)/2;
                if(left>=4*unit){
                    var saved=g.Save();
                    g.TranslateTransform(left,Height/2f-7*unit);g.ScaleTransform(unit,unit);
                    DrawMark(g,color);
                    g.Restore(saved);
                    bounds.X+=advance;bounds.Width-=advance;
                }
            }
            TextRenderer.DrawText(g,Text,Font,bounds,color,flags);
        }
        void DrawMark(Graphics g,Color color){
            using(var p=new Pen(color,1.2f)){
                p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                if(Name=="DesktopTools"){
                    for(int i=0;i<4;i++)
                        using(var box=Art.Round(new Rectangle(1+7*(i%2),1+7*(i/2),5,5),2))g.DrawPath(p,box);
                }else if(Name=="ClearSpeech"){
                    g.DrawLine(p,2,3.5f,12,3.5f);g.DrawLine(p,5.5f,1.5f,8.5f,1.5f);
                    g.DrawLines(p,new[]{new PointF(3.5f,4),new PointF(4,12),new PointF(10,12),new PointF(10.5f,4)});
                }else if(Name=="RecentSpeech"){
                    g.DrawEllipse(p,1.5f,1.5f,11,11);
                    g.DrawLines(p,new[]{new PointF(7,3.8f),new PointF(7,7),new PointF(9.2f,8.3f)});
                }else if(Text=="Stop"){
                    using(var box=Art.Round(new Rectangle(2,2,10,10),2))
                    using(var b=new SolidBrush(color))g.FillPath(b,box);
                }else{
                    g.DrawArc(p,2,2,10,10,208,299);
                    g.DrawLines(p,new[]{new PointF(2,1.7f),new PointF(2,5.2f),new PointF(5.5f,5.2f)});
                }
            }
        }
    }
    sealed class HistoryRow:Button {
        readonly float zoom;
        bool over;
        internal readonly RecentSpeech.Entry Entry;
        int S(int n){return (int)Math.Round(n*zoom);}
        internal HistoryRow(RecentSpeech.Entry entry,float scale,int width,int i){
            Entry=entry;zoom=scale;TabIndex=i;AccessibleName="Replay "+entry.At+" "+entry.Line;
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;DoubleBuffered=true;BackColor=Art.Ink;
            Font=new Font("Segoe UI",13*zoom,FontStyle.Regular,GraphicsUnit.Pixel);
            Cursor=Cursors.Hand;Width=width;
            Height=Math.Max(S(42),S(20)+TextRenderer.MeasureText(entry.Line,Font,new Size(Width-S(76),4096),
                TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding).Height);
        }
        protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(over||Focused?Art.Raised:Art.Ink);g.SmoothingMode=SmoothingMode.AntiAlias;
            var accent=Enabled?Art.Snow:Art.Soft;
            using(var p=new Pen(Art.Edge))g.DrawLine(p,0,0,Width,0);
            using(var b=new SolidBrush(accent))g.FillPolygon(b,new[]{new Point(S(3),S(14)),new Point(S(3),S(23)),new Point(S(10),S(18))});
            using(var font=new Font("Segoe UI Semibold",10.5f*zoom,FontStyle.Regular,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,Entry.At,font,new Rectangle(S(15),S(11),S(52),S(15)),Art.Soft,TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g,Entry.Line,Font,new Rectangle(S(68),S(9),Width-S(74),Height-S(12)),Art.Snow,
                TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
        }
    }
    sealed class HistoryView:Panel {
        internal event Action<string> Play;
        readonly float scale;
        internal HistoryView(float zoom){
            scale=zoom;Name="VoiceHistory";AccessibleName="Spoken replies this session";
            BackColor=Art.Ink;DoubleBuffered=true;AutoScroll=true;Visible=false;
        }
        internal void LoadItems(RecentSpeech items){
            SuspendLayout();
            try{
                AutoScrollPosition=Point.Empty;
                while(Controls.Count>0){var c=Controls[0];Controls.RemoveAt(0);c.Dispose();}
                int y=0,w=Width-SystemInformation.VerticalScrollBarWidth-2;
                for(int i=0;i<items.Count;i++){
                    var row=new HistoryRow(items[i],scale,w,i){Top=y};
                    row.Click+=(s,e)=>{if(Play!=null)Play(row.Entry.Line);};
                    Controls.Add(row);y+=row.Height;
                }
                AutoScrollMinSize=new Size(0,y);
            }finally{ResumeLayout();}
        }
    }
}
