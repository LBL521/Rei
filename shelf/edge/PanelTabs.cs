using System;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        bool Tabs {get{return prefs.Tabbed&&!prefs.NativeIcons;}}
        TabPanel PanelOf(Zone z){return Tabs?prefs.Panel(z.N):null;}
        Placement Box(Zone z){var p=PanelOf(z);return p==null?prefs.Places[z.N]:p.Box;}
        bool IsTabVisible(Zone z)
        {
            if(stacked)return z.N==0;
            var p=PanelOf(z);return p==null||p.Active==z.N;
        }
        bool Folded(Zone z)
        {
            var p=PanelOf(z);
            return p!=null&&prefs.AutoFold?!p.Peek:Box(z).Collapsed;
        }
        void LimitPanel(Zone z)
        {
            if(!Tabs){prefs.Clamp(z.N,work.Width,work.Height);return;}
            var box=Box(z);
            bool folded=box.Collapsed;
            box.Collapsed=Folded(z);
            Layout.ClampPanel(box,work.Width,work.Height);
            box.Collapsed=folded;
        }
        void EnsurePanels()
        {
            if(!Tabs)return;
            if(prefs.Panels.Sum(p=>p.Tabs.Count)!=prefs.Places.Length) prefs.DefaultPanels(work.Width,work.Height);
            foreach(var panel in prefs.Panels)LimitPanel(zones[panel.Active]);
        }
        void SwitchLayout(bool on,bool reset=false)
        {
            if(prefs.NativeIcons||drag!=null||looseHeld!=null)return;
            stacked=false;privateShown=false;undo=null;
            if(reset)prefs.DefaultPanels(work.Width,work.Height);
            prefs.Tabbed=on;
            foreach(var p in prefs.Panels)p.Peek=false;
            Rebuild(false);Save();
        }
        void SetOpen(Zone z,bool open)
        {
            var p=PanelOf(z);
            if(p==null)return;
            if(!prefs.AutoFold)p.Box.Collapsed=!open;
            else{
                p.Peek=open;
                p.CloseAt=DateTime.UtcNow.AddMilliseconds(1200);
                if(open&&!test)foldDelay.Start();
            }
            LimitPanel(z);
        }
        // Rebind the two live HWNDs rather than create/destroy a form on
        // every tab click. Each logical zone still owns its own page & items.
        void ActivateTab(Zone next,bool expand)
        {
            var p=PanelOf(next);
            if(p==null)return;
            var old=zones[p.Active];
            if(old!=next){
                if(markOwner==old)ClearMark();
                if(!stacked&&old.Win!=null&&next.Win!=null&&!old.Win.IsDisposed&&!next.Win.IsDisposed){
                    var win=next.Win;next.Win=old.Win;old.Win=win;
                    ((Action<Zone>)next.Win.Tag)(next);((Action<Zone>)old.Win.Tag)(old);
                    old.Painted=next.Painted=null;old.Hover=next.Hover=null;
                    old.Cells.Clear();
                }
                p.Active=next.N;
                order.Remove(next);order.Add(next);
            }
            if(expand)SetOpen(next,true);
        }
        readonly Forms.Timer storeDelay=Timer(550),foldDelay=Timer(110),highlightDelay=Timer(2300);
        Zone hotZone;
        DateTime hoverAt;
        string highlighted;
        void InitTabTimers()
        {
            storeDelay.Tick+=delegate{storeDelay.Stop();Save();};
            foldDelay.Tick+=delegate{CheckHover();};
            highlightDelay.Tick+=delegate{
                highlightDelay.Stop();string path=highlighted;highlighted=null;
                foreach(var z in zones)if(IsTabVisible(z)&&z.Cells.Any(c=>c.Entry!=null&&c.Entry.Path==path))Paint(z);
            };
        }
        void DeferSave()
        {
            if(test)return;
            storeDelay.Stop();storeDelay.Start();
        }
        void SelectTab(Zone z,bool expand=true)
        {
            if(!Tabs||stacked||drag!=null||looseHeld!=null||dropping!=null||ended)return;
            var p=PanelOf(z);if(p==null)return;
            bool folded=Folded(z);
            if(p.Active==z.N&&(!expand||!folded))return;
            if(!test&&!folded)WarmPages();
            ActivateTab(z,expand);
            if(hotZone!=null&&PanelOf(hotZone)==p)hotZone=z;
            if(folded!=Folded(z)||dirty||parked||!z.Win.Visible||test)Rebuild(false);
            else Draw(z);
            DeferSave();
        }
        void HoverPanel(Zone z,bool entering)
        {
            if(!Tabs||stacked||!IsTabVisible(z)||parked)return;
            if(entering){
                hotZone=z;hoverAt=DateTime.UtcNow.AddMilliseconds(170);
                if(prefs.AutoFold&&Folded(z))foldDelay.Start();
            }else if(hotZone==z){
                hotZone=null;
                var p=PanelOf(z);
                if(prefs.AutoFold&&p!=null&&p.Peek){p.CloseAt=DateTime.UtcNow.AddMilliseconds(950);foldDelay.Start();}
            }
            if(!Folded(z)&&drag==null)Paint(z);
        }
        void CheckHover()
        {
            if(ended||!Tabs||stacked||parked||!prefs.AutoFold){foldDelay.Stop();return;}
            if(handling||popup!=null||menu!=null&&menu.Visible||drag!=null||dropping!=null||looseHeld!=null||
               Desktop.PrimaryHeld()||searchWindow!=null&&!searchWindow.IsDisposed)return;
            var at=Pointer();var now=DateTime.UtcNow;bool changed=false,pending=false;
            foreach(var p in prefs.Panels){
                var z=zones[p.Active];
                bool inside=hotZone==z&&LooseGroup(z).Contains(at);
                if(inside&&!p.Peek&&hoverAt!=DateTime.MaxValue){
                    if(hoverAt>now)pending=true;
                    else {SetOpen(z,true);changed=true;}
                }else if(!inside&&p.Peek){
                    if(p.CloseAt>now)pending=true;
                    else {SetOpen(z,false);changed=true;}
                }
            }
            if(changed)Rebuild(false);
            if(!pending)foldDelay.Stop();
        }
        void TogglePanel(Zone z)
        {
            if(!IsTabVisible(z))ActivateTab(z,false);
            bool open=Folded(z);
            SetOpen(z,open);
            if(!open){hoverAt=DateTime.MaxValue;privateShown=false;}
            order.Remove(z);order.Add(z);
            Rebuild(false);DeferSave();
        }
        void Wheel(Zone z,Forms.MouseEventArgs e)
        {
            if(stacked||drag!=null||e.Delta==0||handling)return;
            int dir=e.Delta>0?-1:1;
            var p=PanelOf(z);
            if(p==null||p.Tabs.Count==1||(Forms.Control.ModifierKeys&Forms.Keys.Shift)!=0){Flip(z,dir);return;}
            int index=(p.Tabs.IndexOf(z.N)+dir+p.Tabs.Count)%p.Tabs.Count;
            SelectTab(zones[p.Tabs[index]]);
        }
        Zone TabAt(Zone host,PointF at)
        {
            if(!Tabs||host==null||stacked)return host;
            var rect=LooseGroup(host);
            var cell=host.Hit(new PointF(at.X-rect.Left,at.Y-rect.Top));
            return cell!=null&&cell.Tab>=0?zones[cell.Tab]:host;
        }
        Zone GroupAt(PointF at)
        {
            return TabAt(order.LastOrDefault(q=>IsTabVisible(q)&&LooseGroup(q).Contains(at)),at);
        }
        Zone ActiveHost(Zone z)
        {
            if(z==null)return null;
            var p=PanelOf(z);return p==null?z:zones[p.Active];
        }
        void PaintTarget(Zone z){if(z!=null)Paint(ActiveHost(z));}
        Zone DropHint(Zone z)
        {
            var target=dropping??(drag==null?null:drag.Over);
            return ActiveHost(target)==z?target:null;
        }
        void MoveTabPreview(Motion m,PointF at)
        {
            if(test)return;
            var position=LooseLocation(new PointF(at.X+12,at.Y+16));
            if(dragPicture!=null){dragPicture.Location=position;return;}
            dragPicture=new Layer("Rei · 移动标签"){AllowDrop=false,PassPointer=true,Location=position};
            dragPicture.PaintFrame(new Size(Px(148),Px(36)),delegate(Bitmap surface){
                using(var g=Graphics.FromImage(surface)){
                    g.Clear(Color.Transparent);g.ScaleTransform(scale,scale);
                    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    var b=new RectangleF(0,0,148,36);
                    Block(g,Color.FromArgb(228,35,61,78),b,12);
                    TextAt(g,prefs.Title(m.Tab),b,12.5f,true);
                }
            });
            var top=looseTiles.LastOrDefault(l=>l.Win.Visible);
            dragPicture.Put(top==null?order.Last(IsTabVisible).Win.Handle:top.Win.Handle);
        }
        void FinishTab(Motion m,bool cancel)
        {
            if(m.Moving||cancel){PaintChanged(m.Source);PaintTarget(m.Over);}
            if(cancel)return;
            var z=zones[m.Tab];
            if(!m.Moving){SelectTab(z);return;}
            if(prefs.Locked)return;
            MoveTab(z,m.Over,m.End,m.DesktopDrop);
        }
        void MoveTab(Zone z,Zone target,PointF at,bool detach)
        {
            var src=PanelOf(z);
            if(src==null||prefs.Locked||target==z||target==null&&!detach)return;
            var dest=PanelOf(target??z);
            int old=src.Tabs.IndexOf(z.N);
            if(old<0)return;
            var previous=prefs.Panels.Select(p=>p.Copy()).ToArray();
            if(target==null){
                var b=src.Box.Copy();b.Left=at.X-b.Width*.5;b.Top=at.Y-22;
                b.Collapsed=false;Layout.ClampPanel(b,work.Width,work.Height);
                if(src.Tabs.Count==1){src.Box=b;dest=src;}
                else{dest=new TabPanel{Box=b};prefs.Panels.Add(dest);}
            }
            if(src==dest&&target!=null){
                int index=dest.Tabs.IndexOf(target.N);
                src.Tabs.RemoveAt(old);dest.Tabs.Insert(index,z.N);
            }else if(src!=dest){
                src.Tabs.RemoveAt(old);
                if(src.Tabs.Count==0)prefs.Panels.Remove(src);
                else if(src.Active==z.N)src.Active=src.Tabs[Math.Min(old,src.Tabs.Count-1)];
                int index=target==null?0:dest.Tabs.IndexOf(target.N)+1;
                dest.Tabs.Insert(index,z.N);
            }
            dest.Active=z.N;SetOpen(z,true);
            if(looseTiles.Count>0&&!CanPlaceLoose()){
                prefs.Panels.Clear();prefs.Panels.AddRange(previous);
                Alert("这个位置放不下分组和独立图标，已恢复原布局。");return;
            }
            order.Remove(z);order.Add(z);hotZone=null;
            undo=delegate{prefs.Panels.Clear();prefs.Panels.AddRange(previous);Rebuild(false);Save();};
            Rebuild(false);Save();
        }
        bool CanPlaceLoose()
        {
            var points=looseTiles.Select(a=>a.At).ToArray();
            var shown=looseTiles.Select(a=>a.Placed).ToArray();
            if(ArrangeLoose())return true;
            for(int i=0;i<points.Length;i++){looseTiles[i].At=points[i];looseTiles[i].Placed=shown[i];}
            return false;
        }
        void RevealOnDesktop(TileEntry item)
        {
            if(item==null||ended)return;
            if(!test&&(!enabled||parked)){
                if(!enabled)Visible(true);
                if(parked){Alert("请先双击桌面空白处显示图标，再试一次。");return;}
            }
            if(!InGroup(item)){
                var a=looseTiles.FirstOrDefault(l=>l.Item.Path==item.Path);
                if(a!=null)Pick(a);
                else if(!test){
                    if(item.Path.StartsWith(":")){Alert("这个系统图标由 Windows 管理。");return;}
                    try{if(item.External)ExternalItems.Open(item,true);else ShellItems.Reveal(item.Path);}
                    catch(Exception){Alert("无法定位此项目，请刷新后重试。");}
                }
                return;
            }
            stacked=false;
            var z=zones[prefs.Group(item)];
            int index=z.Items.FindIndex(t=>t.Path==item.Path);
            if(index<0){Alert("该项目已变化，请刷新搜索。");return;}
            Unfold(z);
            highlighted=item.Path;Rebuild(false);
            if(z.Capacity>0){z.Page=index/z.Capacity;Draw(z);}
            var panel=PanelOf(z);
            if(panel!=null&&prefs.AutoFold)panel.CloseAt=DateTime.UtcNow.AddSeconds(3.5);
            if(!test){highlightDelay.Stop();highlightDelay.Start();}
            DeferSave();
        }
    }
}
