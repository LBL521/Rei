// Compile together with NativePlacement.cs. Only synthetic geometry is used.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Shelf.Edge
{
    public static class NativePlacementTests
    {
        static int checks;
        static void Check(bool ok,string note)
        {
            if(!ok)throw new InvalidOperationException(note);
            checks++;
        }
        static RectangleF[] Fit(RectangleF work,RectangleF[] preferred,RectangleF[] occupied)
        {
            var a=preferred.ToArray();var b=occupied.ToArray();
            var actual=NativePlacement.Fit(work,preferred,occupied);
            Check(a.SequenceEqual(preferred)&&b.SequenceEqual(occupied),"input changed");
            Check(actual!=null&&actual.Length==preferred.Length,"no solution");
            for(int i=0;i<actual.Length;i++){
                var p=actual[i];
                Check(p.Size==preferred[i].Size&&work.Contains(p),"bounds");
                Check(!occupied.Any(r=>p.IntersectsWith(r)),"overlaps icon");
                Check(!actual.Take(i).Any(r=>p.IntersectsWith(r)),"overlaps group");
            }
            return actual;
        }
        public static int Main()
        {
            var work=new RectangleF(0,0,1440,762);
            var panels=new[]{new RectangleF(1130,22,288,323),new RectangleF(1130,361,288,227)};
            var icons=new List<RectangleF>();
            for(int i=0;i<12;i++)for(int j=0;j<7;j++)
                if(i<11||j<2)icons.Add(new RectangleF(i*75,j*108,75,108));
            for(int i=17;i<19;i++)for(int j=0;j<7;j++)
                if(i==18||j<4)icons.Add(new RectangleF(i*75,j*108,75,108));
            icons.Add(new RectangleF(1900,190,75,108));
            var result=Fit(work,panels,icons.ToArray());
            Check(result[0].X==943.5f&&result[0].X==result[1].X,"center and align");
            Check(result[0].Y==panels[0].Y&&result[1].Y==panels[1].Y,"keep Y");
            Check(Fit(work,result,icons.ToArray()).SequenceEqual(result),"idempotent");
            Check(Fit(work,panels,new RectangleF[0]).SequenceEqual(panels),"original");
            var exact=new[]{new RectangleF(0,0,1440,200),new RectangleF(0,333,1440,490)};
            var fold=Fit(work,new[]{new RectangleF(18,21,238,46)},exact);
            Check(fold[0].Y==200&&fold[0].X==18,"vertical fallback");
            var small=new RectangleF(-41,5,100,110);
            Fit(small,new[]{new RectangleF(0,1,50,110),new RectangleF(0,20,50,110)},new RectangleF[0]);
            Check(NativePlacement.Fit(work,panels,new[]{work})==null,"no space");
            Check(NativePlacement.Fit(work,new[]{new RectangleF(0,0,2000,40)},null)==null,"too wide");
            var random=new Random(518);
            for(int i=0;i<100;i++){
                var boxes=new[]{new RectangleF(random.Next(0,1230),random.Next(0,250),288,224),
                    new RectangleF(random.Next(0,1230),random.Next(300,670),275,170)};
                var blockers=Enumerable.Range(0,30).Select(j=>new RectangleF(random.Next(-30,660),random.Next(-50,790),72,92)).ToArray();
                Fit(work,boxes,blockers);
            }
            Console.WriteLine("NativePlacement assertions: "+checks);
            return 0;
        }
    }
}
