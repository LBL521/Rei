// Run at the repository root on Windows. No images or font files are loaded from disk.
using System;
using System.Collections.Generic;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

static class Brand {
    static Color Ink(int rgb) { return Color.FromArgb(255,Color.FromArgb(rgb)); }
    static GraphicsPath Round(float x,float y,float width,float height,float radius) {
        var path=new GraphicsPath();
        float d=radius*2;
        path.AddArc(x,y,d,d,180,90);
        path.AddArc(x+width-d,y,d,d,270,90);
        path.AddArc(x+width-d,y+height-d,d,d,0,90);
        path.AddArc(x,y+height-d,d,d,90,90);
        path.CloseFigure();
        return path;
    }
    static void Zero(Graphics g,int x,Color color) {
        using(var shape=Round(x,65,81,135,40))
        using(var hole=Round(x+24,90,33,85,16))
        using(var fill=new SolidBrush(color)){
            shape.AddPath(hole,false);
            g.FillPath(fill,shape);
        }
    }
    static void Mark(Graphics g,float x,float y,float size) {
        var state=g.Save();
        g.TranslateTransform(x,y);
        g.ScaleTransform(size/256,size/256);
        using(var box=Round(4,4,248,248,57))
        using(var paint=new LinearGradientBrush(new Point(20,5),new Point(210,256),Ink(0x1c445c),Ink(0x061a2e)))
            g.FillPath(paint,box);
        var rings=g.Save();
        using(var shear=new Matrix(1,0,-.18f,1,24,0))g.MultiplyTransform(shear);
        Zero(g,41,Ink(0xe5f8ff));
        Zero(g,134,Ink(0x76d4ff));
        g.Restore(rings);
        using(var dot=new SolidBrush(Ink(0xff4957)))g.FillEllipse(dot,191,24,28,28);
        g.Restore(state);
    }
    static void Text(Graphics g,string value,string font,int size,FontStyle style,int x,int y,int color) {
        using(var face=new Font(font,size,style,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(Ink(color)))
            g.DrawString(value,face,brush,new PointF(x,y),StringFormat.GenericTypographic);
    }
    static void Banner() {
        using(var image=new Bitmap(1440,332,PixelFormat.Format24bppRgb))
        using(var g=Graphics.FromImage(image)){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            using(var sky=new LinearGradientBrush(new Point(0,0),new Point(1440,332),Ink(0xf4fbff),Ink(0xa0d5ef)))
                g.FillRectangle(sky,0,0,1440,332);
            var state=g.Save();
            using(var shear=new Matrix(3.2f,0,-.61f,3.2f,776,-254))g.MultiplyTransform(shear);
            Zero(g,41,Color.FromArgb(125,255,255,255));
            Zero(g,134,Color.FromArgb(160,255,255,255));
            g.Restore(state);
            state=g.Save();
            g.TranslateTransform(1106,166);
            g.RotateTransform(-17);
            using(var orbit=new Pen(Color.FromArgb(105,30,107,149),1.6f))
                g.DrawEllipse(orbit,-438,-87,876,174);
            using(var dot=new SolidBrush(Ink(0xf54252)))g.FillEllipse(dot,182,-93,31,31);
            g.Restore(state);
            Mark(g,68,65,202);
            Text(g,"SHIGUO    /    DESKTOP  00","Consolas",23,FontStyle.Bold,316,61,0x305a73);
            Text(g,"ReiDesk","Segoe UI",108,FontStyle.Bold,310,76,0x0a2438);
            Text(g,"师果  ·  零号桌面","Microsoft YaHei UI",31,FontStyle.Regular,316,222,0x18415b);
            image.Save("docs/reidesk.png",ImageFormat.Png);
        }
    }
    static void Main() {
        if(!File.Exists("shelf/edge/App.cs"))throw new Exception("Run at the repository root");
        var sizes=new[]{16,20,24,32,40,48,64,96,128,256};
        var pngs=new List<byte[]>();
        foreach(int n in sizes){
            using(var large=new Bitmap(n*4,n*4,PixelFormat.Format32bppArgb))
            using(var small=new Bitmap(n,n,PixelFormat.Format32bppArgb))
            using(var source=Graphics.FromImage(large))
            using(var target=Graphics.FromImage(small))
            using(var stream=new MemoryStream()){
                source.SmoothingMode=SmoothingMode.AntiAlias;
                Mark(source,0,0,n*4);
                target.InterpolationMode=InterpolationMode.HighQualityBicubic;
                target.PixelOffsetMode=PixelOffsetMode.HighQuality;
                target.DrawImage(large,0,0,n,n);
                small.Save(stream,ImageFormat.Png);
                pngs.Add(stream.ToArray());
            }
        }
        using(var f=new BinaryWriter(File.Create("shelf/Shelf.ico"))){
            f.Write((ushort)0);f.Write((ushort)1);f.Write((ushort)sizes.Length);
            int offset=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++){
                f.Write((byte)sizes[i]);f.Write((byte)sizes[i]);f.Write((ushort)0);
                f.Write((ushort)1);f.Write((ushort)32);
                f.Write(pngs[i].Length);f.Write(offset);offset+=pngs[i].Length;
            }
            foreach(var data in pngs)f.Write(data);
        }
        Banner();
    }
}
