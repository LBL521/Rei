using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        LooseTile picked;
        bool looseDouble;
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr win);
        [DllImport("user32.dll")]static extern IntPtr SetFocus(IntPtr win);

        void ClearPick()
        {
            var old=picked;picked=null;
            if(old!=null&&!ended&&!parked)RenderLoose(old);
        }
        void Pick(LooseTile a)
        {
            if(a!=picked){ClearPick();picked=a;RenderLoose(a);}
            if(test||a.Win.IsDisposed||!a.Win.Visible)return;
            SetForegroundWindow(a.Win.Handle);
            SetFocus(a.Win.Handle);
        }
        void OpenLoose(LooseTile a)
        {
            var t=a.Item;
            if(test||t.Path.StartsWith(":")||t.External||t.Personal&&!privateShown||CanOpen(t)){Act(t,false);return;}
            if(!Inventory.Available(t)){Reload();return;}
            try{ShellItems.Open(t.Path);Conceal();}
            catch(Exception){Alert("无法打开文件。可以用右键选择打开方式。");}
        }
        static string KeyCommand(Forms.Keys key)
        {
            switch(key){
                case Forms.Keys.Enter:return "open";
                case Forms.Keys.Escape:return "cancel";
                case Forms.Keys.F2:return "rename";
                case Forms.Keys.Delete:return "delete";
                case Forms.Keys.Apps:case Forms.Keys.Shift|Forms.Keys.F10:return "menu";
                case Forms.Keys.Alt|Forms.Keys.Enter:return "properties";
                case Forms.Keys.Control|Forms.Keys.C:return "copy";
                case Forms.Keys.Control|Forms.Keys.X:return "cut";
                case Forms.Keys.Control|Forms.Keys.V:return "paste";
            }
            return null;
        }
        void BindKeyboard(LooseTile a)
        {
            var win=a.Win;
            win.KeyPreview=true;
            win.Deactivate+=delegate{if(picked==a)ClearPick();};
            win.KeyDown+=delegate(object s,Forms.KeyEventArgs e){
                if(picked!=a||parked||ended||handling||drag!=null||looseHeld!=null)return;
                string cmd=KeyCommand(e.KeyData);
                if(cmd==null)return;
                e.Handled=true;e.SuppressKeyPress=true;
                if(cmd=="cancel"){ClearPick();return;}
                if(cmd=="open"){OpenLoose(a);return;}
                FileCommand(a.Item,cmd,new Point(win.Left+win.Width/2,win.Top+win.Height/2));
            };
        }

        // A single leaf in the same directory. Never offer a replace, move
        // across volumes, or let an extensionless shortcut lose its suffix.
        static string RenameTarget(TileEntry t,string name)
        {
            if(t==null||string.IsNullOrWhiteSpace(name)||name.Length>255||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
                name.EndsWith(".")||name.EndsWith(" ")||name.StartsWith(" ")||name=="."||name=="..")return null;
            string stem=name.Split('.')[0].TrimEnd().ToUpperInvariant();
            if(stem=="CON"||stem=="PRN"||stem=="NUL"||stem=="AUX"||stem=="CONIN$"||stem=="CONOUT$"||
                (stem.Length==4&&(stem.StartsWith("COM")||stem.StartsWith("LPT"))&&"0123456789¹²³".Contains(stem[3])))return null;
            if(t.Link){
                string ext=Path.GetExtension(t.Path);
                if(!name.EndsWith(ext,StringComparison.OrdinalIgnoreCase))name+=ext;
            }
            if(name.Length>255)return null;
            string parent=Path.GetDirectoryName(t.Path);
            string target=Path.Combine(parent,name);
            return Inventory.DropPath(target)==target?target:null;
        }
        void RenameItem(TileEntry t)
        {
            if(test||ended||parked||handling||t.Path.StartsWith(":")||!Inventory.Available(t))return;
            handling=true;
            try{
                using(var dlg=new Forms.Form())
                using(var font=new Font("Microsoft YaHei UI",10)){
                    dlg.Text="重命名"+(t.Link?"快捷方式":t.Folder?"文件夹":"文件");
                    dlg.StartPosition=Forms.FormStartPosition.CenterScreen;dlg.FormBorderStyle=Forms.FormBorderStyle.FixedDialog;
                    dlg.MinimizeBox=dlg.MaximizeBox=false;dlg.ShowInTaskbar=false;dlg.Icon=icon;
                    dlg.AutoScaleMode=Forms.AutoScaleMode.None;dlg.Font=font;
                    dlg.ClientSize=new Size(Px(432),Px(155));
                    string original=Path.GetFileName(t.Path);
                    string label=t.Link?Path.GetFileNameWithoutExtension(original):original;
                    var info=new Forms.Label{Text=Path.GetDirectoryName(t.Path),AutoEllipsis=true,ForeColor=Color.DimGray,UseMnemonic=false};
                    info.SetBounds(Px(18),Px(13),Px(395),Px(26));
                    var input=new Forms.TextBox{Text=label,MaxLength=255};
                    input.SetBounds(Px(18),Px(47),Px(396),Px(30));
                    var cancel=new Forms.Button{Text="取消",DialogResult=Forms.DialogResult.Cancel};
                    var ok=new Forms.Button{Text="重命名",DialogResult=Forms.DialogResult.OK};
                    cancel.SetBounds(Px(220),Px(100),Px(90),Px(34));ok.SetBounds(Px(324),Px(100),Px(90),Px(34));
                    dlg.Controls.AddRange(new Forms.Control[]{input,info,cancel,ok});dlg.AcceptButton=ok;dlg.CancelButton=cancel;
                    dlg.Shown+=delegate{dlg.Activate();input.Focus();int dot=label.LastIndexOf('.');
                        input.Select(0,!t.Link&&!t.Folder&&dot>0?dot:label.Length);};
                    while(dlg.ShowDialog()==Forms.DialogResult.OK){
                        string next=RenameTarget(t,input.Text);
                        if(next==t.Path||input.Text==label)return;
                        if(next==null){info.Text="名称无效，请换个名字。";continue;}
                        if(!Inventory.Available(t)){Alert("原文件已变化，请刷新后重试。");return;}
                        if(!string.Equals(next,t.Path,StringComparison.OrdinalIgnoreCase)&&(File.Exists(next)||Directory.Exists(next))){
                            info.Text="同一位置已有这个名称，请换个名字。";continue;
                        }
                        if(!t.Folder&&!t.Link&&!String.Equals(Path.GetExtension(next),Path.GetExtension(original),StringComparison.OrdinalIgnoreCase)&&
                            Forms.MessageBox.Show("修改扩展名后，文件可能无法正常打开。仍然修改吗？","确认更改扩展名",
                                Forms.MessageBoxButtons.YesNo,Forms.MessageBoxIcon.Warning,Forms.MessageBoxDefaultButton.Button2)!=Forms.DialogResult.Yes)continue;
                        try{
                            if(t.Folder)Directory.Move(t.Path,next);else File.Move(t.Path,next);
                        }catch(Exception){info.Text="无法改名，请检查权限、重名或文件占用。";continue;}
                        prefs.Relabel(t.Path,next);renamed.Add(next);invalidated.Add(t.Path);
                        undo=null;Save();Reload();return;
                    }
                }
            }finally{handling=false;}
        }
    }
}
