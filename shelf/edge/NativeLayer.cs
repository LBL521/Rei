using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Shelf.Edge
{
    // Explorer's windows are observed only. Every positioning operation below
    // targets a handle owned by this application.
    internal static class Desktop
    {
        internal static readonly IntPtr None=IntPtr.Zero;
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr h,uint cmd);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr h,IntPtr after,string cls,string title);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] internal static extern int GetStyle(IntPtr h,int index);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        internal static bool EscapeHeld(){return (GetAsyncKeyState(27)&0x8000)!=0;}
        internal static bool PrimaryHeld(){
            return (GetAsyncKeyState(SystemInformation.MouseButtonsSwapped?2:1)&0x8000)!=0;
        }
        static uint Owner(IntPtr h){
            uint id;
            return h!=None && GetWindowThreadProcessId(h,out id)!=0?id:0;
        }
        static IntPtr IconList(IntPtr parent,uint explorer){
            if(!IsWindowVisible(parent) || Owner(parent)!=explorer)return None;
            var view=FindWindowEx(parent,None,"SHELLDLL_DefView",null);
            if(Owner(view)!=explorer)return None;
            var list=FindWindowEx(view,None,"SysListView32",null);
            return Owner(list)==explorer?list:None;
        }
        internal static IntPtr Host(out bool? iconsVisible){
            iconsVisible=null;
            var shell=GetShellWindow();
            uint explorer=Owner(shell);
            if(explorer==0)return None;
            // Windows 11 may host DefView on Progman or a top-level WorkerW.
            var parent=shell;
            for(int i=0;i<128;i++){
                var list=IconList(parent,explorer);
                if(list!=None){
                    iconsVisible=IsWindowVisible(list);
                    return parent;
                }
                parent=FindWindowEx(None,i==0?None:parent,"WorkerW",null);
                if(parent==None)break;
            }
            return None;
        }
        internal static IntPtr Host(){bool? shown;return Host(out shown);}
        internal static bool? IconsVisible(){bool? shown;Host(out shown);return shown;}
        internal static IntPtr ListFor(IntPtr host){
            uint explorer=Owner(GetShellWindow());
            return host==None||explorer==0?None:IconList(host,explorer);
        }
        internal static bool Anchor(IntPtr ours,IntPtr target){
            if(ours==None || target==None || ours==target)return false;
            for(int attempt=0;attempt<2;attempt++){
                // A menu or tooltip above the desktop may close between
                // GetWindow and SetWindowPos. Look up the neighbor again.
                var prev=GetWindow(target,3);
                if(prev==ours)return true;
                if(prev==None || (GetStyle(prev,-20)&8)!=0)prev=None;
                if(SetWindowPos(ours,prev,0,0,0,0,0x213))return true;
            }
            return false;
        }
    }

    internal sealed class Layer : Form
    {
        internal bool PassPointer;
        IntPtr anchor;
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int cmd);
        [DllImport("gdi32.dll",SetLastError=true)] static extern IntPtr CreateCompatibleDC(IntPtr h);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll",SetLastError=true)] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll",SetLastError=true)] static extern IntPtr CreateDIBSection(
            IntPtr dc,ref DibInfo info,uint usage,out IntPtr bits,IntPtr section,uint offset);
        [DllImport("kernel32.dll",EntryPoint="RtlMoveMemory")]
        static extern void Copy(IntPtr dest,IntPtr source,UIntPtr length);
        [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(
            IntPtr window,IntPtr destination,ref Point position,ref Size size,IntPtr source,
            ref Point origin,int key,ref Alpha blend,int flags);
        [DllImport("user32.dll",EntryPoint="UpdateLayeredWindow",SetLastError=true)]
        static extern bool UpdateBlend(IntPtr window,IntPtr destination,IntPtr position,
            IntPtr size,IntPtr source,IntPtr origin,int key,ref Alpha blend,int flags);
        byte blendOpacity=255;
        bool hasFrame;
        internal bool SetBlend(byte value){
            if(IsDisposed||Disposing||value==blendOpacity)return true;
            // Reuse USER's existing per-pixel surface. Never switch to
            // SetLayeredWindowAttributes or keep another bitmap for a fade.
            if(hasFrame&&IsHandleCreated){
                var nil=IntPtr.Zero;
                var blend=new Alpha{Opacity=value,Format=1};
                if(!UpdateBlend(Handle,nil,nil,nil,nil,nil,0,ref blend,2)){
                    if(value==255)blendOpacity=255;
                    return false;
                }
            }
            blendOpacity=value;
            return true;
        }
        protected override void OnHandleDestroyed(EventArgs e){
            Glass=0;
            hasFrame=false;
            base.OnHandleDestroyed(e);
        }
        [StructLayout(LayoutKind.Sequential)] struct DibInfo {
            public int HeaderSize,Width,Height;
            public short Planes,Bits;
            public int Compression,ImageBytes,XResolution,YResolution,Palette,Important;
        }
        [StructLayout(LayoutKind.Sequential,Pack=1)] struct Alpha {
            public byte Operation,Flags,Opacity,Format;
        }
        internal Layer(string title){
            AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;
            MinimizeBox=MaximizeBox=false;
            // WinForms should capture the pointer, but never move input focus
            // onto the widget or let DefWindowProc handle the button press.
            SetStyle(ControlStyles.UserMouse,true);
            SetStyle(ControlStyles.StandardClick|ControlStyles.StandardDoubleClick,true);
            SetStyle(ControlStyles.Selectable,false);
            Text=title;
            AllowDrop=true;
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override void OnFormClosing(FormClosingEventArgs e){
            base.OnFormClosing(e);
            // A focused icon may receive Alt+F4. Its lifetime belongs to the
            // model, and explicit disposal and Windows shutdown still work.
            if(e.CloseReason==CloseReason.UserClosing)e.Cancel=true;
        }
        protected override bool IsInputKey(Keys keyData){
            if(KeyPreview){
                var key=keyData&Keys.KeyCode;
                if(key==Keys.Escape||key==Keys.Enter||key==Keys.Apps||key==Keys.F10)return true;
            }
            return base.IsInputKey(keyData);
        }
        protected override CreateParams CreateParams {
            get{
                var cp=base.CreateParams;
                // WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TOOLWINDOW, no APPWINDOW
                cp.ExStyle=(cp.ExStyle|0x08080080)&~0x40000;
                if(PassPointer)cp.ExStyle|=0x20;
                return cp;
            }
        }
        protected override void OnPaint(PaintEventArgs e){}
        protected override void OnPaintBackground(PaintEventArgs e){}
        protected override void OnMouseWheel(MouseEventArgs e){
            // Windows routes a wheel over an inactive window here when
            // "Scroll inactive windows" is enabled. Do not relay it to the host.
            base.OnMouseWheel(e);
            var wheel=e as HandledMouseEventArgs;
            if(wheel!=null)wheel.Handled=true;
        }
        protected override void WndProc(ref Message msg){
            if(msg.Msg==0x21){msg.Result=new IntPtr(3);return;} // MA_NOACTIVATE
            if(msg.Msg==0x46 && msg.LParam!=IntPtr.Zero && anchor!=IntPtr.Zero){
                // Keep initial display and restoration behind ordinary apps.
                int offset=IntPtr.Size*2+16;
                int flags=Marshal.ReadInt32(msg.LParam,offset);
                if((flags&0x40)!=0){
                    var prev=Desktop.GetWindow(anchor,3);
                    if(prev!=msg.HWnd && prev!=IntPtr.Zero && (Desktop.GetStyle(prev,-20)&8)==0){
                        Marshal.WriteIntPtr(msg.LParam,IntPtr.Size,prev);
                        flags&=~4;
                    }else flags|=4;
                    Marshal.WriteInt32(msg.LParam,offset,flags|0x210);
                }
            }
            base.WndProc(ref msg);
        }
        // Present takes a premultiplied frame in physical pixels. Upload the
        // bytes unchanged (GetHbitmap can flatten alpha). No bitmap, DC or
        // bitmap lock survives this method, even on an interrupted display.
        internal void Present(Bitmap bitmap){Upload(bitmap.Size,bitmap,null);}
        internal void PaintFrame(Size size,Action<Bitmap> render){Upload(size,null,render);}
        void Upload(Size size,Bitmap bitmap,Action<Bitmap> render){
            if(IsDisposed || Disposing)return;
            var h=Handle;
            var position=Location;
            var info=new DibInfo{HeaderSize=40,Width=size.Width,Height=-size.Height,Planes=1,Bits=32};
            var dc=CreateCompatibleDC(IntPtr.Zero);
            if(dc==IntPtr.Zero)throw new Win32Exception();
            IntPtr dib=IntPtr.Zero,old=IntPtr.Zero;
            try{
                IntPtr bits;
                dib=CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0);
                if(dib==IntPtr.Zero || bits==IntPtr.Zero)throw new Win32Exception();
                int row=checked(size.Width*4);
                if(render!=null){
                    // For panels draw into the Win32 surface itself. A full-size
                    // second bitmap is especially expensive during high-DPI resize.
                    using(var surface=new Bitmap(size.Width,size.Height,row,PixelFormat.Format32bppPArgb,bits))
                        render(surface);
                }else{
                    var data=bitmap.LockBits(new Rectangle(Point.Empty,size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                    try{
                        if(data.Stride==row)Copy(bits,data.Scan0,(UIntPtr)checked((uint)(row*size.Height)));
                        else for(int y=0;y<size.Height;y++)
                            Copy(IntPtr.Add(bits,y*row),IntPtr.Add(data.Scan0,y*data.Stride),(UIntPtr)(uint)row);
                    }finally{bitmap.UnlockBits(data);}
                }
                old=SelectObject(dc,dib);
                if(old==IntPtr.Zero)throw new Win32Exception();
                var origin=Point.Empty;
                var blend=new Alpha{Opacity=blendOpacity,Format=1};
                if(!UpdateLayeredWindow(h,IntPtr.Zero,ref position,ref size,dc,ref origin,0,ref blend,2))
                    throw new Win32Exception();
                hasFrame=true;
                // A hidden Form can miss WM_WINDOWPOSCHANGED on the first
                // upload. Pull the new dimensions back from the native HWND.
                if(Size!=size)UpdateBounds();
            }finally{
                if(old!=IntPtr.Zero)SelectObject(dc,old);
                DeleteDC(dc);
                if(dib!=IntPtr.Zero)DeleteObject(dib);
            }
        }
        internal int Glass;
        internal string PlacementError;
        internal bool Put(IntPtr target){
            PlacementError=null;
            if(IsDisposed || Disposing){PlacementError="closed";return false;}
            if(target==IntPtr.Zero){PlacementError="missing-host";Park();return false;}
            anchor=target;
            var h=Handle;
            if(!Desktop.Anchor(h,target)){PlacementError="anchor-"+Marshal.GetLastWin32Error();return false;}
            if(!Visible)Show();
            if(IsDisposed || Disposing){PlacementError="closed-on-show";return false;}
            h=Handle;
            if(IsIconic(h) || !Desktop.IsWindowVisible(h))
                ShowWindow(h,4); // SW_SHOWNOACTIVATE
            if(!Desktop.Anchor(h,target)){PlacementError="reanchor-"+Marshal.GetLastWin32Error();return false;}
            if(Desktop.IsWindowVisible(h))return true;
            PlacementError="hidden";return false;
        }
        internal void Park(){
            anchor=IntPtr.Zero;
            if(!IsDisposed && Visible)Hide();
        }
        internal void ReleaseFrame(){
            if(!Visible&&!IsDisposed&&!Disposing&&IsHandleCreated)DestroyHandle();
        }
    }
}
