using System;
using System.Drawing;

namespace Shelf.Edge
{
    // All coordinates here are DIPs in the desktop work area. Reuse the
    // occupancy buffer so a drag never allocates a list of candidate cells.
    internal sealed class LooseGrid
    {
        readonly int size;
        int cols,rows,step,first;
        float x0,y0;
        bool[] occupied=new bool[0];
        internal int Free {get;private set;}
        internal LooseGrid(int tileSize){size=tileSize;}
        internal void Reset(RectangleF work,int pitch)
        {
            step=pitch;
            x0=work.Left+(pitch-size);y0=work.Top+(pitch-size);
            cols=Math.Max(0,(int)(work.Width/pitch));
            rows=Math.Max(0,(int)(work.Height/pitch));
            first=0;Free=cols*rows;
            if(occupied.Length<Free)occupied=new bool[Free];
            else Array.Clear(occupied,0,Free);
        }
        void Use(int i){if(!occupied[i]){occupied[i]=true;Free--;}}
        internal void Block(RectangleF r)
        {
            if(r.IsEmpty)return;
            // Touching a panel's edge is allowed. Mark only overlapping cells.
            int left=Math.Max(0,1+(int)Math.Floor(((double)r.Left-x0-size)/step));
            int top=Math.Max(0,1+(int)Math.Floor(((double)r.Top-y0-size)/step));
            int right=Math.Min(cols,(int)Math.Ceiling(((double)r.Right-x0)/step));
            int bottom=Math.Min(rows,(int)Math.Ceiling(((double)r.Bottom-y0)/step));
            for(int x=left;x<right;x++)for(int y=top;y<bottom;y++)Use(x*rows+y);
        }
        PointF Cell(int i){return new PointF(x0+i/rows*step,y0+i%rows*step);}
        int Axis(float value,float start,int count)
        {
            return Math.Max(0,Math.Min(count-1,(int)Math.Ceiling(((double)value-start)/step-.5)));
        }
        int Closest(PointF p){return Axis(p.X,x0,cols)*rows+Axis(p.Y,y0,rows);}
        internal bool Claim(PointF p)
        {
            if(Free==0)return false;
            int i=Closest(p);
            if(occupied[i]||Cell(i)!=p)return false;
            Use(i);return true;
        }
        internal PointF Rounded(PointF p){return Cell(Closest(p));}
        internal PointF TakeFirst()
        {
            while(occupied[first])first++;
            Use(first);return Cell(first++);
        }
        internal bool Nearest(PointF p,out PointF result)
        {
            result=PointF.Empty;
            if(Free==0)return false;
            int closest=Closest(p);
            if(!occupied[closest]){result=Cell(closest);return true;}
            double best=Double.PositiveInfinity;
            for(int x=0;x<cols;x++){
                double dx=x0+x*step-p.X;
                if(dx*dx>=best)continue;
                for(int y=0;y<rows;y++){
                    if(occupied[x*rows+y])continue;
                    double dy=y0+y*step-p.Y,d=dx*dx+dy*dy;
                    if(d>=best)continue;
                    best=d;result=new PointF(x0+x*step,y0+y*step);
                }
            }
            return !Double.IsInfinity(best);
        }
    }
}
