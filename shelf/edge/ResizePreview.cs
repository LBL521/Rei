using System;
using System.Drawing;
using System.Drawing.Imaging;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        static Forms.Cursor ResizeCursor(ResizeSide side)
        {
            switch(side){
                case ResizeSide.Left:case ResizeSide.Right:return Forms.Cursors.SizeWE;
                case ResizeSide.Top:case ResizeSide.Bottom:return Forms.Cursors.SizeNS;
                case ResizeSide.TopRight:case ResizeSide.BottomLeft:return Forms.Cursors.SizeNESW;
                default:return Forms.Cursors.SizeNWSE;
            }
        }
        void PreviewResize(Motion m,RectangleF next,bool folded)
        {
            var z=m.Source;var p=Box(z);
            if(p.Width==next.Width&&p.Height==next.Height&&p.Left==next.Left&&p.Top==next.Top&&p.Collapsed==folded)return;
            p.Left=next.Left;p.Top=next.Top;p.Width=next.Width;p.Height=next.Height;p.Collapsed=folded;
            if(Tabs&&prefs.AutoFold)SetOpen(z,!folded);
            // Live reflow for regular windows. On a large high-DPI surface use
            // four narrow edges until release instead of two full-sized pixel
            // buffers for every frame. Never retain the outline between drags.
            int width=Px(p.Width),height=Px(p.Collapsed?46:p.Height);
            if(!test&&(m.Outline!=null||(long)width*height>1250000)){
                var at=LooseLocation(next.Location);
                int line=Math.Max(3,Px(2));
                if(m.Outline==null)m.Outline=new Layer[4];
                DrawEdge(m,0,new Rectangle(at.X,at.Y,width,line));
                DrawEdge(m,1,new Rectangle(at.X,at.Y+height-line,width,line));
                DrawEdge(m,2,new Rectangle(at.X,at.Y+line,line,height-2*line));
                DrawEdge(m,3,new Rectangle(at.X+width-line,at.Y+line,line,height-2*line));
            }else{
                Position(z);z.Page=m.Page;Prepare(z,true);Paint(z);
            }
        }
        static void DrawEdge(Motion m,int index,Rectangle bounds)
        {
            var pane=m.Outline[index];
            if(pane==null)pane=m.Outline[index]=new Layer("Rei · 调整大小"){
                AllowDrop=false,PassPointer=true
            };
            if(pane.Location!=bounds.Location)pane.Location=bounds.Location;
            if(pane.Size!=bounds.Size||!pane.Visible){
                using(var pixels=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppPArgb)){
                    using(var g=Graphics.FromImage(pixels)){
                        g.Clear(Color.FromArgb(225,242,255,253));
                        using(var pen=new Pen(Color.FromArgb(168,22,63,66)))
                            g.DrawRectangle(pen,0,0,bounds.Width-1,bounds.Height-1);
                    }
                    pane.Present(pixels);
                }
            }
            if(!pane.Visible)pane.Put(m.Source.Win.Handle);
        }
        static void ClearOutline(Motion m)
        {
            if(m.Outline==null)return;
            foreach(var pane in m.Outline)if(pane!=null)pane.Dispose();
            m.Outline=null;
        }
    }
}
