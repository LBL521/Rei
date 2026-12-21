using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        const int LooseSize=78;
        sealed class LooseTile
        {
            internal TileEntry Item;
            internal Layer Win;
            internal PointF At;
            internal bool Placed,Hot;
            internal int Painted=-1;
            internal string PaintedPath,PaintedName;
            internal Bitmap PaintedIcon; // Borrowed identity only. The icon cache owns disposal.
        }
        readonly List<LooseTile> looseTiles=new List<LooseTile>();
        Forms.Timer looseTimer;
        Forms.ContextMenuStrip looseMenu;
        LooseTile looseHeld;
        PointF looseDown,looseNext,loosePointer;
        bool looseMoved,looseOverflow,looseSending,looseDesktop;
        bool LooseBusy(){return looseHeld!=null || (looseMenu!=null && looseMenu.Visible);}
        IEnumerable<TileEntry> LooseItems(){return looseTiles.Select(a=>a.Item);}
        void PrepareLoose()
        {
            if(looseHeld!=null)EndLoose(true);
            if(prefs.NativeIcons){
                // Do not put any click target over an Explorer icon, even when
                // the item is also listed as a shortcut in one of our groups.
                picked=null;looseOverflow=false;
                foreach(var a in looseTiles){
                    hint.SetToolTip(a.Win,null);a.Win.Dispose();
                }
                looseTiles.Clear();
                return;
            }
            var old=looseTiles.ToDictionary(x=>x.Item.Path,StringComparer.OrdinalIgnoreCase);
            looseTiles.Clear();
            var entries=DesktopEntries().Where(t=>!InGroup(t)).ToList();
            // Fail before allocating windows for an impossible layout. The
            // caller can restore the native desktop rather than omit files.
            looseOverflow=entries.Count>Math.Floor(work.Width/LooseSize)*Math.Floor(work.Height/LooseSize);
            if(!looseOverflow)foreach(var t in entries){
                LooseTile a;
                if(!old.TryGetValue(t.Path,out a))a=NewLooseTile();
                else old.Remove(t.Path);
                // Always bind actions to the latest inventory, even when the pixels match.
                a.Item=t;looseTiles.Add(a);
            }
            foreach(var a in old.Values){
                if(picked==a)picked=null;
                hint.SetToolTip(a.Win,null);
                a.Win.Dispose();
            }
        }
        LooseTile NewLooseTile(LooseTile existing=null)
        {
            var win=new Layer("Rei · 独立图标"){Cursor=Forms.Cursors.Default,AllowDrop=false};
            var a=existing??new LooseTile();
            if(existing!=null){
                if(picked==a)picked=null;
                RetireLayer(a.Win);
            }
            a.Win=win;a.Painted=-1;a.PaintedIcon=null;a.Hot=false;
            win.HandleDestroyed+=delegate{a.Painted=-1;a.PaintedIcon=null;};
            BindKeyboard(a);
            win.MouseEnter+=delegate{a.Hot=true;if(looseHeld==null)RenderLoose(a);};
            win.MouseLeave+=delegate{a.Hot=false;if(looseHeld==null)RenderLoose(a);};
            win.MouseDown+=delegate(object sender,Forms.MouseEventArgs e){
                if(e.Button!=Forms.MouseButtons.Left || LooseBusy() || ended || parked || handling || drag!=null)return;
                ClearMark();looseHeld=a;looseNext=a.At;looseDown=Pointer();looseMoved=false;looseDouble=e.Clicks>=2;
                if(looseTimer==null){
                    looseTimer=Timer(15);
                    looseTimer.Tick+=delegate{
                        if(looseHeld==null || ended || parked || Desktop.EscapeHeld()){EndLoose(true);return;}
                        TrackLoose();
                        if(!Desktop.PrimaryHeld())EndLoose(false);
                    };
                }
                win.Capture=true;looseTimer.Start();
            };
            win.MouseMove+=delegate{if(looseHeld==a&&!looseSending)TrackLoose();};
            win.MouseCaptureChanged+=delegate{if(looseHeld==a&&!looseSending&&!win.Capture)EndLoose(true);};
            win.MouseUp+=delegate(object sender,Forms.MouseEventArgs e){
                if(ended || parked || looseSending)return;
                if(e.Button==Forms.MouseButtons.Left&&looseHeld==a){TrackLoose();EndLoose(Desktop.EscapeHeld());}
                else if(e.Button==Forms.MouseButtons.Right&&!LooseBusy()&&!handling)FileMenu(a.Item);
            };
            return a;
        }
        void MenuLoose(TileEntry t)
        {
            if(test)return;
            if(popup!=null)popup.Close();
            var strip=new Forms.ContextMenuStrip{ShowImageMargin=false};
            popup=looseMenu=strip;
            strip.Closed+=delegate{
                if(looseMenu==strip)looseMenu=null;
                if(popup==strip)popup=null;
                Post(strip.Dispose);
            };
            if(!t.Personal||privateShown){
                if(CanOpen(t))Option(strip.Items,"打开",delegate{Act(t,false);});
                Option(strip.Items,"在文件夹中显示",delegate{Act(t,true);});
                strip.Items.Add(new Forms.ToolStripSeparator());
            }else Option(strip.Items,"临时显示名称",delegate{Act(t,false);});
            var groups=new Forms.ToolStripMenuItem("加入分组"){Padding=new Forms.Padding(9,5,10,5)};
            foreach(var z in zones){
                int n=z.N;
                Option(groups.DropDownItems,prefs.Title(n),delegate{Collect(t,n);});
            }
            strip.Items.Add(groups);
            if(t.External)Option(strip.Items,"移除入口，保留原文件",delegate{RemoveExternal(t);});
            if(undo!=null)Option(strip.Items,"撤销上次调整",Undo);
            strip.Show(Forms.Cursor.Position);away=0;dismiss.Start();
        }
        static RectangleF LooseBox(PointF at){return new RectangleF(at.X,at.Y,LooseSize,LooseSize);}
        RectangleF LooseGroup(Zone z)
        {
            if(!IsTabVisible(z))return RectangleF.Empty;
            if(stacked){
                if(z.N!=0)return RectangleF.Empty;
                int x=z.Win.Left-screen.Left;
#if EDGE_PROBE
                x+=screen.Width+Math.Abs(Forms.SystemInformation.VirtualScreen.Left)+500;
#endif
                return new RectangleF(x/scale,(z.Win.Top-screen.Top)/scale,196,43);
            }
            var p=Box(z);
            return new RectangleF((float)p.Left,(float)p.Top,(float)p.Width,Folded(z)?46:(float)p.Height);
        }
        Point LooseLocation(PointF at)
        {
            int x=screen.Left+Px(at.X);
#if EDGE_PROBE
            x-=screen.Width+Math.Abs(Forms.SystemInformation.VirtualScreen.Left)+500;
#endif
            return new Point(x,screen.Top+Px(at.Y));
        }
        const int NormalPitch=82;
        int loosePitch=NormalPitch;
        readonly LooseGrid looseGrid=new LooseGrid(LooseSize);
        PointF[] loosePlan=new PointF[0];
        struct LooseRequest
        {
            internal int Index;
            internal PointF Target,Cell;
            internal double Distance;
        }
        void BeginLooseGrid(int pitch)
        {
            looseGrid.Reset(work,pitch);
            foreach(var z in zones)looseGrid.Block(LooseGroup(z));
        }
        bool NearestLoose(PointF requested,LooseTile exclude,out PointF snapped)
        {
            int pitch=looseTiles.Count==0?NormalPitch:loosePitch;
            BeginLooseGrid(pitch);
            foreach(var tile in looseTiles)
                if(tile!=exclude&&tile.Placed)looseGrid.Block(LooseBox(tile.At));
            if(looseGrid.Nearest(requested,out snapped))return true;
            // Dropping an extra icon may require compacting the entire grid.
            // Preview that same layout without changing any displayed tile.
            return exclude==null&&pitch!=LooseSize&&PlanLoose(LooseSize)&&
                looseGrid.Nearest(requested,out snapped);
        }
        bool ArrangeLoose()
        {
            int pitch=NormalPitch;
            if(!PlanLoose(pitch)){
                pitch=LooseSize;
                if(!PlanLoose(pitch))return false;
            }
            loosePitch=pitch;
            for(int i=0;i<looseTiles.Count;i++){
                looseTiles[i].At=loosePlan[i];looseTiles[i].Placed=true;
            }
            return true;
        }
        bool PlanLoose(int pitch)
        {
            BeginLooseGrid(pitch);
            if(looseGrid.Free<looseTiles.Count)return false;
            if(loosePlan.Length<looseTiles.Count)loosePlan=new PointF[looseTiles.Count];
            var requested=new List<LooseRequest>();
            var automatic=new List<int>();
            for(int i=0;i<looseTiles.Count;i++){
                var a=looseTiles[i];
                // An existing tile always keeps its cell ahead of newly
                // created files and items coming back from disbanded groups.
                if(a.Placed&&looseGrid.Claim(a.At)){loosePlan[i]=a.At;continue;}
                PointF target;
                if(!prefs.Loose.TryGetValue(a.Item.Path,out target)){
                    if(!a.Placed){automatic.Add(i);continue;}
                    target=a.At;
                }
                PointF cell=looseGrid.Rounded(target);
                double dx=cell.X-target.X,dy=cell.Y-target.Y;
                requested.Add(new LooseRequest{Index=i,Target=target,Cell=cell,Distance=dx*dx+dy*dy});
            }
            // Reserve exact matches first, then rounded positions. Only
            // displace a colliding item after all direct claims are settled.
            requested.Sort(delegate(LooseRequest a,LooseRequest b){
                int d=a.Distance.CompareTo(b.Distance);
                return d!=0?d:a.Index.CompareTo(b.Index);
            });
            int conflicts=0;
            for(int i=0;i<requested.Count;i++){
                var r=requested[i];
                if(looseGrid.Claim(r.Cell))loosePlan[r.Index]=r.Cell;
                else requested[conflicts++]=r;
            }
            for(int i=0;i<conflicts;i++){
                var r=requested[i];
                if(!looseGrid.Nearest(r.Target,out loosePlan[r.Index]))return false;
                looseGrid.Claim(loosePlan[r.Index]);
            }
            foreach(var i in automatic)loosePlan[i]=looseGrid.TakeFirst();
            return true;
        }
        void DrawLoose()
        {
            if(looseTiles.Count==0 || looseHeld!=null)return;
            looseOverflow=!ArrangeLoose();
            if(looseOverflow || parked || test)return;
            bool adjusted=false;
            foreach(var a in looseTiles){
                DrawTile(a);
                PointF old;
                // Preserve the settled grid across restarts. Don't persist
                // temporary changes caused by collapsing into the compact bar.
                if(!stacked&&(!prefs.Loose.TryGetValue(a.Item.Path,out old)||old!=a.At)){
                    prefs.Loose[a.Item.Path]=a.At;adjusted=true;
                }
            }
            if(adjusted)DeferSave();
        }
        void DrawTile(LooseTile a)
        {
            var target=LooseLocation(a.At);
            if(a.Win.Location!=target)a.Win.Location=target;
            hint.SetToolTip(a.Win,a.Item.Personal&&!privateShown?"双击临时显示名称":a.Item.Path+"\n双击打开，右键显示 Windows 菜单，拖入分组即可收纳");
            RenderLoose(a);
        }
        void RenderLoose(LooseTile a)
        {
            if(ended||test||parked||a.Win.IsDisposed||!a.Placed)return;
            // Reload creates fresh entries for unchanged files. Compare what FileIcon
            // draws, including a replacement image under the same cache key.
            var item=a.Item;
            bool secret=item.Personal&&!privateShown;
            Bitmap image=null;
            if(!secret&&!item.Path.StartsWith(":"))icons.TryGetValue(Key(item),out image);
            int state=(a.Hot?1:0)|(picked==a?2:0)|(secret?4:0)|
                (prefs.Star(item)>0?8:0)|(item.Folder?16:0)|(item.Link?32:0);
            if(a.Painted==state&&a.PaintedPath==item.Path&&a.PaintedName==item.Name&&
                ReferenceEquals(a.PaintedIcon,image)&&a.Win.IsHandleCreated)return;
            a.Win.PaintFrame(new Size(Px(LooseSize),Px(LooseSize)),delegate(Bitmap frame){
                using(var g=Graphics.FromImage(frame)){
                    g.Clear(Color.Transparent);
                    g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    // One alpha step keeps blank pixels inside the tile draggable.
                    var box=LooseBox(PointF.Empty);
                    Block(g,picked==a?Color.FromArgb(102,97,165,231):White(a.Hot?38:1),box,8);
                    if(picked==a)using(var border=new Pen(White(165),1))
                        using(var edge=Rounded(new RectangleF(.6f,.6f,LooseSize-1.2f,LooseSize-1.2f),8))g.DrawPath(border,edge);
                    FileIcon(g,new Cell{Box=box,Entry=item});
                }
            });
            a.Painted=state;a.PaintedPath=item.Path;a.PaintedName=item.Name;a.PaintedIcon=image;
        }
        bool PutLoose(ref IntPtr host)
        {
            if(looseOverflow)return false;
            foreach(var a in looseTiles){
                if(!a.Placed)return false;
                if(!a.Win.Put(host)){
                    Status("tile-rebuild "+a.Win.PlacementError);
                    NewLooseTile(a);a.Win.SetBlend(fadeLevel);DrawTile(a);
                    if(!a.Win.Put(host))return false;
                }
                host=a.Win.Handle;
            }
            return true;
        }
        void TrackLoose()
        {
            var a=looseHeld;if(a==null)return;
            var at=Pointer();float dx=at.X-looseDown.X,dy=at.Y-looseDown.Y;
            if(!looseMoved&&Math.Abs(dx)<4&&Math.Abs(dy)<4)return;
            looseMoved=true;a.Win.Cursor=Forms.Cursors.SizeAll;
            var spot=PointTarget(at);
            AimLoose(a,at,spot);
            if(spot==Spot.Other&&(!a.Item.Personal||privateShown))ExportLoose(a);
            else MovePicture(a.Item);
        }
        void AimLoose(LooseTile a,PointF at,Spot spot)
        {
            float dx=at.X-looseDown.X,dy=at.Y-looseDown.Y;
            looseNext=new PointF(Math.Max(0,Math.Min(a.At.X+dx,work.Width-LooseSize)),
                                 Math.Max(0,Math.Min(a.At.Y+dy,work.Height-LooseSize)));
            loosePointer=looseNext;
            Zone next=stacked||spot!=Spot.Group?null:GroupAt(at);
            looseDesktop=next==null&&(spot==Spot.Desktop||spot==Spot.Group&&OnOtherTile(at));
            if(looseDesktop&&!prefs.Locked&&NearestLoose(looseNext,a,out looseNext)){
                if(looseHeld==a)MarkGrid(looseNext);
            }else{looseDesktop=false;ClearMark();}
            if(next==dropping)return;
            var prior=dropping;dropping=next;
            if(ActiveHost(prior)!=ActiveHost(next))PaintTarget(prior);
            PaintTarget(next);
        }
        void EndLoose(bool cancel)
        {
            var a=looseHeld;if(a==null)return;
            looseHeld=null;looseTimer.Stop();
            HideDragPicture();
            var over=dropping;dropping=null;
            if(a.Win.Capture)a.Win.Capture=false;
            a.Win.Cursor=Forms.Cursors.Default;
            PaintTarget(over);
            if(!cancel&&looseMoved&&over!=null){Collect(a.Item,over.N);return;}
            if(!cancel&&looseMoved&&looseDesktop&&!prefs.Locked){
                if(a.At!=looseNext){
                    a.At=looseNext;prefs.Loose[a.Item.Path]=a.At;DeferSave();
                }
            }
            a.Win.Location=LooseLocation(a.At);RenderLoose(a);
            if(!cancel&&!looseMoved){
                if(looseDouble)OpenLoose(a);else Pick(a);
            }
        }
        void ParkLoose()
        {
            EndLoose(true);
            if(looseMenu!=null)looseMenu.Close();
            foreach(var a in looseTiles){a.Hot=false;hint.SetToolTip(a.Win,null);a.Win.Park();}
        }
        void DisposeLoose()
        {
            looseHeld=null;
            if(looseTimer!=null)looseTimer.Dispose();
            foreach(var a in looseTiles)a.Win.Dispose();
            looseTiles.Clear();
        }
    }
}
