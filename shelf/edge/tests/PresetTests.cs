using System;
using System.Linq;

namespace Shelf.Edge
{
    public static class PresetTests
    {
        static double Bottom(Placement p){return p.Top+(p.Collapsed?46:p.Height);}
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new Exception("Preset test failed: "+detail);
        }

        static void Bounds(Placement[] all,int w,int h,string tag)
        {
            for(int i=0;i<all.Length;i++){
                var p=all[i];
                Check(p.Left>=0 && p.Top>=0 && p.Left+p.Width<=w && Bottom(p)<=h &&
                    p.Width>=Math.Min(w,216) && p.Height>=Math.Min(h,170) && p.Height<=h,tag+" bounds "+i);
                for(int j=0;j<i;j++){
                    var q=all[j];
                    Check(p.Left+p.Width<=q.Left || q.Left+q.Width<=p.Left ||
                        Bottom(p)<=q.Top || Bottom(q)<=p.Top,tag+" overlap "+i+"/"+j);
                }
            }
        }
        static void Defaults()
        {
            var layout=new Layout(null);
            var p=layout.Places;
            Presets.Apply(layout,"sides",1440,762);
            Check(p.Take(4).All(a=>!a.Collapsed) && p[4].Collapsed,"sides defaults");
            Check(p[0].Left==p[1].Left && p.Skip(2).All(a=>a.Left==p[2].Left) &&
                p[2].Left-(p[0].Left+p[0].Width)>=800,"wallpaper space");
            p[4].Collapsed=false;
            layout.Clamp(4,1440,762);
            Bounds(p,1440,762,"sides unfolded");
            foreach(int priority in new[]{-1,5}){
                Presets.Apply(layout,"right",1440,762,priority);
                Check(p.All(a=>a.Left==p[0].Left && a.Left>1100) && p.Count(a=>!a.Collapsed)==2 &&
                    !p[0].Collapsed && !p[2].Collapsed,"right defaults");
            }
            Presets.Apply(layout,"top",1440,762);
            Check(p.All(a=>a.Top==p[0].Top && a.Collapsed) && p[0].Top<=16,"top defaults");
            Presets.Apply(layout,"grid",1440,762);
            Check(Math.Abs(p.Min(a=>a.Top)+p.Max(a=>Bottom(a))-762)<=1,"centered vertically");
            foreach(var row in p.GroupBy(a=>a.Top))
                Check(Math.Abs(row.Min(a=>a.Left)+row.Max(a=>a.Left+a.Width)-1440)<=1,"centered row");
            var original=p[0].Copy();
            Presets.Apply(layout,"right",Double.NaN,762);
            Presets.Apply(layout,"top",1440,Double.PositiveInfinity);
            Presets.Apply(layout,"sides",216,100);
            Check(p[0].Left==original.Left && p[0].Top==original.Top &&
                p[0].Width==original.Width && p[0].Height==original.Height,"invalid sizes");
        }

        public static string Run()
        {
            Defaults();
            int cases=0;
            var sizes=new[]{
                new[]{216,460},new[]{320,560},new[]{432,230},new[]{640,360},
                new[]{720,360},new[]{800,450},new[]{800,600},new[]{1024,576},
                new[]{1080,1920},new[]{1280,672},new[]{1366,720},new[]{1440,762},
                new[]{1920,1040},new[]{2560,1392},new[]{3840,2100}
            };
            for(int n=1;n<=10;n++){
                var layout=new Layout(null){Clean=false,Locked=true,Airy=false,AutoSpace=false,
                    Follow=false,ManualOnly=true,ClickOnly=true,Bottom=true};
                while(layout.Places.Length>n)layout.Remove(0);
                for(int i=5;i<n;i++)layout.Add("extra "+i,1440,762);
                var sample=new TileEntry{Path="sample",Name="sample",Group=0};
                int destination=Math.Min(3,n-1);
                layout.Assign(sample,destination,44);
                layout.Standalone.Add("other");
                var before=layout.Places.ToArray();
                var homes=new Placement[n];
                for(int i=0;i<n;i++){
                    before[i].Name="panel "+i;
                    before[i].Home=homes[i]=new Placement{Left=i,Top=22,Width=252,Height=333,Collapsed=true};
                }
                foreach(var size in sizes){
                    int w=size[0],h=size[1];
                    foreach(string mode in new[]{"sides","right","top","grid"}){
                        int requests=mode=="right" || mode=="top"?n:0;
                        for(int k=-1;k<requests;k++){
                            if(k<0)Presets.Apply(layout,mode,w+.75,h+.5);
                            else Presets.Apply(layout,mode,w,h,k);
                            string tag=mode+" "+n+" groups "+w+"x"+h+" priority "+k;
                            var p=layout.Places;
                            Bounds(p,w,h,tag);
                            int count=p.Count(a=>!a.Collapsed);
                            if(mode=="grid" && (w/216)*(h/170)>=n)Check(count==n,tag);
                            if(mode=="top" && k<0)Check(count==0,tag);
                            bool fits=mode=="right" ? (h-124)/46+(w/216-1)*(h/46)>=n :
                                h>=46*(int)Math.Ceiling((double)n/(w/216))+124;
                            if(k>=0 && fits)Check(count==1 && !p[k].Collapsed,tag);
                            Check(layout.Group(sample)==destination && layout.Star(sample)==44 && layout.Standalone.Contains("other") &&
                                !layout.Clean && layout.Locked && !layout.Airy && !layout.AutoSpace && !layout.Follow &&
                                layout.ManualOnly && layout.ClickOnly && layout.Bottom,tag+" metadata");
                            for(int i=0;i<n;i++)
                                Check(p[i]==before[i] && p[i].Name=="panel "+i && p[i].Home==homes[i] &&
                                    homes[i].Left==i && homes[i].Top==22 && homes[i].Width==252 &&
                                    homes[i].Height==333 && homes[i].Collapsed,tag+" home "+i);
                            cases++;
                        }
                    }
                }
            }
            for(int mask=0;mask<32;mask++){
                var layout=new Layout(null);
                layout.Add("custom",1440,762);
                for(int i=4;i>=0;i--)if((mask&(1<<i))==0)layout.Remove(i);
                foreach(var size in sizes){
                    foreach(string mode in new[]{"sides","right","top","grid"}){
                        Presets.Apply(layout,mode,size[0],size[1]);
                        Bounds(layout.Places,size[0],size[1],mode+" mask "+mask);
                        Check(layout.Original(layout.Places.Length-1)==5,"custom retained");
                        if(mask==0 && mode!="top" && size[1]>=170)Check(!layout.Places[0].Collapsed,"single custom");
                        cases++;
                    }
                }
            }
            return "Presets OK: "+cases+" geometry and metadata checks";
        }

        public static void Main(){Console.WriteLine(Run());}
    }
}
