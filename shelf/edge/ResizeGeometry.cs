using System;
using System.Drawing;

namespace Shelf.Edge
{
    [Flags]
    internal enum ResizeSide
    {
        None=0,Left=1,Top=2,Right=4,Bottom=8,
        TopLeft=Top|Left,TopRight=Top|Right,BottomLeft=Bottom|Left,BottomRight=Bottom|Right
    }

    internal static class ResizeGeometry
    {
        // Logical units, matching the limits in Layout.Clamp. A folded header
        // retains its expanded height even when it sits at the bottom of the screen.
        const float MinWidth=216,MinHeight=170,Header=46,Grip=6,Corner=15;
        internal static void Grips(float w,float h,bool collapsed,Action<ResizeSide,RectangleF> add)
        {
            add(ResizeSide.Left,new RectangleF(0,0,Grip,h));
            add(ResizeSide.Right,new RectangleF(w-Grip,0,Grip,h));
            add(ResizeSide.Top,new RectangleF(0,0,w,Grip));
            add(ResizeSide.Bottom,new RectangleF(0,h-Grip,w,Grip));
            // Corners are registered last, taking priority where edges meet.
            add(ResizeSide.TopLeft,new RectangleF(0,0,Corner,Corner));
            add(ResizeSide.TopRight,new RectangleF(w-Corner,0,Corner,Corner));
            add(ResizeSide.BottomLeft,new RectangleF(0,h-Corner,Corner,Corner));
            add(ResizeSide.BottomRight,collapsed?new RectangleF(w-Corner,h-Corner,Corner,Corner):
                new RectangleF(w-30,h-29,30,29));
        }
        internal static RectangleF FromHeader(RectangleF start,ResizeSide side,float dx,float dy,
            SizeF work,out bool folded)
        {
            // A deliberate outward pull expands the header, anchored at its
            // opposite edge. Sideways drags keep the old expanded height.
            bool up=(side&ResizeSide.Top)!=0&&dy<=-8&&start.Top+Header>=MinHeight;
            bool down=(side&ResizeSide.Bottom)!=0&&dy>=8&&work.Height-start.Top>=MinHeight;
            folded=!up&&!down;
            if(folded)side&=ResizeSide.Left|ResizeSide.Right;
            else start.Height=Header;
            return Adjust(start,side,dx,dy,work);
        }
        internal static RectangleF Adjust(RectangleF start,ResizeSide side,float dx,float dy,SizeF work)
        {
            // Always use the bounds at mouse-down. The opposite edge stays put
            // at minimum size, at the screen boundary and after drag reversal.
            float l=start.Left,t=start.Top,r=start.Right,b=start.Bottom;
            if((side&ResizeSide.Left)!=0)l=Math.Max(0,Math.Min(r-MinWidth,l+(float)Math.Round(dx)));
            else if((side&ResizeSide.Right)!=0)r=Math.Min(work.Width,Math.Max(l+MinWidth,r+(float)Math.Round(dx)));
            if((side&ResizeSide.Top)!=0)t=Math.Max(0,Math.Min(b-MinHeight,t+(float)Math.Round(dy)));
            else if((side&ResizeSide.Bottom)!=0)b=Math.Min(work.Height,Math.Max(t+MinHeight,b+(float)Math.Round(dy)));
            return RectangleF.FromLTRB(l,t,r,b);
        }
    }
}
