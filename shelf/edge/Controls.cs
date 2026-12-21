using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        static readonly HashSet<string> Openable=new HashSet<string>(
            (".doc .docx .ppt .pptx .xls .xlsx .pdf .epub .txt .rtf .md .wps .et .dps .csv .xmind .mp3 .wav .flac .m4a .aac "+
             ".png .jpg .gif .bmp .jpeg .webp .tiff .heic .avif .mp4 .avi .mkv .webm .mov .wmv .zip .rar .7z").Split(' '),
            StringComparer.OrdinalIgnoreCase);
        static bool CanOpen(TileEntry t){return t.Folder||t.Link||Openable.Contains(Path.GetExtension(t.Path));}
        readonly Forms.Timer privacy=Timer(30000);
        string trialAction;
        void Conceal(){
            privacy.Stop();if(!privateShown)return;
            privateShown=false;Rebuild();
        }
        void Act(TileEntry item,bool reveal)
        {
            if(item.Personal && !privateShown){
                privateShown=true;Rebuild();
                if(!test){privacy.Stop();privacy.Start();}
                return;
            }
            if(test){trialAction=item.Path;return;}
            try{
                if(item.Path==":papers")Inventory.OpenPapers();
                else if(item.Path==":pc"||item.Path==":bin"){
                    string shell=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                    using(Process.Start(new ProcessStartInfo(shell,item.Path==":pc"?"shell:MyComputerFolder":"shell:RecycleBinFolder"){UseShellExecute=false})){}
                }else{
                    if(!Inventory.Available(item)){Alert("这个项目已发生变化，已重新读取桌面。");Reload();return;}
                    if(item.External)ExternalItems.Open(item,reveal);
                    else if(reveal || !CanOpen(item))ShellItems.Reveal(item.Path);
                    else ShellItems.Open(item.Path);
                }
                Conceal();
            }catch(Exception){Alert("无法打开，请检查文件位置或关联应用。");}
        }
        void ShowItem(TileEntry t,int group,long star)
        {
            stacked=false;
            prefs.Assign(t,group,star);
            var z=zones[group];Unfold(z);
            Save();Rebuild();
            int index=z.Items.FindIndex(x=>x.Path==t.Path);
            if(index>=0&&z.Capacity>0){z.Page=index/z.Capacity;Draw(z);}
        }
        void Change(TileEntry t,int group,long star)
        {
            int old=prefs.Group(t);long pin=prefs.Star(t);
            if(group==old && pin==star)return;
            undo=delegate{ShowItem(t,old,pin);};
            ShowItem(t,group,star);
        }
        void Undo(){var action=undo;undo=null;if(action!=null)action();}
        void OptionsChanged(){Rebuild();Save();}
        void RemoveExternal(TileEntry item)
        {
            int prior=prefs.Group(item);long pin=prefs.Star(item);
            bool single=prefs.Standalone.Contains(item.Path);
            Drawing.PointF point;bool placed=prefs.Loose.TryGetValue(item.Path,out point);
            prefs.Forget(item);Save();Reload();
            undo=delegate{
                prefs.Assign(item,prior,pin);
                if(single)prefs.Standalone.Add(item.Path);
                if(placed)prefs.Loose[item.Path]=point;
                Save();Reload();
            };
        }
        void Edit(Zone z)
        {
            if(z==null && zones.Count>=10){Alert("最多可放 10 个分组。");return;}
            using(var dialogFont=new Drawing.Font("Microsoft YaHei UI",10))
            using(var dialog=new Forms.Form()){
                dialog.Text=z==null?"新建桌面分组":"重命名分组";
                dialog.AutoScaleMode=Forms.AutoScaleMode.Dpi;
                dialog.AutoScaleDimensions=new Drawing.SizeF(96,96);
                dialog.StartPosition=Forms.FormStartPosition.CenterScreen;
                dialog.FormBorderStyle=Forms.FormBorderStyle.FixedDialog;
                dialog.MaximizeBox=dialog.MinimizeBox=false;dialog.ShowInTaskbar=false;
                dialog.Icon=icon;dialog.Font=dialogFont;
                dialog.ClientSize=new Drawing.Size(346,150);
                var label=new Forms.Label{Text="分组名称",Left=20,Top=16,Width=300,Height=24};
                var input=new Forms.TextBox{Text=z==null?"":prefs.Title(z.N),Left=20,Top=44,Width=305,MaxLength=12};
                var ok=new Forms.Button{Text=z==null?"新建":"保存",Left=235,Top=96,Width=90,Height=34,DialogResult=Forms.DialogResult.OK};
                var cancel=new Forms.Button{Text="取消",Left=135,Top=96,Width=90,Height=34,DialogResult=Forms.DialogResult.Cancel};
                EventHandler update=delegate{
                    string val=input.Text.Trim();bool exists=zones.Any(a=>a!=z&&String.Equals(prefs.Title(a.N),val,StringComparison.OrdinalIgnoreCase));
                    ok.Enabled=val.Length>0&&!exists;
                    label.Text=exists?"已有同名分组，请换个名称":"分组名称";
                };
                input.TextChanged+=update;update(null,null);dialog.Controls.AddRange(new Forms.Control[]{label,input,ok,cancel});
                dialog.AcceptButton=ok;dialog.CancelButton=cancel;
                dialog.Shown+=delegate{dialog.Activate();input.Focus();input.SelectAll();};
                if(dialog.ShowDialog()!=Forms.DialogResult.OK||!ok.Enabled)return;
                undo=null;
                if(z==null){
                    int index=prefs.Add(input.Text.Trim(),work.Width,work.Height);
                    if(index>=0){
                        if(!Tabs&&prefs.Mode!="free")Presets.Apply(prefs,prefs.Mode,work.Width,work.Height,index);
                        if(prefs.Mode!="focus")prefs.Places[index].Collapsed=false;
                        if(prefs.NativeIcons)fitPending=true;
                    }
                }
                else prefs.Places[z.N].Name=input.Text.Trim();
                OptionsChanged();
            }
        }
        void RemoveZone(Zone z)
        {
            bool last=zones.Count==1;
            var members=DesktopEntries().Where(t=>InGroup(t)&&prefs.Group(t)==z.N).ToArray();
            string note=last?"这是最后一个分组。将恢复 Windows 原生桌面，可从托盘重新建组。":members.Length==0?"这是一个空分组。":prefs.NativeIcons?
                "将移除组内 "+members.Length+" 个快捷入口，Windows 桌面上的图标保留在原位。":"组内 "+members.Length+" 个图标会直接放到桌面空位。";
            if(!test&&MessageBox.Show("解散「"+prefs.Title(z.N)+"」分组吗？\n\n"+note+"原文件和其他分组的内容保持不变。","解散分组",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
            var places=prefs.Places.Select(p=>{var copy=p.Copy();copy.Home=p.Home==null?null:p.Home.Copy();return copy;}).ToArray();
            var labels=prefs.Labels.ToDictionary(k=>k.Key,k=>new Layout.Mark{Bucket=k.Value.Bucket,
                Pin=k.Value.Pin,External=k.Value.External,Folder=k.Value.Folder,Automatic=k.Value.Automatic});
            var panels=prefs.Panels.Select(p=>p.Copy()).ToArray();
            var pages=zones.Select(g=>g.Page).ToArray();
            string mode=prefs.Mode;
            bool native=prefs.NativeIcons,manual=prefs.ManualOnly;
            var previous=prefs.Standalone.ToArray();
            if(last){
                Park();prefs.ClearLast(DesktopEntries());stacked=false;
                fitPending=checkedItems=false;
            }else if(!prefs.Remove(z.N,members))return;
            var released=prefs.Standalone.Except(previous,StringComparer.OrdinalIgnoreCase).ToArray();
            privateShown=false;
            undo=delegate{
                if(last){prefs.NativeIcons=native;prefs.ManualOnly=manual;checkedItems=false;fitPending=native;}
                prefs.Standalone.ExceptWith(released);
                prefs.Panels.Clear();prefs.Panels.AddRange(panels);
                pages.CopyTo(prefs.Pages,0);
                prefs.Places=places;prefs.Mode=mode;prefs.Labels.Clear();
                foreach(var entry in labels)prefs.Labels.Add(entry.Key,entry.Value);
                prefs.Arrange(work.Width,work.Height,false);
                fitPending=prefs.NativeIcons;
                foreach(var q in zones)q.Page=pages[q.N];OptionsChanged();
            };
            if(!Tabs&&mode!="free"&&!(prefs.NativeIcons&&mode=="right"))Presets.Apply(prefs,mode,work.Width,work.Height);
            fitPending=prefs.NativeIcons&&!last;
            foreach(var q in zones)q.Page=prefs.Pages[q.N];
            OptionsChanged();
        }
        void InitTray()
        {
            privacy.Tick+=delegate{if(drag==null&&!handling&&!menu.Visible&&popup==null)Conceal();};
            dismiss.Tick+=delegate{
                var active=popup??menu;
                if(!active.Visible){dismiss.Stop();return;}
                var pos=Forms.Cursor.Position;
                if(active.Bounds.Contains(pos) || active.Items.OfType<Forms.ToolStripMenuItem>().Any(x=>x.HasDropDownItems&&x.DropDown.Visible&&x.DropDown.Bounds.Contains(pos)))
                    away=0;
                else if(++away>40 || Desktop.PrimaryHeld())active.Close();
                if(Desktop.EscapeHeld())active.Close();
            };
            icon=Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
            menu=new Forms.ContextMenuStrip{ShowImageMargin=false};
            menu.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
                Fill(menu,null,null);e.Cancel=false;
            };
            menu.Opened+=delegate{away=0;dismiss.Start();};
            tray=new Forms.NotifyIcon{Text="Rei · 单击显示或隐藏分组，右键设置",Icon=icon,ContextMenuStrip=menu,Visible=true};
            tray.MouseClick+=delegate(object s,Forms.MouseEventArgs e){if(e.Button==Forms.MouseButtons.Left)Visible(!enabled);};
        }
        void Option(Forms.ToolStripItemCollection list,string label,Action action)
        {
            var row=new Forms.ToolStripMenuItem(label.Replace("&","&&")){Padding=new Forms.Padding(9,5,10,5)};
            row.Click+=delegate{
                if(handling||ended)return;
                handling=true;
                Post(new Action(delegate{
                    try{if(!ended)action();}finally{handling=false;}
                }));
            };
            list.Add(row);
        }
        Forms.ContextMenuStrip popup;
        readonly Forms.Timer dismiss=Timer(125);
        int away;
        void Menu(Zone z,TileEntry item,bool layouts=false)
        {
            if(handling||test||ended)return;
            if(popup!=null)popup.Close();
            var strip=new Forms.ContextMenuStrip{ShowImageMargin=false};
            popup=strip;
            strip.Closed+=delegate{
                if(strip==popup)popup=null;
                Post(new Action(strip.Dispose));
            };
            if(layouts)LayoutOptions(strip.Items);else Fill(strip,z,item);
            strip.Show(Forms.Cursor.Position);away=0;dismiss.Start();
        }
        void Fill(Forms.ContextMenuStrip strip,Zone z,TileEntry item)
        {
            var list=strip.Items;
            while(list.Count>0){var entry=list[0];list.RemoveAt(0);entry.Dispose();}
            if(item!=null){
                if(CanOpen(item))Option(list,"打开",delegate{Act(item,false);});
                Option(list,"在文件夹中显示",delegate{Act(item,true);});
                list.Add(new Forms.ToolStripSeparator());
                long star=prefs.Star(item);
                Option(list,star==0?"置顶到本组":"取消置顶",delegate{Change(item,z.N,star==0?DateTime.Now.Ticks:0);});
                var sub=new Forms.ToolStripMenuItem("移到其他分组"){Padding=new Forms.Padding(9,5,10,5)};
                foreach(var other in zones.Where(a=>a!=z)){
                    int n=other.N;Option(sub.DropDownItems,prefs.Title(n),delegate{Change(item,n,star);});
                }
                list.Add(sub);
                if(item.External)Option(list,"移除入口，保留原文件",delegate{RemoveExternal(item);});
                else if(!prefs.ManualOnly&&prefs.Labels.ContainsKey(item.Path))Option(list,"恢复自动归类",delegate{Change(item,prefs.Destination(item.Group),0);});
                if(!item.External||!prefs.NativeIcons)Option(list,prefs.NativeIcons?"移出分组，保留桌面图标":"单独放在桌面",delegate{PutOnDesktop(item,null);});
                if(undo!=null)Option(list,"撤销上次调整",Undo);
                return;
            }
            Option(list,"搜索桌面文件和软件",ShowSearch);
            if(prefs.NativeIcons&&papers!=null)Option(list,"打开「论文资料」",delegate{Act(new TileEntry{Path=":papers",Name="论文资料",Folder=true},false);});
            if(enabled){
                if(z!=null&&!stacked){
                    Option(list,Folded(z)?"展开此栏":"折叠此栏",delegate{Toggle(z);});
                    Option(list,"重命名分组…",delegate{Edit(z);});
                    Option(list,zones.Count==1?"解散最后一组，恢复原桌面…":prefs.NativeIcons?"解散分组，保留桌面图标…":"解散分组，图标放回桌面…",delegate{RemoveZone(z);});
                }
                Option(list,prefs.Sorted?"重新按名称和类型整理…":"按名称和类型整理…",delegate{SortDesktop(true);});
                if(prefs.Sorted&&!test&&File.Exists(BeforeSort))Option(list,"恢复整理前的分组…",RestoreBeforeSort);
                if(zones.Count<10)Option(list,"＋ 新建分组…",delegate{if(stacked)Stack();Edit(null);});
                if(undo!=null)Option(list,"撤销上次调整",Undo);
                if(privateShown)Option(list,"隐藏个人资料名称",Conceal);
                list.Add(new Forms.ToolStripSeparator());
                if(!prefs.NativeIcons&&zones.Count>0)
                    Option(list,Tabs?"切回独立分组":"切换为双栏标签",delegate{SwitchLayout(!Tabs);});
                if(zones.Count>0)Option(list,stacked?"展开分组":"全部收起",Stack);
                if(!prefs.Sorted&&zones.Count>0&&prefs.Standalone.Count>0)Option(list,prefs.NativeIcons?"为全部桌面项目添加分组入口":"让单独图标重新入组",delegate{
                    prefs.Standalone.Clear();prefs.ManualOnly=false;undo=null;OptionsChanged();
                });
                if(!prefs.Sorted&&zones.Count>0)Option(list,prefs.ManualOnly?"恢复自动分组":"只显示手动收纳的项目",delegate{
                    prefs.ManualOnly=!prefs.ManualOnly;privateShown=false;
                    foreach(var q in zones)q.Page=0;
                    OptionsChanged();
                });
                Option(list,prefs.Locked?"解锁布局":"锁定布局",delegate{prefs.Locked=!prefs.Locked;OptionsChanged();});
                if(Tabs)TabOptions(list);
                else Option(list,prefs.Airy?"切换为深色半透明":"切换为透明底色",delegate{prefs.Airy=!prefs.Airy;OptionsChanged();});
                var layouts=new Forms.ToolStripMenuItem("一键布局"){Padding=new Forms.Padding(9,5,10,5)};
                LayoutOptions(layouts.DropDownItems);list.Add(layouts);
                if(Waiting)Option(list,"立即重试显示分组",delegate{Visible(true);});
                else Option(list,"刷新桌面",delegate{Reload();Visible(true);});
                list.Add(new Forms.ToolStripSeparator());
            }
            if(zones.Count>0)IconOptions(list);
            Option(list,(prefs.Follow?"✓  ":"")+"跟随桌面图标一起显隐",delegate{
                prefs.Follow=!prefs.Follow;Save();Visible(true);
            });
            Option(list,prefs.NativeIcons?(enabled?"隐藏分组":"显示分组"):(enabled?"切回 Windows 原桌面":"显示整理后的桌面"),delegate{Visible(!enabled);});
            Option(list,prefs.NativeIcons?"退出Rei":"退出并恢复原桌面",Exit);
        }
    }
}
