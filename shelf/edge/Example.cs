using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        // Test-only artwork. None of the names, file paths or icons come from
        // the live desktop. The panel layout and renderer are the production ones.
        static Bitmap SampleArtwork(string name)
        {
            var icon=new Bitmap(68,68,PixelFormat.Format32bppPArgb);
            string label=null;
            int rgb;
            switch(name){
                case ".docx":rgb=0x2865BD;label="W";break;
                case ".xlsx":rgb=0x23835A;label="X";break;
                case ".pptx":rgb=0xD55D3D;label="P";break;
                case ".pdf":rgb=0xDB5550;label="PDF";break;
                case "浏览器":rgb=0x268BD1;break;
                case "编辑器":rgb=0x4755AA;break;
                case "搜索":rgb=0x21857D;break;
                case "笔记":rgb=0xD38934;break;
                case "日历":rgb=0xDD5F58;break;
                case "邮件":rgb=0x3976CB;break;
                case "文献库":rgb=0x477C72;break;
                case "对话":rgb=0x349F6A;break;
                case "网盘":rgb=0x2B92B6;break;
                case "音乐":rgb=0xD4426C;break;
                case "视频":rgb=0x2C8DA4;break;
                case "游戏":rgb=0x7057AF;break;
                case "相册":rgb=0x418C68;break;
                case "直播":rgb=0xD96888;break;
                default:rgb=0x687BC4;break;
            }
            var color=Color.FromArgb(unchecked((int)0xff000000)|rgb);
            using(var g=Graphics.FromImage(icon))
            using(var pen=new Pen(Color.White,1.75f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
                g.ScaleTransform(2,2);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                if(label!=null){
                    Block(g,White(248),new RectangleF(6,1,25,32),3);
                    Stroke(g,Color.FromArgb(130,color),1.7f,11,6,25,6);
                    Stroke(g,Color.FromArgb(130,color),1.7f,11,10,21,10);
                    var cover=new RectangleF(1,12,24,18);
                    Block(g,color,cover,3);
                    TextAt(g,label,cover,label=="PDF"?9:12,true);
                    return icon;
                }
                using(var path=Rounded(new RectangleF(.5f,.5f,33,33),9))
                using(var paint=new LinearGradientBrush(new Point(0,0),new Point(12,34),
                    Color.FromArgb(color.R+24,color.G+23,color.B+22),color))
                    g.FillPath(paint,path);
                switch(name){
                    case "浏览器":
                        g.DrawEllipse(pen,7,7,20,20);g.DrawEllipse(pen,13,7,8,20);g.DrawLine(pen,7,17,27,17);break;
                    case "编辑器":
                        Stroke(g,Color.White,1.8f,12,11,6,17,12,23);
                        Stroke(g,Color.White,1.8f,22,11,28,17,22,23);
                        g.DrawLine(pen,19,8,15,26);break;
                    case "搜索":
                        g.DrawEllipse(pen,7,7,15,15);g.DrawLine(pen,20,20,27,27);break;
                    case "笔记":Mark(g,17,17,1);break;
                    case "日历":
                        g.DrawRectangle(pen,8,9,18,17);g.DrawLine(pen,8,14,26,14);
                        g.DrawLine(pen,12,7,12,11);g.DrawLine(pen,22,7,22,11);
                        for(int i=0;i<3;i++)Dot(g,12+5*i,19,1.2f,242);break;
                    case "邮件":
                        g.DrawRectangle(pen,7,10,20,14);
                        Stroke(g,Color.White,1.65f,7,10,17,18,27,10);break;
                    case "文献库":Mark(g,17,17,0);break;
                    case "对话":
                        g.DrawEllipse(pen,7,8,20,17);g.DrawLine(pen,11,23,9,26);
                        for(int i=0;i<3;i++)Dot(g,12+5*i,16.5f,1.1f,255);break;
                    case "网盘":
                        g.DrawArc(pen,6,14,11,11,90,185);g.DrawArc(pen,11,9,14,14,190,165);
                        g.DrawArc(pen,18,15,10,10,290,160);g.DrawLine(pen,12,25,23,25);break;
                    case "音乐":
                        Stroke(g,Color.White,1.9f,13,23,13,11,24,8,24,20);
                        g.FillEllipse(Brushes.White,7,20,7,6);g.FillEllipse(Brushes.White,18,17,7,6);break;
                    case "视频":
                        g.DrawEllipse(pen,7,7,20,20);
                        g.FillPolygon(Brushes.White,new[]{new Point(14,12),new Point(22,17),new Point(14,22)});break;
                    case "游戏":Mark(g,17,17,3);break;
                    case "相册":
                        g.DrawRectangle(pen,7,9,20,16);Dot(g,21,14,1.6f,255);
                        Stroke(g,Color.White,1.7f,7,22,14,15,20,21,23,18,27,22);break;
                    case "直播":
                        using(var r=Rounded(new RectangleF(7,11,20,15),4))g.DrawPath(pen,r);
                        Stroke(g,Color.White,1.75f,13,7,17,11,21,7);
                        g.DrawLine(pen,13,17,13,20);g.DrawLine(pen,21,17,21,20);break;
                    default:
                        using(var r=Rounded(new RectangleF(8,8,18,18),4))g.DrawPath(pen,r);
                        for(int i=0;i<3;i++)Dot(g,12+i*5,12+i*5,1.6f,255);break;
                }
            }
            return icon;
        }

        void Example()
        {
            if(!test)throw new InvalidOperationException();
            ClearIcons();
            stacked=privateShown=false;dropping=null;drag=null;
            scale=2;screen=new Rectangle(0,0,2880,1524);work=new RectangleF(0,0,1440,762);
            prefs.Labels.Clear();prefs.Places=new Placement[5];
            prefs.Airy=true;prefs.ManualOnly=prefs.Locked=false;
            prefs.Arrange(work.Width,work.Height,true);
            prefs.Standalone.Clear();
            inventory=new Inventory();papers="example";
            string[][] groups={
                new[]{"课程作业","开题报告","提纲.docx","汇报.pptx","数据.xlsx","文献.pdf","笔记.docx","期末复习","问卷.xlsx","阅读清单"},
                new[]{"拍摄素材","剪辑工程","插画","作品集.pdf","脚本.docx","方案.pptx"},
                new[]{"浏览器","编辑器","搜索","笔记","日历","邮件","文献库","对话","网盘","时钟","工具箱"},
                new[]{"音乐","视频","游戏","相册","直播","桌游"},
                new[]{"暂存","附件","备份","下载记录.xlsx"}
            };
            for(int i=0;i<groups.Length;i++)foreach(string name in groups[i]){
                bool app=i==2 || i==3;
                var item=new TileEntry{Name=name,Group=i,Folder=!app&&!Path.HasExtension(name),Link=app,
                    Path="sample/"+i+"/"+name+(app?".lnk":"")};
                inventory.All.Add(item);
                if(!item.Folder && !icons.ContainsKey(Key(item)))
                    icons[Key(item)]=SampleArtwork(app?name:Path.GetExtension(name));
            }
            foreach(var z in zones)z.Page=0;
            Rebuild();
            Directory.CreateDirectory(TestRoot);
            string backdrop=Path.Combine(TestRoot,"scene.png");
            using(var contact=new Bitmap(1440,922,PixelFormat.Format24bppRgb))
            using(var canvas=Graphics.FromImage(contact)){
            canvas.Clear(Color.FromArgb(23,27,32));
            canvas.InterpolationMode=InterpolationMode.HighQualityBicubic;
            canvas.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            for(int k=0;k<4;k++){
            prefs.Mode=Modes[k];Presets.Apply(prefs,prefs.Mode,1440,762);Rebuild();
            using(var stage=new Bitmap(Px(1440),Px(810),PixelFormat.Format32bppPArgb)){
                using(var g=Graphics.FromImage(stage)){
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    if(File.Exists(backdrop)){
                        using(var scene=Image.FromFile(backdrop))g.DrawImage(scene,0,0,stage.Width,stage.Height);
                    }else{
                        using(var sky=new LinearGradientBrush(new Point(0,0),new Point(Px(600),stage.Height),
                            Color.FromArgb(126,162,171),Color.FromArgb(23,53,70)))
                            g.FillRectangle(sky,0,0,stage.Width,stage.Height);
                    }
                    foreach(var zone in zones){
                        var place=prefs.Places[zone.N];
                        using(var card=Render(zone))g.DrawImageUnscaled(card,Px(place.Left),Px(place.Top));
                    }
                }
                using(var result=new Bitmap(1440,810,PixelFormat.Format24bppRgb)){
                    using(var g=Graphics.FromImage(result)){
                        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                        g.DrawImage(stage,0,0,result.Width,result.Height);
                    }
                    if(k==0)result.Save(Path.Combine(TestRoot,"preview.png"),ImageFormat.Png);
                    float x=16+(k%2)*714,y=8+(k/2)*456;
                    TextAt(canvas,LayoutNames[k],new RectangleF(x,y,300,40),18,true,true);
                    canvas.DrawImage(result,x,y+43,694,390);
                }
            }
            }
            contact.Save(Path.Combine(TestRoot,"presets.png"),ImageFormat.Png);
            }
            using(var search=new SearchWindow(this))
                search.SaveExample(Path.Combine(TestRoot,"search.png"));
            ClearIcons();
        }
    }
}
