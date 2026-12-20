using System;
using System.Collections.Generic;
using System.Linq;

namespace Shelf.Edge
{
    // Pure, work-area-relative geometry. Keep the Placement objects themselves
    // so the owner retains group names, Home snapshots, pins and assignments.
    internal static class Presets
    {
        const int MinimumWidth=216, MinimumHeight=170, Fold=46, Extra=MinimumHeight-Fold;

        internal static void Apply(Layout layout,string mode,double width,double height)
        {
            Apply(layout,mode,width,height,-1);
        }

        internal static void Apply(Layout layout,string mode,double width,double height,int priority)
        {
            if(layout==null || !(width>=1 && height>=Fold) ||
                width>Int32.MaxValue || height>Int32.MaxValue)return;
            int w=(int)width,h=(int)height,n=layout.Places.Length;
            if(n==0)return;
            if(priority<0 || priority>=n)priority=-1;
            int maxCols=Math.Min(n,Math.Max(1,w/MinimumWidth));
            int minCols=Ceil(n,h/Fold);
            // A work area too small even for all headers cannot satisfy the
            // minimum panel size. Leave the existing positions untouched.
            if(minCols>maxCols)return;
            if(mode=="top")Top(layout,w,h,maxCols,priority);
            else if(mode=="grid")Grid(layout,w,h,minCols,maxCols);
            else if(mode=="right")Right(layout,w,h,minCols,maxCols,priority);
            else if(mode=="focus")Focus(layout,w,h,Math.Min(maxCols,Math.Max(2,minCols)),priority);
            else Sides(layout,w,h,Math.Min(maxCols,Math.Max(2,minCols)),priority);
        }

        static int Ceil(int a,int b){return 1+(a-1)/b;}
        static int Space(int size,int count,int minimum,int desired)
        {
            return Math.Max(0,Math.Min(desired,(size-minimum)/(count+1)));
        }
        static void Set(Layout layout,int i,int x,int y,int w,int h,bool collapsed)
        {
            var p=layout.Places[i]??(layout.Places[i]=new Placement());
            p.Left=x;p.Top=y;p.Width=w;p.Height=h;p.Collapsed=collapsed;
        }

        // Alternate by index, independent of the original category templates.
        // Each column keeps its own open group when focus changes elsewhere.
        static void Focus(Layout layout,int w,int h,int columns,int priority)
        {
            int n=layout.Places.Length;
            int margin=Space(w,columns,columns*MinimumWidth,22);
            int width=Math.Min(352,(w-(columns+1)*margin)/columns);
            for(int c=0;c<columns;c++){
                int x=margin+(c/2)*(width+margin);
                if(c%2!=0)x=w-x-width;
                int count=Ceil(n-c,columns);
                int active=c;
                if(priority>=0 && priority%columns==c)active=priority;
                else for(int i=c;i<n;i+=columns){
                    var p=layout.Places[i];
                    if(p!=null && !p.Collapsed){active=i;break;}
                }

                // Keep every header visible before spending space on tiles.
                // The tile grid needs 82 DIP of chrome and 72.5 DIP per row.
                int room=h-(count-1)*Fold;
                if(room<MinimumHeight)active=-1;
                int rows=Math.Min(4,(int)((room-82)/72.5));
                int target=active<0?Fold:Math.Max(MinimumHeight,(int)Math.Ceiling(82+72.5*rows));
                int gap=Math.Min(12,(room-target)/(count+1));
                int top=Math.Min(22,(room-target-(count-1)*gap)/2);
                int full=active<0?Math.Min(h,380):Math.Min(380,room-2*top-(count-1)*gap);
                for(int i=c;i<n;i+=columns){
                    Set(layout,i,x,top,width,full,i!=active);
                    top+=(i==active?full:Fold)+gap;
                }
            }
        }

        static void Sides(Layout layout,int w,int h,int columns,int priority)
        {
            int n=layout.Places.Length;
            int margin=Space(w,columns,columns*MinimumWidth,22);
            int width=Math.Min(288,(w-(columns+1)*margin)/columns);
            var groups=new List<int>[columns];
            for(int c=0;c<columns;c++)groups[c]=new List<int>();
            for(int i=0;i<n;i++){
                int c=i%columns;
                if(columns==2){
                    int id=layout.Original(i);
                    c=id<2?0:id<5?1:groups[0].Count<=groups[1].Count?0:1;
                    if(groups[c].Count>=Ceil(n,2))c=1-c;
                }
                groups[c].Add(i);
            }
            for(int c=0;c<columns;c++){
                int x=margin+(c/2)*(width+margin);
                if(c%2==1)x=w-x-width;
                Stack(layout,groups[c],x,width,h,false,priority);
            }
        }

        static void Right(Layout layout,int w,int h,int minCols,int maxCols,int priority)
        {
            int n=layout.Places.Length;
            // Keep one compact column unless a second is required to fit the
            // requested open panel. Never displace a header below the screen.
            int withOpen=h>=MinimumHeight?(h-Extra)/Fold:0;
            int cols=minCols;
            if(withOpen>0 && withOpen+(cols-1)*(h/Fold)<n && cols<maxCols)cols++;
            int margin=Space(w,cols,cols*MinimumWidth,16);
            int width=Math.Min(274,(w-(cols+1)*margin)/cols);
            int focus=priority<0?0:priority;
            var order=new List<int>();
            if(cols>1)order.Add(focus);
            for(int i=0;i<n;i++)if(cols==1 || i!=focus)order.Add(i);
            int start=0;
            for(int c=0;c<cols;c++){
                int count=Ceil(n-start,cols-c);
                if(c==0 && withOpen>0 && withOpen+(cols-1)*(h/Fold)>=n)
                    count=Math.Min(count,withOpen);
                int x=w-(c+1)*(width+margin);
                Stack(layout,order.GetRange(start,count),x,width,h,true,priority);
                start+=count;
            }
        }

