using System;
using System.Linq;

namespace Shelf.Edge
{
    internal static class FocusTests
    {
        static void Check(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException(message);
        }

        static Layout Fixture(int count)
        {
            var layout=new Layout(null);
            layout.Places=Enumerable.Range(0,count).Select(i=>new Placement{
                Name="Group "+i,Template=Math.Max(0,5-i),Collapsed=true,
                Home=new Placement{Left=i,Width=240,Height=192}
            }).ToArray();
            return layout;
        }

        static double Bottom(Placement p){return p.Top+(p.Collapsed?46:p.Height);}

        static void Standard()
        {
            var layout=Fixture(8);
            var p=layout.Places;
            Presets.Apply(layout,"focus",1440,762);
            for(int i=0;i<p.Length;i++){
                var q=p[i];
                Check(q.Width==352 && q.Height==380,"four rows and four columns");
                Check(q.Left==(i%2==0?22:1066),"alternate by index");
                Check(q.Top==(i<2?22:Bottom(p[i-2])+12),"stack spacing");
                Check(q.Collapsed==(i>=2),"default selection");
            }
            Presets.Apply(layout,"focus",1440,762,7);
            var right=p.Where((q,i)=>i%2==1).Select(q=>q.Copy()).ToArray();
            Presets.Apply(layout,"focus",1440,762,4);
            Check(!p[7].Collapsed && !p[4].Collapsed && p[0].Collapsed,"independent selection");
            for(int i=1;i<p.Length;i+=2){
                var saved=right[i/2];
                Check(saved.Top==p[i].Top && saved.Collapsed==p[i].Collapsed,
                    "changing left must keep right positions");
            }
            Presets.Apply(layout,"focus",1440,762);
            Presets.Apply(layout,"focus",1440,762,8);
            Check(!p[7].Collapsed && !p[4].Collapsed,"remember both sides");
            p[4].Collapsed=true;
            Presets.Apply(layout,"focus",1440,762);
            Check(!p[0].Collapsed && !p[7].Collapsed,"fallback for closed column");
            layout=Fixture(0);
            Presets.Apply(layout,"focus",1440,762);
            Check(layout.Places.Length==0,"empty desktop");
        }

        static void Geometry(Layout layout,int w,int h,int k,int columns)
        {
            var all=layout.Places;
            Presets.Apply(layout,"focus",w+.25,h+.25,k);
            for(int i=0;i<all.Length;i++){
                var p=all[i];
                Check(p.Left>=0 && p.Top>=0 && p.Left+p.Width<=w && Bottom(p)<=h &&
                    p.Width>=Math.Min(w,216) && p.Height>=Math.Min(h,170) && p.Height<=h,"bounds");
                Check(p.Name=="Group "+i && p.Template==Math.Max(0,5-i) && p.Home.Left==i,
                    "preserve custom metadata");
                for(int j=0;j<i;j++){
                    var q=all[j];
                    Check(p.Left+p.Width<=q.Left || q.Left+q.Width<=p.Left ||
                        Bottom(p)<=q.Top || Bottom(q)<=p.Top,"overlap");
                }
            }
            var groups=all.GroupBy(p=>p.Left).ToArray();
            Check(groups.Length==columns,"column count");
            foreach(var group in groups){
                int room=h-(group.Count()-1)*46;
                Check(group.Count(p=>!p.Collapsed)==(room>=170?1:0),"one open group if it fits");
                if(k>=0 && group.Contains(all[k]) && room>=170)Check(!all[k].Collapsed,"priority");
                if(room>=372)Check(group.All(p=>p.Height>=372),"four rows if space permits");
            }
        }

        public static void Main()
        {
            Standard();
            int cases=0;
            for(int n=1;n<=10;n++){
                var layout=Fixture(n);
                foreach(int w in new[]{200,216,320,431,432,512,640,720,768,800,1024,1440,1920,3840})
                foreach(int h in new[]{46,92,138,169,170,184,215,216,230,262,276,308,354,360,400,450,460,540,556,576,600,720,762,1080}){
                    int maxColumns=Math.Min(n,Math.Max(1,w/216));
                    int minColumns=1+(n-1)/(h/46);
                    if(minColumns>maxColumns)continue;
                    int columns=Math.Min(maxColumns,Math.Max(2,minColumns));
                    for(int k=-1;k<n;k++){
                        Geometry(layout,w,h,k,columns);
                        cases++;
                    }
                }
            }
            Console.WriteLine("Focus OK: "+cases+" layouts, including small screens and focus changes.");
        }
    }
}
