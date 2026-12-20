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
        }
        readonly List<LooseTile> looseTiles=new List<LooseTile>();
        Forms.Timer looseTimer;
        Forms.ContextMenuStrip looseMenu;
        LooseTile looseHeld;
        PointF looseDown,looseNext;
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
                if(a.Item!=t)a.Painted=-1;
                a.Item=t;looseTiles.Add(a);
            }
            foreach(var a in old.Values){
                if(picked==a)picked=null;
                hint.SetToolTip(a.Win,null);
                a.Win.Dispose();
            }
        }
        LooseTile NewLooseTile()
        {
            var win=new Layer("ReiDesk · 独立图标"){Cursor=Forms.Cursors.Default,AllowDrop=false};
            var a=new LooseTile{Win=win};
            BindKeyboard(a);
            win.MouseEnter+=delegate{a.Hot=true;if(looseHeld==null)RenderLoose(a);};
            win.MouseLeave+=delegate{a.Hot=false;if(looseHeld==null)RenderLoose(a);};
            win.MouseDown+=delegate(object sender,Forms.MouseEventArgs e){
                if(e.Button!=Forms.MouseButtons.Left || LooseBusy() || ended || parked || handling || drag!=null)return;
                looseHeld=a;looseNext=a.At;looseDown=Pointer();looseMoved=false;looseDouble=e.Clicks>=2;
                if(looseTimer==null){
                    looseTimer=Timer(18);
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
            if(stacked){
                if(z.N!=0)return RectangleF.Empty;
                int x=z.Win.Left-screen.Left;
#if EDGE_PROBE
                x+=screen.Width+Math.Abs(Forms.SystemInformation.VirtualScreen.Left)+500;
#endif
                return new RectangleF(x/scale,(z.Win.Top-screen.Top)/scale,196,43);
            }
            var p=prefs.Places[z.N];
            return new RectangleF((float)p.Left,(float)p.Top,(float)p.Width,p.Collapsed?46:(float)p.Height);
        }
        Point LooseLocation(PointF at)
        {
            int x=screen.Left+Px(at.X);
#if EDGE_PROBE
            x-=screen.Width+Math.Abs(Forms.SystemInformation.VirtualScreen.Left)+500;
#endif
            return new Point(x,screen.Top+Px(at.Y));
        }
        bool FitsLoose(PointF at,List<RectangleF> taken)
        {
            var box=LooseBox(at);
            if(!work.Contains(box))return false;
            foreach(var r in taken)if(r.IntersectsWith(box))return false;
            return true;
        }
        bool ArrangeLoose()
        {
            // If gutters or older automatic positions fragment the free area,
            // retry with a compact grid before giving control back to Explorer.
            return ArrangeLoose(82,true) || ArrangeLoose(78,false);
        }
        bool ArrangeLoose(int pitch,bool reuse)
        {
            var taken=zones.Select(LooseGroup).Where(r=>!r.IsEmpty).ToList();
            // Reserve hand-placed icons before previously automatic positions.
            var waiting=new List<LooseTile>();
            foreach(var a in looseTiles.OrderByDescending(t=>prefs.Loose.ContainsKey(t.Item.Path))){
                PointF saved;
                if(prefs.Loose.TryGetValue(a.Item.Path,out saved)&&FitsLoose(saved,taken)){
                    a.At=saved;a.Placed=true;
                }else if(!reuse || !a.Placed || !FitsLoose(a.At,taken)){
                    a.Placed=false;waiting.Add(a);continue;
                }
                taken.Add(LooseBox(a.At));
            }
            // Columns first, with small gutters. Pack more tightly when needed.
            if(waiting.Count==0)return true;
            int n=0,margin=pitch-LooseSize;
            // If a drop was just outside a panel, use the nearest open slot.
            // Keep the compact fallback independent of placement preferences.
            if(reuse){
                foreach(var a in waiting){
                    PointF requested;
                    if(!prefs.Loose.TryGetValue(a.Item.Path,out requested))break;
                    double best=Double.PositiveInfinity;
                    for(float x=margin;x+LooseSize<=work.Width;x+=pitch)
                        for(float y=margin;y+LooseSize<=work.Height;y+=pitch){
                            var candidate=new PointF(x,y);
                            double dx=x-requested.X,dy=y-requested.Y,distance=dx*dx+dy*dy;
                            if(distance>=best||!FitsLoose(candidate,taken))continue;
                            a.At=candidate;best=distance;
                        }
                    if(Double.IsInfinity(best))return false;
                    a.Placed=true;taken.Add(LooseBox(a.At));
                    if(++n==waiting.Count)return true;
                }
            }
            for(float x=margin;x+LooseSize<=work.Width;x+=pitch)
                for(float y=margin;y+LooseSize<=work.Height;y+=pitch){
                    var spot=new PointF(x,y);
                    if(!FitsLoose(spot,taken))continue;
                    var a=waiting[n++];a.At=spot;a.Placed=true;taken.Add(LooseBox(spot));
                    if(n==waiting.Count)return true;
                }
            return false;
        }
        void DrawLoose()
        {
            if(looseTiles.Count==0 || looseHeld!=null)return;
            looseOverflow=!ArrangeLoose();
            if(looseOverflow || parked || test)return;
            foreach(var a in looseTiles){
                var target=LooseLocation(a.At);
                if(a.Win.Location!=target)a.Win.Location=target;
                hint.SetToolTip(a.Win,a.Item.Personal&&!privateShown?"双击临时显示名称":a.Item.Path+"\n双击打开，右键显示 Windows 菜单，拖入分组即可收纳");
                RenderLoose(a);
            }
        }
        void RenderLoose(LooseTile a)
        {
            if(ended||test||parked||a.Win.IsDisposed||!a.Placed)return;
            // Reuse each layered window's current pixels when only a group
            // moved or changed page. Do not keep additional thumbnail bitmaps.
            int state=(a.Hot?1:0)|(picked==a?2:0)|(a.Item.Personal&&privateShown?4:0)|
                (prefs.Star(a.Item)>0?8:0)|(icons.ContainsKey(Key(a.Item))?16:0);
            if(a.Painted==state&&a.Win.IsHandleCreated)return;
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
                    FileIcon(g,new Cell{Box=box,Entry=a.Item});
                }
            });
            a.Painted=state;
        }
        bool PutLoose(ref IntPtr host)
        {
            if(looseOverflow)return false;
            foreach(var a in looseTiles){
                if(!a.Placed||!a.Win.Put(host))return false;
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
            looseDesktop=spot==Spot.Desktop||spot==Spot.Group&&LooseBox(a.At).Contains(at);
            Zone next=stacked||spot!=Spot.Group?null:order.LastOrDefault(z=>LooseGroup(z).Contains(at));
            if(next==dropping)return;
            var prior=dropping;dropping=next;
            if(prior!=null)Paint(prior);
            if(next!=null)Paint(next);
        }
        void EndLoose(bool cancel)
        {
            var a=looseHeld;if(a==null)return;
            looseHeld=null;looseTimer.Stop();
            HideDragPicture();
            var over=dropping;dropping=null;
            if(a.Win.Capture)a.Win.Capture=false;
            a.Win.Cursor=Forms.Cursors.Default;
            if(over!=null)Paint(over);
            if(!cancel&&looseMoved&&over!=null){Collect(a.Item,over.N);return;}
            if(!cancel&&looseMoved&&looseDesktop&&!prefs.Locked){
                var taken=zones.Select(LooseGroup).Where(r=>!r.IsEmpty).ToList();
                taken.AddRange(looseTiles.Where(b=>b!=a).Select(b=>LooseBox(b.At)));
                if(FitsLoose(looseNext,taken)){
                    a.At=looseNext;prefs.Loose[a.Item.Path]=a.At;Save();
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
