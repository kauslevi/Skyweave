using System;

namespace SkyVoice {
    // Pixel calculations only. The form supplies measurements and monitor geometry.
    internal sealed class ReplyLayout {
        internal const string Title="Skyweave Voice reply",Field="Reply",Submit="Send";
        internal const int Bar=36,Card=290;
        internal readonly int Width,TitleLeft,TitleWidth,EditorTop,Height;
        internal readonly int FieldLeft,FieldWidth,InputLeft,InputWidth,SendLeft,SendWidth;
        internal readonly bool Expanded,CanSend,InputFocus;

        static int Pixels(float scale,int value){return (int)Math.Round(value*scale);}

        internal ReplyLayout(float scale,int measuredTitle,bool editing,bool privacy,bool focused)
            :this(scale,measuredTitle,0,editing,privacy,focused){}

        internal ReplyLayout(float scale,int measuredTitle,int measuredField,bool editing,bool privacy,bool focused){
            Expanded=editing;
            CanSend=editing && !privacy;
            InputFocus=editing && focused;
            TitleLeft=Pixels(scale,36);
            int compact=Math.Max(Pixels(scale,218),measuredTitle+2*TitleLeft+Pixels(scale,6));
            FieldLeft=Pixels(scale,12);
            FieldWidth=Pixels(scale,40);
            if(editing)FieldWidth=Math.Max(FieldWidth,measuredField+Pixels(scale,3));
            InputLeft=FieldLeft+FieldWidth+Pixels(scale,8);
            SendWidth=Pixels(scale,58);
            int right=Pixels(scale,10)+SendWidth+Pixels(scale,16);
            // Keep the normal card size unless a wide font would squeeze the editor.
            int minimum=InputLeft+Pixels(scale,120)+right;
            Width=editing?Math.Max(minimum,Math.Max(Pixels(scale,Card),compact)):compact;
            TitleWidth=Width-2*TitleLeft;
            EditorTop=Pixels(scale,Bar)+Pixels(scale,6);
            Height=editing?EditorTop+Pixels(scale,48):Pixels(scale,Bar);
            SendLeft=Width-Pixels(scale,10)-SendWidth;
            InputWidth=SendLeft-Pixels(scale,16)-InputLeft;
        }

        internal static int Clamp(int value,int min,int max){
            return Math.Max(min,Math.Min(max,value));
        }

        // If neither side fits, bound the window to the larger clear vertical
        // space. The editor, guard and warning precede optional lower cards.
        internal static int FitHeight(int left,int top,int right,int safeBottom,
                int workLeft,int workTop,int workRight,int workBottom,int width,int height,int gap){
            int capacity=workBottom-workTop-2*gap;
            if(Math.Max(left-workLeft,workRight-right)<width+2*gap){
                capacity=Math.Min(capacity,Math.Max(top-workTop,workBottom-safeBottom)-2*gap);
            }
            // No usable strip at all. Leave the non-overlap decision to Place.
            return capacity>0?Math.Min(height,capacity):height;
        }

        // Coordinates include the work area's origin, which can be negative.
        // Prefer room for a full card. Never choose a side narrower than the panel.
        internal static void Place(int left,int top,int right,int bottom,int safeBottom,
                int workLeft,int workTop,int workRight,int workBottom,int width,int height,
                int bar,int gap,int reserve,out int x,out int y){
            int minX=workLeft+gap,maxX=workRight-gap-width;
            int minY=workTop+gap,maxY=workBottom-gap-height;
            int roomRight=workRight-right-2*gap,roomLeft=left-workLeft-2*gap;
            if(Math.Max(roomLeft,roomRight)>=width){
                bool useLeft=roomRight<width || (roomRight<reserve && roomLeft>roomRight);
                x=Clamp(useLeft?left-gap-width:right+gap,minX,maxX);
                y=Clamp(top+Math.Max(0,(bottom-top-bar)/2),minY,maxY);
                return;
            }
            x=Clamp(left+(right-left-width)/2,minX,maxX);
            int below=Math.Max(minY,safeBottom+gap),above=Math.Min(maxY,top-gap-height);
            if(below<=maxY){y=below;return;}
            if(above>=minY){y=above;return;}
            // Keep the editor and warnings above other cards when a tall stack
            // cannot fit. Prefer leaving lower content offscreen to covering the host.
            if(below+bar<=workBottom-gap){y=below;return;}
            y=above;
        }
    }
}
