using System;
using System.Drawing;
using System.Linq;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        bool fitPending=true;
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
        RectangleF[] ReadDesktopCells()
        {
            var rows=IconBounds.Geometry();
            if(rows==null)return null;
            var v=Forms.SystemInformation.VirtualScreen;
            int dx=v.Left-screen.Left,dy=v.Top-screen.Top;
            rows=rows.Where(r=>r.X+dx>=0&&r.Y+dy>=0&&r.X+dx<screen.Width&&r.Y+dy<screen.Height).ToList();
            if(rows.Count==0)return new RectangleF[0];
            int left=GridInset(rows.Select(r=>r.X+dx).ToArray(),rows[0].DX);
            int top=GridInset(rows.Select(r=>r.Y+dy).ToArray(),rows[0].DY);
            return rows.Select(r=>new RectangleF((r.X+dx-left)/scale-3,(r.Y+dy-top)/scale-3,
                r.DX/scale+6,r.DY/scale+6)).ToArray();
        }
        void FitToDesktop(bool requested)
        {
            fitPending=false;
            if(!prefs.NativeIcons||test)return;
            var cells=ReadDesktopCells();
            if(cells==null){
                if(requested)Alert("暂时无法读取 Windows 图标位置，保留当前分组位置。");
                return;
            }
            desktopCells=cells;
            var compact=NativePlacement.Fit(work,new[]{new RectangleF(work.Width-212,16,196,43)},cells);
            compactSpot=compact==null?(PointF?)null:compact[0].Location;
            if(prefs.Locked&&!requested)return;
            var boxes=prefs.Places.Select(p=>new RectangleF((float)p.Left,(float)p.Top,
                (float)p.Width,p.Collapsed?46:(float)p.Height)).ToArray();
            var result=NativePlacement.Fit(work,boxes,desktopCells);
            if(result==null){
                if(requested)Alert("空位不足以放下这些分组。可以先收起或缩小分组。");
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
            Park();checkedItems=false;undo=null;
            prefs.NativeIcons=native;fitPending=native;
            Reload();Save();
        }
        void IconOptions(Forms.ToolStripItemCollection list)
        {
            var parent=new Forms.ToolStripMenuItem(prefs.NativeIcons?"桌面图标  ·  Windows 原生":"桌面图标  ·  收纳模式");
            parent.Padding=new Forms.Padding(9,5,10,5);
            Option(parent.DropDownItems,(prefs.NativeIcons?"✓  ":"    ")+"Windows 原生，保留桌面图标",delegate{SwitchIcons(true);});
            Option(parent.DropDownItems,(!prefs.NativeIcons?"✓  ":"    ")+"收纳模式，由程序绘制独立图标",delegate{SwitchIcons(false);});
            list.Add(parent);
        }
    }
}
