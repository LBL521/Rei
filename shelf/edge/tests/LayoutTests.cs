// Build with Layout.cs, Inventory.cs, ../Catalog.cs and ../Groups.cs as a separate
// console program. Tests only touch their own uniquely named temporary XML file.
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace Shelf.Edge
{
    internal static class LayoutTests
    {
        static int checkedCount;
        static void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException(label);
            checkedCount++;
        }
        static double Height(Placement p){return p.Collapsed?46:p.Height;}
        static void Verify(Layout layout,double w,double h,bool disjoint)
        {
            var places=layout.Places;
            for(int i=0;i<places.Length;i++){
                var a=places[i];
                string context=w+" x "+h+" "+i+"/"+places.Length;
                Check(a.Left>=0 && a.Top>=0 && a.Width>=Math.Min(w,216) && a.Height>=Math.Min(h,170)
                    && a.Left+a.Width<=w && a.Top+Height(a)<=h && a.Height<=h,"bounds "+context);
                if(disjoint)for(int j=0;j<i;j++){
                    var b=places[j];
                    Check(a.Left>=b.Left+b.Width || b.Left>=a.Left+a.Width ||
                          a.Top>=b.Top+Height(b) || b.Top>=a.Top+Height(a),"overlap "+context+" with "+j);
                }
            }
        }
        static void Geometry()
        {
            var m=new Layout(null);
            Check(m.Clean && m.Airy && m.Follow && !m.ManualOnly && !m.Locked && m.Title(2)=="软件","defaults");
            m.Arrange(1440,762,false);
            var p=m.Places;
            Verify(m,1440,762,true);
            Check(p[0].Left==22 && p[0].Width==288 && p[0].Height==344 &&
                  p[1].Top-p[0].Height-p[0].Top==16 && p[2].Left==1130 && p[4].Collapsed,"two columns");
            Console.WriteLine(String.Join(" | ",p.Select(a=>a.Left+","+a.Top+" "+a.Width+"x"+Height(a))));
            p[4].Collapsed=false;m.Clamp(4,1440,762);Verify(m,1440,762,true);
            p[4].Collapsed=true;p[4].Top=1000;p[4].Left=-99;
            m.Clamp(4,1440,762);
            Check(p[4].Top==716 && p[4].Left==0 && p[4].Height==170,"collapsed clamp");
            p[4].Collapsed=false;m.Clamp(4,1440,762);
            Check(p[4].Top==592 && p[4].Height==170,"expand at lower edge");
            p[1].Name="  新名字  ";p[1].Left=111;p[1].Height=216.5;
            m.Arrange(1440,762,false);
            Check(p[1].Left==111 && p[1].Height==216.5,"keep manual layout");
            p[1].Left=Double.NaN;p[1].Height=Double.PositiveInfinity;
            m.Clamp(1,1440,762);Verify(m,1440,762,false);
            m.Arrange(1440,762,true);
            Check(p[1].Left==22 && m.Title(1)=="新名字","reset but preserve title");
            for(int i=5;i<=10;i++){
                if(i>5)Check(m.Add("分组"+i,1440,762)==i-1,"extra slot");
                Verify(m,1440,762,true);
                foreach(int w in new[]{320,432,512,640,768,800,1024,1280,1440,1920,3840}){
                    foreach(int h in new[]{94,138,220,320,390,460,560,680,762,1080}){
                        m.Arrange(w,h,true);
                        Verify(m,w,h,(w/216)*(h/46)>=i);
                        m.Arrange(1440,762,true);
                        m.Arrange(w,h,false);
                        Verify(m,w,h,(w/216)*(h/46)>=i);
                    }
                }
                m.Arrange(1440,762,true);
            }
            Check(m.Add("满",1440,762)==-1 && m.Places.Length==10,"capacity");
            Check(!m.Remove(-1) && !m.Remove(10),"invalid slots");
            Check(m.Remove(9) && m.Places.Length==9,"remove last slot");
            m.Arrange(0,0,true);m.Arrange(1440,762,true);Verify(m,1440,762,true);
            m=new Layout(null);
            m.Arrange(800,450,false);
            for(int n=5;n<10;n++){
                Check(m.Add("分组",800,450)==n,"compact insert");
                Verify(m,800,450,true);
            }
            m.Places[1].Left=m.Places[0].Left;
            m.Places[1].Top=m.Places[0].Top;
            m.Arrange(800,450,false);
            Check(m.Places[1].Top==m.Places[0].Top && m.Places[1].Left==m.Places[0].Left,"keep deliberate overlap");
        }
        static void Persistence(string file)
        {
            var a=new TileEntry{Path="A & B",Group=0};
            var b=new TileEntry{Path="item 2",Group=1};
            File.WriteAllText(file,"<edge position='bottom' hover='off'><label key='A &amp; B' bucket='3' pin='123'/></edge>");
            var m=new Layout(file);m.Arrange(1440,762,false);
            Check(!m.Broken && m.Clean && m.Bottom && m.ClickOnly && m.Group(a)==3 && m.Star(a)==123,"legacy");
            m.Airy=m.Locked=true;m.Clean=false;
            m.Places[0].Name="论文 & 文献";m.Places[1].Name=" ";
            m.Places[0].Left=41.0625;m.Places[0].Top=31.8125;
            m.Places[0].Width=266.625;m.Places[0].Height=310.8125;m.Places[0].Collapsed=true;
            m.Assign(a,m.Add("新增 A",1440,762),10);m.Assign(b,m.Add("新增 B",1440,762),20);
            m.Standalone.Add(a.Path);m.AutoSpace=false;m.Mode="top";
            m.Loose[a.Path]=new System.Drawing.PointF(75.5f,367.25f);
            m.Places[0].Home=m.Places[0].Copy();m.Places[0].Home.Left=126;
            var original=Thread.CurrentThread.CurrentCulture;
            try{
                Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("fr-FR");
                Check(m.Save(),"atomic replacement");
            } finally {Thread.CurrentThread.CurrentCulture=original;}
            m=new Layout(file);m.Arrange(1440,762,false);
            var p=m.Places[0];
            Check(!m.AutoSpace&&p.Home!=null&&p.Home.Left==126&&m.Standalone.Contains(a.Path),"desktop and prior layout");
            Check(m.Mode=="top"&&m.Loose[a.Path].X==75.5f&&m.Loose[a.Path].Y==367.25f,"preset and loose tile position");
            m.Assign(a,5,10);Check(!m.Standalone.Contains(a.Path),"drag back into group");
            Check(m.Places.Length==7 && m.Title(0)=="论文 & 文献" && m.Title(1)=="创作" &&
                  m.Title(6)=="新增 B" && p.Collapsed && p.Left==41.0625 && p.Top==31.8125 &&
                  p.Width==266.625 && p.Height==310.8125,"persisted dimensions");
            Check(!m.Clean && m.Locked && m.Airy && m.Bottom && m.ClickOnly,"preferences");
            Check(m.Group(a)==5 && m.Group(b)==6 && m.Star(a)==10,"custom assignment");
            Check(m.Remove(5) && m.Group(a)==0 && m.Star(a)==10 && m.Group(b)==5 && m.Star(b)==20 &&
                  m.Title(5)=="新增 B","remove, release, shift");
            Check(m.Relabel(b.Path,"changed") && m.Save(),"rename and save");
            b.Path="changed";m=new Layout(file);
            Check(m.Places.Length==6 && m.Group(a)==0 && m.Group(b)==5,"reload after removal");
            m.Arrange(1440,762,true);
            Check(m.Title(5)=="新增 B" && m.Group(b)==5 && m.Places.Length==6,"reset keeps custom groups");
            File.WriteAllText(file,"<edge count='999'><place index='2' width='1000' height='200' top='NaN' left='-Infinity' name='保留名字'/>"+
                "<place index='9'/><place index='-1'/><place index='4' width='-100' top='4' height='2' left='0'/><label key='x' bucket='9' pin='0'/></edge>");
            m=new Layout(file);m.Arrange(1440,762,false);Verify(m,1440,762,true);
            Check(!m.Broken && m.Places.Length==5 && m.Title(2)=="保留名字" && m.Labels.Count==0,"invalid fields");
            foreach(string text in new[]{"<edge","<unsupported/>","<!DOCTYPE edge [<!ENTITY e 'test'>]><edge/>"}){
                File.WriteAllText(file,text);m=new Layout(file);
                Check(m.Broken && !m.Save() && File.ReadAllText(file)==text,"do not overwrite broken XML");
                m.Arrange(1440,762,false);Verify(m,1440,762,true);
            }
        }
        static void Removal(string file)
        {
            File.WriteAllText(file,"<edge count='6'><place index='5' name='自定义'/></edge>");
            var m=new Layout(file);
            Check(!m.NewItemsReady && m.Original(0)==0 && m.Original(4)==4 && m.Original(5)==5,"legacy ids");
            m.NewItemsReady=true;
            m.Arrange(1440,762,true);
            var doc=new TileEntry{Path="essay",Group=0};
            var app=new TileEntry{Path="tool",Group=2};
            var art=new TileEntry{Path="paint",Group=1};
            var song=new TileEntry{Path="music",Group=3};
            m.Places[2].Home=m.Places[2].Copy();
            m.Places[2].Home.Left=237;
            m.Places[3].Name="休闲";
            m.Assign(app,1,55);
            m.Assign(song,5,0);
            m.Assign(doc,1,0);
            m.Standalone.Add(art.Path);
            m.Loose[art.Path]=new System.Drawing.PointF(34.5f,238.25f);
            Check(m.Remove(1) && m.Places.Length==5 && m.Title(1)=="软件" && m.Title(2)=="休闲" &&
                m.Title(4)=="自定义" && m.Original(4)==5,"shift without relabelling");
            Check(m.Group(app)==1 && m.Star(app)==55 && m.Group(song)==4 && m.Group(art)==3 &&
                m.Group(doc)==0 && !m.Labels.ContainsKey(doc.Path),"auto, pinned and explicit assignment");
            Check(m.Remove(0) && m.Destination(0)==2 && m.Destination(1)==2 && m.Group(doc)==2 &&
                m.Destination(2)==0 && m.Group(app)==0 && m.Group(song)==3,"template routing");
            m.Arrange(1280,700,true);
            Check(m.Save(),"save reduced set");
            m=new Layout(file);
            Check(m.NewItemsReady && m.Places.Length==4 && m.Group(app)==0 && m.Star(app)==55 &&
                m.Original(0)==2 && m.Original(1)==3 && m.Original(2)==4 && m.Original(3)==5 &&
                m.Title(0)=="软件" && m.Title(1)=="休闲","ids after restart");
            Check(m.Places[0].Home.Left==237 && m.Places[0].Home.Copy().Template==2 &&
                m.Standalone.Contains(art.Path) && m.Loose[art.Path].X==34.5f,"free layout and loose item retained");
            m.Assign(app,0,0);
            Check(!m.Labels.ContainsKey(app.Path),"unpin to shifted default");
            m.Assign(app,2,0);
            Check(m.Group(app)==2 && m.Labels.ContainsKey(app.Path),"template id is not a slot");
            Check(m.Remove(2) && m.Group(doc)==0 && m.Group(app)==0 && m.Group(song)==2,"no other bucket");
            m.ManualOnly=true;
            m.Assign(song,2,0);
            Check(m.Remove(2) && m.Group(song)==1 && m.Labels.ContainsKey(song.Path) && m.Save(),"manual membership");
            m=new Layout(file);
            Check(m.Group(song)==1 && m.Labels.ContainsKey(song.Path) && m.Remove(0) && !m.Remove(0) &&
                m.Places.Length==1 && m.Title(0)=="休闲" && m.Destination(4)==0,"last system group");
            Check(m.Add("唯一",1440,762)==1 && m.Original(1)==5 && m.Remove(0) && !m.Remove(0) &&
                m.Original(0)==5 && m.Save(),"one custom group");
            m=new Layout(file);
            Check(m.Places.Length==1 && m.Title(0)=="唯一" && m.Original(0)==5 &&
                m.Group(song)==0 && m.Group(art)==0 && m.Destination(-1)==0,"one after restart");
            for(int i=1;i<10;i++)Check(m.Add("组 "+i,1440,762)==i && m.Original(i)==5,"replace builtins");
            Check(m.Add("满",1440,762)==-1 && m.Save(),"custom capacity");
            m=new Layout(file);
            Check(m.Places.Length==10 && Enumerable.Range(0,10).All(i=>m.Original(i)==5),"only custom groups");
            File.WriteAllText(file,"<edge count='3'><place index='0' template='4'/><place index='1' template='4'/>"+
                "<place index='2' template='999'/></edge>");
            m=new Layout(file);
            Check(m.Original(0)==4 && m.Original(1)==5 && m.Original(2)==2 && m.Destination(4)==0,"malformed templates");
        }
        static void Disband(string file)
        {
            File.WriteAllText(file,"<edge count='2'><place index='0' template='2'/><place index='1' template='3'/></edge>");
            var m=new Layout(file);m.Arrange(1440,762,false);
            var doc=new TileEntry{Path="report",Group=0};
            var game=new TileEntry{Path="game",Group=3};
            var app=new TileEntry{Path="app",Group=2};
            var bin=new TileEntry{Path=":bin",Group=4};
            var items=new[]{doc,game,app,bin};
            Check(m.RecoverDisbanded(items)&&m.Standalone.SetEquals(new[]{"report",":bin"}),"legacy migration");
            m.Assign(doc,0,54);Check(m.Save(),"save reassignment");
            m=new Layout(file);
            Check(!m.RecoverDisbanded(items)&&!m.Standalone.Contains(doc.Path)&&m.Standalone.Contains(bin.Path),"do not migrate twice");
            Check(m.Remove(0,new[]{doc,app})&&m.Save(),"disband and save");
            m=new Layout(file);
            Check(m.Standalone.SetEquals(new[]{"report",":bin","app"})&&m.Title(0)=="娱乐"&&m.Star(doc)==54,"desktop after restart");
            Check(!m.Remove(0,new[]{game})&&!m.Standalone.Contains(game.Path),"last group unaffected");
        }
        static void Run()
        {
            Geometry();
            string file=Path.Combine(Path.GetTempPath(),"ShelfLayout-"+Guid.NewGuid().ToString("N")+".xml");
            if(File.Exists(file))throw new InvalidOperationException();
            try {Persistence(file);Removal(file);Disband(file);}
            finally {if(File.Exists(file))File.Delete(file);}
            Console.WriteLine("Layout assertions: "+checkedCount);
        }
        public static int Main()
        {
            try { Run(); return 0; }
            catch(Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }
    }
}
