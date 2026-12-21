using System;
using System.Drawing;
using System.Linq;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        bool fitPending=true;
        bool geometryKnown,noNativeSpace;
        Rectangle desktopArea;
        DateTime nextFit;
        int fitFailures;
        bool readingGeometry;
        int geometryVersion;
        PointF? compactSpot;
        RectangleF[] desktopCells=new RectangleF[0];
        Point CompactLocation()
        {
            if(prefs.NativeIcons&&compactSpot.HasValue){
                var pt=compactSpot.Value;
                return new Point(screen.Left+Px(pt.X),screen.Top+Px(pt.Y));
            }
            return new Point(screen.Right-Px(212),screen.Top+Px(16));
        }
        static int GridInset(int[] positions,int step)
        {
            if(step<=0||positions.Length==0)return 0;
            int inset=positions.Select(p=>((p%step)+step)%step).GroupBy(n=>n)
                .OrderByDescending(g=>g.Count()).First().Key;
            return inset<=step/2?inset:0;
        }
        // Explorer's coordinates refer to the image within the grid cell.
        // Use only geometry; the shell has sole control of icon locations.
        RectangleF[] ReadDesktopCells(System.Collections.Generic.List<IconBounds.ItemInfo> rows)
        {
            if(rows==null||rows.Count==0&&inventory!=null&&inventory.All.Any(t=>!t.External))return null;
            var v=Forms.SystemInformation.VirtualScreen;
            int dx=v.Left-screen.Left,dy=v.Top-screen.Top;
            rows=rows.Where(r=>r.X+dx>=0&&r.Y+dy>=0&&r.X+dx<screen.Width&&r.Y+dy<screen.Height).ToList();
            if(rows.Count==0)return new RectangleF[0];
            int left=GridInset(rows.Select(r=>r.X+dx).ToArray(),rows[0].DX);
            int top=GridInset(rows.Select(r=>r.Y+dy).ToArray(),rows[0].DY);
            return rows.Select(r=>new RectangleF((r.X+dx-left)/scale-3,(r.Y+dy-top)/scale-3,
                r.DX/scale+6,r.DY/scale+6)).ToArray();
        }
        void QueueFit(int delay)
        {
            if(!prefs.NativeIcons||test||ended)return;
            if(nextFit==DateTime.MinValue||nextFit>DateTime.UtcNow.AddMilliseconds(delay))
                nextFit=DateTime.UtcNow.AddMilliseconds(delay);
        }
        void CheckDesktopGeometry()
        {
            if(!prefs.NativeIcons||!enabled||test||handling||drag!=null||dropping!=null||Desktop.PrimaryHeld())return;
            if(desktopArea!=Forms.SystemInformation.VirtualScreen){
                desktopArea=Forms.SystemInformation.VirtualScreen;
                QueueFit(400);
            }
            if(nextFit==DateTime.MinValue||DateTime.UtcNow<nextFit||readingGeometry)return;
            nextFit=DateTime.MinValue;
            // Reading hundreds of Shell positions can block behind Explorer.
            // Only one worker may be active even during rename/display bursts.
            int version=++geometryVersion;
            var area=desktopArea;
            readingGeometry=true;
            var worker=new System.Threading.Thread(new System.Threading.ThreadStart(delegate{
                var rows=IconBounds.Geometry();
                Post(delegate{
                    readingGeometry=false;
                    if(!enabled||!prefs.NativeIcons||version!=geometryVersion)return;
                    if(drag!=null||handling||dropping!=null||Desktop.PrimaryHeld()||
                        area!=Forms.SystemInformation.VirtualScreen){QueueFit(450);return;}
                    ApplyDesktopCells(ReadDesktopCells(rows),false);
                    dirty=true;Sync();
                });
            })){IsBackground=true};
            worker.SetApartmentState(System.Threading.ApartmentState.STA);
            worker.Start();
        }
        bool PlaceNativeColumn(int active)
        {
            var result=NativePlacement.Column(work,desktopCells,prefs.Places.Length,active);
            if(result==null)return false;
            for(int i=0;i<result.Length;i++){
                var p=prefs.Places[i];var box=result[i];
                p.Left=box.X;p.Top=box.Y;p.Width=box.Width;
                p.Collapsed=i!=active;
                if(!p.Collapsed)p.Height=box.Height;
            }
            return true;
        }
        void FitToDesktop(bool requested)
        {
            fitPending=false;
            nextFit=DateTime.MinValue;
            if(!prefs.NativeIcons||test)return;
            geometryVersion++;
            desktopArea=Forms.SystemInformation.VirtualScreen;
            ApplyDesktopCells(ReadDesktopCells(IconBounds.Geometry()),requested);
        }
        void ApplyDesktopCells(RectangleF[] cells,bool requested)
        {
            if(cells==null){
                QueueFit(500<<Math.Min(5,fitFailures));
                fitFailures=Math.Min(5,fitFailures+1);
                if(requested)Alert("暂时无法读取 Windows 图标位置，保留当前分组位置。");
                return;
            }
            fitFailures=0;geometryKnown=true;desktopCells=cells;
            var compact=NativePlacement.Fit(work,new[]{new RectangleF(work.Width-212,16,196,43)},cells);
            compactSpot=compact==null?(PointF?)null:compact[0].Location;
            if(prefs.Locked&&!requested&&!noNativeSpace)return;
            PlaceNativeGroups(requested);
        }
        bool FitNativePanel(int n)
        {
            if(!prefs.NativeIcons||!geometryKnown||test)return true;
            var p=prefs.Places[n];
            var box=new RectangleF((float)p.Left,(float)p.Top,(float)p.Width,p.Collapsed?46:(float)p.Height);
            var blocked=desktopCells.Concat(prefs.Places.Where(q=>q!=p).Select(q=>
                new RectangleF((float)q.Left,(float)q.Top,(float)q.Width,q.Collapsed?46:(float)q.Height))).ToArray();
            var result=NativePlacement.Fit(work,new[]{box},blocked);
            if(result==null)return false;
            p.Left=result[0].X;p.Top=result[0].Y;return true;
        }
        void PlaceNativeGroups(bool requested,int preferred=-1)
        {
            bool hadNoSpace=noNativeSpace;
            noNativeSpace=false;
            int active=preferred>=0?preferred:Array.FindIndex(prefs.Places,p=>!p.Collapsed);
            if(prefs.Mode=="right"&&PlaceNativeColumn(active))return;
            var boxes=prefs.Places.Select(p=>new RectangleF((float)p.Left,(float)p.Top,
                (float)p.Width,p.Collapsed?46:(float)p.Height)).ToArray();
            var result=NativePlacement.Fit(work,boxes,desktopCells);
            if(result==null){
                if(prefs.Mode!="free"&&PlaceNativeColumn(active)){
                    prefs.Mode="right";
                    if(requested)Alert("原布局会挡住桌面图标，已改为单列排列。");
                    return;
                }
                if(!compactSpot.HasValue){
                    noNativeSpace=true;
                    if(!hadNoSpace)Alert("桌面没有可用空位，分组暂时收至托盘。腾出位置后会自动恢复。");
                    QueueFit(12000);
                }else if(!stacked){
                    stacked=true;
                    Alert("空位不足，分组已收起。腾出空间后可以点开。");
                }else if(requested)Alert("空位不足以放下这些分组。可以先收起或缩小分组。");
                return;
            }
            for(int i=0;i<result.Length;i++){
                prefs.Places[i].Left=result[i].X;
                prefs.Places[i].Top=result[i].Y;
            }
        }
        void SwitchIcons(bool native)
        {
            if(prefs.NativeIcons==native||drag!=null||looseHeld!=null)return;
            if(!native&&!test&&Forms.MessageBox.Show("收纳模式会临时隐藏 Windows 图标，由收纳程序显示和拖动独立图标。切回原生模式即可恢复。","切换到收纳模式",
                Forms.MessageBoxButtons.OKCancel,Forms.MessageBoxIcon.Information)!=Forms.DialogResult.OK)return;
            ResetRecovery();Park();checkedItems=false;undo=null;
            prefs.NativeIcons=native;fitPending=native;geometryKnown=noNativeSpace=false;
            Reload();Save();
            if(!enabled)Visible(true);
        }
        void IconOptions(Forms.ToolStripItemCollection list)
        {
            var parent=new Forms.ToolStripMenuItem(prefs.NativeIcons?"桌面图标  ·  保留原图标":"桌面图标  ·  收纳去重");
            parent.Padding=new Forms.Padding(9,5,10,5);
            Option(parent.DropDownItems,(!prefs.NativeIcons?"✓  ":"    ")+"收纳去重，已收纳的图标只在组内显示",delegate{SwitchIcons(false);});
            Option(parent.DropDownItems,(prefs.NativeIcons?"✓  ":"    ")+"Windows 原生，组内图标也在桌面显示",delegate{SwitchIcons(true);});
            list.Add(parent);
        }
    }
}
