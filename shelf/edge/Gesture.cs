using System;
using System.Drawing;
using System.Linq;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        sealed class Motion{
            internal Zone Source,Over;
            internal TileEntry Entry;
            internal PointF Start,End;
            internal bool DesktopDrop,Exporting;
            internal RectangleF Rect;
            internal int Page,Tab=-1;
            internal ResizeSide Side;
            internal bool Resize {get{return Side!=ResizeSide.None;}}
            internal bool Moving,Collapsed;
            internal Layer[] Outline;
        }
        Motion drag;
        Cell pressed;
        Zone dropping;
        readonly Forms.Timer moving=Timer(15);
        Zone MakeZone(int i,Zone existing=null)
        {
            var z=existing??new Zone{N=i};
            if(existing!=null)RetireLayer(z.Win);
            var win=z.Win=new Layer("Rei · "+prefs.Title(i));
            win.Tag=(Action<Zone>)delegate(Zone next){z=next;i=next.N;};
            z.Painted=null;z.Hover=null;
            win.HandleDestroyed+=delegate{z.Painted=null;};
            win.Disposed+=delegate{if(drag!=null&&drag.Source==z)ClearOutline(drag);};
            win.MouseWheel+=delegate(object s,Forms.MouseEventArgs e){Wheel(z,e);};
            win.MouseEnter+=delegate{HoverPanel(z,true);};
            win.MouseLeave+=delegate{if(drag==null)Hover(z,null);HoverPanel(z,false);};
            win.MouseMove+=delegate(object s,Forms.MouseEventArgs e){
                if(drag==null)Hover(z,z.Hit(new PointF(e.X/scale,e.Y/scale)));
                else if(drag.Source==z&&!drag.Exporting&&!drag.Resize&&win.Capture&&Desktop.PrimaryHeld())Track(Pointer());
            };
            win.MouseDown+=delegate(object s,Forms.MouseEventArgs e){
                if(handling||drag!=null||ended||e.Button!=Forms.MouseButtons.Left)return;
                var c=z.Hit(new PointF(e.X/scale,e.Y/scale));
                pressed=null;
                if(c==null)return;
                if(c.Tab>=0){
                    if(prefs.Locked){pressed=c;return;}
                    BeginMotion(z,null,false,Pointer());drag.Tab=c.Tab;win.Capture=true;moving.Start();return;
                }
                if(c.Kind=="head"&&e.Clicks>=2){Toggle(z);return;}
                if(c.Entry!=null||((c.Kind=="head"||c.Kind=="size")&&!prefs.Locked)){
                    BeginMotion(z,c.Entry,c.Side,Pointer());
                    win.Capture=true;moving.Start();
                }else pressed=c;
            };
            win.MouseCaptureChanged+=delegate{if(drag!=null&&!drag.Exporting&&drag.Source==z&&!win.Capture)Finish(true);};
            win.MouseUp+=delegate(object s,Forms.MouseEventArgs e){
                if(drag!=null){
                    if(!drag.Exporting&&e.Button==Forms.MouseButtons.Left){Track(Pointer());Finish(Desktop.EscapeHeld());}
                    return;
                }
                var c=z.Hit(new PointF(e.X/scale,e.Y/scale));
                if(e.Button==Forms.MouseButtons.Right){
                    var t=c==null?null:c.Entry;
                    if(t==null){
                        if(c!=null&&c.Tab>=0){var tab=zones[c.Tab];SelectTab(tab,false);Menu(tab,null);}
                        else Menu(z,null);
                    }else FileMenu(t);return;
                }
                var button=pressed;pressed=null;
                if(c==null||button!=c||e.Button!=Forms.MouseButtons.Left||handling)return;
                if(c.Tab>=0)SelectTab(zones[c.Tab]);
                else if(c.Kind=="moreTabs")MoreTabs(z);
                else if(c.Kind=="stack")Stack();
                else if(c.Kind=="search")Post(ShowSearch);
                else if(c.Kind=="layouts")Menu(z,null,true);
                else if(c.Kind=="fold"||c.Kind=="head"&&prefs.Locked&&Folded(z))Toggle(z);
                else if(c.Kind=="menu")Menu(z,null);
                else if(c.Kind=="prev")Flip(z,-1);
                else if(c.Kind=="next")Flip(z,1);
                else if(c.Kind.StartsWith("p"))Flip(z,Int32.Parse(c.Kind.Substring(1))-z.Page);
            };
            win.DragEnter+=delegate(object sender,Forms.DragEventArgs e){Over(z,e);};
            win.DragOver+=delegate(object sender,Forms.DragEventArgs e){Over(z,e);};
            win.DragLeave+=delegate{if(ActiveHost(dropping)==z){dropping=null;Paint(z);}};
            win.DragDrop+=delegate(object sender,Forms.DragEventArgs e){Drop(z,e);};
            return z;
        }
        void Hover(Zone z,Cell c){
            if(c==z.Hover)return;
            bool redraw=z.Hover!=null&&z.Hover.Highlight||c!=null&&c.Highlight;
            z.Hover=c;
            hint.SetToolTip(z.Win,c==null?null:c.Help);
            z.Win.Cursor=c==null?Forms.Cursors.Default:c.Kind=="size"?ResizeCursor(c.Side):
                c.Kind=="head"&&!prefs.Locked?Forms.Cursors.SizeAll:Forms.Cursors.Hand;
            if(redraw)MarkCell(z,c);
        }
        static Forms.DragDropEffects Effect(Forms.DragEventArgs e)
        {
            try{
                if(e.Data==null||!e.Data.GetDataPresent(Forms.DataFormats.FileDrop,false))return Forms.DragDropEffects.None;
                if((e.AllowedEffect&Forms.DragDropEffects.Link)!=0)return Forms.DragDropEffects.Link;
                if((e.AllowedEffect&Forms.DragDropEffects.Copy)!=0)return Forms.DragDropEffects.Copy;
            }catch(Exception){}
            return Forms.DragDropEffects.None;
        }
        void Over(Zone z,Forms.DragEventArgs e){
            e.Effect=stacked||drag!=null||looseHeld!=null?Forms.DragDropEffects.None:Effect(e);
            if(e.Effect==Forms.DragDropEffects.None)return;
            var next=TabAt(z,Pointer());
            if(dropping==next)return;
            ClearMark();var prior=dropping;dropping=next;
            if(ActiveHost(prior)!=z)PaintTarget(prior);Paint(z);
        }
        void Drop(Zone z,Forms.DragEventArgs e){
            var effect=Effect(e);e.Effect=Forms.DragDropEffects.None;dropping=null;
            try{
                if(stacked||drag!=null||looseHeld!=null||effect==Forms.DragDropEffects.None)return;
                var files=e.Data.GetData(Forms.DataFormats.FileDrop,false) as string[];
                if(files==null)return;
                z=TabAt(z,Pointer());
                int added=prefs.Import(inventory,files,z.N);
                if(added==0){Alert("没有可添加的本地文件或文件夹。");return;}
                // Never signal Move: the source must keep its original files.
                e.Effect=effect;undo=null;z.Page=0;
                Unfold(z);OptionsChanged();
                if(added<files.Length)Alert("已添加 "+added+" 个入口，跳过重复或不可用项目。");
            }catch(Exception){Alert("无法添加这个项目，原文件保留在原处。");}
            finally{if(e.Effect==Forms.DragDropEffects.None)PaintTarget(z);}
        }
        void ContinueDrag(object sender,EventArgs e)
        {
            if(drag==null){moving.Stop();return;}
            if(Desktop.EscapeHeld()||ended||!enabled){Finish(true);return;}
            Track(Pointer());
            if(!Desktop.PrimaryHeld())Finish(false);
        }
        void Flip(Zone z,int delta)
        {
            if(Folded(z)||drag!=null||stacked)return;
            int page=Math.Min(z.Pages-1,Math.Max(0,z.Page+delta));
            if(z.Page!=page){z.Page=page;Draw(z);if(Tabs)DeferSave();}
        }
        void Toggle(Zone z)
        {
            if(Tabs){TogglePanel(z);return;}
            var p=Box(z);p.Collapsed=!p.Collapsed;
            privateShown=false;
            if(order.Last()!=z){order.Remove(z);order.Add(z);}
            if(!p.Collapsed)FocusLayout(z.N);
            else if(prefs.NativeIcons&&prefs.Mode=="right"&&geometryKnown)PlaceNativeColumn(-1);
            else if(prefs.Mode=="focus"){
                foreach(var q in prefs.Places)
                    if(q.Left==p.Left&&q.Top>p.Top)q.Top-=p.Height-46;
            }
            prefs.Clamp(z.N,work.Width,work.Height);Rebuild(false);Save();
        }
        PointF Pointer()
        {
            var xy=Forms.Cursor.Position;
            return new PointF((xy.X-screen.Left)/scale,(xy.Y-screen.Top)/scale);
        }
        void BeginMotion(Zone z,TileEntry entry,bool resize,PointF start)
        {
            BeginMotion(z,entry,resize?ResizeSide.BottomRight:ResizeSide.None,start);
        }
        void BeginMotion(Zone z,TileEntry entry,ResizeSide side,PointF start)
        {
            ClearMark();
            if(entry==null)BringForward(z);
            var p=Box(z);
            drag=new Motion{Start=start,Source=z,Entry=entry,Side=side,Page=z.Page,Collapsed=Folded(z),
                Rect=new RectangleF((float)p.Left,(float)p.Top,(float)p.Width,(float)p.Height)};
            moving.Interval=15;
            if(drag.Resize){
                z.Win.Cursor=ResizeCursor(side);hint.SetToolTip(z.Win,null);
            }
        }
        static double Snap(double value,double max)
        {
            if(Math.Abs(value-22)<6)return 22;
            if(Math.Abs(value-(max-22))<6)return max-22;
            return Math.Round(value);
        }
        void Track(PointF now)
        {
            var m=drag;
            float dx=now.X-m.Start.X,dy=now.Y-m.Start.Y;
            if(m.Resize){
                if((m.Side&(ResizeSide.Left|ResizeSide.Right))==0)dx=0;
                if((m.Side&(ResizeSide.Top|ResizeSide.Bottom))==0)dy=0;
            }
            if(!m.Moving && Math.Max(Math.Abs(dx),Math.Abs(dy))<(m.Resize?2:4))return;
            m.Moving=true;
            var z=m.Source;var p=Box(z);
            if(m.Tab>=0){
                z.Win.Cursor=Forms.Cursors.SizeAll;
                var target=GroupAt(now);
                var old=m.Over;m.Over=target;m.End=now;
                m.DesktopDrop=target==null&&work.Contains(now)&&(test||PointTarget(now)==Spot.Desktop);
                if(old!=target){PaintTarget(old);PaintTarget(target);}
                MoveTabPreview(m,now);
                return;
            }
            if(m.Entry!=null){
                if(m.Entry.Personal&&!privateShown)return;
                z.Win.Cursor=Forms.Cursors.SizeAll;
                var spot=PointTarget(now);Aim(m,now,spot);
                if(spot==Spot.Other&&!m.Entry.Path.StartsWith(":"))Export(m);else if(drag==m)MovePicture(m.Entry);
                return;
            }
            if(m.Resize){
                bool folded=false;
                var bounds=m.Collapsed?ResizeGeometry.FromHeader(m.Rect,m.Side,dx,dy,work.Size,out folded):
                    ResizeGeometry.Adjust(m.Rect,m.Side,dx,dy,work.Size);
                PreviewResize(m,bounds,folded);
            }else{
                p.Left=Snap(m.Rect.Left+dx,work.Width-p.Width);
                p.Top=Snap(m.Rect.Top+dy,work.Height-(Folded(z)?46:p.Height));
                LimitPanel(z);Position(z);
            }
        }
        void Finish(bool cancel)
        {
            Motion m=drag;if(m==null)return;drag=null;moving.Stop();
            HideDragPicture();ClearOutline(m);
            var z=m.Source;var p=Box(z);
            if(z.Win.Capture)z.Win.Capture=false;
            z.Win.Cursor=Forms.Cursors.Default;z.Hover=null;
            if(m.Tab>=0){FinishTab(m,cancel);return;}
            PaintTarget(m.Over);
            bool changed=p.Left!=m.Rect.X||p.Top!=m.Rect.Y||p.Width!=m.Rect.Width||p.Height!=m.Rect.Height||Folded(z)!=m.Collapsed;
            if(!cancel&&changed&&m.Moving&&m.Entry==null&&prefs.NativeIcons){
                if(!FitNativePanel(z.N)){
                    cancel=true;
                    Alert("这个尺寸会盖住桌面图标或其他分组，已保留原位置。");
                }else Position(z);
            }
            if(!cancel&&changed&&m.Moving&&m.Entry==null&&!test&&looseTiles.Count>0){
                if(!CanPlaceLoose()){
                    cancel=true;
                    Alert("请为桌面上的独立图标保留一些空位，本次调整已撤销。");
                }
            }
            if(cancel){
                p.Left=m.Rect.X;p.Top=m.Rect.Y;p.Width=m.Rect.Width;p.Height=m.Rect.Height;
                if(Tabs&&prefs.AutoFold)SetOpen(z,!m.Collapsed);else p.Collapsed=m.Collapsed;
                z.Page=m.Page;
                Position(z);Draw(z);return;
            }
            if(m.Entry!=null){
                PaintChanged(z);
                if(!m.Moving)Act(m.Entry,false);
                else if(m.Over!=null)Change(m.Entry,m.Over.N,prefs.Star(m.Entry));
                else if(m.DesktopDrop){
                    if(prefs.NativeIcons&&m.Entry.External)RemoveExternal(m.Entry);
                    else PutOnDesktop(m.Entry,m.End);
                }
            }else if(m.Moving){
                if(m.Resize){
                    Position(z);z.Page=m.Page;Prepare(z,true);PaintChanged(z);ScheduleIcons();
                }
                if(changed){
                    undo=null;if(!Tabs){prefs.AutoSpace=false;prefs.Mode="free";}Save();
                    if(!test)DrawLoose();
                }
            }else if(!m.Resize&&Folded(z))Toggle(z);
        }
    }
}
