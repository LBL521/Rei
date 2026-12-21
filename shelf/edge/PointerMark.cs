using System;
using System.Drawing;
using System.Linq;
using System.Drawing.Drawing2D;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        // One click-through surface follows the cell under the pointer. Its
        // pixels are independent of the panel bitmap and can be reused.
        Layer markLayer;
        Zone markOwner;
        bool markSlot;
        Size markSize;
        void ClearMark()
        {
            markOwner=null;
            if(markLayer!=null)markLayer.Park();
        }
        void MarkCell(Zone z,Cell c)
        {
            if(c==null||!c.Highlight||drag!=null||looseHeld!=null||dropping!=null||!IsTabVisible(z)){
                if(markOwner==z)ClearMark();
                return;
            }
            if(!z.Win.Visible||z.Win.IsDisposed)return;
            var b=c.Box;b.Inflate(-1,-1);
            MarkRect(z,new Point(z.Win.Left+Px(b.Left),z.Win.Top+Px(b.Top)),b.Size,z.Win.Handle);
        }
        void MarkGrid(PointF cell)
        {
            if(test||parked||prefs.NativeIcons)return;
            var top=looseTiles.LastOrDefault(t=>t.Win.Visible);
            var panel=order.LastOrDefault(z=>IsTabVisible(z)&&z.Win.Visible);
            if(top==null&&panel==null)return;
            MarkRect(null,LooseLocation(cell),new SizeF(LooseSize,LooseSize),
                top==null?panel.Win.Handle:top.Win.Handle);
        }
        void MarkRect(Zone z,Point pos,SizeF logical,IntPtr anchor)
        {
            if(test||ended||parked||fadeTarget==0)return;
            bool slot=z==null;
            var size=new Size(Math.Max(1,Px(logical.Width)),Math.Max(1,Px(logical.Height)));
            try{
                if(markLayer==null||markLayer.IsDisposed){
                    markLayer=new Layer("Rei · 指针提示"){AllowDrop=false,PassPointer=true};
                    markSize=Size.Empty;
                }
                bool paint=markSize!=size||markSlot!=slot||!markLayer.IsHandleCreated;
                if(!paint&&markLayer.Visible&&markLayer.Location==pos&&markOwner==z)return;
                if(markLayer.Location!=pos)markLayer.Location=pos;
                if(paint){
                    markLayer.PaintFrame(size,delegate(Bitmap frame){
                        using(var g=Graphics.FromImage(frame)){
                            g.Clear(Color.Transparent);g.ScaleTransform(scale,scale);
                            g.SmoothingMode=SmoothingMode.AntiAlias;
                            var b=new RectangleF(1,1,logical.Width-2,logical.Height-2);
                            Block(g,slot?Color.FromArgb(65,82,184,220):White(34),b,9);
                            if(slot){
                                using(var shape=Rounded(b,9))
                                using(var line=new Pen(Color.FromArgb(221,197,239,255),1.5f))g.DrawPath(line,shape);
                            }
                        }
                    });
                    markSize=size;markSlot=slot;
                }
                if(!markLayer.Put(anchor)){ClearMark();return;}
                markOwner=z;
            }catch(System.ComponentModel.Win32Exception){
                markLayer.Dispose();markLayer=null;markOwner=null;
            }
        }
        bool OnOtherTile(PointF at)
        {
            if(prefs.NativeIcons)return false;
            foreach(var a in looseTiles)if(a.Placed&&LooseBox(a.At).Contains(at))return true;
            return false;
        }
    }
}
