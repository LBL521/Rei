using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Shelf.Edge
{
    // Work-area coordinates only. No desktop writes and no changes to saved
    // preferences. When an obstacle leaves, the preferred placement is reusable.
    internal static class NativePlacement
    {
        const float Gap=4;
        // Keep the whole column inside one clear strip, so switching the
        // open panel never jumps across Explorer icons. Reserve the same
        // footprint when all groups are closed.
        internal static RectangleF[] Column(RectangleF work,RectangleF[] occupied,int count,int active)
        {
            if(!Valid(work)||count<1||count>10||active< -1||active>=count)return null;
            float room=work.Height-(count-1)*46;
            if(room<170)return null;
            float gap=Math.Min(6,(float)Math.Floor((room-170)/(count+1)));
            float height=Math.Min(380,room-gap*(count+1));
            float span=height+(count-1)*(46+gap);
            float top=work.Top+Math.Min(16,(work.Height-span)/2);
            foreach(float width in new float[]{274,262,244,216}){
                var band=new RectangleF(work.Right-width-16,top,width,span);
                var fit=Fit(work,new[]{band},occupied);
                if(fit==null)continue;
                var result=new RectangleF[count];
                float y=fit[0].Y;
                for(int i=0;i<count;i++){
                    result[i]=new RectangleF(fit[0].X,y,width,i==active?height:46);
                    y=result[i].Bottom+gap;
                }
                return result;
            }
            return null;
        }
        static bool Valid(RectangleF box)
        {
            return box.Width>0&&box.Height>0&&
                !float.IsInfinity(box.Left)&&!float.IsInfinity(box.Top)&&
                !float.IsInfinity(box.Right)&&!float.IsInfinity(box.Bottom)&&
                box.Right>box.Left&&box.Bottom>box.Top;
        }
        static float Clamp(float x,float left,float right){return Math.Max(left,Math.Min(right,x));}
        static bool Free(RectangleF work,RectangleF r,List<RectangleF> taken)
        {
            if(!work.Contains(r))return false;
            foreach(var other in taken)if(r.IntersectsWith(other))return false;
            return true;
        }

        // Project blockers onto X. In a narrow corridor center the group, in a
        // wide space prefer the nearest edge with a small breathing margin.
        // The two exact endpoints are also legal if a tight fit is necessary.
        static IEnumerable<float> Slots(RectangleF work,RectangleF r,List<RectangleF> sorted,bool endpoints)
        {
            float left=work.Left;
            for(int i=0;i<=sorted.Count;i++){
                bool end=i==sorted.Count;
                var b=end?RectangleF.Empty:sorted[i];
                if(!end&&(b.Bottom<=r.Top||b.Top>=r.Bottom||b.Right<=left))continue;
                float right=(end?work.Right:b.Left)-r.Width;
                if(right>=left){
                    float x=r.X;
                    if(x<left||x>right)x=right-left<=r.Width?(left+right)/2:
                        Clamp(x,left+Math.Min(Gap,(right-left)/2),right-Math.Min(Gap,(right-left)/2));
                    yield return x;
                    if(endpoints){
                        if(x!=left)yield return left;
                        if(x!=right&&right!=left)yield return right;
                    }
                }
                if(end)break;
                left=Math.Max(left,b.Right);
                if(left+r.Width>work.Right)break;
            }
        }

        // First keep the entire preferred column together at its original Y
        // coordinates. Allow an icon in the gap between two panels.
        static bool Columns(RectangleF work,RectangleF[] result,List<RectangleF> taken)
        {
            var blocked=new List<int>();
            for(int i=0;i<result.Length;i++){
                if(Free(work,result[i],taken))taken.Add(result[i]);
                else blocked.Add(i);
            }
            foreach(var column in blocked.GroupBy(i=>result[i].Left)){
                var band=column.Select(i=>result[i]).Aggregate(RectangleF.Union);
                if(band.Top<work.Top||band.Bottom>work.Bottom)return false;
                var blockers=taken.Where(b=>column.Any(i=>result[i].Bottom>b.Top&&result[i].Top<b.Bottom))
                    .OrderBy(b=>b.Left).ToList();
                var slots=Slots(work,band,blockers,false).OrderBy(x=>Math.Abs(x-band.X)).ToList();
                if(slots.Count==0)return false;
                foreach(int i in column){
                    var p=result[i];p.X=slots[0];
                    if(!Free(work,p,taken))return false;
                    taken.Add(p);result[i]=p;
                }
            }
            return true;
        }
        static double Score(RectangleF p,RectangleF r)
        {
            double dx=p.X-r.X,dy=p.Y-r.Y;
            return dx*dx+dy*dy*2;
        }
        // A legal rectangle can slide vertically until its top/bottom meets
        // an obstacle or the work area. No scan over physical pixels is needed.
        static IEnumerable<RectangleF> Choices(RectangleF work,RectangleF r,List<RectangleF> taken)
        {
            var sorted=taken.OrderBy(b=>b.Left).ToList();
            var rows=new HashSet<float>{Clamp(r.Y,work.Top,work.Bottom-r.Height),work.Top,work.Bottom-r.Height};
            foreach(var b in taken){
                if(b.Bottom+r.Height<=work.Bottom)rows.Add(b.Bottom);
                if(b.Top-r.Height>=work.Top)rows.Add(b.Top-r.Height);
            }
            var preferred=new List<RectangleF>();var edges=new List<RectangleF>();
            foreach(float y in rows){
                var p=r;p.Y=y;
                foreach(float x in Slots(work,p,sorted,false)){
                    p.X=x;
                    if(Free(work,p,taken))preferred.Add(p);
                }
                p.X=r.X;
                foreach(float x in Slots(work,p,sorted,true)){
                    p.X=x;
                    if(Free(work,p,taken))edges.Add(p);
                }
            }
            return preferred.OrderBy(p=>Score(p,r)).Concat(edges.OrderBy(p=>Score(p,r))).Distinct();
        }
        static bool Pack(RectangleF work,RectangleF[] result,List<RectangleF> taken,int[] order,int next,ref int budget)
        {
            if(next==order.Length)return true;
            if(--budget<0)return false;
            int i=order[next];var desired=result[i];
            foreach(var p in Choices(work,desired,taken)){
                result[i]=p;taken.Add(p);
                if(Pack(work,result,taken,order,next+1,ref budget))return true;
                taken.RemoveAt(taken.Count-1);
                if(budget<=0)break;
            }
            result[i]=desired;return false;
        }
        internal static RectangleF[] Fit(RectangleF work,RectangleF[] preferred,RectangleF[] occupied)
        {
            if(!Valid(work)||preferred==null||preferred.Any(p=>!Valid(p)||p.Width>work.Width||p.Height>work.Height))
                return null;
            var icons=(occupied??new RectangleF[0]).Where(b=>Valid(b)&&work.IntersectsWith(b))
                .Select(b=>RectangleF.Intersect(work,b)).ToList();
            var result=(RectangleF[])preferred.Clone();
            if(Columns(work,result,new List<RectangleF>(icons)))return result;
            Array.Copy(preferred,result,result.Length);
            // Bound the irregular-layout search to avoid blocking the UI on
            // overfull desktops. Larger panels get first choice of free space.
            var order=Enumerable.Range(0,result.Length).OrderByDescending(i=>result[i].Width*result[i].Height).ToArray();
            int budget=128;
            return Pack(work,result,icons,order,0,ref budget)?result:null;
        }
    }
}
