using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        // A rapid wheel gesture revisits recently drawn tabs. Retain their
        // pixels briefly, never the drawing contexts or additional HWNDs.
        // Uniform horizontal stretches of the panel background compress well.
        const int PageChunk=12288, PageBudget=1024*1024;
        sealed class PageImage
        {
            internal readonly List<int[]> Chunks=new List<int[]>();
            internal int Cost,Width,Height;
        }
        readonly Dictionary<string,PageImage> pages=new Dictionary<string,PageImage>();
        int[] pixels,packed;
        int cacheUsed;
        Forms.Timer pageTimer;
        DateTime lastTab;
        bool cycling;
        void WarmPages()
        {
            var now=DateTime.UtcNow;
            cycling=(now-lastTab).TotalMilliseconds<850;
            lastTab=now;
            if(!cycling&&pageTimer==null)return;
            if(pageTimer==null){
                pageTimer=Timer(1400);
                pageTimer.Tick+=delegate{ClearPages();};
            }
            pageTimer.Stop();pageTimer.Start();
        }
        void ClearPages()
        {
            if(pageTimer!=null)pageTimer.Stop();
            cycling=false;lastTab=DateTime.MinValue;
            pages.Clear();cacheUsed=0;pixels=packed=null;
        }
        void PaintPage(Zone z,string key,Bitmap bmp)
        {
            if(!cycling||!Tabs||key==null||stacked||privateShown||z.Height<=46||drag!=null||
                looseHeld!=null||dropping!=null||(long)bmp.Width*bmp.Height>1100000){
                RenderInto(z,bmp);return;
            }
            PageImage page;
            bool hit=pages.TryGetValue(key,out page);
            if(hit&&(page.Width!=bmp.Width||page.Height!=bmp.Height)){RenderInto(z,bmp);return;}
            if(!hit){
                RenderInto(z,bmp);
                if(pages.Count>=8||cacheUsed>=PageBudget)return;
                page=new PageImage{Width=bmp.Width,Height=bmp.Height};
            }
            if(pixels==null){pixels=new int[PageChunk];packed=new int[PageChunk+2];}
            int count=bmp.Width*bmp.Height;
            var data=bmp.LockBits(new Rectangle(Point.Empty,bmp.Size),hit?ImageLockMode.WriteOnly:ImageLockMode.ReadOnly,
                PixelFormat.Format32bppPArgb);
            if(data.Stride!=bmp.Width*4){
                bmp.UnlockBits(data);if(hit)RenderInto(z,bmp);return;
            }
            try{
                for(int offset=0,n=0;offset<count;offset+=PageChunk,n++){
                    int length=Math.Min(count-offset,PageChunk);
                    var ptr=IntPtr.Add(data.Scan0,offset*4);
                    if(hit){
                        var block=page.Chunks[n];
                        if(block.Length==length)Marshal.Copy(block,0,ptr,length);
                        else{
                            DecodeBlock(block,pixels);Marshal.Copy(pixels,0,ptr,length);
                        }
                    }else{
                        Marshal.Copy(ptr,pixels,0,length);
                        int size=EncodeBlock(pixels,packed,length);
                        page.Cost+=size;
                        if(cacheUsed+page.Cost>PageBudget){cacheUsed=PageBudget;return;}
                        int[] copy=new int[size];Array.Copy(size==length?pixels:packed,copy,size);
                        page.Chunks.Add(copy);
                    }
                }
            }finally{bmp.UnlockBits(data);}
            if(!hit){pages[key]=page;cacheUsed+=page.Cost;}
        }

        // Positive lengths copy literals, negative lengths repeat one pixel.
        // If a chunk would expand, store the original pixels verbatim instead.
        static int EncodeBlock(int[] input,int[] result,int count)
        {
            int w=0,literal=0,i=0;
            while(i+3<count){
                int v=input[i];
                if(input[i+1]!=v||input[i+2]!=v||input[i+3]!=v){i++;continue;}
                if(i>literal){
                    int raw=i-literal;
                    result[w++]=raw;Array.Copy(input,literal,result,w,raw);w+=raw;
                }
                int begin=i;i+=4;
                while(i<count&&input[i]==v)i++;
                result[w++]=begin-i;result[w++]=v;literal=i;
            }
            if(literal<count){
                int raw=count-literal;
                if(w+1+raw>=count)return count;
                result[w++]=raw;Array.Copy(input,literal,result,w,raw);w+=raw;
            }
            return w;
        }
        static void DecodeBlock(int[] block,int[] result)
        {
            int w=0,i=0;
            while(i<block.Length){
                int run=block[i++];
                if(run>0){Array.Copy(block,i,result,w,run);i+=run;w+=run;}
                else{int v=block[i++],end=w-run;while(w<end)result[w++]=v;}
            }
        }
    }
}
