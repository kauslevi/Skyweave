using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
namespace SkyVoice {
    internal static class Dock {
        [StructLayout(LayoutKind.Sequential)]struct Box {public int left,top,right,bottom;}
        delegate bool Visit(IntPtr h,IntPtr context);
        [DllImport("user32.dll")]static extern bool EnumWindows(Visit v,IntPtr arg);
        [DllImport("user32.dll")]static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Box b);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder text,int count);
        [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int result,int size);
        internal sealed class Candidate {
            public IntPtr Handle;
            public Rectangle Rect;
            public string Class;
        }
        internal static List<Candidate> Windows(HashSet<int> ids){
            var windows=new List<Candidate>();
            if(ids==null || ids.Count==0)return windows;
            EnumWindows(delegate(IntPtr h,IntPtr data){
                int id,cloaked; Box b;
                if(GetWindowThreadProcessId(h,out id)==0 || !ids.Contains(id) ||
                    !IsWindowVisible(h) || IsIconic(h) || !GetWindowRect(h,out b) ||
                    (DwmGetWindowAttribute(h,14,out cloaked,4)==0 && cloaked!=0))return true;
                var cls=new StringBuilder(192);
                GetClassName(h,cls,cls.Capacity);
                var r=Rectangle.FromLTRB(b.left,b.top,b.right,b.bottom);
                if(r.Width>0 && r.Height>0)windows.Add(new Candidate{Handle=h,Rect=r,Class=cls.ToString()});
                return true;
            },IntPtr.Zero);
            return windows;
        }
        // The actual floating control includes a transparent margin for its
        // shadow. The WinUI host behind it can span the entire monitor.
        internal static Rectangle Anchor(IEnumerable<Candidate> windows,float scale){
            Rectangle best=Rectangle.Empty,host=Rectangle.Empty;
            var controls=new List<Rectangle>();
            double bestScore=Double.MaxValue;
            int shadow=(int)Math.Round(22.67*scale);
            int height=(int)Math.Round(36*scale);
            foreach(var w in windows){
                Rectangle r=w.Rect;
                if(w.Class=="WinUIDesktopWin32WindowClass" && r.Width>=640*scale && r.Height<=280*scale){
                    host=r;continue;
                }
                if(w.Class!="OpenAI.Skydive.Overlay" || r.Width<24*scale || r.Width>780*scale ||
                   r.Height<24*scale || r.Height>195*scale)continue;
                var area=Screen.FromRectangle(r).Bounds;
                if(!r.IntersectsWith(area))continue;
                // Prefer the top-center control over annotation or task windows.
                double score=Math.Abs(r.Top+shadow-area.Top-height/2)*3+
                    Math.Abs(r.Left+r.Width/2-area.Left-area.Width/2)+
                    Math.Abs(r.Height-height-shadow*2)*2;
                if(r.Height>=height+shadow && r.Width>=height+shadow){
                    int pad=Math.Min(shadow,Math.Min((r.Height-height)/2,(r.Width-height)/2));
                    r.Inflate(-pad,-pad);
                }
                controls.Add(r);
                if(score>=bestScore)continue;
                bestScore=score;
                best=r;
            }
            if(!best.IsEmpty){
                // The icon and its wider status/stop badge can share one window.
                // Protect both sides, including the Voice rim. Keep the vertical
                // alignment on the icon, independent of the badge underneath.
                if(best.Width<144*scale){
                    int cx=best.Left+best.Width/2;
                    int half=(int)Math.Ceiling(54*scale),rim=(int)Math.Ceiling(10*scale);
                    int left=Math.Min(cx-half,best.Left-rim),right=Math.Max(cx+half,best.Right+rim);
                    foreach(var other in controls){
                        if(other==best || other.Width>320*scale ||
                           Math.Abs(other.Left+other.Width/2-cx)>36*scale ||
                           other.Top>best.Bottom+32*scale || other.Bottom<best.Top-16*scale)continue;
                        left=Math.Min(left,other.Left-rim);
                        right=Math.Max(right,other.Right+rim);
                    }
                    best=Rectangle.FromLTRB(left,best.Top,right,best.Bottom);
                }
                return best;
            }
            if(!host.IsEmpty){
                int half=(int)Math.Round(120*scale);
                return new Rectangle(host.Left+host.Width/2-half,host.Top+(int)Math.Round(26*scale),half*2,height);
            }
            return Rectangle.Empty;
        }
        // Move out immediately as Skydive expands. Wait for a stable smaller
        // control before moving in, so animation frames cannot pull Voice across it.
        internal sealed class Transition {
            Rectangle pending;
            long since;
            internal void Reset(){pending=Rectangle.Empty;}
            internal Rectangle Resolve(Rectangle last,Rectangle next,long now){
                if(last.IsEmpty || next.Width>=last.Width ||
                   Math.Abs(last.Left+last.Width/2-next.Left-next.Width/2)>last.Width/2){
                    Reset();return next;
                }
                if(pending!=next){pending=next;since=now;}
                if(now-since<300)return Rectangle.FromLTRB(Math.Min(last.Left,next.Left),last.Top,
                    Math.Max(last.Right,next.Right),last.Bottom);
                Reset();return next;
            }
        }
        internal static int SafeBottom(Rectangle anchor,int barHeight){
            // On very narrow monitors the alternative position is below the icon.
            return anchor.Width<barHeight*5 ? Math.Max(anchor.Bottom,anchor.Top+(int)Math.Ceiling(barHeight*2.2)):anchor.Bottom;
        }
        internal static Point Place(Rectangle anchor,Rectangle area,Size panel,int barHeight,int gap,int reserve){
            int x,y;
            ReplyLayout.Place(anchor.Left,anchor.Top,anchor.Right,anchor.Bottom,SafeBottom(anchor,barHeight),
                area.Left,area.Top,area.Right,area.Bottom,panel.Width,panel.Height,barHeight,gap,reserve,out x,out y);
            return new Point(x,y);
        }
    }
}
