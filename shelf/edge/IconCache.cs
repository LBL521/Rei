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
        const int CacheLimit=160;
        // Cancellation invalidates the results but leaves the worker slot
        // occupied until the STA returns from its current shell call.
        HashSet<string> loadingKeys;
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
            Interlocked.Increment(ref iconSeq);load.Stop();
            DisposeBatch(icons);pendingIcons.Clear();
            lock(queuedIcons){
                foreach(var batch in queuedIcons)DisposeBatch(batch);
                queuedIcons.Clear();
            }
        }
        void PruneIcons()
        {
            var useful=new HashSet<string>(inventory.All.Select(Key),StringComparer.OrdinalIgnoreCase);
            if(loading&&(!loadingKeys.IsSubsetOf(useful)||loadingKeys.Overlaps(invalidated)))
                Interlocked.Increment(ref iconSeq);
            foreach(string k in icons.Keys.ToArray())if(!useful.Contains(k)||invalidated.Contains(k))RemoveIcon(k);
            invalidated.Clear();
        }
        void ScheduleIcons()
        {
            if(!test&&!ended&&!parked&&!loading&&!load.Enabled)load.Start();
        }
        // Keep icons for other pages in a bounded cache. Reopening a group does
        // not reparse its shortcuts, start another worker or show placeholders.
        void LoadIcons()
        {
            if(parked||ended||loading)return;
            var front=zones.SelectMany(z=>z.Cells).Where(c=>!stacked&&c.Entry!=null).Select(c=>c.Entry).Concat(LooseItems());
            var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var todo=new List<TileEntry>();
            foreach(var item in front.Concat(inventory.All)){
                if(item.Path.StartsWith(":")||item.Personal&&!privateShown)continue;
                string k=Key(item);if(!keys.Add(k))continue;
                if(!icons.ContainsKey(k))todo.Add(item);
                if(keys.Count>=CacheLimit)break;
            }
            if(icons.Count+todo.Count>CacheLimit)
                foreach(string k in icons.Keys.Where(k=>!keys.Contains(k)).ToArray())RemoveIcon(k);
            if(todo.Count==0)return;
            int ticket=Interlocked.Increment(ref iconSeq);
            loadingKeys=new HashSet<string>(todo.Select(Key),StringComparer.OrdinalIgnoreCase);
            var thread=new Thread(new ThreadStart(delegate{
                var batch=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
                var clock=System.Diagnostics.Stopwatch.StartNew();
                int limit=3;
                foreach(var item in todo){
                    if(ended||Volatile.Read(ref iconSeq)!=ticket)break;
                    string key=Key(item);
                    // Shared folder/extension keys need no access to a sample
                    // file, which may already have disappeared during a rename.
                    try{batch[key]=key[0]==':'?ShellItems.TypeIcon(item.Folder?"":Path.GetExtension(item.Path),item.Folder):ShellItems.Icon(item.Path,64);}
                    catch(Exception){batch[key]=null;}
                    if(batch.Count>=limit||clock.ElapsedMilliseconds>=55){
                        ReturnIcons(ticket,batch,false);
                        batch=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
                        limit=10;clock.Restart();
                    }
                }
                ReturnIcons(ticket,batch,true);
            })){IsBackground=true,Priority=ThreadPriority.BelowNormal};
            thread.SetApartmentState(ApartmentState.STA);thread.Start();
        }
        void ReturnIcons(int ticket,Dictionary<string,Bitmap> batch,bool last)
        {
            // Post may be abandoned at shutdown. Retain ownership until the
            // UI accepts the batch or ClearIcons disposes it.
            lock(queuedIcons){
                if(ended){DisposeBatch(batch);return;}
                queuedIcons.Add(batch);
            }
            Post(delegate{
                lock(queuedIcons)queuedIcons.Remove(batch);
                if(last){loadingKeys=null;ScheduleIcons();}
                if(ticket!=iconSeq){DisposeBatch(batch);return;}
                foreach(var pair in batch)icons[pair.Key]=pair.Value;
                if(parked||batch.Count==0)return;
                if(!stacked)foreach(var z in zones)
                    if(z.Cells.Any(c=>c.Entry!=null&&batch.ContainsKey(Key(c.Entry))))Paint(z);
                if(looseTiles.Count!=0){
                    foreach(var k in batch.Keys)pendingIcons.Add(k);
                    PaintPendingIcons();
                }
            });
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
