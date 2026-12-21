using System;
using System.IO;
using System.Linq;

namespace Shelf.Edge
{
    internal static class SmartSortTests
    {
        static void Check(bool success,string message)
        {
            if(!success)throw new InvalidOperationException(message);
        }
        static TileEntry Item(string name,bool folder=false,bool shared=false,bool external=false)
        {
            return Inventory.Describe(@"C:\Samples\"+name,folder,shared,external);
        }
        public static void Main()
        {
            string dir=Path.Combine(Path.GetTempPath(),"qx-sort-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string file=Path.Combine(dir,"active.xml"),backup=Path.Combine(dir,"previous.xml");
            try{
                var entries=new[]{
                    new TileEntry{Path=":papers",Name="论文资料",Folder=true},
                    new TileEntry{Path=":pc",Name="此电脑"},
                    new TileEntry{Path=":bin",Name="回收站"},
                    Item("论文资料.zip"),Item("开题.pptx"),Item("微信.lnk",false,true),
                    Item("优秀班集体答辩.docx"),Item("课程作业",true),Item("OpenCode.lnk"),
                    Item("摄影素材.xlsx"),Item("a.JPG"),Item("Steam.url"),
                    Item("个人证明材料",true),Item("通知.PDF"),Item("未命名",true),
                    Item("文献笔记.pdf",false,false,true),Item("docs.pdf",true)
                };
                string[] expected={"论文课程","常用工具","常用工具","论文课程","论文课程","常用工具",
                    "校园事务","论文课程","AI 与开发","创作素材","创作素材","游戏娱乐","文档资料",
                    "文档资料","待确认","论文课程","待确认"};
                var current=new Layout(file);
                current.Places=current.Places.Take(2).ToArray();
                current.Places[0].Name="原来的分组";current.Places[1].Name="第二组";
                current.Mode="free";current.Arrange(1440,762,true);
                current.Assign(entries[15],1,123);current.Standalone.Add(entries[4].Path);
                Check(current.Save(backup),"create rollback");
                var plan=new SmartSort(entries.Concat(entries));
                Check(plan.Count==entries.Length,"deduplicate input");
                var next=new Layout(file,backup);
                plan.Apply(next,1440,762);
                Check(next.Save(),"apply");
                next=new Layout(file);
                Check(next.Sorted&&next.ManualOnly&&next.NativeIcons&&next.Mode=="right"&&next.Places.Length==8,"native mode survives sort");
                Check(next.Standalone.Count==0&&next.Labels.Count==entries.Length,"membership");
                for(int i=0;i<entries.Length;i++)
                    Check(next.Title(next.Group(entries[i]))==expected[i],"classification "+i);
                Check(next.HasExternal(entries[15].Path)&&next.Star(entries[15])==123,"external pin");
                for(int i=0;i<8;i++){
                    var trial=new Layout(file);
                    var released=entries.Where(t=>trial.Group(t)==i).ToArray();
                    Check(trial.Remove(i,released)&&trial.Save(Path.Combine(dir,"removed.xml")),"disband");
                    trial=new Layout(Path.Combine(dir,"removed.xml"));
                    Check(trial.Standalone.SetEquals(released.Select(t=>t.Path)),"standalone after reopening");
                    foreach(var item in entries.Except(released))
                        Check(trial.Title(trial.Group(item))==next.Title(next.Group(item)),"unrelated item");
                }
                var a=entries[3];var b=entries[4];
                next.Standalone.Add(b.Path);
                Check(next.Relabel(a.Path,b.Path)&&!next.Relabel(a.Path,b.Path)&&!next.Standalone.Contains(b.Path),"rename collision");
                Check(next.Labels.ContainsKey(b.Path)&&!next.Labels.ContainsKey(a.Path),"new identity");
                while(next.Places.Length>1)next.Remove(next.Places.Length-1,entries.Where(t=>next.Group(t)==next.Places.Length-1).ToArray());
                next.ClearLast(entries);Check(next.Save(),"last group");
                next=new Layout(file);
                Check(next.NativeIcons&&next.Places.Length==0&&next.HasExternal(entries[15].Path),"last group reload");
                Check(next.Add("新组",1440,762)==0,"add after empty");
                var original=new Layout(file,backup);
                Check(original.Save()&&new Layout(file).NativeIcons&&original.Title(0)=="原来的分组"&&
                    original.Standalone.Contains(entries[4].Path)&&!original.Sorted&&original.Places.Length==2,"restore original");
                Console.WriteLine("SmartSort OK: name and type rules, pins, each of 8 groups dissolved and reopened, last group, recreate, rename, restore.");
            }finally{
                foreach(string f in new[]{file,backup,Path.Combine(dir,"removed.xml")})if(File.Exists(f))File.Delete(f);
                Directory.Delete(dir,false);
            }
        }
    }
}
