using System;
using System.Drawing;
using System.IO;
using System.Linq;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        string freshFolder;
        DateTime freshUntil=DateTime.MinValue;
        Forms.Form folderEditor;
        static bool DefaultFolderName(string name)
        {
            foreach(var prefix in new[]{"新建文件夹","New folder"}){
                if(name.Equals(prefix,StringComparison.OrdinalIgnoreCase))return true;
                if(!name.StartsWith(prefix+" (",StringComparison.OrdinalIgnoreCase)||!name.EndsWith(")"))continue;
                int n;
                if(Int32.TryParse(name.Substring(prefix.Length+2,name.Length-prefix.Length-3),out n)&&n>0)return true;
            }
            return false;
        }
        void NoticeFolder(string path)
        {
#if !EDGE_PROBE
            if(test||parked||!enabled||prefs.NativeIcons||!DefaultFolderName(Path.GetFileName(path)))return;
            // Do not prompt during a batch copy or for changes from another app.
            freshFolder=path;freshUntil=DateTime.UtcNow.AddMilliseconds(1700);
#endif
        }
        void CloseFolderEditor()
        {
            var f=folderEditor;folderEditor=null;
            if(f!=null&&!f.IsDisposed)f.Close();
        }
        void PresentNewFolder()
        {
            if(freshFolder==null||parked||handling||ended||drag!=null||popup!=null||looseHeld!=null)return;
            string path=freshFolder;freshFolder=null;
            if(DateTime.UtcNow>freshUntil||prefs.NativeIcons||test||folderEditor!=null||menu!=null&&menu.Visible)return;
            var a=looseTiles.FirstOrDefault(v=>v.Item.Path==path&&v.Item.Folder&&!v.Item.External&&!v.Item.Personal);
            if(a==null||!a.Placed||!a.Win.Visible)return;
            IntPtr active=Desktop.GetForegroundWindow();
            if(active==IntPtr.Zero||active!=Desktop.Host()&&active!=Desktop.GetShellWindow())return;
            var t=a.Item;
            var edit=new Forms.Form{
                Text="重命名新文件夹",ShowInTaskbar=false,FormBorderStyle=Forms.FormBorderStyle.None,
                AutoScaleMode=Forms.AutoScaleMode.None,StartPosition=Forms.FormStartPosition.Manual
            };
            var font=new Font("Microsoft YaHei UI",Px(13),GraphicsUnit.Pixel);
            var field=new Forms.TextBox{Text=Path.GetFileName(path),MaxLength=255,Font=font,
                TextAlign=Forms.HorizontalAlignment.Center,BorderStyle=Forms.BorderStyle.FixedSingle};
            field.Width=Px(184);
            int x=a.Win.Left+(a.Win.Width-field.Width)/2,y=a.Win.Top+Px(39);
            edit.Bounds=new Rectangle(Math.Max(screen.Left,Math.Min(screen.Right-field.Width,x)),
                Math.Max(screen.Top,Math.Min(screen.Bottom-field.Height,y)),field.Width,field.Height);
            edit.Controls.Add(field);folderEditor=edit;
            edit.FormClosed+=delegate{if(folderEditor==edit)folderEditor=null;font.Dispose();};
            edit.Deactivate+=delegate{if(folderEditor==edit)CloseFolderEditor();};
            field.KeyDown+=delegate(object sender,Forms.KeyEventArgs e){
                if(e.KeyCode!=Forms.Keys.Enter&&e.KeyCode!=Forms.Keys.Escape)return;
                e.Handled=e.SuppressKeyPress=true;
                if(e.KeyCode==Forms.Keys.Escape||field.Text==Path.GetFileName(path)){CloseFolderEditor();return;}
                string next=RenameTarget(t,field.Text);
                if(next==null||Directory.Exists(next)||File.Exists(next)){
                    field.SelectAll();Alert("名称无效或已存在，请换个名称。");return;
                }
                if(!Directory.Exists(path)||!looseTiles.Contains(a)||a.Item.Path!=path){
                    CloseFolderEditor();Alert("文件夹已变化，请重新选择。");return;
                }
                try{Directory.Move(path,next);}
                catch(Exception){field.SelectAll();Alert("无法重命名，请检查文件夹权限和名称。");return;}
                CloseFolderEditor();
                prefs.Relabel(path,next);renamed.Add(next);invalidated.Add(path);
                undo=null;Save();Reload();
            };
            edit.Shown+=delegate{field.Focus();field.SelectAll();};
            edit.Show();
        }
    }
}
