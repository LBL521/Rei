using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    // The process that loads Explorer extensions exits when its menu or dialog
    // closes. Explorer plug-ins are not retained by the desktop renderer.
    internal static class FileAction
    {
        internal const int More=10,Rename=11,Refresh=12,Failed=13,Missing=14,NoProperties=15,MenuTimedOut=16;
        internal const string Bin="::{645FF040-5081-101B-9F08-00AA002F954E}";
        internal const string Computer="::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
        internal static int Run(string[] args)
        {
            try{
                int x,y;
                if(args.Length!=5||!int.TryParse(args[2],out x)||!int.TryParse(args[3],out y))return Failed;
                string file;
                using(var r=new StreamReader(Console.OpenStandardInput(),new UTF8Encoding(false,true)))file=r.ReadLine();
                if(string.IsNullOrEmpty(file)||file.Length>32768)return Failed;
                string action=args[1];
                bool special=file==Bin||file==Computer;
                TileEntry item;
                // This is the isolated --file-action process only. Time out
                // before the menu is shown, never during an invocation.
                using(var loading=action=="menu"?new ShellMenu.LoadDeadline(8000,
                    delegate{Environment.Exit(MenuTimedOut);}):null){
                    item=special?null:Inventory.Dropped(file);
                    if(!special&&item==null)return Missing;
                    if(action=="menu"||action=="test-menu-properties"){
                        action=ShellMenu.Show(file,new Point(x,y),args[4]=="1",action=="test-menu-properties",loading);
                        if(loading!=null&&!loading.Ready())return MenuTimedOut;
                        if(action==null)return 0;
                        if(action=="organize")return More;
                        if(action=="fallback")return Failed;
                        if(action=="rename")return special?Failed:Rename;
                    }
                }
                // Read-only integration check, including Unicode transport to a real STA.
                if(action=="probe"){
                    var verbs=ShellMenu.Probe(file);
                    return new[]{"copy","cut","rename","delete","properties"}.All(v=>verbs.Contains(v))?0:Failed;
                }
                if(action=="properties"&&!special)return ShellMenu.Properties(file)?0:NoProperties;
                if(action=="delete"){
                    if(special||!Inventory.Available(item))return Missing;
                    string label=item.Link?"快捷方式":item.Folder?"文件夹及其内容":"文件";
                    string note=item.External?"这会删除原位置的"+label+"。只想取消收纳，请选择「Rei」里的「移除入口」。":
                        item.Shared?"公共桌面的其他用户也会受到影响。":"Windows 将按系统设置处理删除。";
                    var result=Forms.MessageBox.Show("确定删除这个"+label+"吗？\r\n\r\n"+file+"\r\n\r\n"+note,
                        "确认删除"+label,Forms.MessageBoxButtons.YesNo,Forms.MessageBoxIcon.Warning,Forms.MessageBoxDefaultButton.Button2);
                    if(result!=Forms.DialogResult.Yes)return 0;
                    if(!Inventory.Available(item))return Missing;
                    return ShellMenu.Verb(file,"delete")?Refresh:Failed;
                }
                if(action=="paste"&&item!=null&&!item.Folder)
                    file=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                return ShellMenu.Verb(file,action)?0:Failed;
            }catch(Exception){return Failed;}
        }

        [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(int id);
        internal static Process Start(string path,string action,Point at,bool extended)
        {
            if(action!="menu"&&action!="probe"&&action!="delete"&&action!="copy"&&action!="cut"&&
                action!="paste"&&action!="properties")throw new ArgumentException("Unknown action");
            var start=new ProcessStartInfo(Forms.Application.ExecutablePath,
                "--file-action "+action+" "+at.X+" "+at.Y+" "+(extended?"1":"0")){
                UseShellExecute=false,RedirectStandardInput=true,CreateNoWindow=true,WorkingDirectory=Program.Base};
            var p=Process.Start(start);
            try{
                if(action!="probe")AllowSetForegroundWindow(p.Id);
                var bytes=new UTF8Encoding(false,true).GetBytes(path+"\n");
                using(var input=p.StandardInput.BaseStream)input.Write(bytes,0,bytes.Length);
                return p;
            }catch{p.Dispose();throw;}
        }
    }

    internal sealed partial class EdgeApp
    {
        int shellTasks,shellRequest;
        void FileMenu(TileEntry t){FileCommand(t,"menu",Forms.Cursor.Position);}
        void Organize(TileEntry t)
        {
            if(t.Path.StartsWith(":")&&InGroup(t)){Menu(zones[prefs.Group(t)],null);return;}
            if(InGroup(t))Menu(zones[prefs.Group(t)],t);else MenuLoose(t);
        }
        void FileCommand(TileEntry item,string command,Point at)
        {
            if(test||ended||handling||item==null||parked)return;
            if(item.Personal&&!privateShown){Act(item,false);return;}
            string path=item.Path==":pc"?FileAction.Computer:item.Path==":bin"?FileAction.Bin:item.Path==":papers"?papers:item.Path;
            if(string.IsNullOrEmpty(path))return;
            if(!item.Path.StartsWith(":")&&!Inventory.Available(item)){
                Alert("未找到原文件。请检查位置或移除失效的入口。");
                if(item.External)Organize(item);else Reload();
                return;
            }
            if(command=="rename"){Post(delegate{RenameItem(item);});return;}
            if(popup!=null)popup.Close();
            if(shellTasks>=4){Alert("已有多个系统菜单或属性窗口打开。请先关闭其中一个。");return;}
            int request=++shellRequest;
            Process child=null;
            try{
                child=FileAction.Start(path,command,at,(Forms.Control.ModifierKeys&Forms.Keys.Shift)!=0);
                shellTasks++;
                child.Exited+=delegate{
                    int result=FileAction.Failed;
                    try{using(child){result=child.ExitCode;}}catch(Exception){}
                    Post(delegate{
                        shellTasks--;
                        if(result==0)return;
                        // Don't pop up a stale error over a later right click.
                        if(request!=shellRequest&&(result==FileAction.Failed||result==FileAction.MenuTimedOut||
                           result==FileAction.NoProperties))return;
                        CommandDone(item,command,result);
                    });
                };
                child.EnableRaisingEvents=true;
            }catch(Exception){
                if(child!=null){shellTasks--;child.Dispose();}
                CommandDone(item,command,FileAction.Failed);
            }
        }
        void PropertyOptions(TileEntry t)
        {
            if(t.Path.StartsWith(":")||t.Personal&&!privateShown){
                Alert("Windows 未能显示属性。可以在资源管理器中重试。");return;
            }
            if(popup!=null||menu!=null&&menu.Visible)return;
            var strip=new Forms.ContextMenuStrip{ShowImageMargin=false};
            popup=strip;
            strip.Closed+=delegate{
                if(popup==strip)popup=null;
                Post(strip.Dispose);
            };
            strip.Items.Add("未能显示属性").Enabled=false;
            Option(strip.Items,"在文件夹中选中原文件",delegate{Act(t,true);});
            Option(strip.Items,"重试打开属性",delegate{
                // Option holds the input guard until its callback returns.
                Post(delegate{FileCommand(t,"properties",Forms.Cursor.Position);});
            });
            strip.Show(Forms.Cursor.Position);away=0;dismiss.Start();
        }
        void CommandDone(TileEntry t,string action,int result)
        {
            if(ended)return;
            if(result==FileAction.Refresh||result==FileAction.Missing){
                if(result==FileAction.Refresh&&!t.Path.StartsWith(":")){
                    try{File.GetAttributes(t.Path);}
                    catch(FileNotFoundException){ForgetGone(t.Path);}
                    catch(DirectoryNotFoundException){ForgetGone(t.Path);}
                    catch(Exception){}
                }
                Reload();return;
            }
            if(parked||handling||drag!=null||looseHeld!=null)return;
            if(!t.Path.StartsWith(":")){
                string old=t.Path;
                t=inventory.All.FirstOrDefault(i=>String.Equals(old,i.Path,StringComparison.OrdinalIgnoreCase));
                if(t==null)return;
            }
            if(result==FileAction.Rename){RenameItem(t);return;}
            if(result==FileAction.More){Organize(t);return;}
            if(result==FileAction.NoProperties||action=="properties"){PropertyOptions(t);return;}
            if(result==FileAction.MenuTimedOut){
                Alert("系统菜单加载超时，已停止等待。可重新右键，或选择「在文件夹中显示」。");
                if(popup==null&&(menu==null||!menu.Visible)&&(!t.Personal||privateShown))Organize(t);
                return;
            }
            if(action=="menu"){
                Alert("未能加载系统菜单。可选「在文件夹中显示」进行操作。");Organize(t);
            }else Alert("Windows 未能完成操作。请在文件所在的文件夹中重试。");
        }
        void ForgetGone(string path)
        {
            prefs.Labels.Remove(path);prefs.Standalone.Remove(path);prefs.Loose.Remove(path);
            undo=null;Save();
        }
    }
}
