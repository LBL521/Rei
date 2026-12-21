#if EDGE_PROBE
using System;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    // This entry point never starts the desktop app or its tray/watchers.
    // EDGE_PROBE moves all layers beyond the leftmost screen, bypasses
    // the Explorer icon lease and disables profile writes in EdgeApp.Save.
    internal sealed partial class EdgeApp
    {
        bool probeVisible;
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr p,uint kind);
        void SmoothFixture()
        {
            prefs=new Layout(null){ManualOnly=true,NativeIcons=false,Mode="focus",Tabbed=true};
            prefs.Places=new Placement[6];
            prefs.Arrange(work.Width,work.Height,true);
            prefs.DefaultPanels(work.Width,work.Height);
            inventory=new Inventory();
            var counts=new[]{19,14,15,12,15,13};
            var titles=new[]{"学业与校园","常用工具","创作素材","AI 与开发","资料与杂项","启动!"};
            papers=null;
            for(int n=0;n<6;n++)prefs.Places[n].Name=titles[n];
            for(int n=0;n<=6;n++){
                int count=n==6?4:counts[n];
                for(int j=0;j<count;j++){
                    string name="示例图标 "+n+"-"+j;
                    var t=new TileEntry{Path="sample/"+name+".lnk",Name=name,Group=0,Link=true};
                    if(n<6)prefs.Assign(t,n,0);else prefs.Standalone.Add(t.Path);
                    inventory.All.Add(t);
                    icons.Add(Key(t),SampleArtwork(j%2==0?"浏览器":"日历"));
                }
            }
            prefs.Standalone.Add(":pc");prefs.Standalone.Add(":bin");
            probeVisible=enabled=true;
            Rebuild();
            for(int i=0;i<20;i++){Forms.Application.DoEvents();Thread.Sleep(10);}
            var z=zones[0];
            Console.WriteLine("version={0} scale={1} panel={2}x{3} grouped={4} loose={5}",
                typeof(EdgeApp).Assembly.GetName().Version,scale,z.Width,z.Height,zones.Sum(a=>a.Count),looseTiles.Count);
            CheckOffscreen();
        }
        void CheckOffscreen()
        {
            Require(!lease.Held&&prefs.FileName==null,"unexpected desktop integration");
            int edge=Forms.SystemInformation.VirtualScreen.Left;
            Require(zones.Count(z=>z.Win.Visible)==2&&
                zones.Where(z=>z.Win.Visible).All(z=>z.Win.Right<=edge&&IsTabVisible(z))&&
                looseTiles.All(a=>a.Win.Visible&&a.Win.Right<=edge),"layer placement");
            Require(Forms.Application.OpenForms.OfType<Layer>().All(w=>!w.Visible||w.Right<=edge),
                "auxiliary layer placement");
        }
        static void MeasureEvents(string label,int count,Action<int> action)
        {
            // These are UI-thread costs with a message drain, not compositor FPS.
            var samples=new double[count];
            for(int i=0;i<count+12;i++){
                long tick=Stopwatch.GetTimestamp();
                action(i);
                Forms.Application.DoEvents();
                if(i>=12)samples[i-12]=(Stopwatch.GetTimestamp()-tick)*1000.0/Stopwatch.Frequency;
            }
            Array.Sort(samples);
            Console.WriteLine("{0} n={1} avg={2:F3}ms median={3:F3}ms p95={4:F3}ms max={5:F3}ms over16.7ms={6}",
                label,count,samples.Average(),samples[count/2],samples[(int)Math.Ceiling(.95*count)-1],
                samples[count-1],samples.Count(v=>v>1000.0/60));
        }
        static void ResourceSnapshot(string label)
        {
            using(var p=Process.GetCurrentProcess())
                Console.WriteLine("{0} privateCommit={1:F2}MiB GDI={2} USER={3}",
                    label,p.PrivateMemorySize64/1048576.0,GetGuiResources(p.Handle,0),GetGuiResources(p.Handle,1));
        }
        void RunSmooth()
        {
            SmoothFixture();
            var z=zones[0];
            HoverPanel(z,true);
            var cells=z.Cells.Where(c=>c.Entry!=null).ToArray();
            Require(cells.Length>1,"requires distinct icons");
            var firstHandle=z.Win.Handle;
            ResourceSnapshot("before");
            MeasureEvents("hover",120,i=>Hover(z,cells[i%cells.Length]));
            CheckOffscreen();
            Hover(z,null);HoverPanel(z,false);
            CheckOffscreen();
            MeasureEvents("switch",120,i=>{
                var panel=prefs.Panels[i%2];
                int next=panel.Tabs[(panel.Tabs.IndexOf(panel.Active)+1)%panel.Tabs.Count];
                SelectTab(zones[next]);
                Require(panel.Active==next&&zones[next].Win.Visible,"tab did not activate");
            });
            CheckOffscreen();
            Require(z.Win.Visible&&z.Win.Handle==firstHandle,"tab HWND not reused");
            if(Environment.GetEnvironmentVariable("REI_RENDER_TIMING")=="1"){
                var size=new Size(Px(z.Width),Px(z.Height));
                using(var bmp=new Bitmap(size.Width,size.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
                    MeasureEvents("prepare",35,i=>Prepare(z));
                    MeasureEvents("upload",35,i=>z.Win.PaintFrame(size,b=>{}));
                    MeasureEvents("draw",35,i=>RenderInto(z,bmp));
                    MeasureEvents("draw-without-icons",35,i=>{
                        var all=z.Cells;z.Cells=all.Where(c=>c.Entry==null).ToList();RenderInto(z,bmp);z.Cells=all;
                    });
                }
            }
            var start=new PointF((float)Box(z).Left+12,(float)Box(z).Top+20);
            var original=z.Win.Location;
            BeginMotion(z,null,false,start);
            int moves=0;Point prior=original;
            try{
                MeasureEvents("track",240,i=>{
                    int offset=10+Math.Abs(i%120-60)*3;
                    Track(new PointF(start.X+offset,start.Y+offset/4));
                    if(z.Win.Location!=prior)moves++;
                    prior=z.Win.Location;
                });
                Require(moves>1&&drag!=null,"no motion");
            }finally{Finish(true);}
            Require(original==z.Win.Location,"drag cancel failed");
            CheckOffscreen();
            ResourceSnapshot("after");
            Console.WriteLine("PASS offscreen");
        }
        [STAThread] public static int Main()
        {
            try{
                Forms.Application.EnableVisualStyles();
                Forms.Application.SetCompatibleTextRenderingDefault(false);
                using(var s=new EdgeApp(false))s.RunSmooth();
                return 0;
            }catch(Exception e){Console.WriteLine(e);return 1;}
        }
    }
}
#endif
