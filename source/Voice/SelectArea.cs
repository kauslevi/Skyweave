using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Automation;
using System.Threading.Tasks;

namespace SkyVoice {
    // An outline is enough to point at content. No image or screen recording.
    internal sealed class SelectArea:Form {
        Point start;
        Rectangle chosen;
        readonly Timer timeout=new Timer{Interval=30000};
        bool selecting,marked;
        readonly Action<Rectangle> selected;
        readonly Func<bool> valid;
        internal SelectArea(Screen screen,Action<Rectangle> onSelect,Func<bool> check){
            selected=onSelect;valid=check;
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            Bounds=screen.Bounds;AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=false;TopMost=true;
            Cursor=Cursors.Cross;DoubleBuffered=true;BackColor=Color.FromArgb(40,23,36);Opacity=.35;
            KeyPreview=true;
            KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)Close();};
            timeout.Tick+=(s,e)=>Close();timeout.Start();
            Deactivate+=(s,e)=>{if(!marked && !Disposing && !IsDisposed)Close();};
        }
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button!=MouseButtons.Left){Close();return;}
            if(marked)return;
            start=e.Location;selecting=Capture=true;Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e){
            if(!selecting)return;
            chosen=Rectangle.Intersect(ClientRectangle,Rectangle.FromLTRB(Math.Min(e.X,start.X),Math.Min(e.Y,start.Y),
                Math.Max(e.X,start.X),Math.Max(e.Y,start.Y)));
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e){
            if(!selecting)return;
            selecting=Capture=false;
            if(chosen.Width<20 || chosen.Height<20 || !valid()){Close();return;}
            marked=true;
            Cursor=Cursors.Default;var screen=RectangleToScreen(chosen);
            var band=new Region(chosen);band.Exclude(Rectangle.Inflate(chosen,-4,-4));
            Region=band;BackColor=Color.FromArgb(255,139,152);Opacity=1;
            timeout.Stop();timeout.Start();Invalidate();selected(screen);
        }
        protected override void OnPaint(PaintEventArgs e){
            if(marked)return;
            using(var pen=new Pen(Color.White,4))if(selecting)e.Graphics.DrawRectangle(pen,chosen);
            if(!selecting)TextRenderer.DrawText(e.Graphics,"Drag around the area   ·   Esc cancels",SystemFonts.MessageBoxFont,
                new Rectangle(0,30,Width,44),Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }
        protected override void Dispose(bool disposing){if(disposing)timeout.Dispose();base.Dispose(disposing);}
    }
    internal static class PickText {
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        static string Read(IntPtr target,int pid){
            try{
                if(target==IntPtr.Zero || GetForegroundWindow()!=target)return "";
                var focus=AutomationElement.FocusedElement;
                if(focus==null || focus.Current.ProcessId!=pid || focus.Current.IsPassword || focus.Current.IsOffscreen)return "";
                object value;
                if(!focus.TryGetCurrentPattern(TextPattern.Pattern,out value))return "";
                var parts=((TextPattern)value).GetSelection();
                if(parts.Length!=1)return "";
                string result=parts[0].GetText(1600).Trim();
                if(GetForegroundWindow()!=target || !Automation.Compare(focus,AutomationElement.FocusedElement))return "";
                return result;
            }catch(Exception){return "";}
        }
        internal static async Task<string> Capture(IntPtr target,int pid){
            var work=Task.Run(()=>Read(target,pid));
            return await Task.WhenAny(work,Task.Delay(1500))==work?work.Result:"";
        }
    }
}
