using System;
using System.Linq;
using System.Drawing;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        void PrepareHeader(Zone z)
        {
            var panel=PanelOf(z);float w=z.Width;
            z.Add("head",0,0,23,46,prefs.Locked?"布局已锁定":"按住这里移动整栏，双击折叠");
            int fit=Math.Max(1,(int)((w-104)/82));
            bool more=panel.Tabs.Count>fit;
            if(more)fit=Math.Max(1,(int)((w-130)/82));
            int count=Math.Min(panel.Tabs.Count,fit);
            int start=Math.Max(0,Math.Min(panel.Tabs.Count-count,panel.Tabs.IndexOf(z.N)-count/2));
            float width=(w-104-(more?24:0))/count;
            for(int i=0;i<count;i++){
                int n=panel.Tabs[start+i];var tab=zones[n];
                z.Add("tab",23+i*width,6,width,34,prefs.Title(n)+" · "+tab.Count+" 项\n滚轮切换，拖动标签调整顺序或移出成组");
                z.Cells.Last().Tab=n;
            }
            if(more)z.Add("moreTabs",w-105,6,24,34,"查看本栏所有标签");
            z.Add("search",w-81,6,26,34,"搜索全部标签和桌面");
            z.Add("menu",w-55,6,26,34,"分组、布局和外观设置");
            z.Add("fold",w-29,6,24,34,Folded(z)?"展开此栏":"收起此栏");
            if(!Folded(z)&&w>=296){
                z.Add("layouts",11,z.Height-29,46,22,"一键布局");
                z.Add("stack",w-92,z.Height-29,61,22,"全部收起");
            }
        }
        void DrawHeader(Graphics g,Zone z,Zone target)
        {
            float w=z.Width;
            for(int i=0;i<3;i++){Dot(g,12,18+5*i,1,167);Dot(g,16,18+5*i,1,167);}
            foreach(var c in z.Cells){
                if(c.Tab>=0){
                    bool active=c.Tab==z.N,over=target!=null&&target.N==c.Tab;
                    var r=c.Box;r.Inflate(-1.5f,-1.5f);
                    if(active||over){
                        Block(g,over?Color.FromArgb(192,29,167,172):Color.FromArgb(233,248,252,255),r,10);
                    }
                    string name=prefs.Title(c.Tab);
                    float size=Math.Max(10.5f,Math.Min(12.6f,(r.Width-5)/Math.Max(1,name.Length)));
                    if(active&&!over){
                        using(var font=new Font("Microsoft YaHei UI",size,FontStyle.Bold,GraphicsUnit.Pixel))
                        using(var brush=new SolidBrush(Color.FromArgb(26,61,80)))
                        using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,
                              Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
                            g.DrawString(name,font,brush,r,fmt);
                    }else TextAt(g,name,r,size,true);
                }else if(c.Kind=="moreTabs")TextAt(g,"›",c.Box,20,true);
                else if(hotZone==z&&c.Kind=="layouts")TextAt(g,"布局",c.Box,11);
                else if(hotZone==z&&c.Kind=="stack")TextAt(g,"全部收起",c.Box,11);
            }
            Lens(g,w-68,23);
            for(int i=0;i<3;i++)Dot(g,w-47+5*i,23,1.35f,241);
            float d=Folded(z)?2.5f:-2.5f;
            Stroke(g,White(246),1.55f,w-22,23-d,w-17,23+d,w-12,23-d);
        }
        void MoreTabs(Zone z)
        {
            if(popup!=null)popup.Close();
            var strip=new Forms.ContextMenuStrip{ShowImageMargin=false};
            popup=strip;
            strip.Closed+=delegate{if(popup==strip)popup=null;Post(strip.Dispose);};
            foreach(int index in PanelOf(z).Tabs){
                int n=index;
                Option(strip.Items,(n==z.N?"✓  ":"    ")+prefs.Title(n)+"  ·  "+zones[n].Count,delegate{SelectTab(zones[n]);});
            }
            strip.Show(Forms.Cursor.Position);away=0;dismiss.Start();
        }
        void TabOptions(Forms.ToolStripItemCollection list)
        {
            Option(list,(prefs.AutoFold?"✓  ":"")+"专注模式 · 移开后自动收起",delegate{
                prefs.AutoFold=!prefs.AutoFold;hotZone=null;
                foreach(var p in prefs.Panels){p.Peek=false;p.Box.Collapsed=false;}
                Rebuild(false);Save();
            });
            var appearance=new Forms.ToolStripMenuItem("背景与透明度"){Padding=new Forms.Padding(9,5,10,5)};
            string[] keys={"clear","mist","dark"},titles={"全透明","浅色磨砂","深色磨砂"};
            int[] levels={0,54,72};
            for(int i=0;i<3;i++){
                int n=i;
                Option(appearance.DropDownItems,(prefs.Surface==keys[n]?"✓  ":"    ")+titles[n],delegate{
                    prefs.Surface=keys[n];prefs.Opacity=levels[n];Rebuild(false);Save();
                });
            }
            appearance.DropDownItems.Add(new Forms.ToolStripSeparator());
            foreach(int value in new[]{20,35,54,72,85}){
                int opacity=value;
                Option(appearance.DropDownItems,(prefs.Opacity==value?"✓  ":"    ")+"背景不透明度 "+opacity+"%",delegate{
                    prefs.Opacity=opacity;Rebuild(false);Save();
                });
            }
            if(NoBlur())appearance.DropDownItems.Add(new Forms.ToolStripMenuItem("兼容模式 · 使用透明底色"){Enabled=false});
            list.Add(appearance);
        }

        [StructLayout(LayoutKind.Sequential)]struct AccentPolicy {internal int State,Flags,Color,Animation;}
        [StructLayout(LayoutKind.Sequential)]struct CompositionAttribute {internal int Attribute;internal IntPtr Data;internal int Size;}
        [DllImport("user32.dll")]static extern bool SetWindowCompositionAttribute(IntPtr window,ref CompositionAttribute value);
        bool? noBlur;
        DateTime nextBackdrop=DateTime.MinValue;
        void RefreshBackdrop()
        {
            if(test||ended||!Tabs||parked||stacked||!noBlur.HasValue||noBlur.Value||
               DateTime.UtcNow<nextBackdrop||drag!=null||handling)return;
            noBlur=null;
            if(NoBlur())foreach(var z in zones)if(IsTabVisible(z)&&z.Win.IsHandleCreated)SetPanelGlass(z);
        }
        bool NoBlur()
        {
            if(test||Forms.SystemInformation.HighContrast||Forms.SystemInformation.TerminalServerSession)return true;
            if(noBlur.HasValue)return noBlur.Value;
            nextBackdrop=DateTime.UtcNow.AddSeconds(30);noBlur=false;
            try{
                foreach(string name in new[]{"wallpaper32","wallpaper64"}){
                    var apps=System.Diagnostics.Process.GetProcessesByName(name);
                    if(apps.Length!=0)noBlur=true;
                    foreach(var app in apps)app.Dispose();
                }
            }catch(Exception){noBlur=true;}
            return noBlur.Value;
        }
        void SetPanelGlass(Zone z)
        {
            // Change composition only on our own HWND. Leave animated wallpaper
            // alone and use the alpha gradient when backdrop blur is unavailable.
            int state=Tabs&&!stacked&&prefs.Surface!="clear"&&!NoBlur()?3:0;
            if(z.Win.Glass==state)return;
            var policy=new AccentPolicy{State=state};
            var data=new CompositionAttribute{Attribute=19,Size=Marshal.SizeOf(policy)};
            data.Data=Marshal.AllocHGlobal(data.Size);
            try{
                Marshal.StructureToPtr(policy,data.Data,false);
                if(!SetWindowCompositionAttribute(z.Win.Handle,ref data))noBlur=true;
                z.Win.Glass=state;
            }catch(EntryPointNotFoundException){noBlur=true;z.Win.Glass=0;}
            finally{Marshal.FreeHGlobal(data.Data);}
        }
    }
}
