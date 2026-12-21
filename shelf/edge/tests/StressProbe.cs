#if !EDGE_PROBE
#error StressProbe must be built with EDGE_PROBE to disable desktop takeover and layout writes.
#endif
// Compile instead of tests/RunProbe.cs, with /main:Shelf.Edge.EdgeApp.
// Output: .test/Stress.exe. Optional argument: even number of measured rounds.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        bool probeVisible;
        [DllImport("user32.dll")] static extern uint GetGuiResources(IntPtr process,uint kind);

        sealed class Stress
        {
            readonly EdgeApp ui;
            readonly int rounds;
            readonly string output;
            readonly Stopwatch clock=Stopwatch.StartNew();
            readonly string[] names={"switch","stack","reload","search","hide-submit","show-submit"};
            readonly long[] elapsed=new long[6];
            readonly int[] counts=new int[6];
            int round=-4, step;
            long started;
            double previousCPU,previousWall;

            internal Stress(EdgeApp owner,int runs,string file){ui=owner;rounds=runs;output=file;}

            void Sample(string label)
            {
                using(var p=Process.GetCurrentProcess()){
                    IntPtr h=p.Handle;
                    double cpu=p.TotalProcessorTime.TotalMilliseconds,wall=clock.Elapsed.TotalMilliseconds;
                    string stats=String.Format("{0} round={1} wall={2:F2}s totalCPU={3:F0}ms intervalCPU={4:F1}%ofOneCore WS={5:F2}MiB private={6:F2}MiB GDI={7} USER={8} handles={9} icons={10} items={11}",
                        label,round,wall/1000,cpu,100*(cpu-previousCPU)/Math.Max(1,wall-previousWall),
                        p.WorkingSet64/1048576d,p.PrivateMemorySize64/1048576d,GetGuiResources(h,0),
                        GetGuiResources(h,1),p.HandleCount,ui.icons.Count,ui.DesktopEntries().Count());
                    previousCPU=cpu;previousWall=wall;
                    if(round>0)for(int i=0;i<names.Length;i++)
                        stats+=String.Format(" {0}={1}x{2:F2}ms",names[i],counts[i],
                            elapsed[i]*1000d/Stopwatch.Frequency/Math.Max(1,counts[i]));
                    File.AppendAllText(output,stats+Environment.NewLine);
                }
            }

            void Measure(int kind,Action operation)
            {
                long start=Stopwatch.GetTimestamp();
                operation();
                if(round>=0){elapsed[kind]+=Stopwatch.GetTimestamp()-start;counts[kind]++;}
            }

            static bool Visible(Layer window)
            {
                bool shown=window.IsHandleCreated&&Desktop.IsWindowVisible(window.Handle);
                Require(shown==window.Visible,"native vs managed visibility");
                if(shown)Require(window.Right<=Forms.SystemInformation.VirtualScreen.Left&&
                    window.Handle!=Desktop.GetForegroundWindow(),"probe escaped offscreen bounds");
                return shown;
            }

            void Check(bool shown,bool compact)
            {
                Require(!ui.lease.Held&&ui.tray==null&&ui.enabled,"unexpected app state");
                Require(ui.parked!=shown&&ui.stacked==compact,"park/stack mismatch");
                foreach(var z in ui.zones)Require(Visible(z.Win)==(shown&&ui.IsTabVisible(z)),"group visibility");
                foreach(var t in ui.looseTiles)Require(Visible(t.Win)==shown&&(!shown||t.Placed),"loose visibility");
                if(!shown)return;
                var windows=ui.zones.Where(z=>z.Win.Visible).Select(z=>z.Win.Bounds)
                    .Concat(ui.looseTiles.Select(t=>t.Win.Bounds)).ToArray();
                for(int i=0;i<windows.Length;i++)for(int j=0;j<i;j++)
                    Require(!windows[i].IntersectsWith(windows[j]),"visible windows overlap");
                if(compact)return;
                if(ui.prefs.NativeIcons&&ui.geometryKnown){
                    Require(ui.looseTiles.Count==0,"Explorer icons must not have app windows");
                    foreach(var p in ui.prefs.Places){
                        var box=new System.Drawing.RectangleF((float)p.Left,(float)p.Top,(float)p.Width,p.Collapsed?46:(float)p.Height);
                        Require(!ui.desktopCells.Any(box.IntersectsWith),"panel obscures Explorer icon");
                    }
                }
                var paths=ui.zones.SelectMany(z=>z.Items).Concat(ui.LooseItems()).Select(t=>t.Path).ToArray();
                var expected=ui.DesktopEntries().Where(t=>!ui.prefs.NativeIcons||ui.InGroup(t)).Select(t=>t.Path).ToArray();
                Require(paths.Length==expected.Length&&!expected.Except(paths,StringComparer.OrdinalIgnoreCase).Any()&&
                    paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()==paths.Length,"missing or duplicate entries");
            }

            bool Settled(bool shown)
            {
                if(ui.parked!=shown&&(!shown||ui.fadeLevel==255)&&(ui.fadeTimer==null||!ui.fadeTimer.Enabled))return true;
                Require(clock.ElapsedMilliseconds-started<5000,"visibility transition timeout");
                return false;
            }

            internal bool Advance()
            {
                if(round==-4&&step==0){
                    if(clock.ElapsedMilliseconds<800||!Settled(true))return false;
                    Require(ui.zones.Count>0,"no groups to exercise");
                    Check(true,false);
                    bool native=ui.prefs.NativeIcons;
                    if(native){
                        ui.Visible(false);
                        Require(!ui.enabled&&ui.parked&&ui.icons.Count==0&&ui.zones.All(z=>!z.Win.IsHandleCreated),"manual hide must release surfaces");
                        ui.Visible(true);
                        Check(true,false);
                        var cells=ui.desktopCells;
                        ui.ApplyDesktopCells(null,false);
                        Require(ui.desktopCells==cells&&ui.nextFit!=DateTime.MinValue,"transient shell read must be retried");
                        ui.ApplyDesktopCells(new[]{ui.work},false);ui.Sync();
                        Require(ui.parked&&ui.noNativeSpace&&ui.enabled,"no room must leave Windows usable");
                        ui.ApplyDesktopCells(cells,false);ui.Sync();
                        Check(true,false);
                    }else{
                        var tile=ui.looseTiles.FirstOrDefault();
                        if(tile!=null){
                            var original=tile.Win;
                            original.Close();
                            Require(!original.IsDisposed,"Alt+F4 destroyed tile");
                            original.Dispose();ui.Sync();
                            Require(original!=tile.Win&&!tile.Win.IsDisposed,"tile was not repaired");
                        }
                        var prior=ui.zones[0].Win;
                        prior.Dispose();ui.Sync();
                        Require(prior!=ui.zones[0].Win&&!ui.zones[0].Win.IsDisposed,"panel was not repaired");
                        Check(true,false);
                    }
                    ui.Fallback("probe");ui.Sync();
                    Require(ui.enabled&&ui.Waiting&&ui.prefs.NativeIcons==native&&!ui.lease.Held,"fallback changed mode");
                    Check(false,false);
                    ui.Reload();Require(ui.Waiting&&ui.parked,"watcher bypassed pause");
                    ui.retryAt=DateTime.UtcNow.AddSeconds(-1);ui.CheckRecovery();
                    Require(!ui.Waiting&&ui.retryCount==0&&ui.prefs.NativeIcons==native,"mode lost after retry");
                    Check(true,false);
                    ui.Fallback("probe");ui.Visible(false);ui.CheckRecovery();
                    Require(!ui.enabled&&!ui.Waiting&&ui.parked,"user hide must cancel retry");
                    ui.Visible(true);Check(true,false);
                }
                int n=ui.zones.Count;
                if(step<n){
                    var z=ui.zones[step];
                    Measure(0,delegate{ui.Toggle(z);});
                    Check(true,false);
                }else switch(step-n){
                    case 0: Measure(1,ui.Stack);Check(true,true);break;
                    case 1: Measure(1,ui.Stack);Check(true,false);break;
                    case 2: Measure(2,ui.Reload);Check(true,false);break;
                    case 3:
                        foreach(string q in new[]{"论文","文件夹","pptx","AI","桌面 软件",""})
                            Measure(3,delegate{
                                var result=ui.SearchMatches(q,false);
                                Require(!result.Any(t=>t.Personal),"private item in public results");
                                if(q.Length==0)Require(result.Count==ui.DesktopEntries().Count(t=>!t.Personal),"search mismatch");
                            });
                        break;
                    case 4:
                        ui.probeVisible=false;Measure(4,ui.Sync);started=clock.ElapsedMilliseconds;break;
                    case 5:
                        if(!Settled(false))return false;
                        Check(false,false);
                        ui.probeVisible=true;Measure(5,ui.Sync);started=clock.ElapsedMilliseconds;break;
                    case 6:
                        if(!Settled(true))return false;
                        Check(true,false);
                        round++;step=0;
                        if(round==0)Sample("warm");
                        if(round==rounds/2)Sample("middle");
                        if(round==rounds){Sample("end");return true;}
                        return false;
                }
                step++;return false;
            }
        }

        [STAThread] public static int Main(string[] args)
        {
            string folder=AppDomain.CurrentDomain.BaseDirectory;
            if(!String.Equals(new DirectoryInfo(folder).Name,".test",StringComparison.OrdinalIgnoreCase))return 3;
            string output=Path.Combine(folder,"stress.txt");
            File.WriteAllText(output,"");
            try{
                int rounds=args.Length==0?24:Int32.Parse(args[0]);
                Require(rounds>=2&&rounds%2==0,"use an even round count >= 2");
                Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
                Forms.Application.EnableVisualStyles();
                Forms.Application.SetCompatibleTextRenderingDefault(false);
                using(var ui=new EdgeApp(false))
                using(var timer=Timer(18)){
                    // Deliberately bypass Start: no tray, watchers, recovery, or user input.
                    if(args.Contains("--native")){
                        ui.prefs.NativeIcons=true;ui.prefs.Mode="right";
                    }
                    if(args.Contains("--managed"))ui.prefs.NativeIcons=false;
                    ui.prefs.Follow=true;ui.probeVisible=true;ui.enabled=true;ui.Reload();
                    var run=new Stress(ui,rounds,output);
                    timer.Tick+=delegate{if(run.Advance()){timer.Stop();Forms.Application.ExitThread();}};
                    timer.Start();Forms.Application.Run();
                }
                File.AppendAllText(output,"PASS"+Environment.NewLine);
                return 0;
            }catch(Exception e){
                File.AppendAllText(output,"FAIL "+e.GetType().Name+" "+e.Message+Environment.NewLine+e.StackTrace);
                return 2;
            }
        }
    }
}
