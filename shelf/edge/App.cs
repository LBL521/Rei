using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Threading;
using System.Reflection;
using System.Collections.Generic;
using Forms=System.Windows.Forms;

[assembly:AssemblyTitle("师果 · 零号桌面")]
[assembly:AssemblyProduct("Shiguo ReiDesk")]
[assembly:AssemblyDescription("随原生桌面显隐的透明分组")]
[assembly:AssemblyVersion("0.11.1.0")]

namespace Shelf.Edge
{
    internal static class Program
    {
        const string Name=@"Local\QingXun.Edge.612EA71B";
        internal static string Base {get{return AppDomain.CurrentDomain.BaseDirectory;}}
        [STAThread] public static int Main(string[] args)
        {
            if(args.Length>0&&args[0]=="--restore-watch")return IconLease.Watch(args);
            return MainUI(args);
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int MainUI(string[] args)
        {
            bool verify=args.Contains("--verify");
            try{
                // Let the outer using/finally restore the desktop before
                // showing an error instead of leaving a disabled list behind
                // a modal WinForms thread-exception dialog.
                Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
                Forms.Application.EnableVisualStyles();
                Forms.Application.SetCompatibleTextRenderingDefault(false);
                if(args.Length>0&&args[0]=="--file-action")return FileAction.Run(args);
                if(verify)return EdgeApp.Verify();
                bool first;
                using(var wake=new EventWaitHandle(false,EventResetMode.AutoReset,Name,out first))
                using(var quiet=new EventWaitHandle(false,EventResetMode.AutoReset,Name+".Quiet"))
                using(var close=new EventWaitHandle(false,EventResetMode.AutoReset,Name+".Quit"))
                using(var fold=new EventWaitHandle(false,EventResetMode.AutoReset,Name+".Stack")){
                    if(args.Contains("--quit")){if(!first)close.Set();else IconLease.Recover();return 0;}
                    if(args.Contains("--hide")){if(!first)quiet.Set();return 0;}
                    bool toggle=args.Contains("--fold");
                    if(!first){if(toggle)fold.Set();else wake.Set();return 0;}
                    using(var ui=new EdgeApp(false)){
                        var a=Listen(wake,ui,delegate{ui.Visible(true);});
                        var b=Listen(quiet,ui,delegate{ui.Visible(false);});
                        var c=Listen(close,ui,ui.Exit);
                        var d=Listen(fold,ui,ui.Stack);
                        try{
                            ui.Start(args.Contains("--sort-once"));if(toggle)ui.Stack();
                            Forms.Application.Run();
                        }finally{a.Unregister(null);b.Unregister(null);c.Unregister(null);d.Unregister(null);}
                    }
                }
                return 0;
            }catch(Exception ex){
                if(verify)EdgeApp.Log(ex.ToString());else Forms.MessageBox.Show(ex.Message,"ReiDesk");
                return 1;
            }
        }
        static RegisteredWaitHandle Listen(EventWaitHandle e,EdgeApp ui,Action action)
        {
            return ThreadPool.RegisterWaitForSingleObject(e,delegate{ui.Post(action);},null,Timeout.Infinite,false);
        }
    }
    internal sealed partial class EdgeApp : IDisposable
    {
        readonly bool test;
        Layout prefs;
        readonly IconLease lease=new IconLease();
        bool checkedItems;
        [System.Diagnostics.Conditional("EDGE_TRACE")]
        static void TraceState(string text)
        {
            try{File.AppendAllText(Path.Combine(TestRoot,"sync.txt"),DateTime.Now.ToString("HH:mm:ss.fff")+" "+text+" "+IconLease.Status()+Environment.NewLine);}catch(Exception){}
        }
        readonly List<Zone> zones=new List<Zone>(),order=new List<Zone>();
        readonly Dictionary<string,Bitmap> icons=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
        readonly Forms.Control dispatch=new Forms.Control();
        Forms.NotifyIcon tray;
        Forms.ContextMenuStrip menu;
        Icon icon;
        static Forms.Timer Timer(int ms){return new Forms.Timer{Interval=ms};}
        readonly Forms.Timer guard=Timer(330),changes=Timer(125),load=Timer(1);
        readonly FileSystemWatcher[] watchers=new FileSystemWatcher[2];
        bool enabled,handling,syncing,privateShown,stacked,parked=true,dirty=true;
        volatile bool ended;
        bool? lastIcons;
        int iconSeq,anchorRetries;
#if !EDGE_PROBE
        int inventoryRetries;
#endif
        Inventory inventory;
        Rectangle screen;
        RectangleF work;
        float scale=1;
        string papers;
        Action undo;
        readonly string fixtureRoot;
        internal EdgeApp(bool testing,string fixture=null)
        {
            test=testing;
            fixtureRoot=testing?fixture:null;
            var handle=dispatch.Handle;
            prefs=new Layout(test?null:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QingXun","desktop-groups.xml"));
            if(test)prefs.NativeIcons=false; // Exercise the compatibility renderer in the original fixture.
            using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;
            SetArea(Forms.Screen.PrimaryScreen.WorkingArea);
            if(!test&&prefs.Mode=="")SelectPreset("right",false);
            moving.Tick+=ContinueDrag;
            changes.Tick+=delegate{
                if(drag!=null||handling||popup!=null||dropping!=null||LooseBusy()||(menu!=null&&menu.Visible)||Desktop.PrimaryHeld())return;
                changes.Stop();Reload();
            };
            guard.Tick+=delegate{RepairWatchers();Sync();};
            load.Tick+=delegate{load.Stop();LoadIcons();};
        }
        void SetArea(Rectangle area)
        {
            screen=area;work=new RectangleF(0,0,area.Width/scale,area.Height/scale);
            prefs.Arrange(work.Width,work.Height,false);
        }
        internal void Post(Action action)
        {
            if(ended)return;
            try{dispatch.BeginInvoke(new Action(delegate{if(!ended)action();}));}
            catch(InvalidOperationException){}
        }
        internal void Exit(){Forms.Application.ExitThread();}
        internal void Start(bool sortOnce=false)
        {
            // Windows owns the whole desktop in native mode, including all user input.
            if(!prefs.NativeIcons)IconLease.Recover();
            InitTray();
            for(int i=0;i<2;i++)Watch(i);
            if(sortOnce){Reload();SortDesktop(false);}
            enabled=true;Reload();guard.Start();
        }
        void Watch(int i)
        {
            FileSystemWatcher w=null;
            try{
                string path=fixtureRoot??Catalog.Folder(i==1);
                if(String.IsNullOrEmpty(path)||path.StartsWith(@"\\")||
                    (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return;
                w=new FileSystemWatcher(path){NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.Attributes};
                w.Created+=OnChange;w.Deleted+=OnChange;w.Changed+=OnChange;w.Renamed+=OnChange;
                w.Error+=delegate{Post(delegate{WatcherLost(i,w);});};
                watchers[i]=w;w.EnableRaisingEvents=true;
                retryWatch[i]=DateTime.MinValue;
            }catch(Exception){
                watchers[i]=null;
                if(w!=null)w.Dispose();
                RetryWatch(i);
            }
        }
        void Rebuild(bool contents=true)
        {
            while(zones.Count>prefs.Places.Length){
                var last=zones.Last();order.Remove(last);zones.Remove(last);
                hint.SetToolTip(last.Win,null);
                last.Win.Dispose();
            }
            while(zones.Count<prefs.Places.Length){
                var z=MakeZone(zones.Count);zones.Add(z);order.Add(z);
            }
            if(fitPending&&prefs.NativeIcons&&!test)FitToDesktop(false);
            if(contents){GroupItems();PrepareLoose();}
            if(!enabled||test)foreach(var z in zones)Prepare(z);
            RefreshSearch();
            dirty=true;if(enabled&&!test)Sync();
        }
        void Alert(string msg){if(tray!=null)tray.ShowBalloonTip(3200,"ReiDesk",msg,Forms.ToolTipIcon.Info);}
        void Save(){
#if !EDGE_PROBE
            if(!test){
                if(prefs.Save())renamePending=false;
                else Alert("无法保存偏好，这次调整仅在本次运行生效。");
            }
#endif
        }
        internal void Visible(bool on)
        {
            TraceState("Visible "+on);
#if !EDGE_PROBE
            inventoryRetries=0;
#endif
            Finish(true);
            if(popup!=null)popup.Close();
            enabled=on;
            if(!on){guard.Stop();Park();}
            else{guard.Start();RepairWatchers();Sync();if(parked&&prefs.Follow&&lastIcons==false)Alert("原桌面图标已隐藏。双击桌面空白处即可一起显示。");}
        }
        internal void Stack()
        {
            if(drag!=null||ended||zones.Count==0)return;
            stacked=!stacked;privateShown=false;

            Rebuild(false);
        }
        void Park(bool release=true)
        {
            CancelFade();ClearPick();
            if(!parked||release&&lease.Held)TraceState("Park release="+release);
            if(release)lease.Release();
            if(parked)return;
            parked=true;load.Stop();privateShown=false;privacy.Stop();CloseSearch();
            ParkLoose();
            foreach(var z in zones)hint.SetToolTip(z.Win,null);
            if(popup!=null)popup.Close();
            foreach(var z in zones)z.Win.Park();
        }
        static bool ShowGroups(bool active,bool follow,bool? native){return active&&(!follow||native!=false);}
        void Fallback(string issue)
        {
            TraceState("fallback "+issue);
            Park();enabled=false;guard.Stop();
            Alert(issue+" 已切回原桌面，可用托盘图标重试。");
        }
        bool Covered()
        {
            if(checkedItems)return true;
            if(inventory.Skipped!=0||prefs.Broken)return false;
            var snapshot=IconBounds.Identities();if(snapshot==null)return false;
            var available=new HashSet<string>(inventory.All.Select(t=>t.Path),StringComparer.OrdinalIgnoreCase);
            available.Add(":bin");available.Add(":pc");
            checkedItems=snapshot.All(t=>t.Path!=null&&available.Contains(t.Path));
            return checkedItems;
        }
        void Sync()
        {
            if(syncing||ended||!enabled||test||drag!=null||dropping!=null||LooseBusy())return;
            syncing=true;
            try{
                bool? visible;var host=Desktop.Host(out visible);
                WatchVisibility(host);
#if EDGE_PROBE
                visible=probeVisible;
#else
                if(!prefs.NativeIcons&&lease.Held&&!lease.Healthy){
                    TraceState("unexpected state guard="+lease.Guarded);
                    if(!lease.Guarded){Fallback("图标恢复进程已停止。");return;}
                    lease.Release();checkedItems=false;
                    if(host!=IntPtr.Zero){Fallback("桌面显示状态发生变化。");return;}
                }
#endif
                lastIcons=visible;
                if(host==IntPtr.Zero){Park();return;}
                if(!ShowGroups(enabled,prefs.Follow,visible)){
#if !EDGE_PROBE
                    if(!prefs.NativeIcons&&!lease.Held&&Covered())lease.Acquire();
#endif
                    FadeOutGroups();return;
                }
#if !EDGE_PROBE
                // The Explorer view can briefly trail a creation or rename.
                if(!prefs.NativeIcons&&!Covered()){
                    if(inventory.Skipped!=0||prefs.Broken||++inventoryRetries>4){
                        Fallback("部分桌面项目暂时无法识别。");return;
                    }
                    if(!changes.Enabled){burst=DateTime.UtcNow;changes.Start();}
                    if(!lease.Held){Park(false);return;}
                }else inventoryRetries=0;
#endif
                var area=Forms.Screen.PrimaryScreen.WorkingArea;
                if(screen!=area){
                    SetArea(area);if(prefs.Mode!="free")Presets.Apply(prefs,prefs.Mode,work.Width,work.Height);
                    if(prefs.NativeIcons)FitToDesktop(false);
                    dirty=true;
                }
                if(parked||dirty){
                    TraceState("draw");
                    parked=false;dirty=false;
                    foreach(var z in zones){
                        if(stacked&&z.N!=0){z.Win.Park();continue;}
                        Position(z);Prepare(z);PaintChanged(z);
                    }
                    DrawLoose();
                    ScheduleIcons();
                }
                FadeInGroups();
                foreach(var z in order){
                    if(stacked&&z.N!=0)continue;
                    if(!z.Win.Put(host)){
                        TraceState("z-order");
                        if(++anchorRetries>=5){anchorRetries=0;Park();}
                        else Park(false);
                        return;
                    }
                    host=z.Win.Handle;
                }
                anchorRetries=0;PaintPendingIcons();
                if(!PutLoose(ref host)){Fallback("当前布局没有足够的空位放下所有独立图标。");return;}
#if !EDGE_PROBE
                if(!prefs.NativeIcons&&!lease.Held){
                    if(!lease.Acquire()){Fallback("未能安全接管系统图标显示。");return;}
                    TraceState("acquired");
                }
#endif
            }finally{syncing=false;}
        }
        void BringForward(Zone z)
        {
            if(order.Last()==z)return;
            order.Remove(z);order.Add(z);Sync();
        }
        public void Dispose()
        {
            if(ended)return;
            ended=true;lease.Dispose();DisposeVisibility();
            if(renamePending)Save();
            CloseSearch();HideDragPicture();DisposeLoose();ClearIcons();
            foreach(var timer in new[]{guard,changes,privacy,moving,dismiss,load})timer.Dispose();
            if(popup!=null)popup.Dispose();
            foreach(var w in watchers)if(w!=null)w.Dispose();
            if(tray!=null){tray.Visible=false;tray.Dispose();}
            if(menu!=null)menu.Dispose();if(icon!=null)icon.Dispose();
            hint.Dispose();
            foreach(var zone in zones)zone.Win.Dispose();
            dispatch.Dispose();
        }
    }
}
