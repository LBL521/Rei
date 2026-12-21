using System;
using System.IO;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using Forms=System.Windows.Forms;

namespace Shelf.Edge {
    internal sealed partial class EdgeApp {
        readonly Dictionary<string,PointF> incoming=new Dictionary<string,PointF>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> renamed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> invalidated=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DateTime burst;
        bool renamePending;
        readonly DateTime[] retryWatch=new DateTime[2];
        readonly int[] watchFailures=new int[2];
        void RetryWatch(int i)
        {
            int delay=1<<Math.Min(5,watchFailures[i]);
            watchFailures[i]=Math.Min(5,watchFailures[i]+1);
            retryWatch[i]=DateTime.UtcNow.AddSeconds(delay);
        }
        void WatcherLost(int i,FileSystemWatcher failed)
        {
            if(ended||failed==null||watchers[i]!=failed)return;
            watchers[i]=null;failed.Dispose();
            RetryWatch(i);
            OnChange(null,null);
        }
        void RepairWatchers()
        {
            bool rescan=false;
            for(int i=0;i<watchers.Length;i++){
                if(retryWatch[i]==DateTime.MinValue||DateTime.UtcNow<retryWatch[i])continue;
                retryWatch[i]=DateTime.MinValue;Watch(i);
                if(watchers[i]!=null)rescan=true;
            }
            if(rescan)OnChange(null,null);
        }
        static PointF CenterIcon(PointF pointer,RectangleF area)
        {
            return new PointF(Math.Max(0,Math.Min(pointer.X-LooseSize/2,area.Width-LooseSize)),
                Math.Max(0,Math.Min(pointer.Y-LooseSize/2,area.Height-LooseSize)));
        }
        void OnChange(object sender,FileSystemEventArgs e)
        {
            Post(delegate{
                if(e!=null){
                    string path=e.FullPath;
                    invalidated.Add(path);
                    var r=e as RenamedEventArgs;
                    if(r!=null){
                        PointF at;
                        invalidated.Add(r.OldFullPath);
                        if(incoming.TryGetValue(r.OldFullPath,out at)){
                            incoming.Remove(r.OldFullPath);incoming[r.FullPath]=at;
                        }else if(inventory!=null&&inventory.All.Any(t=>String.Equals(t.Path,r.OldFullPath,StringComparison.OrdinalIgnoreCase)))
                            renamed.Add(path);
                        if(prefs.Relabel(r.OldFullPath,path)){undo=null;renamePending=true;}
                    }else if(e.ChangeType==WatcherChangeTypes.Created){
                        var pt=Pointer();
                        bool desktop=!prefs.NativeIcons&&work.Contains(pt)&&DesktopSpace(pt);
                        incoming[path]=desktop?CenterIcon(pt,work):PointF.Empty;
                        if(desktop&&incoming.Count==1)NoticeFolder(path);
                        else freshFolder=null;
                    }else if(e.ChangeType==WatcherChangeTypes.Deleted)incoming.Remove(path);
                }
                if(!changes.Enabled)burst=DateTime.UtcNow;
                else if((DateTime.UtcNow-burst).TotalMilliseconds<400)changes.Stop();
                changes.Start();
            });
        }
        // Show new desktop entries outside the folded groups. A subsequent explicit
        // drag, pin or assignment always takes precedence over watcher events.
        bool PlaceNew(Inventory prior,Inventory latest,bool migrate)
        {
            var existing=prior==null?null:new HashSet<string>(prior.All.Select(t=>t.Path),StringComparer.OrdinalIgnoreCase);
            bool changed=false;
            foreach(var item in latest.All){
                string path=item.Path;
                if(item.External||item.Shared||prefs.Labels.ContainsKey(path)||prefs.Standalone.Contains(path)||renamed.Contains(path))continue;
                PointF at;
                bool created=incoming.TryGetValue(path,out at)||(existing!=null&&!existing.Contains(path));
                if(!created && migrate && item.Folder && (item.Name.StartsWith("新建文件夹")||item.Name.StartsWith("New folder",StringComparison.OrdinalIgnoreCase))){
                    try{created=Directory.GetCreationTimeUtc(path)>DateTime.UtcNow.AddHours(-3);}catch(IOException){}catch(UnauthorizedAccessException){}
                }
                if(!created)continue;
                prefs.Standalone.Add(path);changed=true;
                if(!at.IsEmpty)prefs.Loose[path]=at;
            }
            incoming.Clear();renamed.Clear();return changed;
        }
        void Reload()
        {
            checkedItems=false;
            var next=fixtureRoot==null?Inventory.Read():Inventory.Read(fixtureRoot,null);
            papers=Inventory.Papers;prefs.AppendExternal(next);
            bool migrate=!test&&!prefs.NewItemsReady;
            bool placed=PlaceNew(inventory,next,migrate);
            inventory=next;
            bool restored=!test&&next.Skipped==0&&prefs.RecoverDisbanded(DesktopEntries());
            if(!test&&next.Skipped==0&&(placed||migrate||restored||renamePending)){
                prefs.NewItemsReady=true;Save();
            }
            if(prefs.NativeIcons){
                if(!geometryKnown||parked||zones.Count!=prefs.Places.Length)fitPending=true;
                else QueueFit(420);
            }
            PruneIcons();Rebuild();
        }
    }
}
