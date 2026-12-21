using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        SearchWindow searchWindow;
        void ShowSearch()
        {
            if(ended||test||inventory==null)return;
            if(searchWindow==null||searchWindow.IsDisposed){
                var window=new SearchWindow(this);
                searchWindow=window;
                window.FormClosed+=delegate{if(searchWindow==window)searchWindow=null;};
                window.Show();
            }
            searchWindow.FocusSearch();
        }
        void CloseSearch()
        {
            var window=searchWindow;searchWindow=null;
            if(window!=null&&!window.IsDisposed)window.Close();
        }
        void RefreshSearch()
        {
            if(searchWindow!=null&&!searchWindow.IsDisposed)searchWindow.UpdateMatches(true);
        }
        string SearchGroup(TileEntry item)
        {
            if(InGroup(item))return prefs.Title(prefs.Group(item));
            if(prefs.NativeIcons)return item.External||item.Path==":papers"?"快捷入口":"Windows 桌面";
            return "独立图标";
        }
        string SearchLocation(TileEntry item)
        {
            if(item.Path==":papers")return "文档";
            if(item.Path==":pc"||item.Path==":bin")return "Windows";
            return item.External?Path.GetDirectoryName(item.Path)??"":item.Shared?"公共桌面":"个人桌面";
        }
        static string SearchKey(string text)
        {
            try{return text.Normalize(NormalizationForm.FormKC).ToUpperInvariant();}
            catch(ArgumentException){return text.ToUpperInvariant();}
        }
        static int SearchScore(string name,string group,string kind,string token)
        {
            int at=name.IndexOf(token,StringComparison.Ordinal);
            if(at==0)return token.Length==name.Length?120:90;
            if(at>0)return 70-Math.Min(20,at);
            if(group.Contains(token))return group==token?48:40;
            if(kind.Contains(token))return 34;
            // Sparse ordered characters allow e.g. 研报 to match 研究报告.
            if(token.Length<2||token.Length>name.Length)return -1;
            int found=0,start=0;
            for(int i=0;i<name.Length;i++){
                if(name[i]!=token[found])continue;
                if(found==0)start=i;
                if(++found==token.Length)return Math.Max(1,29-(i-start+1-token.Length));
            }
            return -1;
        }
        // These rows live only while search is open. Rebuild on a desktop
        // change or a privacy toggle, but not on every IME keystroke.
        sealed class SearchRow
        {
            internal TileEntry Item;
            internal string Group,Place;
            internal int Priority;
            string nameKey,groupKey,kindKey;
            public override string ToString(){return Item.Name+"  "+Group+"  "+Place;}
            internal int Score(string[] tokens){
                if(tokens.Length==0)return Priority;
                if(nameKey==null){
                    nameKey=SearchKey(Item.Name);
                    groupKey=SearchKey(Group);
                    string type=Item.Folder?"文件夹 目录":Item.Link?"软件 应用 快捷方式":"文件";
                    string ext=Item.Path.StartsWith(":")?"":Path.GetExtension(Item.Path);
                    kindKey=SearchKey(type+" "+ext+" "+(Item.External?"外部":"桌面"));
                }
                int score=Priority;
                foreach(string token in tokens){
                    int rank=SearchScore(nameKey,groupKey,kindKey,token);
                    if(rank<0)return -1;
                    score+=rank;
                }
                return score;
            }
        }
        IEnumerable<SearchRow> SearchRows(bool includePersonal)
        {
            foreach(var item in DesktopEntries()){
                if(item.Personal&&!includePersonal)continue;
                yield return new SearchRow{Item=item,Group=SearchGroup(item),Place=SearchLocation(item),
                    Priority=item.Path==":papers"?3:prefs.Star(item)!=0?2:item.Path.StartsWith(":")?1:0};
            }
        }
        static IEnumerable<SearchRow> RankRows(IEnumerable<SearchRow> rows,string query)
        {
            var tokens=SearchKey(query??"").Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            return rows.Select(r=>new KeyValuePair<int,SearchRow>(r.Score(tokens),r))
                .Where(p=>p.Key>=0).OrderByDescending(p=>p.Key).Select(p=>p.Value);
        }
        internal List<TileEntry> SearchMatches(string query,bool includePersonal)
        {
            return RankRows(SearchRows(includePersonal),query).Select(r=>r.Item).ToList();
        }

        // Leave Chinese candidate selection and composition keys to the IME.
        sealed class SearchInput : Forms.TextBox
        {
            [DllImport("user32.dll",CharSet=CharSet.Unicode)]
            static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr wp,string text);
            internal bool Composing;
            protected override void OnHandleCreated(EventArgs e){
                base.OnHandleCreated(e);
                SendMessage(Handle,0x1501,new IntPtr(1),"搜索文件、软件或分组，空格分隔关键词");
            }
            protected override void WndProc(ref Forms.Message m){
                if(m.Msg==0x10D)Composing=true;
                if(m.Msg==0x10E)Composing=false;
                base.WndProc(ref m);
            }
        }
        sealed class SearchWindow : Forms.Form
        {
            readonly EdgeApp desk;
            readonly SearchInput input=new SearchInput();
            readonly Forms.ListBox results=new Forms.ListBox();
            readonly Forms.CheckBox personal=new Forms.CheckBox();
            readonly Forms.Label empty=new Forms.Label();
            readonly Forms.Label status=new Forms.Label();
            readonly Font small,normal,heading;
            readonly int width,row,footer;
            static readonly Color Ink=Color.FromArgb(25,40,48),Quiet=Color.FromArgb(91,108,118),
                Accent=Color.FromArgb(12,111,96),Wash=Color.FromArgb(228,244,239),Mist=Color.FromArgb(244,247,248);
            enum ResultAction {Open,Folder,Desktop}
            ResultAction downAction;
            List<SearchRow> rows;
            int hovered=-1,down=-1;
            int P(int n){return desk.Px(n);}
            Font Typeface(int size,bool bold){
                return new Font("Microsoft YaHei UI",P(size),bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
            }
            static void Flat(Forms.Button button){
                button.FlatStyle=Forms.FlatStyle.Flat;
                button.FlatAppearance.BorderSize=0;
                button.FlatAppearance.MouseOverBackColor=Wash;
                button.BackColor=Color.White;
                button.ForeColor=Accent;
                button.Cursor=Forms.Cursors.Hand;
            }
            internal SearchWindow(EdgeApp owner)
            {
                desk=owner;
                AutoScaleMode=Forms.AutoScaleMode.None;
                StartPosition=Forms.FormStartPosition.Manual;
                FormBorderStyle=Forms.FormBorderStyle.None;
                BackColor=Color.White;ForeColor=Ink;ShowInTaskbar=false;
                Text="搜索桌面";TopMost=false;DoubleBuffered=true;
                var area=desk.test?desk.screen:Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
                width=Math.Min(P(626),area.Width-P(22));row=P(60);
                int count=Math.Max(2,Math.Min(6,(area.Height-P(180))/row));
                footer=P(102)+count*row;
                ClientSize=new Size(width,footer+P(51));
                Location=new Point(area.Left+(area.Width-width)/2,area.Top+Math.Max(0,(area.Height-Height)/3));
                using(var edge=Rounded(new RectangleF(0,0,width,Height),P(17)))Region=new Region(edge);
                small=Typeface(12,false);normal=Typeface(14,false);heading=Typeface(17,false);
                Font=normal;
                var close=new Forms.Button{Text="Esc",AccessibleName="关闭搜索",Font=small};
                Flat(close);close.BackColor=Mist;close.ForeColor=Quiet;
                close.SetBounds(width-P(61),P(16),P(43),P(29));
                close.Click+=delegate{Close();};
                input.Font=heading;input.BackColor=Color.White;input.ForeColor=Ink;
                input.BorderStyle=Forms.BorderStyle.None;input.MaxLength=200;
                input.AccessibleName="搜索桌面项目";
                input.SetBounds(P(56),(P(61)-input.PreferredHeight)/2,width-P(130),input.PreferredHeight);
                input.TextChanged+=delegate{UpdateMatches(false);};
                status.Font=small;status.ForeColor=Quiet;status.TextAlign=ContentAlignment.MiddleLeft;
                status.SetBounds(P(20),P(63),width-P(190),P(37));
                personal.Text="包含个人资料";personal.Font=small;personal.ForeColor=Quiet;
                personal.SetBounds(width-P(143),P(64),P(128),P(35));
                personal.CheckedChanged+=delegate{rows=null;UpdateMatches(false);input.Focus();};
                results.BorderStyle=Forms.BorderStyle.None;
                results.DrawMode=Forms.DrawMode.OwnerDrawFixed;
                results.IntegralHeight=false;results.ItemHeight=row;
                results.AccessibleName="桌面搜索结果";results.Cursor=Forms.Cursors.Hand;
                results.AccessibleDescription="Enter 打开，Ctrl+Enter 在文件夹中定位，Shift+Enter 在桌面上找图标";
                results.SetBounds(P(10),P(102),width-P(20),count*row);
                results.DrawItem+=DrawRow;
                results.MouseMove+=delegate(object s,Forms.MouseEventArgs e){
                    int n=results.IndexFromPoint(e.Location);
                    SetHover(n);
                };
                results.MouseLeave+=delegate{SetHover(-1);};
                results.MouseDown+=delegate(object s,Forms.MouseEventArgs e){
                    down=e.Button==Forms.MouseButtons.Left?results.IndexFromPoint(e.Location):-1;
                    downAction=ActionAt(e.X);
                };
                results.MouseUp+=delegate(object s,Forms.MouseEventArgs e){
                    int index=down;down=-1;
                    if(index<0||e.Button!=Forms.MouseButtons.Left||index!=results.IndexFromPoint(e.Location)
                        ||!results.ClientRectangle.Contains(e.Location)||downAction!=ActionAt(e.X))return;
                    results.SelectedIndex=index;
                    OpenSelected(downAction);
                };
                empty.Bounds=results.Bounds;empty.ForeColor=Quiet;empty.TextAlign=ContentAlignment.MiddleCenter;
                empty.Text="桌面上没有匹配项\n\n试试更短的关键词";
                Controls.AddRange(new Forms.Control[]{input,personal,results,empty,close,status});
                if(!desk.test)ActiveControl=input;
                UpdateMatches(false);
            }
            internal void SaveExample(string output)
            {
                if(!desk.test || Visible || desk.papers!="example" ||
                   desk.inventory.All.Any(t=>!t.Path.StartsWith("sample/",StringComparison.Ordinal)))
                    throw new InvalidOperationException("Expected synthetic desktop");
                input.Text="学业";
                if(results.Items.Count<6)throw new InvalidOperationException("Missing sample results");
                // Create only hidden handles. DrawToBitmap prints the form into
                // a local bitmap. It never requests desktop pixels or focus.
                var hiddenHandle=Handle;
                foreach(Forms.Control control in Controls){
                    if(control!=empty)hiddenHandle=control.Handle;
                }
                using(var frame=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format24bppRgb)){
                    DrawToBitmap(frame,ClientRectangle);
                    if(Visible || ContainsFocus)throw new InvalidOperationException("Search preview surfaced");
                    frame.Save(output,System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            internal void FocusSearch(){Activate();input.Focus();input.SelectAll();}
            internal void UpdateMatches(bool preserve){
                if(IsDisposed||Disposing)return;
                var current=results.SelectedItem as SearchRow;
                string previous=preserve&&current!=null?current.Item.Path:null;
                if(preserve||rows==null)rows=desk.SearchRows(personal.Checked).ToList();
                var list=RankRows(rows,input.Text).ToList();
                results.BeginUpdate();
                try{
                    down=hovered=-1;
                    results.Items.Clear();
                    foreach(var result in list)results.Items.Add(result);
                    if(list.Count>0)results.SelectedIndex=previous==null?0:Math.Max(0,list.FindIndex(r=>r.Item.Path==previous));
                }finally{results.EndUpdate();}
                results.Visible=list.Count>0;empty.Visible=list.Count==0;
                status.Text=input.Text.Trim().Length==0?"桌面项目   "+list.Count:"找到 "+list.Count+" 项";
            }
            void SetHover(int next){
                if(hovered==next)return;
                int previous=hovered;hovered=next;
                if(previous>=0&&previous<results.Items.Count)results.Invalidate(results.GetItemRectangle(previous));
                if(next>=0&&next<results.Items.Count)results.Invalidate(results.GetItemRectangle(next));
            }
            ResultAction ActionAt(int x){
                int w=results.ClientSize.Width;
                if(x>=w-P(78))return ResultAction.Desktop;
                if(x>=w-P(146))return ResultAction.Folder;
                return ResultAction.Open;
            }
            void OpenSelected(ResultAction action){
                var current=results.SelectedItem as SearchRow;
                if(current==null)return;
                var item=current.Item;
                if(item.Personal&&!personal.Checked)return;
                Close();
                if(action==ResultAction.Desktop){desk.RevealOnDesktop(item);return;}
                bool reveal=action==ResultAction.Folder&&!item.Path.StartsWith(":");
                // Consent applies to this action only. Never turn on the desktop's
                // global private-name switch simply because search was opened.
                if(item.Personal&&!desk.privateShown)
                    item=new TileEntry{Path=item.Path,Name=item.Name,Group=item.Group,Shared=item.Shared,
                        Folder=item.Folder,External=item.External,Link=item.Link};
                desk.Act(item,reveal);
            }
            protected override bool ProcessCmdKey(ref Forms.Message msg,Forms.Keys keys)
            {
                if(input.Composing)return base.ProcessCmdKey(ref msg,keys);
                if(keys==Forms.Keys.Escape){Close();return true;}
                if(keys==(Forms.Keys.Control|Forms.Keys.L)){FocusSearch();return true;}
                if(keys==Forms.Keys.Up||keys==Forms.Keys.Down){
                    int i=results.SelectedIndex+(keys==Forms.Keys.Up?-1:1);
                    if(results.Items.Count>0)results.SelectedIndex=Math.Max(0,Math.Min(results.Items.Count-1,i));
                    return true;
                }
                if(keys==(Forms.Keys.Shift|Forms.Keys.Enter)){OpenSelected(ResultAction.Desktop);return true;}
                if(keys==(Forms.Keys.Control|Forms.Keys.Enter)){OpenSelected(ResultAction.Folder);return true;}
                if(keys==Forms.Keys.Enter&&(input.Focused||results.Focused)){OpenSelected(ResultAction.Open);return true;}
                return base.ProcessCmdKey(ref msg,keys);
            }
            void Caption(Graphics g,string label,Font font,Rectangle rect,Color tint,bool center=false){
                var flags=Forms.TextFormatFlags.VerticalCenter|Forms.TextFormatFlags.SingleLine|
                    Forms.TextFormatFlags.EndEllipsis|Forms.TextFormatFlags.NoPrefix|Forms.TextFormatFlags.NoPadding;
                if(center)flags|=Forms.TextFormatFlags.HorizontalCenter;
                Forms.TextRenderer.DrawText(g,label,font,rect,tint,flags);
            }
            void Placeholder(Graphics g,TileEntry item,Rectangle box){
                int x=box.X,y=box.Y;
                if(item.Folder){
                    Block(g,Color.FromArgb(237,161,44),new Rectangle(x,y+P(4),P(15),P(10)),P(3));
                    Block(g,Color.FromArgb(255,223,144),new Rectangle(x,y+P(8),P(32),P(20)),P(3));
                    Block(g,Color.FromArgb(255,194,73),new Rectangle(x,y+P(12),P(32),P(17)),P(3));
                }else if(item.Path==":pc"){
                    Block(g,Quiet,new Rectangle(x+P(2),y+P(4),P(28),P(20)),P(3));
                    Block(g,Color.FromArgb(77,171,211),new Rectangle(x+P(4),y+P(6),P(24),P(15)),P(1));
                    Stroke(g,Quiet,P(2),x+P(16),y+P(24),x+P(16),y+P(28));
                    Stroke(g,Quiet,P(2),x+P(10),y+P(28),x+P(22),y+P(28));
                }else if(item.Path==":bin"){
                    Block(g,Color.FromArgb(171,189,202),new Rectangle(x+P(6),y+P(9),P(20),P(20)),P(3));
                    Stroke(g,Quiet,P(2),x+P(5),y+P(6),x+P(27),y+P(6));
                    Stroke(g,Quiet,P(2),x+P(12),y+P(3),x+P(20),y+P(3));
                    for(int i=0;i<2;i++)Stroke(g,Color.White,P(2),x+P(13+6*i),y+P(14),x+P(13+6*i),y+P(24));
                }else if(item.Link){
                    Block(g,Color.FromArgb(221,232,252),box,P(8));
                    for(int i=0;i<4;i++)Block(g,Color.FromArgb(53,98,170),
                        new Rectangle(x+P(8+i%2*9),y+P(8+i/2*9),P(7),P(7)),P(2));
                }else{
                    string ext=Path.GetExtension(item.Path);
                    Block(g,Color.FromArgb(216,236,234),box,P(8));
                    Caption(g,ext.Length>1?ext.Substring(1,1).ToUpperInvariant():"文",normal,box,Accent,true);
                }
            }
            void DrawRow(object sender,Forms.DrawItemEventArgs e){
                if(e.Index<0||e.Index>=results.Items.Count)return;
                var entry=(SearchRow)results.Items[e.Index];var item=entry.Item;
                int top=e.Bounds.Top,w=results.ClientSize.Width;
                var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
                g.FillRectangle(Brushes.White,e.Bounds);
                bool selected=(e.State&Forms.DrawItemState.Selected)!=0;
                if(selected||hovered==e.Index)
                    Block(g,selected?Wash:Mist,new RectangleF(P(2),top+P(1),w-P(4),row-P(2)),P(10));
                bool narrow=w<P(460),showIcon=w>=P(320);
                if(showIcon){
                    var box=new Rectangle(P(14),top+P(14),P(32),P(32));
                    Bitmap picture;
                    if(!item.Path.StartsWith(":")&&desk.icons.TryGetValue(Key(item),out picture)&&picture!=null){
                        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        g.DrawImage(picture,box);
                    }else Placeholder(g,item,box);
                }
                int left=P(showIcon?58:10),labelWidth=Math.Max(1,w-P(narrow?150:248)-left);
                Caption(g,item.Name,normal,new Rectangle(left,top+P(8),labelWidth,P(23)),Ink);
                string detail=narrow?entry.Group+" · "+entry.Place:entry.Place;
                Caption(g,detail,small,new Rectangle(left,top+P(31),labelWidth,P(20)),Quiet);
                if(!narrow)Caption(g,entry.Group,small,new Rectangle(w-P(242),top,P(92),row),Quiet,true);
                string action=item.Path.StartsWith(":")?"打开":"文件位置";
                Caption(g,action,small,new Rectangle(w-P(146),top,P(68),row),Accent,true);
                var button=new Rectangle(w-P(74),top+P(14),P(63),P(32));
                Block(g,selected?Accent:Wash,button,P(8));
                Caption(g,"找图标",small,button,selected?Color.White:Accent,true);
            }
            protected override void OnPaint(Forms.PaintEventArgs e){
                base.OnPaint(e);
                var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var pen=new Pen(Color.FromArgb(224,231,233),Math.Max(1,P(1))))
                using(var path=Rounded(new RectangleF(1,1,Width-2,Height-2),P(17))){
                    g.DrawPath(pen,path);g.DrawLine(pen,P(18),P(61),Width-P(18),P(61));
                    g.DrawLine(pen,P(18),footer+P(2),Width-P(18),footer+P(2));
                }
                using(var pen=new Pen(Accent,P(2)){StartCap=LineCap.Round,EndCap=LineCap.Round}){
                    g.DrawEllipse(pen,P(21),P(20),P(16),P(16));
                    g.DrawLine(pen,P(35),P(34),P(41),P(40));
                }
                string keys=width>=P(546)?"↑ ↓  选择      Enter  打开      Ctrl+Enter  文件位置      Shift+Enter  找图标":
                    width>=P(400)?"Enter  打开      Shift+Enter  找图标":"Shift+Enter  找图标";
                Caption(g,keys,
                    small,new Rectangle(P(21),footer+P(3),width-P(42),P(46)),Quiet);
            }
            protected override void Dispose(bool disposing){
                base.Dispose(disposing);
                if(disposing){small.Dispose();normal.Dispose();heading.Dispose();}
            }
        }
    }
}