        static void Stack(Layout layout,List<int> ids,int x,int width,int height,bool right,int priority)
        {
            int n=ids.Count;
            int available=height-n*Fold;
            int budget=available/Extra;
            var expanded=new HashSet<int>();
            if(budget>0 && ids.Contains(priority))expanded.Add(priority);
            // In right-only mode a specific request is exclusive. In the
            // two-sided preset, preserve usable rows for the four main groups.
            foreach(int i in ids){
                if(expanded.Count>=budget)break;
                int id=layout.Original(i);
                if(right ? priority<0 && (i==0 || id==2) : id<4 || layout.Places.Length==1)
                    expanded.Add(i);
            }
            if(!right)foreach(int i in ids){
                if(expanded.Count>=Math.Min(2,budget))break;
                if(layout.Original(i)==5)expanded.Add(i);
            }
            int open=expanded.Count,minimum=n*Fold+open*Extra;
            int margin=Space(height,n,minimum,right?14:22);
            int gap=Math.Min(margin,right?10:16);
            int space=height-2*margin-(n-1)*gap-(n-open)*Fold;
            int size=open==0?Math.Min(height,270):Math.Min(right?350:344,space/open);
            // Leave room to raise and unfold the last header on the default
            // right edge, where three full-height panels can fit.
            int pair=space;
            if(!right && n==3 && layout.Original(ids[2])==4){
                int reserve=height-margin-gap-MinimumHeight-4;
                if(reserve>=2*MinimumHeight)pair=Math.Min(pair,reserve);
            }
            int software=Math.Min(330,pair/2+Math.Min(48,pair/2-MinimumHeight));
            bool split=!right && open==2 && expanded.Any(i=>layout.Original(i)==2)
                && expanded.Any(i=>layout.Original(i)==3);
            int top=margin;
            foreach(int i in ids){
                bool folded=!expanded.Contains(i);
                int full=size;
                int id=layout.Original(i);
                if(!right && id==4)full=Math.Min(height,MinimumHeight);
                // Make the software list taller than entertainment when there
                // is spare room, without sacrificing a visible title.
                if(split){
                    if(id==2)full=software;
                    if(id==3)full=Math.Min(230,pair-software);
                }
                Set(layout,i,x,top,width,full,folded);
                top+=(folded?Fold:full)+gap;
            }
        }

        static void Top(Layout layout,int w,int h,int maxCols,int priority)
        {
            int n=layout.Places.Length,rows=Ceil(n,maxCols),cols=Ceil(n,rows);
            int gap=Space(w,cols,cols*MinimumWidth,12);
            int width=Math.Min(260,(w-(cols+1)*gap)/cols);
            if(h<rows*Fold+Extra)priority=-1;
            int vgap=Space(h,rows,rows*Fold+(priority>=0?Extra:0),10);
            int full=Math.Min(300,h-(rows-1)*Fold-(rows+1)*vgap);
            if(priority<0)full=Math.Min(300,h);
            int y=vgap;
            for(int start=0;start<n;start+=cols){
                int count=Math.Min(cols,n-start),x=(w-count*width-(count-1)*gap)/2;
                for(int c=0;c<count;c++)
                    Set(layout,start+c,x+c*(width+gap),y,width,full,start+c!=priority);
                y+=(priority>=start && priority<start+count?full:Fold)+vgap;
            }
        }

        static void Grid(Layout layout,int w,int h,int minCols,int maxCols)
        {
            int n=layout.Places.Length,cols=0,rows=0,open=0,gapX=0,gapY=0,width=0,height=0;
            int bestCount=-1,bestArea=-1;
            double bestShape=Double.MaxValue;
            // Rank feasible grids by visible groups, usable tile area, then
            // similarity of the grid's aspect ratio to the work area.
            for(int c=minCols;c<=maxCols;c++){
                int r=Ceil(n,c),unfold=Math.Min(r,(h-r*Fold)/Extra);
                int gx=Space(w,c,c*MinimumWidth,16),gy=Space(h,r,r*Fold+unfold*Extra,16);
                int cw=Math.Min(352,(w-(c+1)*gx)/c);
                int ch=unfold==0?Math.Min(280,h):Math.Min(342,(h-(r+1)*gy-(r-unfold)*Fold)/unfold);
                int visible=Math.Min(n,c*unfold),area=cw*(unfold==0?Fold:ch);
                double shape=Math.Abs(Math.Log(c*(double)cw*h/(r*(double)ch*w)));
                if(visible<bestCount || visible==bestCount && (area<bestArea ||
                    area==bestArea && shape>=bestShape))continue;
                cols=c;rows=r;open=unfold;gapX=gx;gapY=gy;width=cw;height=ch;
                bestCount=visible;bestArea=area;bestShape=shape;
            }
            int y=(h-open*height-(rows-open)*Fold-(rows-1)*gapY)/2;
            for(int row=0;row<rows;row++){
                int count=Math.Min(cols,n-row*cols),x=(w-count*width-(count-1)*gapX)/2;
                for(int c=0;c<count;c++)
                    Set(layout,row*cols+c,x+c*(width+gapX),y,width,height,row>=open);
                y+=(row>=open?Fold:height)+gapY;
            }
        }
    }
}
