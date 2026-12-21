using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        static string TestRoot {get{return Path.Combine(Program.Base,"shelf","edge",".test");}}
        internal static void Log(string msg)
        {
            Directory.CreateDirectory(TestRoot);
            File.WriteAllText(Path.Combine(TestRoot,"status.txt"),msg);
        }
        static void Require(bool success,string msg){if(!success)throw new InvalidOperationException(msg);}
        internal static int Verify()
        {
            bool? before=Desktop.IconsVisible();
            using(var s=new EdgeApp(true)){
                Require(ShowGroups(true,true,true)&&!ShowGroups(true,true,false)&&ShowGroups(true,false,false)&&!ShowGroups(false,false,true),"follow");
                s.Reload();
                int total=s.inventory.All.Count,skipped=s.inventory.Skipped;
                var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var counts=String.Join(",",s.zones.Select(z=>z.Items.Count(t=>!t.Path.StartsWith(":"))));
                foreach(var z in s.zones){
                    if(s.prefs.Places[z.N].Collapsed)s.Toggle(z);
                    s.Flip(z,-999);
                    do{
                        foreach(var cell in z.Cells.Where(c=>c.Entry!=null)){
                            var item=cell.Entry;
                            if(!item.Path.StartsWith(":"))Require(seen.Add(item.Path),"duplicate");
                        }
                        if(z.Page+1>=z.Pages)break;
                        s.Flip(z,1);
                    }while(true);
                }
                Require(seen.Count==total,"paging lost items");
                s.work=new RectangleF(0,0,1440,762);
                s.prefs.Arrange(1440,762,true);s.Rebuild();
                var a=s.zones[0];var placement=s.prefs.Places[0];
                var origin=new PointF((float)placement.Left,(float)placement.Top);
                s.BeginMotion(a,null,false,origin);s.Track(new PointF(389,129));s.Finish(false);
                Require(placement.Left==389&&placement.Top==129,"move");
                s.BeginMotion(a,null,true,origin);double start=placement.Width;
                s.Track(new PointF(origin.X+70,origin.Y+50));s.Finish(false);
                Require(placement.Width==start+70,"resize");
                s.BeginMotion(a,null,false,origin);s.Track(new PointF(-100,-100));s.Finish(true);
                Require(placement.Left==389&&placement.Top==129,"cancel");
                s.Toggle(a);Require(a.Height==46,"fold");s.Toggle(a);
                s.Stack();Require(a.Height==43&&a.Cells.Any(c=>c.Kind=="search")&&a.Cells.Any(c=>c.Kind=="stack"),"stack");
                s.Stack();Require(a.Width==start+70&&s.prefs.Places[4].Collapsed,"restore");
                int idx=s.prefs.Add("资料",1440,762);s.Rebuild();
                var dest=s.prefs.Places[idx];
                var sample=new TileEntry{Path="test.docx",Name="练习.docx",Group=0};
                s.inventory.All.Add(sample);s.Rebuild();
                s.BeginMotion(a,sample,false,origin);
                s.Track(new PointF((float)dest.Left+75,(float)dest.Top+23));s.Finish(false);
                Require(s.prefs.Group(sample)==idx && s.trialAction==null,"move entry");
                s.Undo();Require(s.prefs.Group(sample)==0,"undo");
                s.BeginMotion(a,sample,false,origin);s.Track(new PointF(2000,2000));s.Finish(false);
                Require(s.prefs.Group(sample)==0 && s.trialAction==null,"outside drop");
                s.BeginMotion(a,sample,false,origin);s.Finish(false);
                Require(s.trialAction==sample.Path,"open");
                s.Change(sample,idx,33);Require(s.prefs.Star(sample)==33,"pin");
                s.RemoveZone(s.zones[idx]);
                Require(s.LooseItems().Contains(sample)&&!s.InGroup(sample)&&!s.zones.Any(q=>q.Items.Contains(sample)),"custom group to desktop");
                s.VerifyDrop();s.VerifySpace();s.VerifyNative();
                int observed=VerifyChanges();
                using(var trial=new EdgeApp(true))trial.VerifySort();
                s.Example();
                Log("PASS Windows native + managed, items="+total+" skipped="+skipped+" groups="+counts+" iconsBefore="+before+" iconsAfter="+Desktop.IconsVisible()+
                    " | watcher="+observed+"ms, watcher restart, stale icons, Shell menu, keyboard, rename, loose drop, cancel, copy payload, delete through last group, restore, search, follow, pages, drag, eight grips, pull header, lock, fold, stack, create, assign, undo, outside drop, click, pin, remove, OLE drop, manual filter, smart sort, focus, no duplicate, prior layout, preview");
            }
            return 0;
        }
        void VerifyNative()
        {
            Require(new Layout(null).NativeIcons,"default must be native");
            var t=inventory.All.FirstOrDefault(x=>!x.Personal&&!x.External);
            if(t==null)return;
            prefs.Standalone.Add(t.Path);Rebuild();
            Require(LooseItems().Contains(t),"old independent layer exists");
            var old=looseTiles.Single(a=>a.Item==t);
            prefs.NativeIcons=true;Rebuild();
            Require(old.Win.IsDisposed&&!looseTiles.Any()&&!lease.Held&&dragPicture==null,"Explorer retains input");
            Require(SearchGroup(t)=="Windows 桌面"&&SearchMatches(t.Name,false).Contains(t),"native icon still searchable");
            Collect(t,0);Require(zones[0].Items.Contains(t)&&!looseTiles.Any(),"add group reference");
            PutOnDesktop(t,new PointF(555,331));Require(!zones[0].Items.Contains(t)&&!looseTiles.Any(),"remove group reference");
            Undo();Require(zones[0].Items.Contains(t)&&!looseTiles.Any(),"restore group reference");
            RemoveZone(zones[0]);Require(!InGroup(t)&&!looseTiles.Any(),"native disband");
            Undo();Require(zones[0].Items.Contains(t)&&!looseTiles.Any(),"native restore");
            prefs.NativeIcons=false;Rebuild();
        }
        static int VerifyChanges()
        {
            var root=Path.Combine(Path.GetTempPath(),"qx-test-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string folder=Path.Combine(root,"新建文件夹 (2)"),renamed=Path.Combine(root,"课程资料");
            try{
                using(var ui=new EdgeApp(true,root)){
                    ui.Reload();ui.Watch(0);
                    var original=ui.watchers[0];
                    Require(original!=null,"initial watcher");
                    ui.WatcherLost(0,original);
                    ui.RepairWatchers();
                    Require(ui.watchers[0]==null,"watcher backoff");
                    Directory.CreateDirectory(folder);
                    ui.retryWatch[0]=DateTime.UtcNow.AddSeconds(-1);
                    ui.RepairWatchers();
                    ui.WatcherLost(0,original);
                    Require(ui.watchers[0]!=null&&ui.watchers[0]!=original,"watcher reconnect");
                    int observed=ui.WaitForLoose(folder);
                    Require(!ui.zones.Any(z=>z.Items.Any(t=>t.Path==folder)),"new item duplicated");
                    Directory.Move(folder,renamed);
                    ui.WaitForLoose(renamed);
                    Require(!ui.prefs.Standalone.Contains(folder)&&ui.prefs.Standalone.Contains(renamed),"rename kept old label");
                    ui.VerifyIconCancellation();
                    ui.VerifyFeatures();
                    return observed;
                }
            }finally{
                foreach(var path in new[]{folder,renamed,root})if(Directory.Exists(path))Directory.Delete(path,false);
            }
        }
        void VerifyIconCancellation()
        {
            var file=Inventory.Describe(@"C:\sample\test.lnk",false,false,false);
            inventory.All.Add(file);
            int ticket=++iconSeq;
            loadingKeys=new HashSet<string>(new[]{file.Path},StringComparer.OrdinalIgnoreCase);
            var queued=new Dictionary<string,Bitmap>{{file.Path,new Bitmap(8,8)}};
            ReturnIcons(ticket,queued,false);
            invalidated.Add(file.Path);PruneIcons();
            inventory.All.Remove(file);PruneIcons();
            Require(loading&&iconSeq!=ticket,"cancelled task still occupies worker");
            ReturnIcons(ticket,new Dictionary<string,Bitmap>(),true);
            Forms.Application.DoEvents();
            Require(!loading&&!icons.ContainsKey(file.Path)&&queued.Count==0&&queuedIcons.Count==0,"stale batch");
            var pending=new Dictionary<string,Bitmap>{{file.Path,new Bitmap(8,8)}};
            ReturnIcons(iconSeq,pending,true);ClearIcons();
            Require(pending.Count==0&&queuedIcons.Count==0,"release undelivered bitmap");
            Forms.Application.DoEvents();
            Require(!icons.ContainsKey(file.Path),"disposed batch ignored");
        }
        int WaitForLoose(string path)
        {
            var sw=System.Diagnostics.Stopwatch.StartNew();
            while(!LooseItems().Any(t=>t.Path==path)){
                Forms.Application.DoEvents();System.Threading.Thread.Sleep(8);
                Require(sw.ElapsedMilliseconds<3500,"missing new icon");
            }
            return (int)sw.ElapsedMilliseconds;
        }
        void VerifyFeatures()
        {
            work=new RectangleF(0,0,1440,762);
            var doc=new TileEntry{Path=@"C:\sample\研究报告.docx",Name="研究报告.docx",Group=0};
            var secret=new TileEntry{Path=@"C:\sample\个人记录.docx",Name="个人记录.docx",Personal=true,Group=4};
            var extra=new TileEntry{Path=@"C:\sample\附件.pdf",Name="附件.pdf",Group=4,External=true};
            inventory.All.AddRange(new[]{doc,secret,extra});papers="sample";
            prefs.Assign(extra,0,7);SelectPreset("sides");
            Require(SearchMatches("研报 DOCX 学业",false).Single()==doc,"fuzzy multi token search");
            Require(!SearchMatches("个人记录",false).Any()&&SearchMatches("个人记录",true).Single()==secret,"privacy");
            Require(SearchMatches("独立图标 文件夹",false).Single().Name=="课程资料","loose search");
            var single=looseTiles.Single();
            Require(ArrangeLoose(),"layout independent");
            VerifySelection(single);
            looseDown=single.At;
            var under=LooseGroup(zones[0]).Location;
            under.X+=60;under.Y+=20;
            AimLoose(single,under,Spot.Other);
            Require(dropping==null&&!looseDesktop,"overlapping app");
            AimLoose(single,under,Spot.Group);
            Require(dropping==zones[0],"independent into group");
            AimLoose(single,single.At,Spot.Desktop);
            Require(dropping==null&&looseDesktop,"independent position");
            Require(ContinueCopy(true,0,true)==Forms.DragAction.Cancel&&ContinueCopy(false,1,true)==Forms.DragAction.Continue&&
                ContinueCopy(false,0,true)==Forms.DragAction.Drop&&ContinueCopy(false,0,false)==Forms.DragAction.Cancel,"copy routing");
            var z=zones[0];var end=new PointF(670,350);
            Require(!zones.Any(q=>LooseGroup(q).Contains(end)),"test point");
            BeginMotion(z,doc,false,PointF.Empty);Track(end);Finish(true);
            Require(InGroup(doc)&&!LooseItems().Contains(doc),"cancel drag out");
            PointF slot;
            Require(NearestLoose(CenterIcon(end,work),null,out slot),"free desktop cell");
            BeginMotion(z,doc,false,PointF.Empty);Track(end);Finish(false);
            Require(!InGroup(doc)&&LooseItems().Contains(doc)&&!z.Items.Contains(doc)&&prefs.Loose[doc.Path]==slot,"drop onto desktop grid");
            Undo();Require(z.Items.Contains(doc)&&!LooseItems().Contains(doc),"restore drop");
            PutOnDesktop(extra,null);Stack();Collect(extra,0);
            Require(!stacked&&z.Items.Contains(extra)&&prefs.Star(extra)>0,"external reimport");
            Toggle(z);Require(prefs.Places[0].Collapsed&&SearchMatches("研报",false).Single()==doc,"search folded group");
            RemoveZone(z);
            Require(zones.Count==4&&LooseItems().Contains(doc)&&LooseItems().Contains(extra)&&prefs.Star(extra)>0&&
                LooseItems().Any(t=>t.Path==":papers")&&SearchMatches("独立图标 研报",false).Single()==doc&&
                !zones.Any(q=>q.Items.Contains(doc)||q.Items.Contains(extra)),"folded group to desktop");
            Undo();Require(zones.Count==5&&zones[0].Items.Contains(doc)&&zones[0].Items.Contains(extra)&&
                LooseItems().Single().Path==single.Item.Path,"restore deleted");
            while(zones.Count>1){
                RemoveZone(zones[0]);
                var list=zones.SelectMany(q=>q.Items).Concat(LooseItems()).ToList();
                Require(list.Count==inventory.All.Count+3&&list.Select(t=>t.Path).Distinct().Count()==list.Count,"lost or duplicate entry");
                Require(list.All(t=>!String.IsNullOrEmpty(SearchGroup(t))),"bad group in search");
            }
            Require(zones.Count==1&&LooseItems().Contains(extra)&&zones[0].Items.Contains(secret),"before final group");
            Undo();Require(zones.Count==2,"restore last deletion");
            RemoveZone(zones[1]);
            Require(zones.Count==1&&LooseItems().Any(t=>t.Path==":bin")&&LooseItems().Any(t=>t.Path==":pc")&&
                LooseItems().Contains(secret)&&!zones[0].Items.Any(),"system items leave with their group");
            var bin=LooseItems().Single(t=>t.Path==":bin");Collect(bin,0);
            Require(zones[0].Items.Count(t=>t.Path==":bin")==1&&!LooseItems().Any(t=>t.Path==":bin"),"collect virtual item");
            Undo();Require(LooseItems().Any(t=>t.Path==":bin"),"undo virtual collection");
            VerifyLegacyDisband();
            VerifyHeaderDrag();
        }
        void VerifySort()
        {
            Reload();
            work=new RectangleF(0,0,1440,762);
            var plan=new SmartSort(DesktopEntries());
            plan.Apply(prefs,work.Width,work.Height);Rebuild();
            Require(prefs.Sorted&&!prefs.NativeIcons&&prefs.ManualOnly&&looseTiles.Count==0,"sort mode");
            var all=DesktopEntries().ToArray();
            var paths=zones.SelectMany(q=>q.Items).Select(t=>t.Path).ToArray();
            Require(all.Length==paths.Length&&paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()==all.Length,"sort unique");
            Require(zones.All(q=>q.Count==q.Items.Count),"include virtual items in counts");
            foreach(var q in zones){
                if(prefs.Places[q.N].Collapsed)Toggle(q);
                Require(!prefs.Places[q.N].Collapsed,"open folded group");
                if(q.Count<=20)Require(q.Pages==1&&q.Cells.Count(c=>c.Entry!=null)==q.Count,"focus single page");
                Require(!zones.Any(other=>other!=q&&LooseGroup(q).IntersectsWith(LooseGroup(other))),"fold collision");
                Toggle(q);
            }
            Require(prefs.Places.All(p=>p.Collapsed),"keep other column closed");
            while(zones.Count>1){
                var target=zones[zones.Count/2];
                var prior=zones.SelectMany(q=>q.Items.Select(t=>new{t,Title=prefs.Title(q.N)})).ToArray();
                var removed=target.Items.ToArray();
                RemoveZone(target);
                Require(removed.All(t=>!InGroup(t)&&LooseItems().Any(a=>a.Path==t.Path)),"removed items back on desktop");
                Require(prior.Where(x=>!removed.Contains(x.t)).All(x=>InGroup(x.t)&&SearchGroup(x.t)==x.Title),"unrelated group changed");
                Require(zones.Sum(q=>q.Items.Count)+looseTiles.Count==all.Length,"disband lost entry");
                Require(ArrangeLoose(),"room for independent icons");
            }
            RemoveZone(zones[0]);
            Require(prefs.NativeIcons&&zones.Count==0&&!looseTiles.Any()&&all.All(t=>!InGroup(t)),"final group releases desktop");
            Undo();Require(zones.Count==1&&!prefs.NativeIcons&&zones[0].Items.Count>0,"undo final group");
        }
        static void VerifyLegacyDisband()
        {
            var p=new Layout(null);
            var art=new TileEntry{Path="picture",Group=1};
            var app=new TileEntry{Path="app",Group=2};
            var manual=new TileEntry{Path="manual",Group=0};
            var pinned=new TileEntry{Path="pinned",Group=3};
            var items=new[]{art,app,manual,pinned};
            p.Assign(manual,3,123);p.Assign(pinned,0,99);
            p.Remove(4);p.Remove(1);p.Remove(0);
            Require(p.RecoverDisbanded(items)&&p.Standalone.SetEquals(new[]{art.Path,pinned.Path})&&
                p.Group(manual)==1&&p.Group(app)==0,"0.8 recovery");
            p.Assign(art,0,5);
            Require(!p.RecoverDisbanded(items)&&!p.Standalone.Contains(art.Path),"one time migration");
        }
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
        static extern IntPtr TestKey(IntPtr h,int msg,IntPtr w,IntPtr l);
        void VerifySelection(LooseTile a)
        {
            Require(test,"isolated test");
            parked=false;
            Pick(a);Require(picked==a,"selection");
            TestKey(a.Win.Handle,0x100,(IntPtr)Forms.Keys.Escape,(IntPtr)1);
            parked=true;
            Require(picked==null,"escape did not clear selection");
            Require(KeyCommand(Forms.Keys.F2)=="rename"&&KeyCommand(Forms.Keys.Delete)=="delete"&&
                KeyCommand(Forms.Keys.Control|Forms.Keys.C)=="copy"&&KeyCommand(Forms.Keys.Control|Forms.Keys.X)=="cut"&&
                KeyCommand(Forms.Keys.Alt|Forms.Keys.Enter)=="properties"&&KeyCommand(Forms.Keys.Apps)=="menu","keys");
            var fake=new TileEntry{Path=@"C:\temp\例子.lnk",Link=true};
            Require(RenameTarget(fake,"新的名称")==@"C:\temp\新的名称.lnk"&&RenameTarget(fake,"新的名称.lnk")==@"C:\temp\新的名称.lnk","shortcut extension");
            foreach(string bad in new[]{".","..","   ",@"..\a","NUL","AUX.lnk","    ","bad:stream",@"a\b","a/b", "file."})
                Require(RenameTarget(fake,bad)==null,"invalid rename");
        }
        void VerifyHeaderDrag()
        {
            prefs.Mode="free";var p=prefs.Places[0];var z=zones[0];
            p.Top=280;p.Height=290;p.Collapsed=true;Prepare(z);
            BeginMotion(z,null,ResizeSide.Top,PointF.Empty);Track(new PointF(0,-160));
            Require(!p.Collapsed&&p.Top==120&&p.Height==206,"pull up");
            Finish(true);Require(p.Collapsed&&p.Top==280&&p.Height==290,"cancel header");
            BeginMotion(z,null,ResizeSide.Bottom,PointF.Empty);Track(new PointF(0,160));Finish(false);
            Require(!p.Collapsed&&p.Top==280&&p.Height==206,"pull down");
            Require(z.Cells.Count(c=>c.Kind=="size")==8,"all edges");
            prefs.Locked=true;Prepare(z);Require(!z.Cells.Any(c=>c.Kind=="size"),"locked edge");
        }
        void VerifySpace()
        {
            prefs.Arrange(1440,762,true);double left=prefs.Places[0].Left;
            prefs.Mode="free";
            foreach(string mode in new[]{"right","sides","top","grid"}){
                SelectPreset(mode);
                foreach(var z in zones){
                    Require(z.Cells.Any(c=>c.Kind=="layouts"),"layout button");
                    var p=prefs.Places[z.N];
                    Require(p.Left>=0&&p.Top>=0&&p.Left+p.Width<=1440&&p.Top+(p.Collapsed?46:p.Height)<=762,"bounds");
                }
                if(mode=="right"||mode=="top"){
                    foreach(var z in zones){Unfold(z);Require(!prefs.Places[z.N].Collapsed,"show requested");}
                }
            }
            SelectPreset("free");Require(prefs.Places[0].Left==left,"prior layout");
            var t=inventory.All.FirstOrDefault(x=>!x.Personal&&!x.External);
            if(t!=null){
                prefs.Standalone.Add(t.Path);Rebuild();
                Require(!zones.Any(z=>z.Items.Any(e=>e.Path==t.Path))&&LooseItems().Count(e=>e.Path==t.Path)==1,"single loose item");
                Collect(t,2);Require(zones.Sum(z=>z.Items.Count(e=>e.Path==t.Path))==1&&!LooseItems().Any(e=>e.Path==t.Path),"single grouped item");
                Undo();Require(LooseItems().Any(e=>e.Path==t.Path),"undo collection");
                prefs.Standalone.Remove(t.Path);Rebuild();
            }
        }
        void VerifyDrop()
        {
            string file=Path.Combine(Path.GetTempPath(),"Rei QXDrop"+Guid.NewGuid().ToString("N")+".txt");
            File.WriteAllText(file,"original");
            try{
                using(var child=FileAction.Start(file,"probe",Point.Empty,false)){
                    Require(child.WaitForExit(12000)&&child.ExitCode==0,"Windows Shell menu");
                }
                var data=new Forms.DataObject();data.SetData(Forms.DataFormats.FileDrop,false,new[]{file,file});
                var e=new Forms.DragEventArgs(data,0,15,15,Forms.DragDropEffects.All|Forms.DragDropEffects.Link,Forms.DragDropEffects.None);
                var z=zones[4];
                Over(z,e);Require(dropping==z&&e.Effect==Forms.DragDropEffects.Link,"drag over");
                Drop(z,e);Require(e.Effect==Forms.DragDropEffects.Link&&prefs.HasExternal(file)&&!prefs.Places[4].Collapsed,"import");
                prefs.ManualOnly=true;Rebuild();
                var item=z.Items.Single(t=>t.Path==file);
                Require(item.External&&Inventory.Available(item)&&z.Items.Count(t=>!t.Path.StartsWith(":"))==1,"filter");
                var payload=DropPayload(item);
                var paths=(string[])payload.GetData(Forms.DataFormats.FileDrop,false);
                Require(paths.Single()==file&&ExportEffects==Forms.DragDropEffects.Copy,"copy payload");
                PutOnDesktop(item,new PointF(642,333));
                RemoveExternal(item);Require(!inventory.All.Any(t=>t.Path==file),"forget");
                Undo();Require(LooseItems().Any(t=>t.Path==file)&&prefs.Loose.ContainsKey(file),"restore external");
                prefs.Forget(item);Reload();
                e=new Forms.DragEventArgs(data,0,15,15,Forms.DragDropEffects.All,Forms.DragDropEffects.None);
                Drop(z,e);Require(e.Effect==Forms.DragDropEffects.Copy&&prefs.HasExternal(file),"copy-only source");
                prefs.Forget(z.Items.Single(t=>t.Path==file));Reload();
                e=new Forms.DragEventArgs(data,0,15,15,Forms.DragDropEffects.Move,Forms.DragDropEffects.None);
                Drop(z,e);Require(e.Effect==Forms.DragDropEffects.None&&!prefs.HasExternal(file),"reject move");
                Require(File.ReadAllText(file)=="original","contents changed");
                prefs.ManualOnly=false;
            }finally{if(File.Exists(file))File.Delete(file);}
        }
    }
}
