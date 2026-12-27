using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SkyVoice {
    // A transparent, mouse-pass-through perimeter keeps the rounded edges
    // anti-aliased. The interior remains an ordinary, accessible Windows edit.
    sealed class Rim : NativeWindow, IDisposable {
        [StructLayout(LayoutKind.Sequential,Pack=1)]struct Blend {public byte op,flags,alpha,format;}
        [DllImport("user32.dll")]static extern bool UpdateLayeredWindow(IntPtr window,IntPtr dest,ref Point at,ref Size size,
            IntPtr source,ref Point start,int key,ref Blend blend,int flags);
        [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int how);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr order,int x,int y,int width,int height,uint flags);
        [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr image);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr image);
        [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
        readonly int bleed;
        readonly float zoom;
        public Rim(Form panel,float scale){
            zoom=scale;bleed=(int)Math.Round(10*zoom);
            CreateHandle(new CreateParams{Parent=panel.Handle,Style=unchecked((int)0x80000000),
                ExStyle=0x00080000|0x20|0x80|0x08000000|8,Caption=""});
        }
        internal void Move(Point at){
            if(Handle!=IntPtr.Zero)SetWindowPos(Handle,IntPtr.Zero,at.X-bleed,at.Y-bleed,0,0,0x15);
        }
        internal void Hide(){if(Handle!=IntPtr.Zero)ShowWindow(Handle,0);}
        internal void Draw(Rectangle bounds,List<Rectangle> shapes){
            var pos=new Point(bounds.Left-bleed,bounds.Top-bleed);
            var size=new Size(bounds.Width+bleed*2,bounds.Height+bleed*2);
            var zero=Point.Empty;
            using(var bmp=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb)){
                using(var g=Graphics.FromImage(bmp)){
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.TranslateTransform(bleed,bleed);
                    for(int i=0;i<shapes.Count;i++){
                        Rectangle rect=shapes[i];
                        int radius=i==0?rect.Height/2:(int)Math.Round(14*zoom);
                        // Feather only the outside, and leave the centre transparent.
                        for(int d=bleed-2;d>0;d-=2){
                            var shadow=Rectangle.Inflate(rect,d,d);
                            shadow.Offset(0,(int)zoom);
                            using(var brush=new SolidBrush(Color.FromArgb(8,0,0,0)))
                            using(var p=Art.Round(shadow,radius+d))g.FillPath(brush,p);
                        }
                    }
                    for(int i=0;i<shapes.Count;i++){
                        Rectangle rect=shapes[i];
                        int radius=i==0?rect.Height/2:(int)Math.Round(14*zoom);
                        int stroke=Math.Max(1,(int)Math.Round(zoom));
                        using(var b=new SolidBrush(Art.Edge))
                        using(var p=Art.Round(rect,radius))g.FillPath(b,p);
                        rect.Inflate(-stroke,-stroke);
                        using(var b=new SolidBrush(Art.Ink))
                        using(var p=Art.Round(rect,radius-stroke))g.FillPath(b,p);
                        // Cut a hole through both the shadow and the rim.
                        rect.Inflate(-2,-2);
                        g.CompositingMode=CompositingMode.SourceCopy;
                        using(var p=Art.Round(rect,radius-stroke-2))g.FillPath(Brushes.Transparent,p);
                        g.CompositingMode=CompositingMode.SourceOver;
                    }
                }
                var blend=new Blend{alpha=255,format=1};
                IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
                IntPtr image=bmp.GetHbitmap(Color.FromArgb(0));
                IntPtr old=SelectObject(dc,image);
                try{
                    if(UpdateLayeredWindow(Handle,IntPtr.Zero,ref pos,ref size,dc,ref zero,0,ref blend,2))
                        ShowWindow(Handle,8);
                }finally{SelectObject(dc,old);DeleteObject(image);DeleteDC(dc);}
            }
        }
        public void Dispose(){if(Handle!=IntPtr.Zero)DestroyHandle();}
    }
}
