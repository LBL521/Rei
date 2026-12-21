using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        const int CacheLimit=160, WarmDelay=120;
        // Cancellation invalidates the results but leaves the worker slot
        // occupied until the STA returns from its current shell call.
        HashSet<string> loadingKeys;
        List<string> warmIcons;
        volatile bool replanIcons,preemptIcons;
        bool loading {get{return loadingKeys!=null;}}
        readonly HashSet<Dictionary<string,Bitmap>> queuedIcons=new HashSet<Dictionary<string,Bitmap>>();
        readonly HashSet<string> pendingIcons=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static string Key(TileEntry t)
        {
            if(t.Folder)return ":dir";
            string ext=Path.GetExtension(t.Path);
            return !t.External&&(t.Link||ext.Equals(".exe",StringComparison.OrdinalIgnoreCase)||ext.Equals(".ico",StringComparison.OrdinalIgnoreCase))?t.Path:":ext"+ext;
        }
        void RemoveIcon(string key)
        {
            Bitmap b;
            if(icons.TryGetValue(key,out b)){if(b!=null)b.Dispose();icons.Remove(key);}
        }
        static void DisposeBatch(Dictionary<string,Bitmap> batch)
        {
            foreach(var bmp in batch.Values)if(bmp!=null)bmp.Dispose();
            batch.Clear();
        }
        void ClearIcons()
        {
            Interlocked.Increment(ref iconSeq);load.Stop();warmIcons=null;
            DisposeBatch(icons);pendingIcons.Clear();
            lock(queuedIcons){
                foreach(var batch in queuedIcons)DisposeBatch(batch);
                queuedIcons.Clear();
            }
        }
        void PruneIcons()
        {
            warmIcons=null;
            var useful=new HashSet<string>(inventory.All.Select(Key),StringComparer.OrdinalIgnoreCase);
            if(loading&&(!loadingKeys.IsSubsetOf(useful)||loadingKeys.Overlaps(invalidated)))
                Interlocked.Increment(ref iconSeq);
            foreach(string k in icons.Keys.ToArray())if(!useful.Contains(k)||invalidated.Contains(k))RemoveIcon(k);
            pendingIcons.IntersectWith(useful);invalidated.Clear();
        }
        void ScheduleIcons()
        {
            if(test||ended||parked)return;
            // A wheel burst must not keep cancelling the very icons that the
            // next tab needs. Yield only to missing keys outside this batch.
            warmIcons=null;
            if(loading){
                replanIcons=true;
                if(!preemptIcons)foreach(var t in VisibleIcons()){
                    if(t.Path.StartsWith(":")||t.Personal&&!privateShown)continue;
                    string k=Key(t);
                    if(!icons.ContainsKey(k)&&!loadingKeys.Contains(k)){preemptIcons=true;break;}
                }
                return;
            }
            load.Interval=1;
            if(!load.Enabled)load.Start();
        }
        IEnumerable<TileEntry> VisibleIcons()
        {
            if(!stacked)foreach(var z in zones)
                if(IsTabVisible(z))foreach(var c in z.Cells)
                    if(c.Entry!=null)yield return c.Entry;
            foreach(var a in looseTiles)yield return a.Item;
        }
        static IEnumerable<TileEntry> PageIcons(Zone z,int page)
        {
            int capacity=z.Capacity>0?z.Capacity:20;
            int first=page*capacity,end=Math.Min(z.Items.Count,first+Math.Min(24,capacity));
            for(int i=first;i<end;i++)yield return z.Items[i];
        }
        // A hidden tab can have stale cells. Read its remembered page from the
        // current inventory, then warm adjacent pages on the expanded panels.
        IEnumerable<TileEntry> NearbyIcons()
        {
            foreach(var z in zones){
                if(!stacked&&IsTabVisible(z)&&z.Cells.Any(c=>c.Entry!=null))continue;
                int page=z.Capacity>0?Math.Min(z.Page,(z.Items.Count-1)/z.Capacity):0;
                foreach(var t in PageIcons(z,Math.Max(0,page)))yield return t;
            }
            if(stacked)yield break;
            foreach(var z in zones){
                if(!IsTabVisible(z)||z.Pages<=1||!z.Cells.Any(c=>c.Entry!=null))continue;
                if(z.Page+1<z.Pages)foreach(var t in PageIcons(z,z.Page+1))yield return t;
                if(z.Page>0)foreach(var t in PageIcons(z,z.Page-1))yield return t;
            }
        }
        void PlanIcons(IEnumerable<TileEntry> items,HashSet<string> keep,List<string> todo,int limit,bool warm)
        {
            foreach(var item in items){
                if(keep.Count>=limit)break;
                if(item.Path.StartsWith(":")||item.Personal&&(warm||!privateShown))continue;
                string k=Key(item);
                if(keep.Add(k)&&!icons.ContainsKey(k))todo.Add(k);
            }
        }
        void DeferWarmIcons()
        {
            if(warmIcons==null||parked||ended)return;
            load.Interval=WarmDelay;load.Start();
        }
        void LoadIcons()
        {
            if(parked||ended||loading)return;
            if(warmIcons!=null){
                var pending=warmIcons;warmIcons=null;StartIcons(pending,true);return;
            }
            var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var front=new List<string>();var nearby=new List<string>();
            PlanIcons(VisibleIcons(),keys,front,CacheLimit,false);
            int limitKeys=Math.Min(CacheLimit,Math.Max(prefs.NativeIcons?64:96,keys.Count+24));
            PlanIcons(NearbyIcons(),keys,nearby,limitKeys,true);
            int excess=icons.Count+front.Count+nearby.Count-limitKeys;
            if(excess>0)
                foreach(string k in icons.Keys.Where(k=>!keys.Contains(k)).Take(excess).ToArray())RemoveIcon(k);
            if(nearby.Count>0)warmIcons=nearby;
            if(front.Count>0)StartIcons(front,false);
            else DeferWarmIcons();
        }
        void StartIcons(List<string> todo,bool warm)
        {
            // Only immutable keys cross to the STA. The worker never touches
            // live UI collections or the current tab's page index.
            int ticket=Interlocked.Increment(ref iconSeq);
            preemptIcons=replanIcons=false;
            loadingKeys=new HashSet<string>(todo,StringComparer.OrdinalIgnoreCase);
            var thread=new Thread(new ThreadStart(delegate{
                var batch=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
                var clock=System.Diagnostics.Stopwatch.StartNew();
                int limit=8;
                foreach(string key in todo){
                    if(ended||preemptIcons||Volatile.Read(ref iconSeq)!=ticket)break;
                    // Shared keys are ":dir" and ":ext" + extension. Do not
                    // resolve shortcuts or open external files to obtain them.
                    try{
                        if(key==":dir")batch[key]=ShellItems.TypeIcon("",true);
                        else if(key[0]==':')batch[key]=ShellItems.TypeIcon(key.Substring(4),false);
                        else batch[key]=ShellItems.Icon(key,64);
                    }catch(Exception){batch[key]=null;}
                    if((!warm||replanIcons)&&(batch.Count>=limit||clock.ElapsedMilliseconds>=42)){
                        ReturnIcons(ticket,batch,false);
                        batch=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
                        limit=16;clock.Restart();
                    }
                }
                ReturnIcons(ticket,batch,true,warm);
            })){IsBackground=true,Priority=warm?ThreadPriority.Lowest:ThreadPriority.BelowNormal};
            thread.SetApartmentState(ApartmentState.STA);thread.Start();
        }
        void ReturnIcons(int ticket,Dictionary<string,Bitmap> batch,bool last,bool warm=false)
        {
            // Post may be abandoned at shutdown. Retain ownership until the
            // UI accepts the batch or ClearIcons disposes it.
            lock(queuedIcons){
                if(ended){DisposeBatch(batch);return;}
                queuedIcons.Add(batch);
            }
            Post(delegate{
                lock(queuedIcons)queuedIcons.Remove(batch);
                if(last){
                    loadingKeys=null;
                    if(replanIcons||ticket!=iconSeq)ScheduleIcons();
                    else DeferWarmIcons();
                }
                if(ticket!=iconSeq){DisposeBatch(batch);return;}
                foreach(var pair in batch)icons[pair.Key]=pair.Value;
                if(parked||batch.Count==0||(warm&&!replanIcons))return;
                if(!stacked)foreach(var z in zones)
                    if(IsTabVisible(z)&&z.Cells.Any(c=>ReceivedIcon(c.Entry,batch)))Paint(z);
                if(looseTiles.Count!=0){
                    foreach(var k in batch.Keys)pendingIcons.Add(k);
                    PaintPendingIcons();
                }
            });
        }
        bool ReceivedIcon(TileEntry item,Dictionary<string,Bitmap> batch)
        {
            Bitmap image;
            return item!=null&&(!item.Personal||privateShown)&&batch.TryGetValue(Key(item),out image)&&image!=null;
        }
        void PaintPendingIcons()
        {
            if(pendingIcons.Count==0||LooseBusy()||parked)return;
            foreach(var a in looseTiles)
                if(pendingIcons.Contains(Key(a.Item)))RenderLoose(a);
            pendingIcons.Clear();
        }
    }
}
