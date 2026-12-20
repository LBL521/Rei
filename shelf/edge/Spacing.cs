using System;
using System.Drawing;
using System.Linq;
using Forms=System.Windows.Forms;

namespace Shelf.Edge {
    internal sealed partial class EdgeApp {
        System.Collections.Generic.IEnumerable<TileEntry> SpecialEntries()
        {
            yield return new TileEntry{Name="此电脑",Path=":pc",Group=4};
            yield return new TileEntry{Name="回收站",Path=":bin",Group=4};
            if(papers!=null)yield return new TileEntry{Name="论文资料",Path=":papers",Folder=true,Group=0};
        }
        System.Collections.Generic.IEnumerable<TileEntry> DesktopEntries()
        {
            return SpecialEntries().Concat(inventory.All);
        }
        bool InGroup(TileEntry item)
        {
            return prefs.Places.Length>0&&!prefs.Standalone.Contains(item.Path)&&(item.Path.StartsWith(":")||item.External||!prefs.ManualOnly||prefs.Labels.ContainsKey(item.Path));
        }
        void Collect(TileEntry t,int n)
        {
            if(t==null||n<0||n>=zones.Count)return;
            Layout.Mark prior;
            prefs.Labels.TryGetValue(t.Path,out prior);
            bool single=prefs.Standalone.Remove(t.Path);
            undo=delegate{
                if(single)prefs.Standalone.Add(t.Path);
                if(prior!=null)prefs.Labels[t.Path]=prior;else prefs.Labels.Remove(t.Path);
                OptionsChanged();
            };
            ShowItem(t,n,DateTime.UtcNow.Ticks);
        }
        void SaveManual()
        {
            foreach(var p in prefs.Places)p.Home=p.Copy();
        }
        void SelectPreset(string mode,bool write=true)
        {
            if(write)undo=null;
            if(prefs.Mode==""||prefs.Mode=="free")SaveManual();
            prefs.AutoSpace=false;stacked=false;privateShown=false;
            prefs.Mode=mode;
            if(mode=="free"){
                for(int i=0;i<prefs.Places.Length;i++){
                    var p=prefs.Places[i];
                    if(p.Home==null)continue;
                    var copy=p.Home.Copy();copy.Name=p.Name;copy.Home=p.Home;
                    prefs.Places[i]=copy;prefs.Clamp(i,work.Width,work.Height);
                }
            }else Presets.Apply(prefs,mode,work.Width,work.Height);
            fitPending=prefs.NativeIcons;
            if(write)OptionsChanged();
        }
        void FocusLayout(int n)
        {
            if(prefs.Mode=="focus"){
                // An intentionally closed column should stay closed while the
                // user switches between groups in the opposite column.
                var column=prefs.Places[n].Left;
                var others=prefs.Places.Where(p=>p.Left!=column).ToDictionary(p=>p,p=>p.Copy());
                Presets.Apply(prefs,prefs.Mode,work.Width,work.Height,n);
                if(others.All(q=>q.Key.Left==q.Value.Left))
                    foreach(var q in others){q.Key.Top=q.Value.Top;q.Key.Collapsed=q.Value.Collapsed;}
            }
            else if(prefs.Mode=="right"||prefs.Mode=="top")
                Presets.Apply(prefs,prefs.Mode,work.Width,work.Height,n);
            else if(prefs.Mode=="sides"){
                var p=prefs.Places[n];
                var bounds=new RectangleF((float)p.Left,(float)Math.Min(p.Top,work.Height-p.Height),(float)p.Width,(float)p.Height);
                if(zones.Any(z=>z.N!=n&&bounds.IntersectsWith(LooseGroup(z))))
                    Presets.Apply(prefs,prefs.Mode,work.Width,work.Height,n);
            }
        }
        void Unfold(Zone z)
        {
            if(prefs.Places[z.N].Collapsed)FocusLayout(z.N);
            if(prefs.Mode!="focus")prefs.Places[z.N].Collapsed=false;
            prefs.Clamp(z.N,work.Width,work.Height);
            BringForward(z);
        }
        static readonly string[] Modes={"focus","right","sides","top","grid","free"};
        static readonly string[] LayoutNames={"两侧各展开一组","靠右紧凑","左右两侧","顶部折叠","居中网格","我的摆放"};
        void LayoutOptions(Forms.ToolStripItemCollection list)
        {
            if(prefs.NativeIcons){
                Option(list,"让分组避开桌面图标",delegate{stacked=false;FitToDesktop(true);OptionsChanged();});
                list.Add(new Forms.ToolStripSeparator());
            }
            for(int i=0;i<Modes.Length;i++){
                string mode=Modes[i];
                if(mode=="free"&&!prefs.Places.Any(p=>p.Home!=null))continue;
                Option(list,(mode==prefs.Mode?"✓  ":"　 ")+LayoutNames[i],delegate{SelectPreset(mode);});
            }
        }
    }
}
