// Compile with ResizeGeometry.cs. Does not create windows or read preferences.
using System;
using System.Drawing;

namespace Shelf.Edge
{
    static class ResizeTests
    {
        static int checks;
        static void Check(bool value,string message)
        {
            if(!value)throw new InvalidOperationException(message);
            checks++;
        }
        static ResizeSide Hit(float x,float y,bool folded)
        {
            ResizeSide found=ResizeSide.None;
            ResizeGeometry.Grips(320,folded?46:350,folded,delegate(ResizeSide side,RectangleF box){
                if(box.Contains(x,y))found=side;
            });
            return found;
        }
        static int Main()
        {
            var sides=new[]{ResizeSide.Left,ResizeSide.Top,ResizeSide.Right,ResizeSide.Bottom,
                ResizeSide.TopLeft,ResizeSide.TopRight,ResizeSide.BottomLeft,ResizeSide.BottomRight};
            int[] x={4,125,317,150,9,311,8,305},y={30,3,60,348,10,9,336,335};
            for(int i=0;i<sides.Length;i++)Check(Hit(x[i],y[i],false)==sides[i],"edge");
            Check(Hit(235,21,false)==ResizeSide.None&&Hit(303,22,false)==ResizeSide.None,"header");
            Check(Hit(3,22,true)==ResizeSide.Left&&Hit(317,25,true)==ResizeSide.Right&&
                Hit(50,45,true)==ResizeSide.Bottom&&Hit(75,3,true)==ResizeSide.Top,"folded");
            Check(Hit(303,22,true)==ResizeSide.None&&Hit(53,28,true)==ResizeSide.None,"folded controls");
            var start=new RectangleF(200,300,320,350);
            var work=new SizeF(1450,820);
            var grown=ResizeGeometry.Adjust(start,ResizeSide.TopLeft,-50,-42,work);
            Check(grown==new RectangleF(150,258,370,392),"upper left expansion");
            var shrunken=ResizeGeometry.Adjust(start,ResizeSide.BottomRight,-54,-102,work);
            Check(shrunken==new RectangleF(200,300,266,248),"lower right reduction");
            var folded=new RectangleF(10,774,320,350);
            Check(ResizeGeometry.Adjust(folded,ResizeSide.Left,-100,50,work)==
                new RectangleF(0,774,330,350),"folded height");
            bool closed;
            Check(ResizeGeometry.FromHeader(folded,ResizeSide.Bottom,0,90,work,out closed)==folded&&closed,
                "cannot open past task bar");
            Check(ResizeGeometry.FromHeader(folded,ResizeSide.Top,0,-7,work,out closed)==folded&&closed,
                "avoid accidental opening");
            Check(ResizeGeometry.FromHeader(folded,ResizeSide.Top,0,-8,work,out closed)==
                new RectangleF(10,650,320,170)&&!closed,"pull up");
            Check(ResizeGeometry.FromHeader(start,ResizeSide.Bottom,0,184,work,out closed)==
                new RectangleF(200,300,320,230)&&!closed,"pull down");
            Check(ResizeGeometry.FromHeader(start,ResizeSide.TopLeft,-14,-183,work,out closed)==
                new RectangleF(186,117,334,229)&&!closed,"pull corner");
            Check(ResizeGeometry.FromHeader(start,ResizeSide.BottomLeft,-12,1,work,out closed)==
                new RectangleF(188,300,332,350)&&closed,"horizontal only");
            foreach(var side in sides){
                for(int dx=-2000;dx<=2000;dx+=53)for(int dy=-2000;dy<=2000;dy+=61){
                    var r=ResizeGeometry.Adjust(start,side,dx,dy,work);
                    Check(r.Left>=0&&r.Top>=0&&r.Right<=work.Width&&r.Bottom<=work.Height,"work area");
                    Check(r.Width>=216&&r.Height>=170,"minimum");
                    if((side&ResizeSide.Left)==0)Check(r.Left==start.Left,"left anchor");
                    if((side&ResizeSide.Right)==0)Check(r.Right==start.Right,"right anchor");
                    if((side&ResizeSide.Top)==0)Check(r.Top==start.Top,"top anchor");
                    if((side&ResizeSide.Bottom)==0)Check(r.Bottom==start.Bottom,"bottom anchor");
                }
                Check(ResizeGeometry.Adjust(start,side,0,0,work)==start,"reversal");
            }
            Console.WriteLine("Resize assertions: "+checks);return 0;
        }
    }
}
