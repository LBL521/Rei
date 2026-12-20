using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    // A short-lived STA hosts Explorer's classic file menu and its extensions.
    // PIDLs, COM references and HMENU all remain on the creating apartment.
    internal static class ShellMenu
    {
        const uint First=1,Last=0x6fff,Organize=0x7100;
        static readonly IntPtr Zero=IntPtr.Zero;

        [ComImport,Guid("000214E6-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFolder {
            void ParseDisplayName();void EnumObjects();void BindToObject();void BindToStorage();
            void CompareIDs();void CreateViewObject();void GetAttributesOf();
            [PreserveSig]int GetUIObjectOf(IntPtr hwnd,uint count,ref IntPtr pidl,ref Guid iid,IntPtr reserved,
                [MarshalAs(UnmanagedType.Interface)]out IMenu result);
        }
        [ComImport,Guid("000214E4-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMenu {
            [PreserveSig]int QueryContextMenu(IntPtr menu,uint index,uint first,uint last,uint flags);
            [PreserveSig]int InvokeCommand(ref Command info);
            [PreserveSig]int GetCommandString(UIntPtr id,uint kind,IntPtr reserved,IntPtr buffer,uint size);
        }
        [ComImport,Guid("000214F4-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMenu2 {
            void Query();void Invoke();void GetString();
            [PreserveSig]int HandleMenuMsg(uint msg,IntPtr wp,IntPtr lp);
        }
        [ComImport,Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMenu3 {
            void Query();void Invoke();void GetString();void HandleMenuMsg();
            [PreserveSig]int HandleMenuMsg2(uint msg,IntPtr wp,IntPtr lp,out IntPtr value);
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Command {
            public int Size;
            public uint Mask;
            public IntPtr Window,Verb,Parameters;
            [MarshalAs(UnmanagedType.LPStr)]public string Directory;
            public int Show;
            public uint HotKey;
            public IntPtr Icon,Title,VerbW,ParametersW;
            [MarshalAs(UnmanagedType.LPWStr)]public string DirectoryW;
            public IntPtr TitleW;
            public Point Point;
        }
        [DllImport("shell32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
        static extern int SHParseDisplayName(string path,IntPtr ctx,out IntPtr item,uint mask,IntPtr attr);
        [DllImport("shell32.dll",ExactSpelling=true)]
        static extern int SHBindToParent(IntPtr item,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IFolder parent,out IntPtr child);
        [DllImport("user32.dll")]static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll")]static extern bool DestroyMenu(IntPtr h);
        [DllImport("user32.dll")]static extern int GetMenuItemCount(IntPtr h);
        [DllImport("user32.dll")]static extern uint GetMenuItemID(IntPtr h,int index);
        [DllImport("user32.dll")]static extern uint GetMenuState(IntPtr h,uint id,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool AppendMenu(IntPtr h,uint flags,UIntPtr id,string text);
        [DllImport("user32.dll")]static extern uint TrackPopupMenuEx(IntPtr h,uint flags,int x,int y,IntPtr owner,IntPtr opts);
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint msg,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll")]static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")]static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("kernel32.dll")]static extern uint GetCurrentProcessId();
        [DllImport("ole32.dll")]static extern int OleFlushClipboard();
        delegate bool WindowProc(IntPtr h,IntPtr param);
        [DllImport("user32.dll")]static extern bool EnumWindows(WindowProc each,IntPtr param);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);

        sealed class Owner : Forms.NativeWindow, IDisposable
        {
            internal IMenu2 second;
            internal IMenu3 third;
            internal Owner(Point p){
                CreateHandle(new Forms.CreateParams{Caption="ReiDesk",Style=unchecked((int)0x80000000),
                    ExStyle=0x80,X=p.X,Y=p.Y,Width=1,Height=1});
            }
            protected override void WndProc(ref Forms.Message m)
            {
                if(m.Msg==0x117||m.Msg==0x120||((m.Msg==0x2b||m.Msg==0x2c)&&m.WParam==Zero)){
                    try{
                        IntPtr result;
                        if(third!=null&&third.HandleMenuMsg2((uint)m.Msg,m.WParam,m.LParam,out result)==0){
                            m.Result=result;return;
                        }
                        if(second!=null&&m.Msg!=0x120&&second.HandleMenuMsg((uint)m.Msg,m.WParam,m.LParam)==0){
                            m.Result=m.Msg==0x117?Zero:new IntPtr(1);return;
                        }
                    }catch(COMException){}
                }
                base.WndProc(ref m);
            }
            public void Dispose(){second=null;third=null;DestroyHandle();}
        }
        static string Canonical(IMenu menu,uint id)
        {
            IntPtr buffer=Marshal.AllocCoTaskMem(1026);
            try{
                foreach(uint type in new uint[]{4,0}){
                    Marshal.WriteInt16(buffer,0);Marshal.WriteInt16(buffer,1024,0);
                    if(menu.GetCommandString((UIntPtr)(id-First),type,Zero,buffer,512)!=0)continue;
                    string name=type==4?Marshal.PtrToStringUni(buffer):Marshal.PtrToStringAnsi(buffer);
                    if(!String.IsNullOrWhiteSpace(name))return name.ToLowerInvariant();
                }
            }catch(COMException){}
            finally{Marshal.FreeCoTaskMem(buffer);}
            return "";
        }
        static bool Owns(IntPtr h)
        {
            uint pid;
            return h!=Zero&&GetWindowThreadProcessId(h,out pid)!=0&&pid==GetCurrentProcessId();
        }
        static void CompleteCommand(IntPtr owner,uint previous,bool clipboard)
        {
            // Some property sheets run on a Shell worker thread. Keep this
            // helper's STA alive only while its visible dialogs need it.
            var elapsed=Stopwatch.StartNew();
            do{
                Forms.Application.DoEvents();
                if(clipboard&&GetClipboardSequenceNumber()!=previous)break;
                Thread.Sleep(24);
            }while(elapsed.ElapsedMilliseconds<400);
            if(GetClipboardSequenceNumber()!=previous&&Owns(GetClipboardOwner()))OleFlushClipboard();
            while(true){
                bool dialog=false;
                EnumWindows(delegate(IntPtr h,IntPtr unused){
                    if(h!=owner&&IsWindowVisible(h)&&Owns(h)){dialog=true;return false;}
                    return true;
                },Zero);
                if(!dialog)return;
                Forms.Application.DoEvents();Thread.Sleep(55);
            }
        }
        static string Run(string path,Point at,bool extended,string requested,List<string> probe)
        {
            if(Forms.Application.OleRequired()!=ApartmentState.STA)return "fallback";
            bool special=path.StartsWith("::{",StringComparison.Ordinal);
            using(var host=new Owner(at)){
                IntPtr item=Zero,menu=Zero,child;
                IMenu context=null;IFolder parent=null;
                try{
                    Guid folderId=typeof(IFolder).GUID,menuId=typeof(IMenu).GUID;
                    if(SHParseDisplayName(path,Zero,out item,0,Zero)<0||item==Zero||
                        SHBindToParent(item,ref folderId,out parent,out child)<0||parent==null||
                        parent.GetUIObjectOf(host.Handle,1,ref child,ref menuId,Zero,out context)<0||context==null)return "fallback";
                    host.second=context as IMenu2;host.third=context as IMenu3;
                    menu=CreatePopupMenu();
                    uint flags=0x80u|(special?0u:0x10u)|(extended?0x100u:0u);
                    if(menu==Zero||context.QueryContextMenu(menu,0,First,Last,flags)<0||GetMenuItemCount(menu)<=0)return "fallback";
                    uint id=0;
                    if(probe!=null||requested!=null){
                        int count=GetMenuItemCount(menu);
                        for(int i=0;i<count;i++){
                            uint current=GetMenuItemID(menu,i);
                            if(current<First||current>Last)continue;
                            string canonical=Canonical(context,current);
                            if(probe!=null&&canonical.Length>0)probe.Add(canonical);
                            if(requested!=null&&canonical==requested&&(GetMenuState(menu,current,0)&3u)==0){id=current;break;}
                        }
                        if(probe!=null)return null;
                        if(id==0)return "fallback";
                    }else{
                        AppendMenu(menu,0x800,UIntPtr.Zero,null);
                        AppendMenu(menu,0,(UIntPtr)Organize,"ReiDesk 桌面收纳…");
                        SetForegroundWindow(host.Handle);
                        id=TrackPopupMenuEx(menu,0x102,at.X,at.Y,host.Handle,Zero);
                        PostMessage(host.Handle,0,Zero,Zero);
                        if(id==0)return null;
                        if(id==Organize)return "organize";
                        if(id<First||id>Last)return "fallback";
                    }
                    string verb=requested??Canonical(context,id);
                    if(requested==null&&(verb=="delete"||verb=="rename"))return verb;
                    // CMIC_MASK_PTINVOKE | CMIC_MASK_UNICODE | CMIC_MASK_NOASYNC.
                    // Shell command IDs are relative to idCmdFirst, including 0.
                    IntPtr offset=new IntPtr(id-First);
                    string dir=special?null:Path.GetDirectoryName(path);
                    var info=new Command{Size=Marshal.SizeOf(typeof(Command)),Mask=0x20004100,
                        Window=host.Handle,Verb=offset,VerbW=offset,Show=1,Directory=dir,DirectoryW=dir,Point=at};
                    if(extended)info.Mask|=0x10000000;
                    if(requested==null&&(Forms.Control.ModifierKeys&Forms.Keys.Control)!=0)info.Mask|=0x40000000;
                    uint before=GetClipboardSequenceNumber();
                    int hr=context.InvokeCommand(ref info);
                    if(hr==unchecked((int)0x800704c7))return null;
                    if(hr<0)return "fallback";
                    CompleteCommand(host.Handle,before,verb=="copy"||verb=="cut");
                    return null;
                }finally{
                    host.second=null;host.third=null;
                    if(menu!=Zero)DestroyMenu(menu);
                    if(context!=null)Marshal.ReleaseComObject(context);
                    if(parent!=null)Marshal.ReleaseComObject(parent);
                    if(item!=Zero)Marshal.FreeCoTaskMem(item);
                }
            }
        }
        internal static string Show(string absolutePath,Point screenPoint,bool extended)
        {
            try{return Run(absolutePath,screenPoint,extended,null,null);}
            catch(Exception){return "fallback";}
        }
        internal static bool Verb(string path,string verb)
        {
            if(verb!="copy"&&verb!="cut"&&verb!="properties"&&verb!="delete"&&verb!="paste")return false;
            try{return Run(path,Forms.Cursor.Position,false,verb,null)==null;}
            catch(Exception){return false;}
        }
        internal static string[] Probe(string path)
        {
            var result=new List<string>();
            if(Run(path,Point.Empty,false,null,result)!=null)throw new InvalidOperationException("Shell menu unavailable");
            return result.ToArray();
        }
    }
}
