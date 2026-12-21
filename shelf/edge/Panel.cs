using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Drawing.Imaging;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        sealed class Cell{
            internal RectangleF Box;
            internal string Kind,Help;
            internal TileEntry Entry;
            internal ResizeSide Side;
            internal int Tab=-1;
            internal bool Highlight {get{return Kind!="head"&&Side==ResizeSide.None;}}
        }
        sealed class Zone{
            internal int N,Page,Pages,Capacity,Count;
            internal float Width,Height;
            internal string Painted;
            internal Layer Win;
            internal List<TileEntry> Items=new List<TileEntry>();
            internal List<Cell> Cells=new List<Cell>();
            internal Cell Hover;
            internal Cell Hit(PointF p){return Cells.LastOrDefault(c=>c.Box.Contains(p));}
            internal void Add(string kind,float x,float y,float w,float h,string tip,TileEntry entry=null){
                Cells.Add(new Cell{Kind=kind,Box=new RectangleF(x,y,w,h),Help=tip,Entry=entry});
            }
            internal void AddGrip(ResizeSide side,RectangleF box){
                Cells.Add(new Cell{Kind="size",Side=side,Box=box,
                    Help=Height==46?"向上或向下拖开分组，左右拖动调宽":"拖动边缘或四角调整大小，按 Esc 取消"});
            }
        }
        readonly Forms.ToolTip hint=new Forms.ToolTip{ShowAlways=true,InitialDelay=550,ReshowDelay=300,AutoPopDelay=6000};
        int Px(double n){return (int)Math.Round(n*scale);}
        void Position(Zone z)
        {
            var p=Box(z);
            var pos=stacked?CompactLocation():
                new Point(screen.Left+Px(p.Left),screen.Top+Px(p.Top));
#if EDGE_PROBE
            pos.X-=screen.Width+Math.Abs(Forms.SystemInformation.VirtualScreen.Left)+500;
#endif
            if(z.Win.Location!=pos)z.Win.Location=pos;
        }
        // Partition only when the desktop or assignments change. A folded
        // panel still has a complete listing for search, drag and disband.
        void GroupItems()
        {
            foreach(var z in zones)z.Items.Clear();
            foreach(var item in inventory.All)
                if(InGroup(item))zones[prefs.Group(item)].Items.Add(item);
            foreach(var z in zones){
                if(z.Items.Count>1)z.Items=z.Items.OrderByDescending(t=>prefs.Star(t))
                    .ThenBy(t=>t.Personal).ThenByDescending(t=>t.Link)
                    .ThenByDescending(t=>t.Folder).ThenBy(t=>t.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
            }
            foreach(var item in SpecialEntries().Reverse())
                if(InGroup(item))zones[prefs.Group(item)].Items.Insert(0,item);
            foreach(var z in zones)z.Count=z.Items.Count;
        }
        void Prepare(Zone z,bool resizing=false)
        {
            var p=Box(z);
            if(markOwner==z)ClearMark();
            if(!resizing){
                z.Win.Text="Rei · "+prefs.Title(z.N);
                hint.SetToolTip(z.Win,null);
            }
            z.Hover=null;z.Cells.Clear();
            z.Width=(float)p.Width;z.Height=Folded(z)?46:(float)p.Height;
            if(stacked){
                z.Width=196;z.Height=43;z.Add("stack",0,0,155,z.Height,"展开全部，恢复之前的布局");
                z.Add("search",155,2,39,39,"搜索所有桌面项目");return;
            }
            float w=z.Width,h=z.Height;
            if(Tabs)PrepareHeader(z);
            else{
            bool compact=p.Collapsed&&prefs.Mode=="focus";
            int tools=compact?57:w<284?134:159;
            z.Add("head",0,0,w-tools-28,45,prefs.Title(z.N)+(p.Collapsed?" · 单击展开":prefs.Locked?" · 已锁定":" · 拖动摆放，双击折叠"));
            z.Add("search",w-tools-28,7,28,31,"搜索文件、软件或分组");
            if(!compact){
                z.Add("layouts",w-tools,7,39,31,"一键排列全部分组");
                z.Add("stack",w-tools+39,7,tools-96,31,"一键收起全部分组");
            }
            z.Add("menu",w-57,6,26,33,"新建分组、设置或退出");
            z.Add("fold",w-31,5,29,35,p.Collapsed?"展开此组":"收起此组");
            }
            if(Folded(z)){
                if(!prefs.Locked)ResizeGeometry.Grips(w,h,true,z.AddGrip);
                return;
            }
            int cols=Math.Max(2,(int)((w-15)/82)),rows=Math.Max(1,(int)((h-82)/72.5));
            // Give long file names the full width available. On the same
            // 4-row panel a fifth column avoids a nearly empty second page.
            if((Tabs||prefs.Mode=="focus")&&cols==4&&rows==4&&w>=350){
                if(z.Count>=9&&z.Count<=12)cols=3;
                if(z.Count>=17&&z.Count<=20)cols=5;
            }
            z.Capacity=rows*cols;z.Pages=Math.Max(1,(z.Items.Count+z.Capacity-1)/z.Capacity);
            z.Page=Math.Min(z.Pages-1,Math.Max(0,z.Page));
            if(z.Pages>1){
                float center=w/2,span=z.Pages>6?27:z.Pages*6+5;
                z.Add("prev",center-span-27,h-29,27,27,"上一页");
                z.Add("next",center+span,h-29,27,27,"下一页");
                if(z.Pages<=6)for(int i=0;i<z.Pages;i++)z.Add("p"+i,center-z.Pages*6+i*12,h-27,12,22,"第 "+(i+1)+" 页");
            }
            float dx=(w-16)/cols,dy=(h-82)/rows;int n=0;
            foreach(var item in z.Items.Skip(z.Page*z.Capacity).Take(z.Capacity)){
                string tip=item.Personal&&!privateShown?"点击临时查看个人资料":item.Path.StartsWith(":")?item.Name:
                    item.Path+(prefs.NativeIcons?"\n拖到桌面移出分组，原文件保留在原位置":"\n拖到空白处单独摆放，拖到其他窗口可复制");
                z.Add("file",8+dx*(n%cols),52+dy*(n/cols),dx,dy,tip,item);n++;
            }
            if(!prefs.Locked)ResizeGeometry.Grips(w,h,false,z.AddGrip);
        }
        void Draw(Zone z)
        {
            Prepare(z);if(!parked&&!test)Paint(z);
            ScheduleIcons();
        }
        static GraphicsPath Rounded(RectangleF r,float radius)
        {
            float d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
            var p=new GraphicsPath();
            p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
            p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();
            return p;
        }
        static void Block(Graphics g,Color color,RectangleF rect,float radius){
            using(var path=Rounded(rect,radius))using(var brush=new SolidBrush(color))g.FillPath(brush,path);
        }
        static Color White(int alpha){return Color.FromArgb(alpha,255,255,255);}
        static void TextAt(Graphics g,string text,RectangleF r,float size,bool bold=false,bool left=false,bool wrap=false,int alpha=255)
        {
            using(var font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var fmt=new StringFormat{Alignment=left?StringAlignment.Near:StringAlignment.Center,LineAlignment=wrap?StringAlignment.Near:StringAlignment.Center,
                Trimming=StringTrimming.EllipsisCharacter,FormatFlags=wrap?StringFormatFlags.LineLimit:StringFormatFlags.NoWrap})
            using(var shade=new SolidBrush(Color.FromArgb(152,0,0,0)))
            using(var ink=new SolidBrush(White(alpha))){
                var below=r;below.Offset(.2f,1);
                g.DrawString(text,font,shade,below,fmt);g.DrawString(text,font,ink,r,fmt);
            }
        }
        static void Stroke(Graphics g,Color color,float thickness,params float[] a){
            using(var p=new Pen(color,thickness){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
                var v=new PointF[a.Length/2];for(int i=0;i<v.Length;i++)v[i]=new PointF(a[2*i],a[2*i+1]);
                g.DrawLines(p,v);
            }
        }
        static void Dot(Graphics g,float x,float y,float r,int a){
            using(var b=new SolidBrush(White(a)))g.FillEllipse(b,x-r,y-r,r*2,r*2);
        }
        static void Mark(Graphics g,float x,float y,int n)
        {
            var color=White(241);
            if(n==0){
                Stroke(g,color,1.5f,x-8,y-6,x-4,y-6,x,y-4,x+4,y-6,x+8,y-6,x+8,y+5,x+4,y+5,x,y+7,x-4,y+5,x-8,y+5,x-8,y-6);
                Stroke(g,color,1.4f,x,y-4,x,y+6);
            }else if(n==1){
                Stroke(g,color,1.5f,x-7,y+7,x-6,y+3,x+4,y-7,x+7,y-4,x-3,y+6,x-7,y+7);
                Stroke(g,color,1.4f,x+1,y+7,x+7,y+7);
            }else if(n==2){
                for(int i=0;i<4;i++){float a=x-7+(i%2)*8.5f,b=y-7+(i/2)*8.5f;
                    using(var path=Rounded(new RectangleF(a,b,5.5f,5.5f),1.3f))using(var pen=new Pen(color,1.35f))g.DrawPath(pen,path);}
            }else if(n==3){
                using(var b=Rounded(new RectangleF(x-8,y-5,16,11),4))using(var pen=new Pen(color,1.5f))g.DrawPath(pen,b);
                Stroke(g,color,1.3f,x-5,y,x-1,y);Stroke(g,color,1.3f,x-3,y-2,x-3,y+2);Dot(g,x+3,y+1,1,250);Dot(g,x+5,y-1,1,250);
            }else{
                Stroke(g,color,1.5f,x-8,y-5,x-2,y-5,x,y-3,x+8,y-3,x+8,y+6,x-8,y+6,x-8,y-5);
            }
        }
        static void Lens(Graphics g,float x,float y)
        {
            using(var pen=new Pen(White(244),1.65f))g.DrawEllipse(pen,x-7,y-7,10.5f,10.5f);
            Stroke(g,White(244),1.8f,x+2.5f,y+2.5f,x+7,y+7);
        }
        string ViewKey(Zone z)
        {
            if(DropHint(z)!=null||highlighted!=null)return null;
            if(stacked)return "compact/"+zones.Count+"/"+prefs.Airy;
            var parts=new System.Text.StringBuilder();
            parts.Append(prefs.Mode).Append('|').Append(Tabs).Append('|').Append(prefs.Surface).Append(prefs.Opacity);
            if(Tabs){
                parts.Append(z.N).Append(hotZone==z);
                foreach(int n in PanelOf(z).Tabs)parts.Append('|').Append(n).Append('/').Append(prefs.Title(n));
            }
            parts.AppendFormat("{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}|{9}",z.Width,z.Height,z.Page,z.Pages,
                z.Count,prefs.Title(z.N),prefs.Original(z.N),prefs.Airy,prefs.Locked,privateShown);
            foreach(var c in z.Cells)if(c.Entry!=null){
                var t=c.Entry;
                parts.Append('\n').Append(t.Path).Append('|').Append(t.Name).Append('|').Append(prefs.Star(t)).Append(icons.ContainsKey(Key(t)));
            }
            return parts.ToString();
        }
        void PaintChanged(Zone z)
        {
            if(z.Painted==null||z.Painted!=ViewKey(z))Paint(z);
        }
        void Paint(Zone z)
        {
            if(parked||test||!IsTabVisible(z)||z.Win.IsDisposed)return;
            string key=ViewKey(z);
            var size=new Size(Math.Max(1,Px(z.Width)),Math.Max(1,Px(z.Height)));
            z.Win.PaintFrame(size,delegate(Bitmap bmp){PaintPage(z,key,bmp);});
            SetPanelGlass(z);
            z.Painted=key;
        }
        Bitmap Render(Zone z)
        {
            var bmp=new Bitmap(Math.Max(1,Px(z.Width)),Math.Max(1,Px(z.Height)),PixelFormat.Format32bppPArgb);
            RenderInto(z,bmp);return bmp;
        }
        void RenderInto(Zone z,Bitmap bmp)
        {
            float w=z.Width,h=z.Height;
            using(var g=Graphics.FromImage(bmp)){
                g.Clear(Color.Transparent);
                g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                var destination=DropHint(z);
                bool target=destination!=null;
                bool clear=Tabs&&prefs.Surface=="clear",mist=Tabs&&prefs.Surface=="mist";
                int tint=target?172:Tabs?Math.Max(1,prefs.Opacity*255/100):prefs.Airy?98:183;
                using(var shape=Rounded(new RectangleF(.6f,.6f,w-1.2f,h-1.2f),h<55?16:18))
                using(var glass=new LinearGradientBrush(new PointF(0,-1),new PointF(0,h+1),
                    mist?Color.FromArgb(tint,65,98,123):Color.FromArgb(tint,30,38,49),
                    mist?Color.FromArgb(tint+12,27,49,66):Color.FromArgb(clear?tint:tint+12,13,23,33)))
                using(var border=new Pen(White(target?248:91),target?2f:.85f)){
                    g.FillPath(glass,shape);g.DrawPath(border,shape);
                }
                if(test&&z.Hover!=null&&drag==null&&z.Hover.Highlight){
                    var box=z.Hover.Box;box.Inflate(-1,-1);
                    Block(g,White(33),box,stacked?15:10);
                }
                if(stacked){
                    Mark(g,23,21,2);TextAt(g,"展开分组",new RectangleF(37,1,77,40),14,true);
                    TextAt(g,zones.Count.ToString(),new RectangleF(112,1,17,40),12);
                    Stroke(g,White(225),1.5f,136,19,141,24,146,19);
                    Stroke(g,White(65),1,155,9,155,34);Lens(g,175,21);return;
                }
                string title=prefs.Title(z.N);
                if(Tabs)DrawHeader(g,z,destination);
                else{
                if(w>=249)Mark(g,21,22,prefs.Original(z.N));
                bool compact=h==46&&prefs.Mode=="focus";
                int tools=compact?57:w<284?134:159;
                float left=w<249?10:36;
                float titleW=Math.Min(w-tools-28-left,Math.Max(32,title.Length*15+4));
                bool count=w-tools-28-left-titleW>=24;
                TextAt(g,title,new RectangleF(left,1,titleW,42),14,true,true);
                if(count)TextAt(g,z.Count.ToString(),new RectangleF(left+titleW,1,24,42),11.5f,false,true,false,218);
                Lens(g,w-tools-14,22);
                if(!compact){
                    Block(g,White(22),new RectangleF(w-tools+1,10,36,25),9);
                    TextAt(g,"布局",new RectangleF(w-tools+1,9,36,26),11.5f);
                    Block(g,White(22),new RectangleF(w-tools+40,10,tools-98,25),9);
                    TextAt(g,w<284?"全收":"全部收起",new RectangleF(w-tools+40,9,tools-98,26),11.5f);
                }
                for(int i=0;i<3;i++)Dot(g,w-49+i*5,22,1.35f,239);
                float d=prefs.Places[z.N].Collapsed?2.3f:-2.3f;
                Stroke(g,White(237),1.55f,w-22,22-d,w-17,22+d,w-12,22-d);
                }
                if(h>46){
                    Stroke(g,White(51),.75f,14,45,w-14,45);
                    foreach(var c in z.Cells){
                        if(c.Entry!=null){
                            if(c.Entry.Path==highlighted){
                                var highlight=c.Box;highlight.Inflate(-1,-1);
                                Block(g,Color.FromArgb(150,30,166,179),highlight,11);
                                using(var edge=Rounded(highlight,11))using(var pen=new Pen(White(245),1.8f))g.DrawPath(pen,edge);
                            }
                            FileIcon(g,c);
                        }
                        if(c.Side==ResizeSide.BottomRight){
                            Stroke(g,White(173),1.3f,w-21,h-10,w-10,h-21);
                            Stroke(g,White(173),1.3f,w-15,h-10,w-10,h-15);
                        }
                        if(c.Kind=="prev"||c.Kind=="next"){
                            int sign=c.Kind=="next"?1:-1;float mid=c.Box.X+13;
                            bool ok=sign>0?z.Page<z.Pages-1:z.Page>0;
                            Stroke(g,White(ok?230:90),1.4f,mid-sign*2,h-20,mid+sign*2,h-16,mid-sign*2,h-12);
                        }
                    }
                    if(z.Pages>6)TextAt(g,(z.Page+1)+" / "+z.Pages,new RectangleF(w/2-26,h-29,52,25),11.8f);
                    else if(z.Pages>1)for(int i=0;i<z.Pages;i++)Dot(g,w/2-z.Pages*6+6+i*12,h-16,i==z.Page?3.2f:2.3f,i==z.Page?248:113);
                    if(z.Count==0&&z.Items.Count==0)TextAt(g,"把文件或文件夹拖到这里",new RectangleF(4,48,w-8,h-75),12.2f);
                }
                if(target&&(!Tabs||h>46)){
                    var box=new RectangleF(5,h/2-17,w-10,34);
                    Block(g,Color.FromArgb(230,35,39,42),box,12);
                    string label=prefs.Title(destination.N);
                    TextAt(g,drag!=null&&drag.Tab>=0?"松开调整标签位置":(dropping!=null?"添加到「":"移到「")+label+"」",box,12.6f,true);
                }
            }
        }
        void FileIcon(Graphics g,Cell cell)
        {
            var item=cell.Entry;var r=cell.Box;float x=r.Left+r.Width/2,y=r.Top+(r.Height-70)/2;
            bool secret=item.Personal&&!privateShown;
            Bitmap image=null;
            if(!secret&&!item.Path.StartsWith(":"))icons.TryGetValue(Key(item),out image);
            if(image!=null)g.DrawImage(image,new RectangleF(x-17,y,34,34));
            else if(secret){
                using(var p=new Pen(White(238),2))g.DrawArc(p,x-6,y+5,12,16,180,180);
                Block(g,White(225),new RectangleF(x-10,y+13,20,15),3);
            }else if(item.Folder){
                Block(g,Color.FromArgb(255,195,83),new RectangleF(x-19,y+4,17,13),3);
                Block(g,Color.FromArgb(255,230,163),new RectangleF(x-19,y+8,38,23),4);
                Block(g,Color.FromArgb(255,198,85),new RectangleF(x-19,y+13,38,19),4);
            }else if(item.Path==":pc"){
                Block(g,White(245),new RectangleF(x-16,y+4,32,22),3);
                Block(g,Color.FromArgb(70,154,213),new RectangleF(x-14,y+6,28,17),1);
                Stroke(g,White(249),2,x,y+24,x,y+30);Stroke(g,White(249),2,x-6,y+30,x+6,y+30);
            }else if(item.Path==":bin"){
                Block(g,White(225),new RectangleF(x-10,y+9,20,22),3);
                Stroke(g,White(235),2,x-12,y+6,x+12,y+6);Stroke(g,White(240),2,x-4,y+3,x+4,y+3);
            }else{
                string ext=Path.GetExtension(item.Name).ToLowerInvariant();
                Color fill=ext==".pdf"||ext==".pptx"?Color.IndianRed:ext==".xlsx"?Color.SeaGreen:Color.SteelBlue;
                Block(g,fill,new RectangleF(x-15,y+1,30,32),6);
                TextAt(g,item.Link?item.Name.Substring(0,1):ext.Length>1?ext.Substring(1).ToUpperInvariant():"•",new RectangleF(x-14,y+1,28,32),item.Link?15:9,true);
            }
            if(!secret&&(prefs.Star(item)>0||item.Path==":papers")){
                Block(g,White(234),new RectangleF(x+19,y+1,5,5),2.5f);
            }
            string name=secret?"个人资料":item.Name;
            TextAt(g,name,new RectangleF(r.X+2,y+36,r.Width-4,34),12,false,false,true);
        }
    }
}
