using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Amadeus
{
    // Always a selection, never a command line. Search text is only compared
    // to application names and is never passed to Process.Start.
    internal sealed class DockLauncher : Form
    {
        const int PageSize=15;
        readonly TextBox search=new TextBox();
        readonly DockCatalog catalog;
        readonly Action<DockItem> open;
        readonly float s;
        readonly Font main,small;
        List<DockItem> shown;
        int selected,revision;
        bool desktopOnly;
        DockItem pressed;
        protected override CreateParams CreateParams {
            get {
                var p=base.CreateParams;
                // Compose the native edit box with its backing plate on first paint.
                p.ExStyle|=0x02000000; // WS_EX_COMPOSITED
                return p;
            }
        }
        protected override void OnVisibleChanged(EventArgs e) {
            base.OnVisibleChanged(e);
            if(Visible && IsHandleCreated) {Invalidate(true);Update();}
        }
        int P(float x){return (int)Math.Round(s*x);}
        Rectangle R(float x,float y,float w,float h){return new Rectangle(P(x),P(y),P(w),P(h));}
        internal DockLauncher(Screen monitor,float scale,DockCatalog items,Action<DockItem> launch) {
            catalog=items;open=launch;
            var b=monitor.WorkingArea;
            s=Math.Max(.6f,Math.Min(scale,Math.Min((b.Width-24)/614f,(b.Height-28)/418f)));
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=false;TopMost=true;
            KeyPreview=true;DoubleBuffered=true;
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|
                ControlStyles.Opaque|ControlStyles.OptimizedDoubleBuffer,true);
            Text=AccessibleName="Amadeus 启动台";
            BackColor=Color.FromArgb(238,243,249);
            main=new Font("Microsoft YaHei UI",P(14),GraphicsUnit.Pixel);
            small=new Font("Microsoft YaHei UI",P(11.5f),GraphicsUnit.Pixel);
            Bounds=new Rectangle(b.X+(b.Width-P(614))/2,b.Y+(b.Height-P(418))/2,P(614),P(418));
            using(var path=DockArt.Round(ClientRectangle,P(24)))Region=new Region(path);
            search.Font=main;search.BorderStyle=BorderStyle.None;
            search.Bounds=R(59,26,321,26);
            search.BackColor=Color.White;search.ForeColor=Color.FromArgb(24,38,53);
            search.AccessibleName="搜索应用和桌面项目";search.MaxLength=128;
            AccessibleDescription="输入应用或桌面图标名称。Tab 切换全部与桌面，Enter 打开，Ctrl+D 固定应用。";
            search.TextChanged+=(sender,e)=>{selected=0;ReadList();};
            search.MouseWheel+=(sender,e)=>Page(e.Delta<0?1:-1);
            Controls.Add(search);
            catalog.RefreshApps();
            ReadList();
            Shown+=(sender,e)=>search.Focus();
            Deactivate+=(sender,e)=>{if(!IsDisposed && !Disposing)Close();};
        }
        void ReadList() {
            revision=catalog.Revision;
            shown=catalog.Search(search.Text.Trim(),desktopOnly);
            FocusItem(selected);
        }
        internal void Changed() {
            if(shown==null || revision!=catalog.Revision) {
                string keep=shown==null || shown.Count==0?null:shown[selected].Id;
                ReadList();
                if(keep!=null)FocusItem(shown.FindIndex(a=>a.Id==keep));
            }
            else Invalidate();
        }
        void Page(int d) {FocusItem((selected/PageSize+d)*PageSize);}
        void FocusItem(int n) {
            selected=Math.Max(0,Math.Min(n,shown.Count-1));
            for(int i=selected/PageSize*PageSize;i<Math.Min(shown.Count,(selected/PageSize+1)*PageSize);i++)
                catalog.Load(shown[i]);
            Invalidate();
        }
        void Pick(int i) {
            if(i<0 || i>=shown.Count)return;
            var a=shown[i];Close();open(a);
        }
        protected override bool ProcessCmdKey(ref Message m,Keys k) {
            switch(k) {
                case Keys.Escape:Close();return true;
                case Keys.Tab:case Keys.Tab|Keys.Shift:Filter(!desktopOnly);return true;
                case Keys.Enter:Pick(selected);return true;
                case Keys.PageUp:Page(-1);return true;
                case Keys.PageDown:Page(1);return true;
                case Keys.Up:FocusItem(selected-5);return true;
                case Keys.Down:FocusItem(selected+5);return true;
                case Keys.Left:if(search.TextLength==0){FocusItem(selected-1);return true;}break;
                case Keys.Right:if(search.TextLength==0){FocusItem(selected+1);return true;}break;
                case Keys.Control|Keys.D:
                    if(shown.Count>0)Pin(shown[selected]);return true;
            }
            return base.ProcessCmdKey(ref m,k);
        }
        void Filter(bool desktop) {
            desktopOnly=desktop;selected=0;ReadList();
            search.AccessibleName=desktop?"搜索桌面项目":"搜索应用和桌面项目";
            search.Focus();
        }
        void Pin(DockItem app) {
            if(!DockCatalog.CanPin(app))return;
            catalog.Pin(app,catalog.Pinned(app)?-1:catalog.PinnedCount);
            Invalidate();
        }
        Rectangle Tile(int i){return R(24+i%5*114,78+i/5*95,109,90);}
        int At(Point p) {
            for(int i=0;i<PageSize;i++)if(Tile(i).Contains(p))return i+selected/PageSize*PageSize;
            return -1;
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            int i=At(e.Location);
            if(i>=0 && i<shown.Count && i!=selected){selected=i;Invalidate();}
        }
        protected override void OnMouseWheel(MouseEventArgs e){Page(e.Delta<0?1:-1);}
        protected override void OnMouseDown(MouseEventArgs e) {
            int i=At(e.Location);
            pressed=i<0 || i>=shown.Count?null:shown[i];
        }
        protected override void OnMouseUp(MouseEventArgs e) {
            var held=pressed;pressed=null;
            if(e.Button==MouseButtons.Left && R(408,19,182,35).Contains(e.Location)) {
                Filter(e.X>=P(487));return;
            }
            if(e.Y>P(366)) {
                if(e.X<P(130))Page(-1);
                if(e.X>P(484))Page(1);
                return;
            }
            int i=At(e.Location);
            if(i<0 || i>=shown.Count || !ReferenceEquals(held,shown[i]))return;
            if(e.Button==MouseButtons.Right)Pin(shown[i]);
            if(e.Button==MouseButtons.Left)Pick(i);
        }
        void Label(Graphics g,string text,Rectangle rect,Color ink) {
            TextRenderer.DrawText(g,text,small,rect,ink,TextFormatFlags.NoPrefix|TextFormatFlags.HorizontalCenter|
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            var ink=Color.FromArgb(38,54,74);var subtle=Color.FromArgb(86,105,130);
            DockArt.Fill(g,R(24,17,372,39),P(13),Color.White);
            DockArt.Fill(g,R(408,19,182,35),P(12),Color.FromArgb(218,226,237));
            DockArt.Fill(g,desktopOnly?R(487,21,101,31):R(410,21,77,31),P(10),Color.White);
            Label(g,"全部",R(410,21,77,31),desktopOnly?subtle:ink);
            Label(g,catalog.Ready?"桌面  "+catalog.DesktopCount:"桌面",R(487,21,101,31),desktopOnly?ink:subtle);
            using(var line=new Pen(subtle,1.6f*s)) {
                g.DrawEllipse(line,R(39,29,12,12));g.DrawLine(line,P(49),P(39),P(54),P(44));
            }
            if(shown.Count==0)Label(g,catalog.Ready?"没有匹配的项目":"正在读取应用和桌面项目…",R(25,143,564,81),subtle);
            for(int i=0;i<PageSize;i++) {
                int ix=selected/PageSize*PageSize+i;
                if(ix>=shown.Count)break;
                var tile=Tile(i);var a=shown[ix];
                if(ix==selected)DockArt.Fill(g,tile,P(14),Color.FromArgb(210,225,245));
                DockArt.AppIcon(g,a,new Rectangle(tile.X+P(32),tile.Y+P(10),P(46),P(46)));
                Label(g,a.Name,new Rectangle(tile.X+P(4),tile.Y+P(58),tile.Width-P(8),P(25)),ink);
                if(catalog.Pinned(a))g.FillEllipse(Brushes.DodgerBlue,tile.Right-P(15),tile.Top+P(10),P(6),P(6));
            }
            int page=selected/PageSize+1,total=Math.Max(1,(shown.Count+PageSize-1)/PageSize);
            if(page>1)Label(g,"‹   上一页",R(17,366,100,38),ink);
            if(page<total)Label(g,"下一页   ›",R(497,366,100,38),ink);
            string tip=shown.Count==0?"":DockCatalog.CanPin(shown[selected])?
                (catalog.Pinned(shown[selected])?"右键从 Dock 移除":"右键固定到 Dock"):"回车打开项目";
            if(shown.Count>0)Label(g,page+" / "+total+"     ·     "+tip,R(100,366,414,38),subtle);
        }
        protected override void Dispose(bool disposing) {
            if(disposing){if(main!=null)main.Dispose();if(small!=null)small.Dispose();}
            base.Dispose(disposing);
        }
    }
}
