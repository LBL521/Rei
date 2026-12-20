using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Shelf.Edge
{
    // The only windows we touch are the exact desktop ListView observed before
    // acquiring the lease. Never change Explorer's preferences or toggle a menu.
    internal sealed class IconLease : IDisposable
    {
        const string OwnerTag="QingXun.Desktop.159D22E2.OriginalList";
        static readonly IntPtr Marker=new IntPtr(0x159d22e2);
        static readonly IntPtr None=IntPtr.Zero;
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint id);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(
            IntPtr parent, IntPtr after, string kind, string caption);
        [DllImport("user32.dll")] static extern bool EnableWindow(IntPtr window,bool enable);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetProp(IntPtr h,string name);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetProp(IntPtr h,string name,IntPtr value);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr h,string name);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h,IntPtr area,bool redraw);
        [DllImport("user32.dll")] static extern int GetWindowRgn(IntPtr h,IntPtr area);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int x,int y,int right,int bottom);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool EqualRgn(IntPtr a,IntPtr b);
        // Outside all client coordinates. Never change WS_VISIBLE, window position,
        // CTM state, wallpaper attributes, Explorer preferences or file attributes.
        static IntPtr Blank(){return CreateRectRgn(-13747,-8253,-13746,-8252);}
        static int Region(IntPtr list)
        {
            var current=CreateRectRgn(0,0,0,0);var ours=Blank();
            try{
                if(current==None||ours==None)return -1;
                if(GetWindowRgn(list,current)==0)return 0;
                return EqualRgn(current,ours)?1:2;
            }finally{if(current!=None)DeleteObject(current);if(ours!=None)DeleteObject(ours);}
        }
        static uint Pid(IntPtr w)
        {
            uint id;
            return w!=None && GetWindowThreadProcessId(w,out id)!=0?id:0;
        }
        sealed class Target
        {
            internal IntPtr Shell, Host, View, List;
            internal uint Explorer;
            internal bool Original {get{return Same()&&GetProp(List,OwnerTag)==None&&Region(List)==0&&IsWindowEnabled(List);}}
            internal bool Ours {get{return Same()&&GetProp(List,OwnerTag)==Marker;}}
            internal bool Managed {get{return Ours&&Region(List)==1&&!IsWindowEnabled(List);}}
            internal bool Same()
            {
                return Shell==GetShellWindow() && Pid(Shell)==Explorer && Pid(Host)==Explorer &&
                    Pid(View)==Explorer && Pid(List)==Explorer &&
                    GetParent(View)==Host && GetParent(List)==View &&
                    FindWindowEx(Host,None,"SHELLDLL_DefView",null)==View &&
                    FindWindowEx(View,None,"SysListView32",null)==List;
            }
            static Target From(IntPtr shell,IntPtr host,uint pid)
            {
                if(host==None || Pid(host)!=pid)return null;
                var view=FindWindowEx(host,None,"SHELLDLL_DefView",null);
                if(view==None || Pid(view)!=pid)return null;
                var list=FindWindowEx(view,None,"SysListView32",null);
                if(list==None)return null;
                var target=new Target{Shell=shell,Host=host,View=view,List=list,Explorer=pid};
                return target.Same()?target:null;
            }
            internal static Target Find()
            {
                IntPtr shell=GetShellWindow();
                uint pid=Pid(shell);
                if(pid==0 || FindWindowEx(None,None,"Progman",null)!=shell)return null;
                using(var explorer=Process.GetProcessById((int)pid))
                    if(!String.Equals(explorer.MainModule.FileName,
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                        StringComparison.OrdinalIgnoreCase))return null;
                var direct=From(shell,shell,pid);
                if(direct!=null)return direct;
                IntPtr worker=None;
                for(int i=0;i<256;i++) {
                    worker=FindWindowEx(None,worker,"WorkerW",null);
                    if(worker==None)break;
                    if(GetParent(worker)!=None)continue;
                    var legacy=From(shell,worker,pid);
                    if(legacy!=null)return legacy;
                }
                return null;
            }
            internal bool Apply(){
                if(!Original||!SetProp(List,OwnerTag,Marker))return false;
                // Suppress interaction as well as drawing. Do not leave an invisible
                // selectable ListView underneath a desktop full of visible widgets.
                EnableWindow(List,false);
                if(!Ours||IsWindowEnabled(List)||Region(List)!=0)return false;
                var region=Blank();
                if(region==None)return false;
                if(SetWindowRgn(List,region,true)==0){DeleteObject(region);return false;}
                return Managed;
            }
            internal void Restore(){
                if(!Ours)return;
                // Leave a later, unrelated region untouched.
                if(Region(List)==1&&SetWindowRgn(List,None,true)==0)return;
                if(Ours&&!IsWindowEnabled(List))EnableWindow(List,true);
                if(Ours&&IsWindowEnabled(List)&&Region(List)!=1)RemoveProp(List,OwnerTag);
            }
        }
        internal static void Recover(){
            try{var t=Target.Find();if(t!=null&&t.Ours)t.Restore();}catch(Exception){}
        }
        internal static string Status(){
            var t=Target.Find();return t==null?"unavailable":"visible="+IsWindowVisible(t.List)+" enabled="+IsWindowEnabled(t.List)+" region="+Region(t.List)+" owned="+t.Ours;
        }
        // Named events are per-run, per-session, nonpersistent. Both sides keep
        // their own handles. Only the GUI ever applies a desktop region.
        sealed class Signals : IDisposable
        {
            internal EventWaitHandle Ready,Armed,Applied,Done;
            internal Signals(string token,bool create)
            {
                string prefix=@"Local\Shelf.Edge.Icons."+token+".";
                try {
                    Ready=Open(prefix+"ready",create);Armed=Open(prefix+"armed",create);
                    Applied=Open(prefix+"applied",create);Done=Open(prefix+"done",create);
                }catch{Dispose();throw;}
            }
            static EventWaitHandle Open(string name,bool create)
            {
                if(!create)return EventWaitHandle.OpenExisting(name);
                bool fresh;
                var ev=new EventWaitHandle(false,EventResetMode.ManualReset,name,out fresh);
                if(!fresh){ev.Dispose();throw new IOException("Lease already exists.");}
                return ev;
            }
            public void Dispose()
            {
                foreach(var ev in new[]{Ready,Armed,Applied,Done})if(ev!=null)ev.Dispose();
            }
        }
        sealed class ProcessWait : WaitHandle
        {
            internal ProcessWait(Process process) {
                SafeWaitHandle=new SafeWaitHandle(process.Handle,false);
            }
        }
        // Check that the process being watched actually launched this instance.
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct ProcessEntry
        {
            public uint size,uses,id;
            public UIntPtr heap;
            public uint module,threads,parent;
            public int priority;
            public uint flags;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string exe;
        }
        [DllImport("kernel32.dll")] static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags,uint pid);
        [DllImport("kernel32.dll")] static extern bool Process32FirstW(SafeFileHandle snap,ref ProcessEntry entry);
        [DllImport("kernel32.dll")] static extern bool Process32NextW(SafeFileHandle snap,ref ProcessEntry entry);
        static bool ParentMatches(int self,int owner)
        {
            using(var snap=CreateToolhelp32Snapshot(2,0)){
                var item=new ProcessEntry{size=(uint)Marshal.SizeOf(typeof(ProcessEntry))};
                if(snap.IsInvalid || !Process32FirstW(snap,ref item))return false;
                do {if(item.id==self)return item.parent==owner;}while(Process32NextW(snap,ref item));
                return false;
            }
        }
        internal static int Watch(string[] args)
        {
            try {
                int pid;long started,list;uint shell;
                Guid nonce;
                if(args==null || args.Length!=6 || args[0]!="--restore-watch" ||
                   !int.TryParse(args[1],out pid) || pid<=0 ||
                   !long.TryParse(args[2],out started) || !uint.TryParse(args[3],out shell) ||
                   !long.TryParse(args[4],out list) || !Guid.TryParseExact(args[5],"N",out nonce))return 2;
                using(var self=Process.GetCurrentProcess())
                using(var owner=Process.GetProcessById(pid))
                using(var exited=new ProcessWait(owner)) {
                    if(!ParentMatches(self.Id,pid) || owner.StartTime.ToUniversalTime().Ticks!=started ||
                       owner.SessionId!=self.SessionId || !String.Equals(owner.MainModule.FileName,
                         self.MainModule.FileName,StringComparison.OrdinalIgnoreCase))return 3;
                    using(var signals=new Signals(nonce.ToString("N"),false)){
                        var target=Target.Find();
                        if(target==null || target.Explorer!=shell || target.List.ToInt64()!=list ||
                            !target.Original)return 4;
                        signals.Ready.Set();
                        int which=WaitHandle.WaitAny(new WaitHandle[]{signals.Done,exited});
                        if(which==1 && signals.Armed.WaitOne(0) && !signals.Done.WaitOne(0))
                            target.Restore();
                    }
                }
                return 0;
            } catch(Exception){return 5;}
        }

        Target target;
        Process guard;
        Signals signals;
        bool armed,applied,disposed;
        internal bool Held {get{return applied;}}
        internal bool Guarded {get{return guard!=null&&!guard.HasExited;}}
        internal bool Healthy
        {
            get {
                try {
                    return target!=null && applied && Guarded && target.Managed;
                }catch(Exception){return false;}
            }
        }
        static Process StartGuard(string app,string args,bool preferNative,out bool native)
        {
            const string companion="QingXun.DesktopWatch.exe";
            string path=Path.Combine(Path.GetDirectoryName(app),"shelf","edge",companion);
            var start=new ProcessStartInfo(app,args){
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
            };
            native=false;
            if(!preferNative)return Process.Start(start);
            // Keep a read-only handle open through launch. Portable copies of
            // the app continue to have the original managed recovery path.
            try{
                using(var expected=typeof(IconLease).Assembly.GetManifestResourceStream("Shelf.Edge.DesktopWatch"))
                if(expected!=null && File.Exists(path))
                using(var candidate=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    if(candidate.Length==expected.Length){
                        int b;
                        while((b=expected.ReadByte())>=0 && b==candidate.ReadByte()){}
                        if(b<0){
                            start.FileName=path;
                            var child=Process.Start(start);
                            native=true;return child;
                        }
                    }
                }
            }catch(Exception){}
            start.FileName=app;
            return Process.Start(start);
        }
        bool WatchReady(bool preferNative)
        {
            string token=Guid.NewGuid().ToString("N");
            signals=new Signals(token,true);
            bool native;
            using(var me=Process.GetCurrentProcess()){
                string args=String.Format(CultureInfo.InvariantCulture,
                    "--restore-watch {0} {1} {2} {3} {4}",me.Id,me.StartTime.ToUniversalTime().Ticks,
                    target.Explorer,target.List.ToInt64(),token);
                guard=StartGuard(me.MainModule.FileName,args,preferNative,out native);
            }
            if(guard!=null){
                using(var gone=new ProcessWait(guard))
                    if(WaitHandle.WaitAny(new WaitHandle[]{signals.Ready,gone},2500)==0&&!guard.HasExited)
                        return true;
            }
            if(!native)return false;
            // No window change has occurred. Retire the unarmed process and
            // use fresh signals so that a late Ready cannot arm the wrong one.
            StopGuard();
            return WatchReady(false);
        }
        internal bool Acquire()
        {
            if(disposed)return false;
            if(target!=null)return Healthy;
            bool keep=false;
            try {
                target=Target.Find();
                if(target==null||!target.Original)return false;
                if(!WatchReady(true)||!target.Original)return false;
                signals.Armed.Set();armed=true;
                if(!target.Apply())return false;
                signals.Applied.Set();applied=true;
                keep=Healthy;return keep;
            } catch(Exception){return false;}
            finally {if(!keep)Release();}
        }
        internal void Release()
        {
            try {
                if(armed && target!=null){
                    for(int i=0;i<3&&target.Ours;i++){
                        if(i>0)Thread.Sleep(20);
                        target.Restore();
                    }
                }
            } catch(Exception){}
            finally {
                StopGuard();
                target=null;armed=applied=false;
            }
        }
        void StopGuard()
        {
            if(signals!=null)signals.Done.Set();
            if(guard!=null){
                try{guard.WaitForExit(700);}catch(Exception){}
                guard.Dispose();guard=null;
            }
            if(signals!=null){signals.Dispose();signals=null;}
        }
        public void Dispose(){disposed=true;Release();}
    }
}
