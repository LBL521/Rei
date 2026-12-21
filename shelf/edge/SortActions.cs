using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        string BeforeSort {get{return Path.Combine(Path.GetDirectoryName(prefs.FileName),"desktop-groups.before-sort.xml");}}

        void SortDesktop(bool confirm)
        {
            if(test||drag!=null||looseHeld!=null)return;
            if(confirm)Reload();
            if(inventory.Skipped!=0||prefs.Broken||(!prefs.NativeIcons&&!Covered())){
                Alert("有桌面项目暂时无法识别，请刷新后再整理。");return;
            }
            var plan=new SmartSort(DesktopEntries());
            if(plan.Count==0)return;
            if(confirm){
                string prompt="将按名称和文件类型重新整理 "+plan.Count+" 项，替换当前分组。\n\n"+plan.Summary()+
                    (prefs.NativeIcons?"\n\n分组只添加入口，Windows 原图标和文件都保留在原位。":
                    "\n\n只在组内显示已收纳的图标，原文件保持原位。独立图标由收纳程序显示和拖动。")+
                    "\n可在「…」里恢复首次整理前的分组。";
                if(MessageBox.Show(prompt,"整理桌面",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK)return;
                var latest=Inventory.Read();
                var paths=new System.Collections.Generic.HashSet<string>(latest.All.Select(t=>t.Path),StringComparer.OrdinalIgnoreCase);
                if(latest.Skipped!=0||!paths.SetEquals(inventory.All.Where(t=>!t.External).Select(t=>t.Path))){
                    Reload();Alert("桌面项目刚刚有变化，请重新确认分类。");return;
                }
            }
            // Keep the original rollback point across repeated sorts. Save the
            // generated profile atomically before changing the running view.
            string source=prefs.Sorted&&File.Exists(BeforeSort)?prefs.FileName:BeforeSort;
            if(!prefs.Save(source)){Alert("未能保存原布局，已取消整理。");return;}
            var next=new Layout(prefs.FileName,source);
            if(next.Broken){Alert("未能读取原布局，已取消整理。");return;}
            plan.Apply(next,work.Width,work.Height);
            ActivateLayout(next);
        }

        void RestoreBeforeSort()
        {
            if(test||drag!=null||looseHeld!=null||!File.Exists(BeforeSort))return;
            var next=new Layout(prefs.FileName,BeforeSort);
            if(next.Broken){Alert("无法读取整理前的布局。");return;}
            next.NativeIcons=prefs.NativeIcons;
            if(MessageBox.Show("恢复整理前的 "+next.Places.Length+" 个分组吗？\n\n保留当前的桌面图标显示方式，原文件不受影响。",
                "恢复整理前的分组",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
            next.Arrange(work.Width,work.Height,false);
            ActivateLayout(next);
        }

        void ActivateLayout(Layout next)
        {
            if(!next.Save()){Alert("布局未能保存，保留当前分组。");return;}
            Park(next.NativeIcons);
            prefs=next;
            fitPending=prefs.NativeIcons;
            undo=null;stacked=privateShown=checkedItems=false;
            foreach(var z in zones)z.Page=prefs.Pages[z.N];
            Reload();
        }
    }
}
