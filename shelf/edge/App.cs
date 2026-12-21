using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Threading;
using System.Reflection;
using System.Collections.Generic;
using Forms=System.Windows.Forms;

[assembly:AssemblyTitle("Rei")]
[assembly:AssemblyProduct("Rei")]
[assembly:AssemblyDescription("随原生桌面显隐的透明分组")]
[assembly:AssemblyVersion("0.12.1.0")]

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
                if(verify)EdgeApp.Log(ex.ToString());
                else{
                    EdgeApp.Status("error "+ex.GetType().Name+" "+ex.HResult);
                    Forms.MessageBox.Show(ex.Message,"Rei");
                }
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
        internal static void Status(string state)
        {
#if !EDGE_PROBE
            try{
                var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QingXun");
                Directory.CreateDirectory(dir);
                var file=new FileInfo(Path.Combine(dir,"desktop-status.log"));
                string line=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+" "+state+Environment.NewLine;
                if(file.Exists&&file.Length>=32768)File.WriteAllText(file.FullName,line);
                else File.AppendAllText(file.FullName,line);
            }catch(Exception){}
#endif
        }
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
        int iconSeq;
        DateTime retryAt;
        int retryCount;
        bool Waiting {get{return retryAt!=DateTime.MinValue;}}
#if !EDGE_PROBE
        DateTime incompleteSince,hiddenRetry;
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
            InitTabTimers();
            moving.Tick+=ContinueDrag;
            changes.Tick+=delegate{
                if(drag!=null||handling||popup!=null||dropping!=null||LooseBusy()||(menu!=null&&menu.Visible)||Desktop.PrimaryHeld())return;
                changes.Stop();Reload();
            };
            guard.Tick+=delegate{RepairWatchers();CheckRecovery();RefreshBackdrop();};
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
            Status("start "+(prefs.NativeIcons?"windows":"managed")+" groups="+zones.Count+
                " grouped="+zones.Sum(z=>z.Items.Count)+" loose="+looseTiles.Count+" skipped="+inventory.Skipped+
                " version=0.12.1 panels="+zones.Count(IsTabVisible)+" tabs="+Tabs+" compatibility="+(Tabs&&NoBlur()));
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
                var z=MakeZone(zones.Count);z.Page=prefs.Pages[z.N];zones.Add(z);order.Add(z);
            }
            EnsurePanels();
            if(fitPending&&prefs.NativeIcons&&!test)FitToDesktop(false);
            ClearMark();ClearPages();
            if(contents){GroupItems();PrepareLoose();}
            if(!enabled||test)foreach(var z in zones)if(IsTabVisible(z)||!Tabs)Prepare(z);
            RefreshSearch();
            dirty=true;if(enabled&&!test)Sync();
        }
        void Alert(string msg){if(tray!=null)tray.ShowBalloonTip(3200,"Rei",msg,Forms.ToolTipIcon.Info);}
        void Save(){
#if !EDGE_PROBE
            if(!test){
                storeDelay.Stop();
                if(Tabs)foreach(var zone in zones)if(zone.N<prefs.Places.Length)prefs.Pages[zone.N]=zone.Page;
                if(prefs.Save())renamePending=false;
                else Alert("无法保存偏好，这次调整仅在本次运行生效。");
            }
#endif
        }
        internal void Visible(bool on)
        {
            TraceState("Visible "+on);
            ResetRecovery();
#if !EDGE_PROBE
            incompleteSince=DateTime.MinValue;
#endif
            Finish(true);
            if(popup!=null)popup.Close();
            enabled=on;
            if(!on){
                guard.Stop();Park();StopVisibilityEvents();ClearIcons();
                foreach(var z in zones){z.Win.ReleaseFrame();z.Painted=null;}
                foreach(var a in looseTiles){a.Win.ReleaseFrame();a.PaintedIcon=null;a.Painted=-1;}
            }else{
                guard.Start();RepairWatchers();
                if(parked)Reload();else Sync();
                if(parked&&prefs.Follow&&lastIcons==false)Alert("原桌面图标已隐藏。双击桌面空白处即可一起显示。");
            }
            if(!test)Status(on?"show":"hide");
        }
        internal void Stack()
        {
            if(drag!=null||ended||zones.Count==0)return;
            if(!stacked&&prefs.NativeIcons&&geometryKnown&&!compactSpot.HasValue){
                Alert("桌面没有空位放置收起栏，可从托盘菜单隐藏分组。");return;
            }
            stacked=!stacked;privateShown=false;
            hotZone=null;foldDelay.Stop();foreach(var panel in prefs.Panels)panel.Peek=false;
            if(!stacked&&prefs.NativeIcons&&geometryKnown)PlaceNativeGroups(true);
            Rebuild(false);
        }
        void Park(bool release=true)
        {
            CancelFade();ClearMark();ClearPages();ClearPick();CloseFolderEditor();
            if(!parked||release&&lease.Held)TraceState("Park release="+release);
            try{
                if(parked)return;
                parked=true;hotZone=null;foldDelay.Stop();foreach(var p in prefs.Panels)p.Peek=false;
                load.Stop();privateShown=false;privacy.Stop();CloseSearch();
                ParkLoose();
                foreach(var z in zones)hint.SetToolTip(z.Win,null);
                if(popup!=null)popup.Close();
                foreach(var z in zones)z.Win.Park();
            }finally{
                if(release){lease.Release();checkedItems=false;}
            }
        }
        static bool ShowGroups(bool active,bool follow,bool? native){return active&&(!follow||native!=false);}
        void RetireLayer(Layer window)
        {
            if(markOwner!=null&&markOwner.Win==window)ClearMark();
            if(window.IsDisposed)return;
            hint.SetToolTip(window,null);window.Dispose();
        }
        void ResetRecovery()
        {
            retryAt=DateTime.MinValue;retryCount=0;
#if !EDGE_PROBE
            incompleteSince=DateTime.MinValue;
#endif
        }
        void CheckRecovery()
        {
            if(!enabled||ended)return;
            if(!Waiting){Sync();return;}
            if(DateTime.UtcNow<retryAt||handling||drag!=null||dropping!=null||LooseBusy()||
               (menu!=null&&menu.Visible)||Desktop.PrimaryHeld())return;
            retryAt=DateTime.MinValue;
            Reload();
        }
        void Fallback(string issue)
        {
            TraceState("fallback "+issue);
            // An incomplete desktop is never a user request to change modes.
            // Return the whole desktop while the panels are out of sight.
            // Re-read the inventory before retrying, without changing the XML.
            int seconds=2<<Math.Min(5,retryCount);
            retryCount=Math.Min(6,retryCount+1);
            retryAt=DateTime.UtcNow.AddSeconds(seconds);
            Park();
            dirty=true;
            if(!test)Status("paused "+issue+" skipped="+inventory.Skipped+" retry="+seconds);
            if(retryCount==1)Alert(issue+" 已临时显示原桌面，稍后自动恢复分组。");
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
            if(syncing||ended||!enabled||test||Waiting||drag!=null||dropping!=null||LooseBusy())return;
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
                if(host==IntPtr.Zero){Park();QueueFit(450);return;}
                if(!ShowGroups(enabled,prefs.Follow,visible)){
#if !EDGE_PROBE
                    if(!prefs.NativeIcons&&!lease.Held&&DateTime.UtcNow>=hiddenRetry){
                        if(Covered())lease.Acquire();
                        hiddenRetry=DateTime.UtcNow.AddSeconds(8);
                    }
#endif
                    FadeOutGroups();return;
                }
#if !EDGE_PROBE
                hiddenRetry=DateTime.MinValue;
                // The Explorer view can briefly trail a creation or rename.
                if(!prefs.NativeIcons&&!Covered()){
                    if(incompleteSince==DateTime.MinValue)incompleteSince=DateTime.UtcNow;
                    if(prefs.Broken||(DateTime.UtcNow-incompleteSince).TotalMilliseconds>=950){
                        Fallback("部分桌面项目暂时无法识别。");return;
                    }
                    if(!changes.Enabled){burst=DateTime.UtcNow;changes.Start();}
                    if(!lease.Held){Park(false);return;}
                }else incompleteSince=DateTime.MinValue;
#endif
                CheckDesktopGeometry();
                var area=Forms.Screen.PrimaryScreen.WorkingArea;
                if(screen!=area){
                    SetArea(area);EnsurePanels();
                    if(prefs.Mode!="free"&&!(prefs.NativeIcons&&prefs.Mode=="right"))
                        Presets.Apply(prefs,prefs.Mode,work.Width,work.Height);
                    if(prefs.NativeIcons)FitToDesktop(false);
                    dirty=true;
                }
                if(prefs.NativeIcons&&(!geometryKnown||noNativeSpace)){Park();return;}
                foreach(var z in zones)if(z.Win.IsDisposed){
                    MakeZone(z.N,z);dirty=true;
                }
                foreach(var a in looseTiles)if(a.Win.IsDisposed){
                    NewLooseTile(a);dirty=true;
                }
                if(parked||dirty){
                    TraceState("draw");
                    parked=false;dirty=false;
                    foreach(var z in zones){
                        if(!IsTabVisible(z)){
                            if(z.Win.IsHandleCreated){z.Win.Park();z.Win.ReleaseFrame();}
                            z.Painted=null;z.Hover=null;z.Cells.Clear();continue;
                        }
                        Position(z);Prepare(z);PaintChanged(z);
                    }
                    DrawLoose();
                    if(looseOverflow&&Tabs&&!stacked){
                        // Give standalone files priority over large open panels.
                        foreach(var panel in prefs.Panels){
                            var q=zones[panel.Active];
                            if(Folded(q))continue;
                            SetOpen(q,false);Prepare(q);PaintChanged(q);DrawLoose();
                            if(!looseOverflow){
                                Alert("桌面空位不足，已临时收起一栏。可以缩小分组后再展开。");break;
                            }
                        }
                    }
                    ScheduleIcons();
                }
                if(looseOverflow||looseTiles.Any(a=>!a.Placed)){
                    Fallback("当前布局放不下所有独立图标。");return;
                }
#if !EDGE_PROBE
                // Prepare every frame and verify recovery before exposing the
                // first panel. Avoid displaying both copies during activation.
                if(!prefs.NativeIcons&&!lease.Held){
                    if(!lease.Acquire()){Fallback("未能安全接管系统图标显示。");return;}
                    TraceState("acquired");
                }
#endif
                FadeInGroups();
                foreach(var z in order){
                    if(!IsTabVisible(z))continue;
                    if(!z.Win.Put(host)){
                        Status("panel-rebuild "+z.Win.PlacementError);
                        MakeZone(z.N,z);z.Win.SetBlend(fadeLevel);Position(z);Prepare(z);Paint(z);
                        if(!z.Win.Put(host)){Fallback("分组窗口暂时无法定位。");return;}
                    }
                    host=z.Win.Handle;
                }
                PaintPendingIcons();
                if(!PutLoose(ref host)){
                    Fallback("独立图标窗口暂时无法定位。");
                    return;
                }
                PresentNewFolder();
                if(retryCount>0){
                    Status("recovered "+(prefs.NativeIcons?"windows":"managed")+" groups="+zones.Count+" loose="+looseTiles.Count);
                    ResetRecovery();
                }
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
            if(renamePending||storeDelay.Enabled)Save();
            CloseFolderEditor();CloseSearch();HideDragPicture();DisposeLoose();ClearIcons();
            if(markLayer!=null)markLayer.Dispose();
            ClearPages();if(pageTimer!=null)pageTimer.Dispose();
            foreach(var timer in new[]{guard,changes,privacy,moving,dismiss,load,foldDelay,storeDelay,highlightDelay})timer.Dispose();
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
