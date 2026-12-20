// Run as a separate console test with Inventory.cs, Layout.cs, ExternalItems.cs,
// ../Groups.cs and ../Catalog.cs. Never opens a file via Explorer or a shell verb.
using System;
using System.IO;
using System.Linq;
using System.Xml;

namespace Shelf.Edge
{
    internal static class ExternalTests
    {
        static int checks;
        static void Check(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException(reason);
            checks++;
        }
        static void Run(string root)
        {
            string own=Directory.CreateDirectory(Path.Combine(root,"desktop")).FullName;
            string shared=Directory.CreateDirectory(Path.Combine(root,"shared")).FullName;
            string folder=Directory.CreateDirectory(Path.Combine(root,"课题 & 材料")).FullName;
            string primary=Path.Combine(own,"桌面.txt"),secondary=Path.Combine(shared,"公共.lnk");
            string doc=Path.Combine(folder,"论文 & 新稿.docx"),link=Path.Combine(folder,"启动.LNK");
            string note=Path.Combine(folder,"提醒.txt"),script=Path.Combine(folder,"示例.pdf.cmd");
            string hidden=Path.Combine(folder,"hidden.txt"),system=Path.Combine(folder,"system.txt");
            string ini=Path.Combine(folder,"desktop.ini"),temp=Path.Combine(folder,"~$开题.docx");
            string config=Path.Combine(root,"options.xml");
            foreach(string f in new[]{primary,secondary,doc,link,note,script,hidden,system,ini,temp})
                File.WriteAllText(f,"data");
            File.SetAttributes(hidden,FileAttributes.Hidden);
            File.SetAttributes(system,FileAttributes.System);
            var before=Directory.GetFiles(root,"*",SearchOption.AllDirectories)
                .ToDictionary(x=>x,File.GetLastWriteTimeUtc);
            File.WriteAllText(config,"<edge airy='0' hover='off' position='bottom'><label key='x' bucket='3' pin='1'/></edge>");
            var inventory=Inventory.Read(own,shared);
            var layout=new Layout(config);
            Check(layout.Airy && layout.ClickOnly && layout.Bottom && !layout.ManualOnly && layout.Follow &&
                layout.Labels["x"].Bucket==3 && !layout.HasExternal("x"),"legacy XML preserved");
            Check(layout.Import(inventory,new[]{doc},-1)==0 && layout.Import(inventory,new[]{doc},5)==0,"invalid group");
            Check(layout.Import(inventory,new[]{hidden,system,ini,temp,"",null,"child.docx",
                @"\\unc\share", @"\\?\D:\thing", @"D:\",doc+":data",doc+" ",doc+".",doc+"?",
                folder+@"\..\文件",Path.Combine(root,"missing")},0)==0,"bad or inaccessible paths ignored");
            int bucket=layout.Add("课题组",1440,762);
            Check(layout.Import(inventory,new[]{doc,doc.ToUpperInvariant(),folder+"\\",link,primary,secondary,script},bucket)==6,
                "mixed paths and case-insensitive dedup");
            Check(inventory.All.Count==6 && inventory.All.Count(x=>x.External)==4,"desktop items retained");
            Check(!layout.HasExternal(primary) && !layout.HasExternal(secondary) && layout.HasExternal(link),
                "desktop entries remain native");
            Check(layout.HasExternal(folder+"\\") && layout.HasExternal(folder.ToUpperInvariant()),
                "normalized lookup");
            Check(inventory.All.All(t=>layout.Group(t)==bucket && layout.Star(t)>0),"assigned and pinned");
            var desktop=inventory.All.Single(t=>t.Path==primary);
            layout.Forget(desktop);
            Check(layout.Group(desktop)==bucket && !Inventory.Available(desktop),"cannot expand desktop authority");
            var dir=inventory.All.Single(t=>t.Path==folder);
            var first=inventory.All.Single(t=>t.Path==doc);
            var lnk=inventory.All.Single(t=>t.Path==link);
            var cmd=inventory.All.Single(t=>t.Path==script);
            Check(Inventory.Available(dir) && dir.Folder && Inventory.Available(first),"valid external paths");
            Check(ExternalItems.CanOpen(dir) && ExternalItems.CanOpen(first) &&
                ExternalItems.CanOpen(lnk) && lnk.Link && lnk.Name=="启动","folder, document and link");
            Check(!ExternalItems.CanOpen(cmd) && !ExternalItems.CanOpen(new TileEntry{Path=script,Link=true}),
                "script only allows reveal");
            Check(layout.Star(first)>layout.Star(dir),"drop order");
            Check(layout.Import(inventory,new[]{note},bucket)==1 &&
                layout.Star(inventory.All.Single(t=>t.Path==note))>layout.Star(first),"newer drops first");
            Check(layout.Import(inventory,new[]{doc},0)==1 && layout.Group(first)==0 &&
                inventory.All.Count(t=>t.Path==doc)==1,"existing reference reassigned");
            layout.Assign(first,first.Group,0);
            Check(layout.HasExternal(doc) && layout.Star(first)==0,"unpin keeps reference");
            layout.Airy=false;layout.Follow=false;layout.ManualOnly=true;
            layout.Standalone.Add(folder);
            layout.Loose[folder]=new System.Drawing.PointF(83.5f,55.25f);
            Check(layout.Save(),"save");
            var cfg=new XmlDocument{XmlResolver=null};cfg.Load(config);
            Check(cfg.DocumentElement.GetAttribute("glass")=="smoke" &&
                !cfg.DocumentElement.HasAttribute("airy"),"new glass setting");
            var m=new Layout(config);
            Check(!m.Airy && !m.Follow && m.ManualOnly && !m.Broken,"new settings round trip");
            var fresh=Inventory.Read(own,shared);
            m.AppendExternal(fresh);m.AppendExternal(fresh);
            Check(fresh.All.Count==7 && fresh.All.Count(x=>x.External)==5,"reload is idempotent");
            Check(m.HasExternal(folder) && m.HasExternal(doc) && fresh.All.Single(t=>t.Path==folder).Folder,"types persisted");
            long order=m.Star(lnk);
            var released=fresh.All.Where(t=>m.Group(t)==bucket&&!m.Standalone.Contains(t.Path)).ToArray();
            Check(m.Remove(bucket,released) && m.Group(desktop)==desktop.Group &&
                m.HasExternal(link) && m.Standalone.Contains(link)&&m.Star(lnk)==order,"external items released");
            Check(m.Standalone.Contains(folder) && m.Loose[folder].Y==55.25f,"standalone folder round trip");
            Check(m.Remove(1) && m.Destination(4)==3 && m.Group(lnk)==3 && m.Group(dir)==3 &&
                m.Remove(3) && m.Group(lnk)==0 && m.Group(dir)==0 && m.Star(lnk)==order,"external fallback");
            m.Airy=true;Check(m.Save(),"save after group deletion");
            Check(before.All(kv=>File.Exists(kv.Key) && kv.Value==File.GetLastWriteTimeUtc(kv.Key)) &&
                Directory.GetFiles(root,"*",SearchOption.AllDirectories).Length==before.Count+1,
                "sources unchanged");
            File.Delete(note);
            var again=new Layout(config);fresh=Inventory.Read(own,shared);again.AppendExternal(fresh);
            Check(released.All(t=>again.Standalone.Contains(t.Path)),"disbanded external items remain independent");
            var stale=fresh.All.Single(t=>t.Path==note);
            Check(again.Airy && stale.External && !Inventory.Available(stale),"missing retained");
            Directory.CreateDirectory(note);
            Check(!Inventory.Available(stale),"folder cannot replace file");
            again.Forget(stale);again.Forget(lnk);Check(again.Save(),"remove references");
            again=new Layout(config);fresh=Inventory.Read(own,shared);again.AppendExternal(fresh);
            Check(fresh.All.Count==5 && !again.HasExternal(note) && !again.HasExternal(link)
                && File.Exists(link) && Directory.Exists(note),"forget never deletes originals");
            Check(again.Standalone.Contains(folder) && again.Loose.ContainsKey(folder) && again.Group(dir)==0 &&
                again.Places.Length==3,"loose folder survived group removal");
            again.Forget(dir);
            Check(!again.Standalone.Contains(folder) && !again.Loose.ContainsKey(folder) &&
                !again.HasExternal(folder) && Directory.Exists(folder),"forget clears folder position and label only");
            File.WriteAllText(config,"<edge><label key='\\\\unc\\folder' external='folder' bucket='0' pin='1'/>"+
                "<label key='D:\\x.txt:bad' external='file' bucket='0' pin='1'/></edge>");
            Check(new Layout(config).Labels.Count==0,"reject unsafe references in XML");
            var large=new Layout(config);
            string current=File.ReadAllText(config);
            large.Places[0].Name=new string('x',1500001);
            Check(!large.Save() && File.ReadAllText(config)==current,"keep good profile if size exceeds read limit");
        }
        public static int Main()
        {
            string parent=Path.GetFullPath(Path.GetTempPath());
            string name="ExternalShelf-"+Guid.NewGuid().ToString("N");
            string root=Path.GetFullPath(Path.Combine(parent,name));
            if(!String.Equals(Path.GetDirectoryName(root),parent.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)
                || Path.GetFileName(root)!=name || Directory.Exists(root))return 1;
            Directory.CreateDirectory(root);
            try{
                Run(root);Console.WriteLine("External assertions: "+checks);return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
            finally{
                if(Directory.Exists(root) && (File.GetAttributes(root)&FileAttributes.ReparsePoint)==0)
                    Directory.Delete(root,true);
            }
        }
    }
}
