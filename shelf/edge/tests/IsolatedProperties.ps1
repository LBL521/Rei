# Run the actual --file-action helpers on disposable, non-interactive Windows desktops.
# No SwitchDesktop or simulated input. Pass -HoldMenu to keep a real menu open beyond the deadline.
param([Parameter(Mandatory)][string]$Application,[switch]$HoldMenu)
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath $Application).Path
$base=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\.test'))
[void][IO.Directory]::CreateDirectory($base)
if (-not ('ReiIsolatedProperties' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.IO;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
public static class ReiIsolatedProperties {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Startup {
        public int size;
        public string reserved,desktop,title;
        public int x,y,w,h,xChars,yChars,fill,flags;
        public short show,reserved2;
        public IntPtr reserved3,input,output,error;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Proc { public IntPtr process,thread; public uint pid,tid; }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateDesktop(string name,string device,IntPtr mode,uint flags,uint rights,IntPtr sa);
    [DllImport("user32.dll")]static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateProcess(string app,StringBuilder cmd,IntPtr proc,IntPtr thread,bool inherit,
        uint flags,IntPtr env,string dir,ref Startup start,out Proc pi);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(IntPtr handle,uint ms);
    [DllImport("kernel32.dll")]static extern bool GetExitCodeProcess(IntPtr handle,out uint status);
    delegate bool Window(IntPtr hwnd, IntPtr param);
    [DllImport("user32.dll")]static extern bool EnumDesktopWindows(IntPtr desktop,Window inspect,IntPtr param);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,StringBuilder text,int cap);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int cap);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr h,uint flags);
    [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint msg,IntPtr wp,IntPtr lp);
    static IntPtr Find(IntPtr test,uint pid,string key,int kind) {
        IntPtr found=IntPtr.Zero;
        EnumDesktopWindows(test,delegate(IntPtr h,IntPtr param){
            uint owner;
            GetWindowThreadProcessId(h,out owner);
            if(owner!=pid)return true;
            var text=new StringBuilder(512);
            if(kind==2) {
                GetWindowText(h,text,text.Capacity);
                if(text.ToString()!="Rei")return true;
            } else {
                if(!IsWindowVisible(h))return true;
                GetClassName(h,text,text.Capacity);
                if(kind==1) {
                    if(text.ToString()!="#32768")return true;
                } else {
                    if(text.ToString()!="#32770")return true;
                    GetWindowText(h,text,text.Capacity);
                    if(!text.ToString().Contains(key))return true;
                }
            }
            found=h;
            return false;
        },IntPtr.Zero);
        return found;
    }
    public static string Run(string exe,string target,string token,string input,int mode) {
        string desktop="ReiTest"+Guid.NewGuid().ToString("N");
        IntPtr z=IntPtr.Zero;
        // No DESKTOP_SWITCHDESKTOP right is requested.
        IntPtr test=CreateDesktop(desktop,null,z,0,0xc7,z);
        if(test==z)throw new Win32Exception(Marshal.GetLastWin32Error());
        try {
            // Only pass the disposable path to this private helper instance.
            if(!target.Contains(token)||!input.Contains(token))throw new ArgumentException("fixture mismatch");
            File.WriteAllText(input,target+"\n",new UTF8Encoding(false));
            string verb=mode==2?"menu":mode==1?"test-menu-properties":"properties";
            int kind=mode==2?1:0;
            using(var stdin=new FileStream(input,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Inheritable)){
                var start=new Startup{size=Marshal.SizeOf(typeof(Startup)),desktop=desktop,flags=0x100,
                    input=stdin.SafeFileHandle.DangerousGetHandle()};
                var cmd=new StringBuilder("\""+exe+"\" --file-action "+verb+" 260 220 0");
                Proc pi;
                if(!CreateProcess(exe,cmd,z,z,true,0x08000000,z,Path.GetDirectoryName(exe),ref start,out pi))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                CloseHandle(pi.thread);
                try{
                    var elapsed=Stopwatch.StartNew();
                    IntPtr sheet;
                    while((sheet=Find(test,pi.pid,token,kind))==z&&elapsed.ElapsedMilliseconds<8000){
                        if(WaitForSingleObject(pi.process,45)==0)break;
                    }
                    long ms=elapsed.ElapsedMilliseconds;
                    if(sheet!=z)Thread.Sleep(kind==1?9100:1250);
                    IntPtr now=Find(test,pi.pid,token,kind);
                    bool shown=now!=z&&sheet==now&&!IsIconic(now)&&MonitorFromWindow(now,0)!=z;
                    if(kind==1){
                        IntPtr owner=Find(test,pi.pid,token,2);
                        if(owner!=z)PostMessage(owner,0x1f,z,z); // WM_CANCELMODE
                        if(now!=z)PostMessage(now,0x1f,z,z);
                    }else if(now!=z)PostMessage(now,16,z,z); // WM_CLOSE
                    uint code;
                    bool done=WaitForSingleObject(pi.process,6500)==0;
                    GetExitCodeProcess(pi.process,out code);
                    string result=verb+" "+Path.GetExtension(target)+" loaded="+ms+"ms visible="+shown+" done="+done+" exit="+code;
                    if(!shown||!done||code!=0)throw new Exception(result);
                    return result;
                }finally{CloseHandle(pi.process);}
            }
        }finally{CloseDesktop(test);}
    }
}
'@
}
$token='ReiTest-'+[Guid]::NewGuid().ToString('N').Substring(0,12)
$root=Join-Path $base $token
if(Test-Path -LiteralPath $root){throw 'unexpected test folder'}
[void][IO.Directory]::CreateDirectory($root)
if((Resolve-Path -LiteralPath $root).Path -cne $root){throw 'fixture path mismatch'}
$file=Join-Path $root "$token-样例.txt"
$link=Join-Path $root "$token-示例快捷方式.lnk"
$inputfile=Join-Path $root "$token-stdin.txt"
try {
  [IO.File]::WriteAllText($file,'Temporary test only')
  $shortcut=(New-Object -ComObject WScript.Shell).CreateShortcut($link)
  $shortcut.TargetPath=$file
  $shortcut.Save()
  foreach($mode in @(0,1)) {
    foreach($path in @($file,$link,$root)){
      [ReiIsolatedProperties]::Run($exe,$path,$token,$inputfile,$mode)
    }
  }
  if($HoldMenu){[ReiIsolatedProperties]::Run($exe,$file,$token,$inputfile,2)}
} finally {
  [IO.File]::Delete($inputfile)
  [IO.File]::Delete($link)
  [IO.File]::Delete($file)
  [IO.Directory]::Delete($root,$false)
}
