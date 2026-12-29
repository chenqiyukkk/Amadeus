using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class DockWindow
    {
        ContextMenuStrip currentMenu;
        DockPeek peek;
        readonly Timer linger=new Timer{Interval=165};
        Point FlyoutAnchor(int i) {
            var rect=plan.Centers[i];
            return new Point(plan.Box.Left+(int)(rect.Left+rect.Width/2),plan.Box.Bottom-(int)(91*Ratio));
        }
        string NameAt(int i) {
            var a=Item(i);
            if(a!=null)return a.Name;
            int n=plan.Centers.Length;
            return i==0?"启动台":i==n-2?"Amadeus":i==n-1?"控制中心":"其他窗口";
        }
        void Dismiss() {
            hoverTimer.Stop();linger.Stop();
            if(peek!=null){peek.Dispose();peek=null;}
        }
        void Linger(object sender,EventArgs args) {
            Point p=Cursor.Position;
            if(peek!=null && !peek.IsDisposed && peek.Bounds.Contains(p))return;
            linger.Stop();Hover(-1);Dismiss();
        }
        void Label(int i) {OpenPeek(i,null);}
        void Peek(int i) {OpenPeek(i,Item(i));}
        void OpenPeek(int i,DockItem a) {
            if(i<0 || hot!=i || down>=0 || deposed || menuVisible)return;
            Dismiss();
            var snapshot=a==null?null:a.Windows.ToArray();
            peek=new DockPeek(FlyoutAnchor(i),Ratio,Monitor.Bounds,NameAt(i),a,index=>{
                if(snapshot!=null && index>=0 && index<snapshot.Length)DockWindows.Activate(snapshot[index],false);
                Dismiss();Hover(-1);
            });
            linger.Tick-=Linger;linger.Tick+=Linger;
            peek.MouseLeave+=(s,e)=>{if(!IsDisposed&&!Disposing)linger.Start();};
            peek.Show();peek.LoadThumbnails();
        }
        void Bind(ContextMenuStrip m,string text,Action act,bool selected=false) {
            var a=new ToolStripMenuItem(text.Replace("&","&&")){Checked=selected,Padding=new Padding(2,4,5,4)};
            a.Click+=(s,e)=>{if(!IsDisposed)act();};
            m.Items.Add(a);
        }
        void ShowCommands(int index) {
            Dismiss();
            if(currentMenu!=null)currentMenu.Dispose();
            var m=currentMenu=new ContextMenuStrip{ShowImageMargin=false,ShowCheckMargin=true};
            DockMenuPaint.Style(m,Ratio);
            var a=Item(index);
            if(a!=null) {
                foreach(var w in a.Windows.ToArray()) {
                    var t=w;
                    Bind(m,Short(t.Title),()=>DockWindows.Activate(t,false),t.Handle==initialActive);
                }
                if(a.Running)m.Items.Add(new ToolStripSeparator());
                if(DockCatalog.CanPin(a)) {
                    Bind(m,a.Running?"打开新窗口":"打开",()=>LaunchItem(a));
                    bool pinned=tasks.Pinned(a);
                    Bind(m,pinned?"从 Dock 移除":"在 Dock 中保留",()=>tasks.Pin(a,pinned?-1:tasks.PinnedCount));
                }
                if(a.Running) {
                    var first=a.Windows[0];
                    Bind(m,DockWindows.IsIconic(first.Handle)?"还原窗口":"最小化窗口",()=>{
                        if(first.IsCurrent && !DockWindows.IsIconic(first.Handle))DockWindows.ShowMinimized(first);
                        else DockWindows.Activate(first,false);
                    });
                    Bind(m,"关闭窗口",()=>DockWindows.RequestClose(first));
                }
            } else if(Overflow && index==plan.Capacity) {
                foreach(var entry in displayed.Skip(plan.Capacity-1)) {
                    var item=entry;
                    if(!item.Running)Bind(m,item.Name,()=>LaunchItem(item));
                    else foreach(var w in item.Windows.ToArray()) {
                        var t=w;
                        Bind(m,Short(t.Title),()=>DockWindows.Activate(t,false));
                    }
                }
            } else if(index==0) {
                Bind(m,"启动台",()=>launcher(this));
                Bind(m,"所有应用…",()=>Start("shell:AppsFolder"));
                Bind(m,"文件资源管理器",()=>Start(DockCatalog.Explorer));
            } else if(index==plan.Centers.Length-2) {
                Bind(m,"和红莉栖聊聊",()=>command("chat"));
                Bind(m,"设置…",()=>command("settings"));
                Bind(m,"切换波纹或纯色背景",()=>command("backdrop"));
                Bind(m,"暂停或继续桌面动画",()=>command("pause"));
                Bind(m,"全部桌面控制…",()=>command("tray"));
            } else {
                Bind(m,"Amadeus 设置…",()=>command("settings"));
                Bind(m,"切换显示桌面",()=>{try{DockWindows.Desktop();}catch(Exception){notify("当前无法显示桌面。");}});
                Bind(m,"全部桌面控制…",()=>command("tray"));
                m.Items.Add(new ToolStripSeparator());
                Bind(m,"后台应用与插件   ·   查看 30 秒",()=>command("notification-area"));
                Bind(m,"日历    "+DateTime.Now.ToString("M 月 d 日    HH:mm"),()=>command("calendar"));
                Bind(m,"声音",()=>Start("ms-settings:sound"));
                Bind(m,"网络",()=>Start("ms-settings:network"));
                Bind(m,"屏幕",()=>Start("ms-settings:display"));
                Bind(m,"Windows 设置…",()=>Start("ms-settings:"));
            }
            if(m.Items.Count>0)m.Items.Add(new ToolStripSeparator());
            Bind(m,"恢复 Windows 任务栏",()=>command("restore"));
            ((ToolStripMenuItem)m.Items[m.Items.Count-1]).ShortcutKeyDisplayString="Alt+Shift+D";
            if(a==null)Bind(m,"退出 Amadeus",()=>command("quit"));
            menuVisible=true;
            m.Closed+=delegate {
                menuVisible=false;
                if(IsDisposed||Disposing)return;
                Hover(-1);if(waitLayout)Changed();
            };
            m.MinimumSize=new Size((int)(230*Ratio),0);
            DockMenuPaint.PrepareLayout(m);
            var p=FlyoutAnchor(index);
            var b=monitor.Bounds;int wdt=m.GetPreferredSize(Size.Empty).Width;
            p.X=Math.Max(b.Left+4,Math.Min(p.X-wdt/2,b.Right-wdt-4));
            m.Show(p,ToolStripDropDownDirection.AboveRight);
        }
        static string Short(string s){return s.Length<=46?s:s.Substring(0,45)+"…";}
    }
    // Own the full menu surface including the icon gutter and separators.
    // Keep ToolStrip's keyboard, accessibility and outside-click behaviour.
    internal sealed class DockMenuPaint : ToolStripProfessionalRenderer
    {
        static readonly Color Surface=Color.FromArgb(248,249,252);
        static readonly Color Ink=Color.FromArgb(32,37,49);
        readonly float scale;
        int P(float value){return Math.Max(1,(int)Math.Round(value*scale));}
        internal DockMenuPaint(float s){scale=Math.Max(1,s);RoundedEdges=false;}
        internal static void Style(ContextMenuStrip menu,float s) {
            if(SystemInformation.HighContrast)return;
            var r=new DockMenuPaint(s);
            menu.Renderer=r;menu.BackColor=Surface;menu.ForeColor=Ink;
            menu.ShowImageMargin=menu.ShowCheckMargin=false;
            menu.Padding=new Padding(r.P(6),r.P(6),r.P(6),r.P(6));
            var font=new Font("Microsoft YaHei UI",13*r.scale,FontStyle.Regular,GraphicsUnit.Pixel);
            menu.Font=font;
            menu.Disposed+=(sender,e)=>font.Dispose();
            menu.ItemAdded+=(sender,e)=>r.Prepare(e.Item);
            foreach(ToolStripItem item in menu.Items)r.Prepare(item);
            menu.Opening+=(sender,e)=>PrepareLayout(menu);
            menu.SizeChanged+=(sender,e)=>{
                if(menu.Width<10||menu.Height<10)return;
                using(var path=DockArt.Round(menu.ClientRectangle,r.P(13))) {
                    var old=menu.Region;menu.Region=new Region(path);if(old!=null)old.Dispose();
                }
            };
        }
        void Prepare(ToolStripItem item) {
            item.Padding=item is ToolStripSeparator?new Padding(0,P(4),0,P(4)):
                new Padding(P(23),P(5),P(16),P(5));
        }
        internal static void PrepareLayout(ContextMenuStrip menu) {
            var r=menu.Renderer as DockMenuPaint;
            if(r==null)return;
            int width=r.P(230);
            foreach(ToolStripItem entry in menu.Items) {
                var item=entry as ToolStripMenuItem;
                if(item==null || !item.Available)continue;
                int text=TextRenderer.MeasureText(item.Text.Replace("&&","&"),item.Font).Width;
                if(!String.IsNullOrEmpty(item.ShortcutKeyDisplayString))
                    text+=TextRenderer.MeasureText(item.ShortcutKeyDisplayString,item.Font).Width+r.P(16);
                width=Math.Max(width,text+r.P(58));
            }
            menu.MinimumSize=new Size(width,0);
            menu.PerformLayout();
        }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Surface);}
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e){}
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
            if(e.Item.Selected && e.Item.Enabled){
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                DockArt.Fill(e.Graphics,new RectangleF(0,0,e.Item.Width,e.Item.Height),P(7),Color.FromArgb(22,113,233));
            }
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
            var item=e.Item as ToolStripMenuItem;
            Color ink=!e.Item.Enabled?Color.FromArgb(138,145,155):e.Item.Selected?Color.White:Ink;
            if(item!=null && !item.Selected && item.Enabled && (item.Text=="退出 Amadeus" || item.Text=="关闭窗口"))
                ink=Color.FromArgb(197,47,48);
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|
                TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding;
            bool trailing=(e.TextFormat&TextFormatFlags.Right)!=0;
            if(trailing)flags|=TextFormatFlags.Right;
            var rect=new Rectangle(P(24),0,Math.Max(1,e.Item.Width-P(43)),e.Item.Height);
            if(!trailing && item!=null && !String.IsNullOrEmpty(item.ShortcutKeyDisplayString))
                rect.Width-=TextRenderer.MeasureText(item.ShortcutKeyDisplayString,e.TextFont).Width;
            TextRenderer.DrawText(e.Graphics,(e.Text??"").Replace("&&","&"),e.TextFont,rect,ink,flags);
            if(!trailing && item!=null && item.Checked) {
                var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
                int y=item.Height/2;
                using(var pen=new Pen(ink,1.7f*scale)){
                    pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                    g.DrawLines(pen,new[]{new Point(P(6),y),new Point(P(10),y+P(4)),new Point(P(17),y-P(5))});
                }
            }
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) {
            int mid=e.Item.Height/2;
            using(var line=new Pen(Color.FromArgb(220,223,229),P(.5f)))
                e.Graphics.DrawLine(line,P(10),mid,e.Item.Width-P(10),mid);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=DockArt.Round(new RectangleF(.5f,.5f,e.ToolStrip.Width-1,e.ToolStrip.Height-1),P(13)))
            using(var p=new Pen(Color.FromArgb(202,204,214),1f))g.DrawPath(p,path);
        }
    }

    // DWM composites thumbnails directly to our tool window. No screenshots,
    // bitmap copies of other applications or window titles are persisted.
    internal sealed class DockPeek : Form
    {
        [StructLayout(LayoutKind.Sequential)]struct Box{internal int L,T,R,B;}
        [StructLayout(LayoutKind.Sequential)]struct Props{
            internal uint Flags;internal Box Destination,Source;
            internal byte Opacity; internal int Visible,Client;
        }
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest,IntPtr source,out IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb,out Size size);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb,ref Props props);
        readonly IntPtr[] thumbs;
        readonly DockTask[] tasks;
        readonly int tile,cap;
        readonly Action<int> choose;
        readonly Font face;
        internal DockPeek(Point anchor,float scale,Rectangle monitor,string title,DockItem app,Action<int> select) {
            choose=select;
            ShowInTaskbar=false;AutoScaleMode=AutoScaleMode.None;Text=title;
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;DoubleBuffered=true;
            BackColor=Color.FromArgb(242,246,252);
            face=new Font("Microsoft YaHei UI",12*scale,GraphicsUnit.Pixel);
            tile=(int)(180*scale);cap=(int)(27*scale);
            int limit=Math.Max(1,Math.Min(4,(monitor.Width-24)/tile));
            tasks=app==null?new DockTask[0]:app.Windows.Take(limit).ToArray();
            thumbs=new IntPtr[tasks.Length];
            int w=tasks.Length>0?tile*tasks.Length:Math.Min((int)(260*scale),TextRenderer.MeasureText(title,face).Width+(int)(18*scale));
            int h=tasks.Length>0?cap+(int)(105*scale):cap;
            Bounds=new Rectangle(Math.Max(monitor.Left+6,Math.Min(monitor.Right-w-6,anchor.X-w/2)),anchor.Y-h,w,h);
            using(var p=DockArt.Round(ClientRectangle,11*scale))Region=new Region(p);
            Cursor=Cursors.Hand;
            MouseUp+=(s,e)=>{if(e.Button==MouseButtons.Left && tasks.Length>0)choose(e.X/tile);};
        }
        internal void LoadThumbnails() {
            for(int i=0;i<tasks.Length;i++) {
                Size z;
                if(!tasks[i].IsCurrent || DwmRegisterThumbnail(Handle,tasks[i].Handle,out thumbs[i])!=0 ||
                   DwmQueryThumbnailSourceSize(thumbs[i],out z)!=0 || z.Width<=0 || z.Height<=0)continue;
                int gap=cap/4;
                float f=Math.Min((tile-2*gap)/(float)z.Width,(Height-cap-2*gap)/(float)z.Height);
                int w=(int)(z.Width*f),h=(int)(z.Height*f),x=i*tile+(tile-w)/2,y=cap+(Height-cap-h)/2;
                var p=new Props{Flags=1|4|8,Opacity=255,Visible=1,Destination=new Box{L=x,T=y,R=x+w,B=y+h}};
                DwmUpdateThumbnailProperties(thumbs[i],ref p);
            }
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams {get{
            var p=base.CreateParams;p.ExStyle=(p.ExStyle&~0x40000)|0x08000088;return p;
        }}
        protected override void OnPaint(PaintEventArgs e) {
            for(int i=0;i<Math.Max(1,tasks.Length);i++) {
                var box=new Rectangle(i*tile+5,0,(tasks.Length==0?Width:tile)-10,cap);
                TextRenderer.DrawText(e.Graphics,tasks.Length==0?Text:tasks[i].Title,face,box,Color.FromArgb(24,36,54),
                    TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.HorizontalCenter|
                    TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            }
        }
        protected override void Dispose(bool disposing){
            if(disposing) {
                if(thumbs!=null)for(int i=0;i<thumbs.Length;i++)if(thumbs[i]!=IntPtr.Zero) {
                    DwmUnregisterThumbnail(thumbs[i]);thumbs[i]=IntPtr.Zero;
                }
                if(face!=null)face.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
