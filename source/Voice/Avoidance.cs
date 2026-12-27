using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace SkyVoice {
    // Ordinary pointer movement is never a reason to dodge a click. Only
    // inspect foreground control geometry and capture ownership, never text.
    internal sealed class Avoidance {
        const int ManualMs=15000, SettleMs=1800;
        internal enum Block { None, Focus, Drag }
        readonly Func<Rectangle,Point,int,Block> inspect;
        long manualUntil,settleUntil;
        bool aside;

        internal Avoidance():this(Inspect){}
        internal Avoidance(Func<Rectangle,Point,int,Block> inspect){this.inspect=inspect;}
        internal void Reset(){aside=false;manualUntil=settleUntil=0;}
        internal void MoveAside(long nowMs){manualUntil=nowMs+ManualMs;}

        internal Point Place(Rectangle anchor,Rectangle work,Size panel,int barHeight,
                int gap,int reserve,Point cursor,long nowMs,bool freeze,bool enabled){
            var home=new Rectangle(Dock.Place(anchor,work,panel,barHeight,gap,reserve),panel);
            var alternate=Alternate(anchor,work,home,gap,barHeight);
            if(alternate==home)return home.Location;
            if(freeze)return aside?alternate.Location:home.Location;
            bool manual=nowMs<manualUntil;
            if(!enabled && !manual){Reset();return home.Location;}
            var block=enabled?inspect(home,cursor,barHeight):Block.None;
            if(block!=Block.None)settleUntil=nowMs+SettleMs;
            var nearHome=Rectangle.Inflate(home,gap,gap).Contains(cursor);
            var nearAlt=Rectangle.Inflate(alternate,gap,gap).Contains(cursor);
            if(!aside){
                // Keep direct access to the speaker and reply field even if
                // a caret appears underneath them while the pointer is here.
                if(manual || (!nearAlt && (block==Block.Drag || (block==Block.Focus && !nearHome))))
                    aside=true;
            }else if(!manual && nowMs>=settleUntil && !nearHome && !nearAlt){
                aside=false;
            }
            return aside?alternate.Location:home.Location;
        }

        static Rectangle Alternate(Rectangle anchor,Rectangle work,Rectangle home,int gap,int barHeight){
            var safe=Rectangle.Inflate(work,-gap,-gap);
            bool right=home.Left>=anchor.Right;
            var other=home;
            other.X=right?anchor.Left-home.Width-gap:anchor.Right+gap;
            if(safe.Contains(other) && !other.IntersectsWith(home))return other;
            // Near a monitor edge there may be room on only one side.
            other=home;
            other.Y=Math.Max(home.Bottom,Dock.SafeBottom(anchor,barHeight))+gap;
            if(safe.Contains(other))return other;
            other.Y=Math.Min(home.Top,anchor.Top)-home.Height-gap;
            if(safe.Contains(other))return other;
            return home;
        }

        [StructLayout(LayoutKind.Sequential)]struct Box {internal int left,top,right,bottom;}
        [StructLayout(LayoutKind.Sequential)]struct Gui {
            internal int size,flags;
            internal IntPtr active,focus,capture,menu,moving,caret;
            internal Box rect;
        }
        [DllImport("user32.dll")]static extern bool GetGUIThreadInfo(uint thread,ref Gui info);
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("kernel32.dll")]static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr hwnd,ref Point pt);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out Box box);
        [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr hwnd,int flags);
        static bool External(IntPtr h){
            uint pid;
            return h!=IntPtr.Zero && GetWindowThreadProcessId(h,out pid)!=0 && pid!=GetCurrentProcessId();
        }
        static Block Inspect(Rectangle home,Point cursor,int barHeight){
            var info=new Gui{size=Marshal.SizeOf(typeof(Gui))};
            if(!GetGUIThreadInfo(0,ref info))return Block.None;
            if((External(info.capture) || External(info.moving)) &&
                Rectangle.Inflate(home,barHeight/2,barHeight/2).Contains(cursor))return Block.Drag;
            if(External(info.caret)){
                var a=new Point(info.rect.left,info.rect.top);
                var b=new Point(info.rect.right,info.rect.bottom);
                if(ClientToScreen(info.caret,ref a) && ClientToScreen(info.caret,ref b) &&
                    home.IntersectsWith(new Rectangle(a.X,a.Y,Math.Max(1,b.X-a.X),Math.Max(1,b.Y-a.Y))))
                    return Block.Focus;
            }
            Box box;
            if(External(info.focus) && GetAncestor(info.focus,2)!=info.focus && GetWindowRect(info.focus,out box)){
                var focus=Rectangle.FromLTRB(box.left,box.top,box.right,box.bottom);
                if(focus.Width>0 && focus.Height>0 && focus.Height<=barHeight*2 &&
                   focus.Width<=barHeight*10 && home.IntersectsWith(focus))return Block.Focus;
            }
            return Block.None;
        }
    }
}
