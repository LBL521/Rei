using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Shelf.Edge
{
    // A snapshot, not an ongoing rule. A rename, a refresh, or dissolving a
    // group must never re-run the classifier over the user's other choices.
    internal sealed class SmartSort
    {
        static readonly string[] Titles={"论文课程","常用工具","校园事务","AI 与开发","创作素材","游戏娱乐","文档资料","待确认"};
        // Groups.Classify returns research, media, campus, development,
        // utilities, games, personal, and unknown in that order.
        static readonly int[] Category={0,4,2,3,1,5,6,7};
        static readonly int[] Templates={0,2,5,5,1,3,4,5};
        static readonly HashSet<string> Documents=new HashSet<string>(
            ".doc .docx .xls .xlsx .ppt .pptx .csv .pdf .rtf .txt .wps .et .dps .md .odt .ods .odp".Split(' '),
            StringComparer.OrdinalIgnoreCase);
        readonly List<TileEntry>[] groups=Titles.Select(t=>new List<TileEntry>()).ToArray();
        internal readonly int Count;
        internal SmartSort(IEnumerable<TileEntry> items)
        {
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var item in items){
                if(!seen.Add(item.Path))continue;
                groups[Classify(item)].Add(item);
            }
            Count=seen.Count;
        }
        internal static int Classify(TileEntry item)
        {
            if(item.Path==":papers")return 0;
            if(item.Path==":pc"||item.Path==":bin")return 1;
            string name=Path.GetFileName(item.Path);
            int category=Category[Groups.Classify(name,item.Folder)];
            if(category!=7)return category;
            if(!item.Folder&&Documents.Contains(Path.GetExtension(name)))return 6;
            if(name.Contains("提交材料")||name.Contains("申报材料"))return 6;
            return 7;
        }
        internal string Summary()
        {
            return String.Join(Environment.NewLine,Enumerable.Range(0,groups.Length)
                .Where(i=>groups[i].Count>0).Select(i=>Titles[i]+"    "+groups[i].Count+" 项"));
        }
        internal void Apply(Layout layout,double width,double height)
        {
            if(Count==0)throw new InvalidOperationException();
            var slots=new List<Placement>();
            var marks=new Dictionary<string,Layout.Mark>(StringComparer.OrdinalIgnoreCase);
            for(int i=0;i<groups.Length;i++){
                if(groups[i].Count==0)continue;
                int n=slots.Count;
                slots.Add(new Placement{Name=Titles[i],Template=Templates[i],Collapsed=n>=2});
                foreach(var item in groups[i])
                    marks.Add(item.Path,new Layout.Mark{Bucket=n,Pin=layout.Star(item),External=item.External,Folder=item.Folder});
            }
            layout.Labels.Clear();
            foreach(var entry in marks)layout.Labels.Add(entry.Key,entry.Value);
            layout.Places=slots.ToArray();
            layout.Panels.Clear();Array.Clear(layout.Pages,0,layout.Pages.Length);
            layout.Standalone.Clear();
            layout.Sorted=layout.ManualOnly=layout.NewItemsReady=layout.DesktopOnDisband=true;
            // Categorization must never change who handles the desktop.
            layout.AutoSpace=false;
            layout.Mode=layout.NativeIcons?"right":"focus";
            Presets.Apply(layout,layout.Mode,width,height);
        }
    }
}
