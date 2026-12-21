// Compile with LooseGrid.cs only. Uses synthetic data, no windows or files.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Shelf.Edge
{
    static class LooseGridTests
    {
        static int checks;
        static void Check(bool ok,string label)
        {
            checks++;
            if(!ok)throw new InvalidOperationException(label);
        }
        static double Dist(PointF p,PointF q)
        {
            double dx=p.X-q.X,dy=p.Y-q.Y;
            return dx*dx+dy*dy;
        }
        static void Main()
        {
            var g=new LooseGrid(78);PointF at;
            g.Reset(new RectangleF(0,0,1440,762),82);
            g.Block(new RectangleF(22,22,388,380));
            g.Block(new RectangleF(1030,22,388,380));
            Check(g.Nearest(new PointF(90,498),out at)&&at==new PointF(86,496),"slightly crooked");
            Check(g.Claim(at)&&!g.Claim(at),"exclusive");
            Check(g.Nearest(new PointF(90,498),out at)&&at==new PointF(168,496),"nearest other");
            Check(g.TakeFirst()==new PointF(4,414),"first clear cell");
            g.Reset(new RectangleF(0,0,156,78),82);
            Check(!g.Nearest(new PointF(0,0),out at),"no regular space");
            g.Reset(new RectangleF(0,0,156,78),78);
            Check(g.TakeFirst()==PointF.Empty&&g.TakeFirst()==new PointF(78,0)&&g.Free==0,"dense");
            var random=new Random(1601);
            for(int i=0;i<1500;i++){
                int step=random.Next(2)==0?78:82;
                var area=new RectangleF(0,0,random.Next(40,2200)+.25f,random.Next(50,1480)+.5f);
                var obstacles=new List<RectangleF>();
                g.Reset(area,step);
                for(int j=0;j<12;j++){
                    var r=new RectangleF(random.Next(-100,2100)+.5f,random.Next(-100,1460),
                        random.Next(1,500),random.Next(1,410)+.75f);
                    g.Block(r);obstacles.Add(r);
                }
                var open=new List<PointF>();
                for(int x=step-78;x+78<=area.Width;x+=step)
                    for(int y=step-78;y+78<=area.Height;y+=step){
                        var tile=new RectangleF(x,y,78,78);
                        if(!obstacles.Any(b=>b.IntersectsWith(tile)))open.Add(tile.Location);
                    }
                Check(open.Count==g.Free,"coverage");
                for(int n=0;n<12;n++){
                    var p=new PointF(random.Next(-300,2500),random.Next(-300,1800));
                    Check(g.Nearest(p,out at)==(open.Count>0),"nearest availability");
                    if(open.Count==0)break;
                    Check(Dist(p,at)==open.Min(q=>Dist(p,q))&&open.Remove(at),"closest clear cell");
                    Check(g.Claim(at)&&g.Free==open.Count,"reserve");
                }
                foreach(var free in open)Check(g.TakeFirst()==free,"fill order");
                Check(g.Free==0,"full");
            }
            Console.WriteLine("PASS "+checks+" loose grid checks");
        }
    }
}
