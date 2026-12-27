using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SkyVoice {
    sealed class VolumeSlider : Control {
        readonly float scale;
        readonly Font number;
        int level;
        bool dragging, over;
        int Unit(int n){return (int)Math.Round(n*scale);}
        int Start { get {return Unit(58);} }
        int End { get {return Width-Unit(46);} }
        public event Action<int> Changed;
        public int Value {
            get{return level;}
            set{
                int next=Math.Max(0,Math.Min(100,value));
                if(next==level)return;
                level=next;
                Invalidate();
                if(IsHandleCreated)AccessibilityNotifyClients(AccessibleEvents.ValueChange,-1);
                if(Changed!=null)Changed(next);
            }
        }
        public VolumeSlider(float zoom,int volume) {
            scale=zoom;
            Name="VoiceVolume";AccessibleName="Voice volume";AccessibleRole=AccessibleRole.Slider;
            AccessibleDescription="Volume for spoken replies and warnings. Use the arrow keys to adjust.";
            BackColor=Art.Ink;TabStop=true;DoubleBuffered=true;
            SetStyle(ControlStyles.Selectable|ControlStyles.ResizeRedraw,true);
            Font=new Font("Segoe UI Semibold",Unit(12),FontStyle.Regular,GraphicsUnit.Pixel);
            number=new Font("Segoe UI Semibold",Unit(12),FontStyle.Regular,GraphicsUnit.Pixel);
            Value=volume;
        }
        sealed class AccessibleSlider : ControlAccessibleObject {
            readonly VolumeSlider slider;
            public AccessibleSlider(VolumeSlider control):base(control){slider=control;}
            public override string Value {
                get{return slider.Value+"%";}
                set{int n;if(value!=null && int.TryParse(value.Trim().TrimEnd('%'),out n))slider.Value=n;}
            }
        }
        protected override AccessibleObject CreateAccessibilityInstance(){return new AccessibleSlider(this);}
        protected override bool IsInputKey(Keys keyData){
            switch(keyData&Keys.KeyCode){
                case Keys.Left:case Keys.Right:case Keys.Down:case Keys.Up:case Keys.Home:case Keys.End:
                case Keys.PageUp:case Keys.PageDown:return true;
            }
            return base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            int delta=e.Shift?5:1;
            switch(e.KeyCode){
                case Keys.Left:case Keys.Down:Value-=delta;break;
                case Keys.Right:case Keys.Up:Value+=delta;break;
                case Keys.Home:Value=0;break;
                case Keys.End:Value=100;break;
                case Keys.PageUp:Value+=10;break;
                case Keys.PageDown:Value-=10;break;
                default:base.OnKeyDown(e);return;
            }
            e.SuppressKeyPress=true;
        }
        void Adjust(int x){Value=(int)Math.Round((x-Start)*100.0/(End-Start));}
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left)return;
            Focus();
            if(e.X>=Start-Unit(10) && e.X<=End+Unit(10)){dragging=true;Capture=true;Adjust(e.X);}
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            if(dragging)Adjust(e.X);
            bool inside=e.X>=Start-Unit(10) && e.X<=End+Unit(10);
            if(inside!=over){over=inside;Cursor=over?Cursors.Hand:Cursors.Default;Invalidate();}
        }
        protected override void OnMouseUp(MouseEventArgs e){
            if(dragging && e.Button==MouseButtons.Left){Adjust(e.X);dragging=false;Capture=false;}
            base.OnMouseUp(e);Invalidate();
        }
        protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture)dragging=false;base.OnMouseCaptureChanged(e);}
        protected override void OnMouseLeave(EventArgs e){over=false;Cursor=Cursors.Default;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseWheel(MouseEventArgs e){if(Focused || over)Value+=Math.Sign(e.Delta)*5;}
        protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
        protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
        protected override void OnPaint(PaintEventArgs e){
            Graphics g=e.Graphics;g.Clear(Art.Ink);g.SmoothingMode=SmoothingMode.AntiAlias;
            int cy=Height/2,x=Start+(int)Math.Round((End-Start)*level/100.0);
            Color accent=level==0?Art.Soft:Art.Snow;
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g,"Volume",Font,new Rectangle(Unit(4),0,Start-Unit(12),Height),
                Art.Snow,flags);
            TextRenderer.DrawText(g,level+"%",number,new Rectangle(End+Unit(8),0,Width-End-Unit(10),Height),
                Art.Snow,flags|TextFormatFlags.Right);
            using(var rail=new Pen(Color.FromArgb(84,84,88),Unit(3)))
            using(var fill=new Pen(accent,Unit(3))){
                rail.StartCap=rail.EndCap=fill.StartCap=fill.EndCap=LineCap.Round;
                g.DrawLine(rail,Start,cy,End,cy);
                if(level>0)g.DrawLine(fill,Start,cy,x,cy);
            }
            int radius=Unit(over||dragging?6:5);
            if((Focused && ShowFocusCues)||over||dragging){
                int halo=radius+Unit(4);
                using(var brush=new SolidBrush(Color.FromArgb(58,accent)))g.FillEllipse(brush,x-halo,cy-halo,halo*2,halo*2);
            }
            using(var brush=new SolidBrush(Art.Snow))g.FillEllipse(brush,x-radius,cy-radius,2*radius,2*radius);
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(0,0,Width-1,Height-1),Art.Snow,Art.Ink);
        }
        protected override void Dispose(bool disposing){if(disposing)number.Dispose();base.Dispose(disposing);}
    }
}
