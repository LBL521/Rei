using System;
using System.IO;
using System.Xml;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Shelf.Edge
{
    // Coordinates are DIPs relative to the work area. Height is always the
    // expanded height, even while only the 46 DIP title is on screen.
    internal sealed class Placement
    {
        public double Left, Top, Width, Height;
        public bool Collapsed;
        public string Name="";
        // A template identifies the original category, independent of the
        // current array index. -1 only occurs in old or uninitialized layouts.
        internal int Template=-1;
        internal Placement Home;
        internal Placement Copy(){return new Placement{Left=Left,Top=Top,Width=Width,Height=Height,Collapsed=Collapsed,Name=Name,Template=Template};}
    }

    // A path is a label here. No move/copy/rename/delete operation on a desktop item.
    internal sealed class TabPanel
    {
        internal readonly List<int> Tabs=new List<int>();
        internal Placement Box=new Placement();
        internal int Active;
        internal bool Peek;
        internal DateTime CloseAt;
        internal TabPanel Copy(){
            var p=new TabPanel{Box=Box.Copy(),Active=Active,Peek=Peek,CloseAt=CloseAt};
            p.Tabs.AddRange(Tabs);return p;
        }
    }

    internal sealed class Layout
    {
        internal static readonly string[] Titles={"学业","创作","软件","娱乐","其他"};
        internal sealed class Mark
        {
            internal int Bucket;
            internal long Pin;
            internal bool External, Folder, Automatic;
        }
        internal readonly Dictionary<string,Mark> Labels=new Dictionary<string,Mark>(StringComparer.OrdinalIgnoreCase);
        internal readonly HashSet<string> Standalone=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string,System.Drawing.PointF> Loose=new Dictionary<string,System.Drawing.PointF>(StringComparer.OrdinalIgnoreCase);
        internal string Mode="";
        // Panel geometry never overwrites the user's independent group layout.
        internal readonly List<TabPanel> Panels=new List<TabPanel>();
        internal readonly int[] Pages=new int[Limit];
        internal bool Tabbed,AutoFold;
        internal string Surface="mist";
        internal int Opacity=54;
        internal TabPanel Panel(int n){
            foreach(var panel in Panels)if(panel.Tabs.Contains(n))return panel;
            return null;
        }
        internal void DropTab(int n)
        {
            foreach(var p in Panels){
                int at=p.Tabs.IndexOf(n);
                if(at>=0)p.Tabs.RemoveAt(at);
                if(p.Active==n&&p.Tabs.Count!=0)p.Active=p.Tabs[Math.Min(at<0?0:at,p.Tabs.Count-1)];
                for(int k=0;k<p.Tabs.Count;k++)if(p.Tabs[k]>n)p.Tabs[k]--;
                if(p.Active>n)p.Active--;
            }
            Panels.RemoveAll(p=>p.Tabs.Count==0);
            Array.Copy(Pages,n+1,Pages,n,Limit-1-n);Pages[Limit-1]=0;
        }
        internal static void ClampPanel(Placement p,double width,double height)
        {
            width=Screen(width);height=Screen(height);
            p.Width=Bound(p.Width,MinWidth,width);p.Height=Bound(p.Height,MinHeight,height);
            p.Left=Bound(p.Left,0,width-p.Width);
            p.Top=Bound(p.Top,0,height-Visible(p));
        }
        internal void DefaultPanels(double w,double h)
        {
            Panels.Clear();
            int count=Places.Length;
            if(count==0)return;
            int columns=count>1&&w>=480?2:1;
            double margin=w<680?8:22;
            double width=Math.Min(388,Math.Min(w*.32,(w-3*margin)/columns));
            width=Math.Max(Math.Min(320,(w-3*margin)/columns),width);
            double height=Math.Min(380,h-2*margin);
            for(int i=0;i<columns;i++){
                var p=new TabPanel{Active=i,Box=new Placement{Left=i==0?margin:w-margin-width,Top=margin,Width=width,Height=height}};
                ClampPanel(p.Box,w,h);
                for(int k=i;k<count;k+=columns)p.Tabs.Add(k);
                Panels.Add(p);
            }
        }
        void ReadPanels(XmlElement root)
        {
            string tabs=root.GetAttribute("tabs");
            Tabbed=tabs=="1"||(tabs==""&&!NativeIcons&&Mode=="focus"&&Sorted);
            AutoFold=root.GetAttribute("autoFold")=="1";
            string surface=root.GetAttribute("surface");
            Surface=surface=="clear"||surface=="dark"||surface=="mist"?surface:Airy?"mist":"dark";
            int opacity;
            Opacity=Int32.TryParse(root.GetAttribute("opacity"),out opacity)?Math.Max(0,Math.Min(90,opacity)):Airy?54:70;
            var seen=new HashSet<int>();
            foreach(XmlElement panel in root.SelectNodes("panel")){
                var p=new TabPanel();var b=p.Box;
                if(!Number(panel,"x",out b.Left)||!Number(panel,"y",out b.Top)||
                   !Number(panel,"w",out b.Width)||!Number(panel,"h",out b.Height)||!Defined(b))continue;
                b.Collapsed=panel.GetAttribute("fold")=="1";
                foreach(XmlElement tab in panel.SelectNodes("tab")){
                    int index,page;
                    if(!Int32.TryParse(tab.GetAttribute("id"),out index)||index<0||index>=Places.Length||!seen.Add(index))continue;
                    p.Tabs.Add(index);
                    if(Int32.TryParse(tab.GetAttribute("page"),out page)&&page>=0&&page<100000)Pages[index]=page;
                }
                if(p.Tabs.Count==0)continue;
                if(!Int32.TryParse(panel.GetAttribute("active"),out p.Active)||!p.Tabs.Contains(p.Active))p.Active=p.Tabs[0];
                Panels.Add(p);
            }
            if(seen.Count!=Places.Length)Panels.Clear();
        }
        void WritePanels(XmlWriter writer)
        {
            writer.WriteAttributeString("tabs",Tabbed?"1":"0");
            writer.WriteAttributeString("autoFold",AutoFold?"1":"0");
            writer.WriteAttributeString("surface",Surface);
            writer.WriteAttributeString("opacity",Opacity.ToString(CultureInfo.InvariantCulture));
            foreach(var p in Panels){
                var b=p.Box;
                writer.WriteStartElement("panel");
                writer.WriteAttributeString("x",XmlConvert.ToString(b.Left));
                writer.WriteAttributeString("y",XmlConvert.ToString(b.Top));
                writer.WriteAttributeString("w",XmlConvert.ToString(b.Width));
                writer.WriteAttributeString("h",XmlConvert.ToString(b.Height));
                writer.WriteAttributeString("fold",b.Collapsed?"1":"0");
                writer.WriteAttributeString("active",XmlConvert.ToString(p.Active));
                foreach(int n in p.Tabs){
                    if(n<0||n>=Places.Length)continue;
                    writer.WriteStartElement("tab");
                    writer.WriteAttributeString("id",XmlConvert.ToString(n));
                    writer.WriteAttributeString("page",XmlConvert.ToString(Pages[n]));writer.WriteEndElement();
                }
                writer.WriteEndElement();
            }
        }
        internal readonly string FileName;
        internal bool Broken, ClickOnly, Bottom, NewItemsReady, DesktopOnDisband, Sorted;
        internal bool Clean=true, Locked, Airy=true, Follow=true, ManualOnly, NativeIcons=true;
        internal bool AutoSpace=true;
        internal Placement[] Places=new Placement[5];
        const int Limit=10;
        const int XmlLimit=1500000;
        const double MinWidth=216, MinHeight=170, Header=46;

        internal Layout(string fileName,string source=null)
        {
            FileName=fileName;
            if(source==null)source=fileName;
            for(int i=0;i<Places.Length;i++)Places[i]=new Placement{Template=i};
            if(source==null || !File.Exists(source)) return;
            try{
                var doc=new XmlDocument{XmlResolver=null};
                using(var r=XmlReader.Create(source,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=XmlLimit}))
                    doc.Load(r);
                var root=doc.DocumentElement;
                if(root.Name!="edge")throw new InvalidDataException();
                Bottom=root.GetAttribute("position")=="bottom"; ClickOnly=root.GetAttribute("hover")=="off";
                Clean=root.GetAttribute("clean")!="0";
                Locked=root.GetAttribute("locked")=="1"; Airy=root.GetAttribute("glass")!="smoke";
                Follow=root.GetAttribute("follow")!="0"; ManualOnly=root.GetAttribute("manualOnly")=="1";
                AutoSpace=root.GetAttribute("avoid")!="0";
                NewItemsReady=root.GetAttribute("newItemsReady")=="1";
                DesktopOnDisband=root.GetAttribute("desktopOnDisband")=="1";
                Sorted=root.GetAttribute("sorted")=="1";
                NativeIcons=root.GetAttribute("icons")!="managed";
                Mode=root.GetAttribute("preset");
                if(!new[]{"right","sides","grid","top","free","focus"}.Contains(Mode))Mode="";
                int count;
                if(Int32.TryParse(root.GetAttribute("count"),out count) && count>=0 && count<=Limit){
                    Array.Resize(ref Places,count);
                    if(count==0){NativeIcons=true;ManualOnly=true;DesktopOnDisband=true;}
                    for(int i=Titles.Length;i<count;i++)Places[i]=new Placement{Template=Titles.Length};
                }
                foreach(XmlElement tag in root.SelectNodes("place")){
                    int index;
                    if(!Int32.TryParse(tag.GetAttribute("index"),out index) || index<0 || index>=Places.Length)continue;
                    var p=new Placement{Name=tag.GetAttribute("name").Trim(),Collapsed=tag.GetAttribute("collapsed")=="1"};
                    if(!Number(tag,"left",out p.Left) || !Number(tag,"top",out p.Top)
                        || !Number(tag,"width",out p.Width) || !Number(tag,"height",out p.Height) || !Defined(p))
                        p=new Placement{Name=p.Name};
                    int template;
                    p.Template=Int32.TryParse(tag.GetAttribute("template"),out template) &&
                        template>=0 && template<=Titles.Length ? template : Math.Min(index,Titles.Length);
                    var home=new Placement{Collapsed=tag.GetAttribute("homeFold")=="1",Template=p.Template};
                    if(Number(tag,"homeLeft",out home.Left)&&Number(tag,"homeTop",out home.Top)&&
                       Number(tag,"homeWidth",out home.Width)&&Number(tag,"homeHeight",out home.Height)&&Defined(home))p.Home=home;
                    Places[index]=p;
                }
                var seen=new HashSet<int>();
                foreach(var p in Places){
                    if(p.Template<Titles.Length && !seen.Add(p.Template))p.Template=Titles.Length;
                    if(p.Home!=null)p.Home.Template=p.Template;
                }
                ReadPanels(root);
                foreach(XmlElement tag in root.SelectNodes("label")){
                    int bucket;long pin;
                    string path=tag.GetAttribute("key");
                    string kind=tag.GetAttribute("external");
                    bool external=kind=="file" || kind=="folder";
                    if(kind!="" && (!external || Inventory.DropPath(path)!=path))continue;
                    if(path.Length>0 && Int32.TryParse(tag.GetAttribute("bucket"),out bucket)
                        && bucket>=0 && bucket<Math.Max(1,Places.Length) && Int64.TryParse(tag.GetAttribute("pin"),out pin))
                        Labels[path]=new Mark{Bucket=bucket,Pin=pin,External=external,Folder=kind=="folder",
                            Automatic=!external && tag.GetAttribute("automatic")=="1"};
                }
                foreach(XmlElement tag in root.SelectNodes("desktopOnly")){
                    string key=tag.GetAttribute("key");
                    if(key.Length>0)Standalone.Add(key);
                }
                foreach(XmlElement tag in root.SelectNodes("loose")){
                    double x,y;string key=tag.GetAttribute("key");
                    if(key.Length>0&&Number(tag,"x",out x)&&Number(tag,"y",out y)&&Math.Abs(x)<100000&&Math.Abs(y)<100000)
                        Loose[key]=new System.Drawing.PointF((float)x,(float)y);
                }
            }catch(Exception){Labels.Clear();Standalone.Clear();Broken=true;}
        }
        static bool Number(XmlElement node,string key,out double value)
        {
            return Double.TryParse(node.GetAttribute(key),NumberStyles.Float,CultureInfo.InvariantCulture,out value)
                && Finite(value);
        }
        static bool Finite(double value){return !Double.IsNaN(value) && !Double.IsInfinity(value);}
        static bool Defined(Placement p)
        {
            return p!=null && Finite(p.Left) && Finite(p.Top) && Finite(p.Width) && Finite(p.Height)
                && p.Width>0 && p.Height>0;
        }
        static double Bound(double n,double min,double max)
        {
            return Math.Min(max,Math.Max(min,Finite(n)?n:min));
        }
        static double Screen(double n){return Finite(n) && n>0?n:1;}
        static double Visible(Placement p){return p.Collapsed?Header:p.Height;}
        internal int Original(int n)
        {
            if(n<0 || n>=Places.Length)return Titles.Length;
            var p=Places[n];
            return p!=null && p.Template>=0 && p.Template<=Titles.Length ? p.Template : Math.Min(n,Titles.Length);
        }
        internal int Destination(int template)
        {
            int fallback=0;
            for(int i=0;i<Places.Length;i++){
                int id=Original(i);
                if(id==template)return i;
                if(id==4)fallback=i;
            }
            return fallback;
        }
        internal string Title(int n)
        {
            var p=Places[n];
            if(p!=null && !String.IsNullOrWhiteSpace(p.Name))return p.Name.Trim();
            int id=Original(n);
            return id<Titles.Length?Titles[id]:"分组 "+(n+1);
        }
        internal void Clamp(int n,double w,double h)
        {
            w=Screen(w);h=Screen(h);
            var p=Places[n]??(Places[n]=new Placement{Template=Original(n)});
            p.Width=Bound(p.Width,MinWidth,w);
            p.Height=Bound(p.Height,MinHeight,h);
            p.Left=Bound(p.Left,0,w-p.Width);
            p.Top=Bound(p.Top,0,Math.Max(0,h-Visible(p)));
        }

        // Use outside columns first. Reduce gaps on compact screens and roll
        // up trailing panels rather than putting an expanded list off screen.
        Placement[] Defaults(int count,double w,double h)
        {
            int cols=Math.Min(count,count>5?4:2);
            while(cols<count && Math.Ceiling((double)count/cols)*Header>h)cols++;
            while(cols>1 && cols*MinWidth>w)cols--;
            var buckets=new List<int>[cols];
            for(int c=0;c<cols;c++)buckets[c]=new List<int>();
            int rows=(count+cols-1)/cols;
            for(int i=0;i<count;i++){
                int c=0;
                if(cols>=2 && rows>=3 && i<5)c=i<2?0:1;
                else for(int k=1;k<cols;k++)if(buckets[k].Count<buckets[c].Count)c=k;
                buckets[c].Add(i);
            }
            double mx=Math.Floor(Bound((w-cols*MinWidth)/(cols+1),0,22)),gapX=Math.Min(16,mx);
            double width=Math.Min(288,Math.Floor((w-2*mx-(cols-1)*gapX)/cols));
            double my=Math.Floor(Bound((h-rows*Header)/(rows+1),0,22)),gap=Math.Min(16,my);
            var result=new Placement[count];
            for(int c=0;c<cols;c++){
                double x=mx+(c/2)*(width+gapX);
                if(c%2!=0)x=w-x-width;
                var ids=buckets[c];
                double room=h-2*my-gap*(ids.Count-1);
                double extra=room-ids.Count*Header;
                double need=0;
                foreach(int i in ids){
                    int id=Original(i);
                    bool open=(id!=4 || count==1) && extra>=MinHeight-Header;
                    double target=id<2?344:id==2?330:id==3?230:id==4?MinHeight:220;
                    result[i]=new Placement{Template=id,Left=x,Width=width,Height=target,Collapsed=!open};
                    if(open){extra-=MinHeight-Header;need+=target-MinHeight;}
                }
                // Leave room to unfold the last panel by sliding it up to the
                // bottom edge on screens where three expanded lists will fit.
                if(ids.Count>0 && Original(ids[ids.Count-1])==4)
                    extra=Math.Max(0,extra-(MinHeight-Header-my-gap+4));
                double scale=need>0?Bound(extra/need,0,1):1;
                double y=my;
                foreach(int i in ids){
                    var p=result[i];p.Top=y;
                    if(!p.Collapsed)p.Height=MinHeight+Math.Floor((p.Height-MinHeight)*scale);
                    y+=Visible(p)+gap;
                }
            }
            return result;
        }
        static bool Overlap(Placement a,Placement b)
        {
            return a.Left < b.Left+b.Width && b.Left < a.Left+a.Width &&
                a.Top < b.Top+Visible(b) && b.Top < a.Top+Visible(a);
        }
        static bool Separate(IList<Placement> items)
        {
            for(int i=0;i<items.Count;i++)
                for(int j=0;j<i;j++)if(Overlap(items[i],items[j]))return false;
            return true;
        }
        // Insert an extra panel without moving the user's existing panels.
        static void Vacant(Placement p,List<Placement> used,double w,double h)
        {
            if(!used.Any(q=>Overlap(q,p)))return;
            var xs=new List<double>{p.Left,22,w-22-p.Width};
            var ys=new List<double>{p.Top,22};
            foreach(var q in used){
                xs.Add(q.Left);xs.Add(q.Left+q.Width+16);xs.Add(q.Left-p.Width-16);
                ys.Add(q.Top);ys.Add(q.Top+Visible(q)+16);
            }
            double x0=p.Left,y0=p.Top;
            for(int pass=0;pass<2;pass++){
                foreach(double x in xs)foreach(double y in ys){
                    p.Left=Bound(x,0,w-p.Width);
                    p.Top=Bound(y,0,Math.Max(0,h-Visible(p)));
                    if(!used.Any(q=>Overlap(q,p)))return;
                }
                p.Collapsed=true;
            }
            p.Left=x0;p.Top=y0;
        }
        internal void Arrange(double w,double h,bool reset)
        {
            w=Screen(w);h=Screen(h);
            // A smaller monitor may push two previously separate groups onto
            // one another. Preserve deliberate overlap in a user-saved layout.
            bool wasSeparate=!reset && Separate(Places.Where(Defined).ToArray());
            var used=new List<Placement>();
            for(int i=0;i<Places.Length;i++)if(!reset && Defined(Places[i])){
                Clamp(i,w,h);used.Add(Places[i]);
            }
            if(wasSeparate && !Separate(used)){reset=true;used.Clear();}
            if(used.Count==Places.Length)return;
            var defaults=Defaults(Places.Length,w,h);
            for(int i=0;i<Places.Length;i++){
                if(!reset && Defined(Places[i]))continue;
                var p=defaults[i];
                if(Places[i]!=null){p.Name=Places[i].Name;p.Home=Places[i].Home;}
                Places[i]=p;Clamp(i,w,h);
                Vacant(p,used,w,h);
                used.Add(p);
            }
            // If there was no room to insert the new group, compact the
            // columns instead of placing it directly over another title.
            if(!reset && wasSeparate && !Separate(used))Arrange(w,h,true);
        }
        internal int Add(string name,double w,double h)
        {
            int n=Places.Length;
            if(n>=Limit)return -1;
            if(Panels.Count!=0){
                var dest=Panels.OrderBy(p=>p.Tabs.Count).First();dest.Tabs.Add(n);dest.Active=n;
            }
            Array.Resize(ref Places,n+1);
            Places[n]=new Placement{Name=(name??"").Trim(),Template=Titles.Length};
            Arrange(w,h,false);
            return n;
        }
        // 0.8 routed vanished categories to Other or slot zero. Only recover
        // those defaults and the pins that 0.8 explicitly marked automatic.
        internal bool RecoverDisbanded(IEnumerable<TileEntry> entries)
        {
            if(DesktopOnDisband||Broken)return false;
            foreach(var t in entries){
                Mark mark;
                if(Labels.TryGetValue(t.Path,out mark)?mark.Automatic:
                   !t.External&&Original(Destination(t.Group))!=t.Group)
                    Standalone.Add(t.Path);
            }
            DesktopOnDisband=true;
            return true;
        }
        internal bool Remove(int n,IEnumerable<TileEntry> members=null)
        {
            if(n<0 || n>=Places.Length || Places.Length<=1)return false;
            // Freeze membership before the slot numbers and template map change.
            if(members!=null)foreach(var item in members)Standalone.Add(item.Path);
            DropTab(n);
            Array.Copy(Places,n+1,Places,n,Places.Length-1-n);
            Array.Resize(ref Places,Places.Length-1);
            int fallback=Destination(4);
            foreach(string key in Labels.Keys.ToArray()){
                var mark=Labels[key];
                if(mark.Bucket==n){
                    // A surviving slot is only a backing reference for pins and
                    // external metadata. Standalone takes precedence in the UI.
                    if(!mark.External && !ManualOnly && mark.Pin==0)Labels.Remove(key);
                    else {mark.Bucket=fallback;mark.Automatic=!mark.External;}
                }
                else if(mark.Bucket>n)mark.Bucket--;
            }
            return true;
        }
        internal void ClearLast(IEnumerable<TileEntry> entries)
        {
            if(Places.Length!=1)throw new InvalidOperationException();
            foreach(var t in entries)Standalone.Add(t.Path);
            Standalone.UnionWith(Labels.Keys);
            Panels.Clear();Array.Clear(Pages,0,Pages.Length);
            Places=new Placement[0];
            ManualOnly=NativeIcons=DesktopOnDisband=true;
        }
        internal int Group(TileEntry item)
        {
            Mark value;
            return Labels.TryGetValue(item.Path,out value) && !value.Automatic ? value.Bucket : Destination(item.Group);
        }
        internal long Star(TileEntry item)
        {
            Mark value;
            return Labels.TryGetValue(item.Path,out value)?value.Pin:0;
        }
        internal void Assign(TileEntry item,int group,long star)
        {
            if(group<0 || group>=Places.Length)throw new ArgumentOutOfRangeException();
            Standalone.Remove(item.Path);
            if(!ManualOnly && !item.External && !item.Path.StartsWith(":") && Destination(item.Group)==group && star==0) Labels.Remove(item.Path);
            else Labels[item.Path]=new Mark{Bucket=group,Pin=star,External=item.External,Folder=item.Folder};
        }
        internal bool HasExternal(string path)
        {
            Mark m;
            return path!=null && Labels.TryGetValue(path.TrimEnd('\\'),out m) && m.External;
        }
        internal void Forget(TileEntry t)
        {
            if(t==null || !t.External || !HasExternal(t.Path))return;
            string key=t.Path.TrimEnd('\\');
            Labels.Remove(key);Standalone.Remove(key);Loose.Remove(key);
        }
        internal void AppendExternal(Inventory inventory)
        {
            // Do not stat or dereference a link during reload. Even a missing
            // item remains listed so that the user can remove the shortcut.
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var t in inventory.All){
                seen.Add(t.Path);
                if(!t.External && HasExternal(t.Path))Labels[t.Path].External=false;
            }
            foreach(var pair in Labels){
                var mark=pair.Value;
                if(mark.External && seen.Add(pair.Key))
                    inventory.All.Add(Inventory.Describe(pair.Key,mark.Folder,false,true));
            }
        }
        internal int Import(Inventory inventory,string[] paths,int group)
        {
            if(inventory==null || paths==null || group<0 || group>=Places.Length)return 0;
            var current=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            for(int i=0;i<inventory.All.Count;i++)current[inventory.All[i].Path]=i;
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var added=new List<TileEntry>();
            foreach(var input in paths){
                string path=Inventory.DropPath(input);
                if(path==null || !seen.Add(path))continue;
                var t=Inventory.Dropped(path);
                if(t==null)continue;
                int i;
                if(current.TryGetValue(path,out i)){
                    if(!inventory.All[i].External)t=inventory.All[i];
                    else inventory.All[i]=t;
                }else inventory.All.Add(t);
                added.Add(t);
            }
            if(added.Count==0)return 0;
            long pin=DateTime.Now.Ticks;
            foreach(var m in Labels.Values)if(m.Pin>pin && m.Pin<=DateTime.MaxValue.Ticks)pin=m.Pin;
            // Earlier items in one drop stay first. New batches outrank old ones.
            for(int i=added.Count-1;i>=0;i--)Assign(added[i],group,++pin);
            return added.Count;
        }
        internal bool Relabel(string oldName,string newName)
        {
            System.Drawing.PointF point;
            Mark m;
            bool placed=Loose.TryGetValue(oldName,out point),single=Standalone.Contains(oldName);
            bool marked=Labels.TryGetValue(oldName,out m);
            // A second rename notification from the watcher is a no-op. A
            // reused name, however, must not inherit a deleted item's group.
            if(!placed&&!single&&!marked)return false;
            Loose.Remove(oldName);Standalone.Remove(oldName);Labels.Remove(oldName);
            Loose.Remove(newName);Standalone.Remove(newName);Labels.Remove(newName);
            if(placed)Loose[newName]=point;
            if(single)Standalone.Add(newName);
            if(marked)Labels[newName]=m;
            return true;
        }
        internal bool Save(string destination=null)
        {
            if(destination==null)destination=FileName;
            if(destination==null)return true;
            if(Broken)return false;
            string part=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                using(var stream=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var w=XmlWriter.Create(stream,new XmlWriterSettings{Indent=true})){
                    w.WriteStartElement("edge");
                    w.WriteAttributeString("position",Bottom?"bottom":"top");
                    w.WriteAttributeString("hover",ClickOnly?"off":"on");
                    w.WriteAttributeString("count",Places.Length.ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("clean",Clean?"1":"0");
                    w.WriteAttributeString("locked",Locked?"1":"0");
                    w.WriteAttributeString("glass",Airy?"clear":"smoke");
                    w.WriteAttributeString("follow",Follow?"1":"0");
                    w.WriteAttributeString("avoid",AutoSpace?"1":"0");
                    w.WriteAttributeString("preset",Mode);
                    w.WriteAttributeString("manualOnly",ManualOnly?"1":"0");
                    w.WriteAttributeString("newItemsReady",NewItemsReady?"1":"0");
                    w.WriteAttributeString("desktopOnDisband",DesktopOnDisband?"1":"0");
                    if(Sorted)w.WriteAttributeString("sorted","1");
                    w.WriteAttributeString("icons",NativeIcons?"windows":"managed");
                    WritePanels(w);
                    for(int i=0;i<Places.Length;i++){
                        var p=Places[i];
                        if(p==null)continue;
                        w.WriteStartElement("place");
                        w.WriteAttributeString("index",i.ToString(CultureInfo.InvariantCulture));
                        w.WriteAttributeString("template",Original(i).ToString(CultureInfo.InvariantCulture));
                        w.WriteAttributeString("name",p.Name??"");
                        if(p.Home!=null){
                            w.WriteAttributeString("homeLeft",p.Home.Left.ToString("R",CultureInfo.InvariantCulture));
                            w.WriteAttributeString("homeTop",p.Home.Top.ToString("R",CultureInfo.InvariantCulture));
                            w.WriteAttributeString("homeWidth",p.Home.Width.ToString("R",CultureInfo.InvariantCulture));
                            w.WriteAttributeString("homeHeight",p.Home.Height.ToString("R",CultureInfo.InvariantCulture));
                            w.WriteAttributeString("homeFold",p.Home.Collapsed?"1":"0");
                        }
                        if(Defined(p)){
                            w.WriteAttributeString("left",p.Left.ToString("R",CultureInfo.InvariantCulture));
                            w.WriteAttributeString("top",p.Top.ToString("R",CultureInfo.InvariantCulture));
                            w.WriteAttributeString("width",p.Width.ToString("R",CultureInfo.InvariantCulture));
                            w.WriteAttributeString("height",p.Height.ToString("R",CultureInfo.InvariantCulture));
                            w.WriteAttributeString("collapsed",p.Collapsed?"1":"0");
                        }
                        w.WriteEndElement();
                    }
                    foreach(var item in Loose){
                        w.WriteStartElement("loose");w.WriteAttributeString("key",item.Key);
                        w.WriteAttributeString("x",item.Value.X.ToString("R",CultureInfo.InvariantCulture));
                        w.WriteAttributeString("y",item.Value.Y.ToString("R",CultureInfo.InvariantCulture));
                        w.WriteEndElement();
                    }
                    foreach(string key in Standalone){
                        w.WriteStartElement("desktopOnly");w.WriteAttributeString("key",key);w.WriteEndElement();
                    }
                    foreach(var p in Labels){
                        w.WriteStartElement("label");w.WriteAttributeString("key",p.Key);
                        if(p.Value.External)w.WriteAttributeString("external",p.Value.Folder?"folder":"file");
                        if(p.Value.Automatic)w.WriteAttributeString("automatic","1");
                        w.WriteAttributeString("bucket",p.Value.Bucket.ToString(CultureInfo.InvariantCulture));
                        w.WriteAttributeString("pin",p.Value.Pin.ToString(CultureInfo.InvariantCulture));w.WriteEndElement();
                    }
                    w.WriteEndElement();
                }
                // A very large drop must not replace a valid profile with one
                // the XML reader would refuse to load on the next launch.
                if(new FileInfo(part).Length>XmlLimit){
                    using(var r=XmlReader.Create(part,new XmlReaderSettings{
                        DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=XmlLimit}))
                        while(r.Read()){}
                }
                if(File.Exists(destination))File.Replace(part,destination,null);else File.Move(part,destination);
                return true;
            } catch(Exception){return false;}
            finally{try{if(File.Exists(part))File.Delete(part);}catch(Exception){}}
        }
    }
}
