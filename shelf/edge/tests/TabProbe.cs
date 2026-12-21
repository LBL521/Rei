#if EDGE_PROBE
using System;
using System.Linq;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        bool probeVisible;
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr p,uint kind);
        static void Pump(int milliseconds){
            var sw=Stopwatch.StartNew();
            do{Forms.Application.DoEvents();Thread.Sleep(5);}while(sw.ElapsedMilliseconds<milliseconds);
        }
        void CheckView(int visible)
        {
            var shown=zones.Where(z=>z.Win.Visible).ToArray();
            Require(shown.Length==visible,"visible="+shown.Length+" expected="+visible);
            Require(!lease.Held,"unexpected icon control");
            Require(shown.All(z=>z.Win.Right<=Forms.SystemInformation.VirtualScreen.Left&&IsTabVisible(z)),"offscreen");
            Require(looseTiles.All(a=>a.Win.Visible==(visible>0)&&(!a.Win.Visible||a.Win.Right<=Forms.SystemInformation.VirtualScreen.Left)),"loose visibility");
            var items=zones.SelectMany(z=>z.Items).Concat(LooseItems()).Select(t=>t.Path).ToList();
            Require(items.Distinct(StringComparer.OrdinalIgnoreCase).Count()==DesktopEntries().Count()&&items.Count==DesktopEntries().Count(),"icon coverage");
            Require(!looseTiles.Any(a=>zones.Any(z=>LooseGroup(z).IntersectsWith(LooseBox(a.At)))),"loose overlap");
        }
        void SnapStats(string phase){
            using(var p=Process.GetCurrentProcess())Console.WriteLine("{0} visible={1} allocated={2} icons={3} private={4:F2}MiB GDI={5} USER={6}",phase,zones.Count(z=>z.Win.Visible),zones.Count(z=>z.Win.IsHandleCreated),icons.Count,p.PrivateMemorySize64/1048576.0,GetGuiResources(p.Handle,0),GetGuiResources(p.Handle,1));
        }
        void VerifySnap(){
            int margin=loosePitch-LooseSize;
            foreach(var tile in looseTiles){
                Require((tile.At.X-margin)%loosePitch==0&&(tile.At.Y-margin)%loosePitch==0,"off grid");
                Require(!looseTiles.Any(other=>other!=tile&&other.At==tile.At),"grid collision");
            }
            if(looseTiles.Count<2)return;
            var first=looseTiles[0];var second=looseTiles[1];
            var original=first.At;
            looseTimer=Timer(15);
            looseHeld=first;looseDown=original;looseMoved=true;
            AimLoose(first,second.At,Spot.Group);
            Require(looseDesktop&&looseNext!=second.At,"free neighbour");
            Require(markLayer!=null&&markLayer.Visible&&markLayer.PassPointer&&
                markLayer.Location==LooseLocation(looseNext)&&markLayer.Right<=Forms.SystemInformation.VirtualScreen.Left,"snap guide");
            EndLoose(true);Require(first.At==original&&!markLayer.Visible,"cancel loose");
            looseHeld=first;looseDown=original;looseMoved=true;
            AimLoose(first,new PointF(work.Width/2+9,work.Height/2+15),Spot.Desktop);
            var landing=looseNext;
            EndLoose(false);
            Require(first.At==landing&&prefs.Loose[first.Item.Path]==landing&&first.Win.Location==LooseLocation(landing),"grid commit");
            Require(ArrangeLoose()&&first.At==landing,"stable after refresh");
            prefs.Locked=true;
            looseHeld=first;looseDown=landing;looseMoved=true;
            AimLoose(first,original,Spot.Desktop);EndLoose(false);
            Require(first.At==landing&&!markLayer.Visible,"lock respected");
            prefs.Locked=false;
            first.At=original;prefs.Loose[first.Item.Path]=original;DrawLoose();
            Console.WriteLine("PASS guide, collision, cancel, snap, refresh, layout lock");
        }
        void VerifyPages(){
            var random=new Random(971);
            var source=new int[PageChunk];var output=new int[PageChunk+2];var restored=new int[PageChunk];
            for(int round=0;round<180;round++){
                int count=round<25?round+1:round==25?PageChunk:random.Next(1,PageChunk+1);
                for(int i=0;i<count;i++)source[i]=i==0||random.Next(10)<=round%10?random.Next():source[i-1];
                int n=EncodeBlock(source,output,count);
                Require(n>0&&n<=count,"encoded length");
                if(n<count){
                    DecodeBlock(output.Take(n).ToArray(),restored);
                    Require(source.Take(count).SequenceEqual(restored.Take(count)),"roundtrip mismatch");
                }
            }
            var z=zones.First(IsTabVisible);
            ClearPages();WarmPages();WarmPages();
            using(var a=Render(z))using(var b=new Bitmap(a.Width,a.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
                string key=ViewKey(z);PaintPage(z,key,b);Require(pages.Count==1,"capture");
                using(var g=Graphics.FromImage(b))g.Clear(Color.Red);
                PaintPage(z,key,b);
                for(int y=0;y<b.Height;y+=5)for(int x=0;x<b.Width;x+=5)
                    Require(a.GetPixel(x,y)==b.GetPixel(x,y),"pixel mismatch");
            }
            ClearPages();
            Console.WriteLine("PASS 180 pixel blocks and rendered page comparison");
        }
        void TabsLive(){
            prefs=new Layout(null,prefs.FileName);prefs.NativeIcons=false;prefs.Follow=true;prefs.Tabbed=true;
            prefs.Arrange(work.Width,work.Height,false);prefs.DefaultPanels(work.Width,work.Height);
            prefs.AutoFold=false;probeVisible=true;enabled=true;
            Reload();Pump(1450);
            if(zones.Count<4)throw new Exception("requires four or more groups");
            CheckView(2);VerifySnap();VerifyPages();SnapStats("ready");
            Console.WriteLine("groups "+String.Join(",",zones.Select(z=>z.Count))+" loose="+looseTiles.Count);
            var cold=Stopwatch.StartNew();
            int initialMissing=NearbyIcons().Concat(VisibleIcons()).Count(t=>!t.Personal&&!t.Path.StartsWith(":")&&!icons.ContainsKey(Key(t)));
            while((loading||load.Enabled||warmIcons!=null)&&cold.ElapsedMilliseconds<6500)Pump(25);
            Console.WriteLine("initial missing="+initialMissing+" extra warmup="+cold.ElapsedMilliseconds+"ms icons="+icons.Count);
            var handles=zones.Where(IsTabVisible).Select(z=>z.Win.Handle).OrderBy(h=>h.ToInt64()).ToArray();
            var samples=new double[120];int misses=0;
            for(int n=0;n<samples.Length;n++){
                var p=prefs.Panels[n%2];int pick=(p.Tabs.IndexOf(p.Active)+1)%p.Tabs.Count;
                var next=zones[p.Tabs[pick]];
                var sw=Stopwatch.StartNew();
                SelectTab(next);samples[n]=sw.Elapsed.TotalMilliseconds;
                Require(p.Active==next.N&&next.Cells.Count>0&&next.Win.Visible,"tab inactive");
                misses+=next.Cells.Count(c=>c.Entry!=null&&!c.Entry.Personal&&!c.Entry.Path.StartsWith(":")&&!icons.ContainsKey(Key(c.Entry)));
                if(n%8==0)Pump(8);
            }
            Array.Sort(samples);
            Console.WriteLine("120 switches avg={0:F2}ms median={1:F2}ms p95={2:F2}ms max={3:F2}ms misses={4}",samples.Average(),samples[60],samples[113],samples[119],misses);
            Require(handles.SequenceEqual(zones.Where(IsTabVisible).Select(z=>z.Win.Handle).OrderBy(h=>h.ToInt64())),"window handles churned");
            Pump(300);CheckView(2);SnapStats("switched");
            Pump(1400);Require(!cycling&&pages.Count==0&&pixels==null,"page expiry");SnapStats("idle after switching");
            Stack();Pump(120);CheckView(1);Stack();Pump(120);CheckView(2);
            prefs.AutoFold=true;Rebuild(false);
            Require(zones.Where(IsTabVisible).All(z=>z.Height==46),"focus collapsed");
            SelectTab(zones[0]);Require(zones[0].Height>46,"peek");
            Pump(1560);Require(zones[0].Height==46,"auto fold");
            SelectTab(zones[0]);Stack();Stack();
            Require(zones.Where(IsTabVisible).All(z=>z.Height==46),"auto-fold after stack");
            prefs.AutoFold=false;Rebuild(false);
            var item=zones[2].Items.FirstOrDefault();
            if(item!=null){
                RevealOnDesktop(item);
                Require(zones[2].Win.Visible&&zones[2].Cells.Any(c=>c.Entry==item),"locate item");
            }
            SwitchLayout(false);Pump(80);CheckView(zones.Count);
            SwitchLayout(true);Pump(80);CheckView(2);
            SnapStats("before CTM simulation");
            for(int i=0;i<16;i++){
                probeVisible=false;Sync();Pump(162);CheckView(0);
                probeVisible=true;Sync();Pump(162);CheckView(2);
            }
            for(int i=0;i<8;i++){probeVisible=false;Sync();Pump(31);probeVisible=true;Sync();Pump(33);}
            Pump(180);CheckView(2);Require(fadeLevel==255,"partial alpha");
            SnapStats("after 16 cycles & 8 interrupted fades");
            Require(!lease.Held&&zones.Count(z=>z.Win.IsHandleCreated)==2,"two windows only");
        }
        void Sample(){
            prefs=new Layout(null){ManualOnly=true,NativeIcons=false,Mode="focus",Tabbed=true};
            prefs.Places=new Placement[6];prefs.Arrange(1440,762,true);
            work=new RectangleF(0,0,1440,762);scale=2;
            inventory=new Inventory();
            string[] labels={"学业与校园","常用工具","创作素材","AI 与开发","资料与杂项","启动!"};
            string[] examples={"课程作业","参考文献","问卷数据","阅读清单","课程笔记","论文初稿","毕业论文","研究报告"};
            string[] apps={"浏览器","邮件","日历","笔记","对话","编辑器","搜索","文献库"};
            for(int n=0;n<6;n++){
                prefs.Places[n].Name=labels[n];
                int count=n==0||n==1?8:25;
                for(int i=0;i<count;i++){
                    string name=n==0?examples[i]:n==1?apps[i]:"样例"+i;
                    var t=new TileEntry{Path="fixture-"+n+"-"+i+(n==1?".lnk":".txt"),Name=name,Group=n,Folder=n==0,Link=n==1};
                    prefs.Assign(t,n,0);inventory.All.Add(t);
                    if(n==1)icons[Key(t)]=SampleArtwork(name);
                }
            }
            prefs.Standalone.Add(":pc");prefs.Standalone.Add(":bin");
            Rebuild();Require(zones.Count(IsTabVisible)==2,"expect 2");
            foreach(var panel in prefs.Panels)panel.Box.Height=235;
            Rebuild(false);
            using(var preview=new Bitmap(1656,490)){
                using(var g=Graphics.FromImage(preview)){
                    using(var b=new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0,0,1656,490),Color.FromArgb(99,138,158),Color.FromArgb(206,186,168),90f))g.FillRectangle(b,0,0,1656,490);
                    foreach(var z in zones.Where(IsTabVisible))using(var shot=Render(z))g.DrawImageUnscaled(shot,24+z.N*830,10);
                }
                preview.Save(Path.Combine(Program.Base,"tabs.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            Require(DefaultFolderName("新建文件夹")&&DefaultFolderName("New folder (2)")&&!DefaultFolderName("资料")&&!DefaultFolderName("新建文件夹 (A)"),"rename filter");
            var left=zones[0];var src=left.Items[0];
            var box=LooseGroup(left);var header=left.Cells.First(c=>c.Tab==2);
            var here=new PointF(box.X+header.Box.X+10,box.Y+20);
            Require(GroupAt(here)==zones[2],"inactive drop target");
            BeginMotion(left,src,false,new PointF(box.X+42,box.Y+120));Track(here);Finish(false);
            Require(prefs.Group(src)==2&&IsTabVisible(zones[2]),"cross-tab assignment");
            Undo();Require(prefs.Group(src)==0&&IsTabVisible(left),"undo move");
            var other=zones[4];var member=other.Items.Last();
            RevealOnDesktop(member);Require(other.Page>0&&other.Cells.Any(c=>c.Entry==member)&&highlighted==member.Path,"search page");
            MoveTab(other,left,here,false);
            Require(prefs.Panels[0].Tabs[0]==other.N,"tab reorder");
            MoveTab(other,zones[1],here,false);
            Require(prefs.Panels[1].Tabs.Contains(other.N)&&prefs.Panels[0].Tabs.Count==2,"cross panel");
            MoveTab(other,null,new PointF(720,455),true);Require(prefs.Panels.Count==3,"detach");
            Undo();Require(prefs.Panels.Count==2,"undo detach");
            var before=prefs.Panels.Select(p=>p.Copy()).ToArray();
            prefs.Panels.Clear();var full=new TabPanel{Active=0,Box=new Placement{Width=720,Height=762}};
            full.Tabs.AddRange(Enumerable.Range(0,6));prefs.Panels.Add(full);
            MoveTab(other,null,new PointF(1080,22),true);
            Require(prefs.Panels.Count==1,"impossible layout rejected");
            prefs.Panels.Clear();prefs.Panels.AddRange(before);Rebuild(false);
            RemoveZone(other);Require(!InGroup(member)&&LooseItems().Contains(member)&&!zones.Any(q=>q.Items.Contains(member)),"disband outside");
            Require(prefs.Panels.SelectMany(p=>p.Tabs).OrderBy(x=>x).SequenceEqual(Enumerable.Range(0,5)),"compact IDs");
            Undo();Require(InGroup(member)&&prefs.Group(member)==4&&prefs.Panel(4).Tabs.Contains(1),"restore");
            prefs.Pages[4]=2;prefs.AutoFold=true;prefs.Opacity=35;
            string file=Path.Combine(Program.Base,"tab-roundtrip.xml");
            Require(prefs.Save(file),"profile save");
            var copy=new Layout(null,file);
            Require(!copy.Broken&&copy.AutoFold&&copy.Tabbed&&copy.Opacity==35&&copy.Pages[4]==2&&copy.Panels.Count==2&&copy.Panel(4).Tabs.Contains(1),"profile read");
            Console.WriteLine("PASS drop, undo, tab reorder, cross-panel, detach, find on nonfirst page, disband and restore, persistence");
        }
        [STAThread]public static int Main(){
            try{
                Forms.Application.EnableVisualStyles();Forms.Application.SetCompatibleTextRenderingDefault(false);
                using(var s=new EdgeApp(true))s.Sample();
                using(var s=new EdgeApp(false))s.TabsLive();
                Console.WriteLine("PASS offscreen");return 0;
            }catch(Exception ex){Console.WriteLine(ex);return 1;}
        }
    }
}
#endif
