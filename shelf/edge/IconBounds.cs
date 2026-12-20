using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace Shelf.Edge
{
    // Read-only geometry and shell identities. The interfaces omit position setters.
    internal static class IconBounds
    {
        [ComImport,Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"),InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface Windows{
            void A();void B();void C();void D();void E();void F();void G();void H();
            [PreserveSig]int FindWindowSW(ref object loc,ref object root,int kind,out int hwnd,int flags,[MarshalAs(UnmanagedType.IDispatch)]out object window);
        }
        [ComImport,Guid("6D5140C1-7436-11CE-8034-00AA006009FA"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Service{void QueryService(ref Guid service,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out Browser browser);}
        [ComImport,Guid("000214E2-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Browser{
            void A();void B();void C();void D();void E();void F();void G();void H();void I();void J();void K();void L();
            void View([MarshalAs(UnmanagedType.IUnknown)]out object view);
        }
        [ComImport,Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface FolderView{
            void A();void B();void C();
            [PreserveSig]int Item(int i,out IntPtr pidl);
            void Count(int flags,out int count);
            void F();void G();void H();
            [PreserveSig]int Position(IntPtr pidl,out Point p);
            [PreserveSig]int Spacing(out Point p);
        }
        internal sealed class ItemInfo {
            internal string Path;
            internal int X,Y,DX,DY;
        }
        [DllImport("shell32.dll",ExactSpelling=true)]
        static extern int SHGetNameFromIDList(IntPtr pidl,uint mode,out IntPtr value);
        static string Name(IntPtr id,uint mode){
            IntPtr text=IntPtr.Zero;
            try{
                if(SHGetNameFromIDList(id,mode,out text)!=0 || text==IntPtr.Zero)return null;
                return Marshal.PtrToStringUni(text);
            }finally{if(text!=IntPtr.Zero)Marshal.FreeCoTaskMem(text);}
        }
        static string Identity(IntPtr id){
            // The desktop is the root of the shell namespace. A direct child
            // PIDL can be read as an absolute PIDL without resolving .lnk targets.
            string value=Name(id,0x80058000); // SIGDN_FILESYSPATH
            if(value==null)value=Name(id,0x80028000); // SIGDN_DESKTOPABSOLUTEPARSING
            if(value==null)return null;
            if(value.Length>=3 && value[1]==':' && value[2]=='\\' &&
               ((value[0]>='a' && value[0]<='z') || (value[0]>='A' && value[0]<='Z')))
                return value;
            if(value.Equals("::{645FF040-5081-101B-9F08-00AA002F954E}",StringComparison.OrdinalIgnoreCase))return ":bin";
            if(value.Equals("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}",StringComparison.OrdinalIgnoreCase))return ":pc";
            return null;
        }
        // Coordinates are in physical pixels relative to the virtual desktop.
        internal static List<ItemInfo> Read(){return Snapshot(true);}
        internal static List<ItemInfo> Identities(){return Snapshot(true,false);}
        internal static List<ItemInfo> Geometry(){return Snapshot(false);}
        static List<ItemInfo> Snapshot(bool paths,bool positions=true){
            object root=0,loc=0,doc=null,view=null;
            Windows all=null;Browser browser=null;
            try{
                all=(Windows)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
                int hwnd;
                if(all.FindWindowSW(ref loc,ref root,8,out hwnd,1,out doc)!=0||doc==null)return null;
                Guid service=new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"),iid=typeof(Browser).GUID;
                ((Service)doc).QueryService(ref service,ref iid,out browser);browser.View(out view);
                var fv=(FolderView)view;
                int count;fv.Count(2,out count);Point space=Point.Empty;
                if(count>512 || count<0 || positions&&(fv.Spacing(out space)!=0 || space.X<=0 || space.Y<=0))return null;
                var result=new List<ItemInfo>(count);
                for(int i=0;i<count;i++){
                    IntPtr id=IntPtr.Zero;
                    try{
                        Point pt=Point.Empty;
                        if(fv.Item(i,out id)!=0 || id==IntPtr.Zero || positions&&fv.Position(id,out pt)!=0)return null;
                        result.Add(new ItemInfo{X=pt.X,Y=pt.Y,DX=space.X,DY=space.Y,Path=paths?Identity(id):null});
                    }finally{if(id!=IntPtr.Zero)Marshal.FreeCoTaskMem(id);}
                }
                int after;fv.Count(2,out after);
                return after==count?result:null;
            }catch(Exception){return null;}
            finally{foreach(object obj in new object[]{view,browser,doc,all})if(obj!=null)Marshal.ReleaseComObject(obj);}
        }
        internal static Rectangle Room(int origin,int width){
                if(width<=0)return Rectangle.Empty;
                var allPoints=Snapshot(false);
                if(allPoints==null || allPoints.Count==0)return Rectangle.Empty;
                int dx=allPoints[0].DX;
                var xs=allPoints.Select(p=>p.X-origin).Where(x=>x>=0&&x<width).Distinct().OrderBy(x=>x).ToArray();
                if(xs.Length==0)return Rectangle.Empty;
                // Explorer reports the left of the icon, not its full grid cell.
                int offset=xs[0]%dx;
                if(offset>dx/2)offset=dx/2;
                int best=0,prev=0,span=0;
                foreach(int x in xs){
                    int left=x-offset;
                    if(left-prev>span){span=left-prev;best=prev;}
                    prev=Math.Max(prev,left+dx);
                }
                if(width-prev>span){best=prev;span=width-prev;}
                return new Rectangle(best,0,span,1);
        }
    }
}
