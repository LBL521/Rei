using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point pt);
        [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,uint flags);
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint id);
        [DllImport("kernel32.dll")]static extern uint GetCurrentProcessId();
        enum Spot{None,Group,Desktop,Other}
        Spot PointTarget(PointF at)
        {
            if(test)return work.Contains(at)?Spot.Desktop:Spot.None;
            IntPtr h=WindowFromPoint(new Point(screen.Left+Px(at.X),screen.Top+Px(at.Y)));
            if(h==IntPtr.Zero)return Spot.None;
            IntPtr root=GetAncestor(h,2);
            if(root==IntPtr.Zero)return Spot.None;
            uint owner;GetWindowThreadProcessId(root,out owner);
            if(owner==GetCurrentProcessId()){
                bool tile=zones.Any(z=>z.Win.Visible&&z.Win.Handle==root)||
                    looseTiles.Any(a=>a.Win.Visible&&a.Win.Handle==root);
                return tile?Spot.Group:Spot.None;
            }
            if(root==Desktop.GetShellWindow()||root==Desktop.Host())return work.Contains(at)?Spot.Desktop:Spot.None;
            return owner!=0?Spot.Other:Spot.None;
        }
        bool DesktopSpace(PointF at){return PointTarget(at)==Spot.Desktop;}
        void PutOnDesktop(TileEntry item,PointF? at)
        {
            if(!InGroup(item))return;
            PointF saved;bool had=prefs.Loose.TryGetValue(item.Path,out saved);
            prefs.Standalone.Add(item.Path);
            if(!prefs.NativeIcons&&at.HasValue){
                var requested=CenterIcon(at.Value,work);
                PointF snapped;
                prefs.Loose[item.Path]=NearestLoose(requested,null,out snapped)?snapped:requested;
            }
            undo=delegate{
                prefs.Standalone.Remove(item.Path);
                if(had)prefs.Loose[item.Path]=saved;else prefs.Loose.Remove(item.Path);
                Unfold(zones[prefs.Group(item)]);OptionsChanged();
            };
            OptionsChanged();
        }
        Layer dragPicture;
        void HideDragPicture()
        {
            ClearMark();
            if(dragPicture!=null){dragPicture.Dispose();dragPicture=null;}
        }
        void MovePicture(TileEntry t)
        {
            if(test||prefs.NativeIcons)return;
            // Match the artwork to the eventual drop position and retain the
            // grab offset when moving an existing loose icon.
            var at=looseHeld==null?CenterIcon(Pointer(),work):loosePointer;
            const int width=38,height=36;
            var dest=LooseLocation(new PointF(at.X+(LooseSize-width)/2,at.Y+(LooseSize-70)/2-1));
            if(dragPicture!=null){if(dragPicture.Location!=dest)dragPicture.Location=dest;return;}
            dragPicture=new Layer("Rei · 拖动"){AllowDrop=false,Location=dest,PassPointer=true};
            dragPicture.SetBlend(156);
            using(var frame=new Bitmap(Px(width),Px(height),PixelFormat.Format32bppPArgb)){
                using(var g=Graphics.FromImage(frame)){
                    g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    // The transparent crop excludes FileIcon's caption and pin.
                    FileIcon(g,new Cell{Box=new RectangleF(0,1,width,70),Entry=t});
                }
                dragPicture.Present(frame);
            }
            var top=looseTiles.LastOrDefault(l=>l.Win.Visible);
            dragPicture.Put(top==null?order.Last(IsTabVisible).Win.Handle:top.Win.Handle);
        }
        void Aim(Motion m,PointF at,Spot spot)
        {
            var over=(test||spot==Spot.Group)?GroupAt(at):null;
            m.DesktopDrop=over==null&&(spot==Spot.Desktop||spot==Spot.Group&&OnOtherTile(at));
            m.End=at;
            PointF cell;
            if(m.DesktopDrop&&!prefs.NativeIcons&&NearestLoose(CenterIcon(at,work),null,out cell))MarkGrid(cell);
            else ClearMark();
            if(over==m.Source)over=null;
            if(over==m.Over)return;
            var old=m.Over;m.Over=over;
            if(ActiveHost(old)!=ActiveHost(over))PaintTarget(old);PaintTarget(over);
        }
        const Forms.DragDropEffects ExportEffects=Forms.DragDropEffects.Copy;
        static Forms.DataObject DropPayload(TileEntry t)
        {
            var data=new Forms.DataObject();
            data.SetData(Forms.DataFormats.FileDrop,true,new[]{t.Path});
            return data;
        }
        // Start OLE only when the pointer reaches another application. Explorer
        // is never given a move effect. Blank desktop drops change layout only.
        static Forms.DragAction ContinueCopy(bool cancel,int buttons,bool other)
        {
            if(cancel)return Forms.DragAction.Cancel;
            if((buttons&3)!=0)return Forms.DragAction.Continue;
            return other?Forms.DragAction.Drop:Forms.DragAction.Cancel;
        }
        void SendCopy(Layer win,TileEntry item,Action<PointF,Spot> returned)
        {
            HideDragPicture();
            if(win.Capture)win.Capture=false;
            Forms.QueryContinueDragEventHandler check=delegate(object sender,Forms.QueryContinueDragEventArgs e){
                bool cancel=e.EscapePressed||ended||parked||!enabled;
                if(cancel||(e.KeyState&3)!=0){
                    e.Action=ContinueCopy(cancel,e.KeyState,false);return;
                }
                var at=Pointer();var spot=PointTarget(at);
                e.Action=ContinueCopy(false,e.KeyState,spot==Spot.Other);
                if(spot!=Spot.Other)returned(at,spot);
            };
            win.QueryContinueDrag+=check;
            try{win.DoDragDrop(DropPayload(item),ExportEffects);}
            catch(Exception){Alert("目标窗口没有接收文件，原文件未移动。");}
            finally{win.QueryContinueDrag-=check;}
        }
        void Export(Motion m)
        {
            if(test||m.Exporting||!Desktop.PrimaryHeld()||!Inventory.Available(m.Entry))return;
            moving.Stop();m.Exporting=true;
            bool local=false;
            try{
                SendCopy(m.Source.Win,m.Entry,delegate(PointF at,Spot spot){
                    if(drag==m){Aim(m,at,spot);local=true;}
                });
            }finally{
                m.Exporting=false;if(drag==m)Finish(!local);
            }
        }
        void ExportLoose(LooseTile a)
        {
            if(test||looseSending||!Desktop.PrimaryHeld()||!Inventory.Available(a.Item))return;
            looseTimer.Stop();looseSending=true;
            bool local=false;
            try{
                SendCopy(a.Win,a.Item,delegate(PointF at,Spot spot){
                    if(looseHeld==a){AimLoose(a,at,spot);local=true;}
                });
            }finally{
                looseSending=false;if(looseHeld==a)EndLoose(!local);
            }
        }
    }
}
