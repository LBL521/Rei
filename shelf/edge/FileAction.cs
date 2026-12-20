using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    // The process that loads Explorer extensions exits when its menu or dialog
    // closes. Explorer plug-ins are not retained by the desktop renderer.
    internal static class FileAction
    {
        internal const int More=10,Rename=11,Refresh=12,Failed=13,Missing=14;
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
                bool special=file==Bin||file==Computer;
                var item=special?null:Inventory.Dropped(file);
                if(!special&&item==null)return Missing;
                // Read-only integration check, including Unicode transport to a real STA.
                if(args[1]=="probe"){
                    var verbs=ShellMenu.Probe(file);
                    return new[]{"copy","cut","rename","delete","properties"}.All(v=>verbs.Contains(v))?0:Failed;
                }
                string action=args[1];
                if(action=="menu"){
                    action=ShellMenu.Show(file,new Point(x,y),args[4]=="1");
                    if(action==null)return 0;
                    if(action=="organize")return More;
                    if(action=="fallback")return Failed;
                    if(action=="rename")return special?Failed:Rename;
                }
                if(action=="delete"){
                    if(special||!Inventory.Available(item))return Missing;
                    string label=item.Link?"快捷方式":item.Folder?"文件夹及其内容":"文件";
                    string note=item.External?"这会删除原位置的"+label+"。只想取消收纳，请选择「ReiDesk 桌面收纳」里的「移除入口」。":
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
            try{
                var p=FileAction.Start(path,command,at,(Forms.Control.ModifierKeys&Forms.Keys.Shift)!=0);
                ThreadPool.QueueUserWorkItem(delegate{
                    int result=FileAction.Failed;
                    try{using(p){p.WaitForExit();result=p.ExitCode;}}catch(Exception){}
                    if(result!=0)Post(delegate{CommandDone(item,command,result);});
                });
            }catch(Exception){CommandDone(item,command,FileAction.Failed);}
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
