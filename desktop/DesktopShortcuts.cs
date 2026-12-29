using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Amadeus.Orbit;

namespace Amadeus
{
    // Native UI only. OrbitHost binds the selection and pending confirmation
    // to this private identity; there is no WebView, navigation or IPC here.
    internal sealed class DesktopShortcuts : IDisposable
    {
        readonly string origin = "https://amadeus.invalid/wallpaper.html?shortcuts=" + Guid.NewGuid().ToString("N");
        readonly Action<double,double> hover;
        readonly Action<string> notice;
        readonly List<Tile> windows = new List<Tile>();
        readonly List<Entry> entries = new List<Entry>();
        OrbitHost host;
        string[] ids;
        string session;
        Rectangle work, actor;
        float scale;
        Func<Rectangle,bool> free;
        Tile looking;
        long revision;
        int page, lastUpdate, lastClick;
        bool disposed, visible, clicked, cramped, redraw;
        internal bool Asking { get; private set; }
        internal IntPtr[] Handles {
            get { return windows.Where(t=>!t.IsDisposed && t.IsHandleCreated).Select(t=>t.Handle).ToArray(); }
        }

        internal DesktopShortcuts(Action<double,double> hover, Action<string> notice)
        {
            if (hover == null || notice == null) throw new ArgumentNullException();
            this.hover = hover;
            this.notice = notice;
        }

        static bool Production { get { return Program.Native && !Program.Verify && !Program.NativeTest; } }

        internal void Choose(IWin32Window owner)
        {
            if (disposed || Asking || !Production || owner == null) return;
            Asking = true;
            OrbitHost draft = null;
            try
            {
                Revoke();
                long key = revision;
                draft = new OrbitHost(origin);
                // Pick initially calls Choose(false). Only the explicit native
                // "allow listing" button can request personal shortcut names.
                string[] chosen = OrbitPicker.Pick(owner, draft);
                if (disposed || revision != key || chosen.Length == 0 || !Production) return;
                if (host != null) host.Dispose();
                host = draft;
                draft = null;
                ids = chosen;
                page = 0;
                cramped = false;
                // Present on the next unobstructed desktop tick, after the
                // modal picker and its native menu have completely closed.
            }
            catch (Exception) { if (!disposed) notice("无法读取选择，请稍后重试。"); }
            finally { if (draft != null) draft.Dispose(); Asking = false; }
        }

        internal void Clear()
        {
            Revoke();
            if (host != null) host.Dispose();
            host = null;
            ids = null;
            page = 0;
            cramped = false;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            visible = false;
            free = null;
            Clear();
        }

        void StopLooking()
        {
            if (looking == null) return;
            looking = null;
            hover(Double.NaN,Double.NaN);
        }

        void RetireWindows()
        {
            StopLooking();
            foreach (var tile in windows) { tile.CancelPress(); tile.Dispose(); }
            windows.Clear();
            redraw = false;
        }

        void Revoke()
        {
            ++revision;
            session = null;
            if (host != null) host.Hide();
            RetireWindows();
            foreach (var e in entries) e.Picture.Dispose();
            entries.Clear();
        }

        // The image bytes originate only from OrbitCatalog's stock/whitelisted
        // resource extraction. Do not resolve paths from a title or shortcut.
        sealed class Grant
        {
            public bool enabled { get; set; }
            public string session { get; set; }
            public Resource[] items { get; set; }
        }
        sealed class Resource
        {
            public string id { get; set; }
            public string kind { get; set; }
            public string name { get; set; }
            public string icon { get; set; }
        }
        sealed class Entry
        {
            internal string Id, Title;
            internal Bitmap Picture;
        }

        bool LoadSelection()
        {
            if (host == null || ids == null || ids.Length == 0) return false;
            string json = host.Present(ids,work,work,actor,scale);
            var grant = new JavaScriptSerializer { MaxJsonLength=16*1024*1024, RecursionLimit=6 }.Deserialize<Grant>(json);
            Guid parsed;
            if (grant == null || !grant.enabled || !host.Enabled || !Guid.TryParseExact(grant.session,"N",out parsed) ||
                grant.items == null || grant.items.Length == 0 || grant.items.Length > ids.Length)
            {
                Clear();
                notice("未找到可安全显示的项目。请选择系统项或无附加参数的白名单应用快捷方式。");
                return false;
            }
            const string png = "data:image/png;base64,";
            var remaining = new HashSet<string>(ids,StringComparer.Ordinal);
            foreach (var item in grant.items)
            {
                if (item == null || !Guid.TryParseExact(item.id,"N",out parsed) || !remaining.Remove(item.id) ||
                    (item.kind != "shortcut" && item.kind != "system") || String.IsNullOrWhiteSpace(item.name) ||
                    item.icon == null || !item.icon.StartsWith(png,StringComparison.Ordinal) || item.icon.Length>200000)
                    throw new InvalidDataException();
                using (var stream = new MemoryStream(Convert.FromBase64String(item.icon.Substring(png.Length))))
                using (var icon = new Bitmap(stream))
                {
                    if (icon.Width>256 || icon.Height>256) throw new InvalidDataException();
                    entries.Add(new Entry { Id=item.id, Title=item.name, Picture=new Bitmap(icon) });
                }
            }
            session = grant.session;
            ids = entries.Select(i=>i.Id).ToArray();
            if (remaining.Count>0) notice("已核验 "+ids.Length+" 项，另有 "+remaining.Count+" 项不符合快捷方式或图标要求。");
            return true;
        }

        internal void Update(Rectangle work, Rectangle actor, float scale, bool visible, Func<Rectangle,bool> free)
        {
            if (disposed) return;
            // Legacy selected tiles require the shell foreground for both look
            // and Press. Don't leave inert hit regions on a secondary screen.
            var foreground=Production && visible && host!=null ? GetForegroundWindow() : IntPtr.Zero;
            bool ok = foreground!=IntPtr.Zero && Desktop(foreground) &&
                free!=null && scale>=.5f && scale<=8 &&
                work.Width>0 && work.Height>0 && work.Width<=32768 && work.Height<=32768 &&
                actor.Width>0 && actor.Height>0 && work.IntersectsWith(actor);
            bool changed = this.work!=work || this.actor!=actor || this.scale!=scale;
            bool lost = this.visible && !ok;
            this.visible = ok;
            this.free = ok ? free : null;
            this.work = work;
            this.actor = actor;
            this.scale = scale;
            lastUpdate = Environment.TickCount;
            try
            {
                if (lost || changed)
                {
                    Revoke();
                    page = 0;
                    cramped = false;
                }
                if (!ok || Asking || host == null) return;
                // A shell-to-WorkerW transition can keep the same layout alive,
                // but a press started under the previous HWND must not survive.
                foreach (var tile in windows) tile.CheckPress(foreground);
                if (session == null && !LoadSelection()) return;
                if (!redraw && windows.Count>0 && windows.All(t => !t.IsDisposed && t.Visible &&
                    t.Bounds==t.Box && free(t.Box))) return;

                RetireWindows();
                var plan = Layout(work,actor,scale,entries.Count,free);
                if (plan.Length == 0 || (plan.Length==1 && entries.Count>1))
                {
                    if (!cramped) notice("人物旁没有足够的空位，环绕图标会在空间恢复后显示。");
                    cramped = true;
                    return;
                }
                cramped = false;
                bool paged = plan.Length < entries.Count;
                int capacity = plan.Length - (paged ? 1 : 0);
                int pages = (entries.Count+capacity-1)/capacity;
                page = page % pages;
                for (int i=0; i<capacity && page*capacity+i<entries.Count; ++i)
                {
                    var entry = entries[page*capacity+i];
                    windows.Add(new Tile(this,plan[i],entry.Title,entry));
                }
                if (paged) windows.Add(new Tile(this,plan[capacity],"下一页 "+(page+1)+"/"+pages,null));
                foreach (var t in windows)
                {
                    if (!free(t.Box)) { RetireWindows(); return; }
                    t.Show();
                    if (t.Bounds != t.Box || GetForegroundWindow() == t.Handle)
                    {
                        RetireWindows();
                        return;
                    }
                }
            }
            catch (Exception)
            {
                Clear();
                if (!disposed) notice("环绕图标暂不可用，已清除本次选择。");
            }
        }

        // At most six pairs. Each proposed hit box, including the caption,
        // must fit in the working area and pass the host's occupancy check.
        static Rectangle[] Layout(Rectangle work, Rectangle actor, float scale, int count, Func<Rectangle,bool> free)
        {
            var result = new List<Rectangle>();
            int w = (int)Math.Ceiling(106*scale), h = (int)Math.Ceiling(84*scale);
            int pad = (int)Math.Ceiling(12*scale);
            int rows = Math.Min(6,(work.Height-pad)/(h+pad));
            if (rows < 1 || count==0) return result.ToArray();
            int[] space = { actor.Left-work.Left-2*pad-w, work.Right-actor.Right-2*pad-w };
            int sides = space.Count(x=>x>=0);
            if (sides==0) return result.ToArray();
            int desired = Math.Min(rows,(count+sides-1)/sides);
            for (int attempt=0; attempt<2; ++attempt)
            {
                int levels = attempt==0 ? desired : rows;
                result.Clear();
                for (int row=0; row<levels && result.Count<count; row++)
                for (int side=0; side<2 && result.Count<count; side++)
                {
                    if (space[side]<0) continue;
                    int n = levels;
                    if (attempt==0 && side==1 && sides==2 && count==2*levels-1) --n;
                    if (row>=n) continue;
                    int stride=Math.Max(h+pad,Math.Min((int)(131*scale),(work.Height-2*pad-h)/Math.Max(1,n-1)));
                    int span=h+(n-1)*stride;
                    int middle=actor.Top+(int)(actor.Height*.46);
                    int top=Math.Max(work.Top+pad,Math.Min(middle-span/2,work.Bottom-pad-span));
                    double angle=n<=1 ? 0 : (row*2.0/(n-1)-1)*1.2;
                    int offset=Math.Min(space[side],(int)((14+Math.Cos(angle)*76)*scale));
                    foreach (int extra in new[]{offset,Math.Min(space[side],offset+w),0}.Distinct())
                    {
                        int x=side==0 ? actor.Left-pad-w-extra : actor.Right+pad+extra;
                        var box=new Rectangle(x,top+row*stride,w,h);
                        if (!work.Contains(box) || actor.IntersectsWith(box) || !free(box)) continue;
                        result.Add(box);
                        break;
                    }
                }
                if (result.Count==count || levels==rows && count>=2*rows) break;
            }
            return result.ToArray();
        }

        static int Since(int stamp) { return unchecked(Environment.TickCount-stamp); }

        static bool Desktop(IntPtr foreground)
        {
            var shell=GetShellWindow();
            if (shell==IntPtr.Zero || foreground==IntPtr.Zero || !IsWindowVisible(foreground)) return false;
            if (foreground == shell) return true;
            uint a,b;
            var name=new StringBuilder(32);
            return GetClassNameW(foreground,name,name.Capacity)>0 && name.ToString()=="WorkerW" &&
                GetWindowThreadProcessId(shell,out a)!=0 && GetWindowThreadProcessId(foreground,out b)!=0 && a==b;
        }

        bool Live(Tile t)
        {
            if (!Production || disposed || !visible || session==null || host==null || !host.Enabled ||
                !windows.Contains(t) || !t.IsHandleCreated || t.IsDisposed || !t.Visible || !t.Enabled ||
                t.Bounds!=t.Box || !work.Contains(t.Box) || t.Box.IntersectsWith(actor)) return false;
            return WindowFromPoint(new Point(t.Box.Left+t.Box.Width/2,t.Box.Top+t.Box.Height/3))==t.Handle;
        }

        void Look(Tile tile, bool enter)
        {
            if (!enter) { if (looking==tile) StopLooking(); return; }
            if (Asking || !Live(tile) || !Desktop(GetForegroundWindow()) || !free(tile.Box)) return;
            StopLooking();
            looking=tile;
            var b=tile.Box;
            hover((b.X-work.Left+b.Width*.5)/work.Width,(b.Y-work.Top+b.Height/3.0)/work.Height);
        }

        sealed class PressPermit
        {
            internal Tile Target;
            internal IntPtr Foreground;
            internal OrbitHost Host;
            internal long Revision;
            internal string Session;
        }

        bool CanPress(Tile tile, IntPtr foreground)
        {
            return !Asking && !redraw && (!clicked || Since(lastClick)>=550) &&
                unchecked((uint)Since(lastUpdate))<=450 && Desktop(foreground) &&
                Live(tile) && free!=null && free(tile.Box) && foreground==GetForegroundWindow();
        }

        PressPermit BeginPress(Tile tile)
        {
            var foreground=GetForegroundWindow();
            if (!CanPress(tile,foreground)) return null;
            return new PressPermit { Target=tile, Foreground=foreground, Host=host,
                Revision=revision, Session=session };
        }

        void Press(Tile tile, PressPermit permit=null)
        {
            // A refresh can retire a tile, rotate a grant or restore a shell
            // foreground between mouse messages. Never adopt a new identity.
            var before=GetForegroundWindow();
            if (permit==null || permit.Target!=tile || permit.Foreground!=before ||
                permit.Host!=host || permit.Revision!=revision || permit.Session!=session ||
                !CanPress(tile,before)) return;
            clicked=true;
            lastClick=Environment.TickCount;
            StopLooking();
            if (tile.Item==null) { ++page; redraw=true; return; }

            var owner=host;
            var key=revision;
            var grant=session;
            var display=Screen.FromHandle(tile.Handle);
            var oldWork=display.WorkingArea;
            if (!oldWork.Contains(work)) return;
            Asking=true;
            OrbitPlan plan=null;
            try
            {
                // Only a local click on the still-visible tile can choose the
                // opaque ID used by Review. All approval remains native.
                plan=owner.Review(origin,origin,"orbit."+grant+"."+tile.Item.Id,true);
                if (plan.Status!="confirm")
                {
                    notice("无法核实快捷方式，请重新选择。");
                    return;
                }
                if (!Live(tile) || before!=GetForegroundWindow() || !Desktop(before) ||
                    owner!=host || session!=grant || revision!=key) return;
                bool yes=OrbitPicker.Ask(tile,plan);
                // The modal loop may have processed a screen change, pause,
                // clear or exit. Never transfer approval to a refreshed grant.
                bool valid=yes && revision==key && owner==host && session==grant && Live(tile) &&
                    before==GetForegroundWindow() && Desktop(before) &&
                    Screen.FromHandle(tile.Handle).DeviceName==display.DeviceName &&
                    Screen.FromHandle(tile.Handle).WorkingArea==oldWork;
                var outcome=owner.Decide(plan,yes,valid ? origin : "",valid);
                plan=null;
                if (yes && !disposed && outcome.Status!="requested")
                    notice(valid ? "目标或授权已变化，未能确认打开结果。" : "桌面或选择发生变化，已取消本次打开。");
            }
            finally
            {
                if (plan!=null && plan.Status=="confirm") owner.Decide(plan,false,"",false);
                Asking=false;
            }
        }

        static int Style(int original)
        {
            return (original & ~0x40000) | 0x08000000 | 0x80; // NOACTIVATE | TOOLWINDOW
        }

        sealed class Tile : Form
        {
            readonly DesktopShortcuts owner;
            readonly string title;
            internal readonly Entry Item;
            internal Rectangle Box { get; private set; }
            bool hot, pressed;
            PressPermit permit;
            Point down;
            int stamp;
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams {
                get { var cp=base.CreateParams; cp.ExStyle=Style(cp.ExStyle); return cp; }
            }

            internal Tile(DesktopShortcuts owner, Rectangle r, string title, Entry item)
            {
                this.owner=owner;
                this.title=title;
                Item=item;
                FormBorderStyle=FormBorderStyle.None;
                AutoScaleMode=AutoScaleMode.None;
                StartPosition=FormStartPosition.Manual;
                TopMost=ShowInTaskbar=MinimizeBox=MaximizeBox=false;
                AccessibleRole=AccessibleRole.PushButton;
                AccessibleName=title;
                DoubleBuffered=true;
                BackColor=Color.FromArgb(33,52,73);
                Box=Bounds=r;
                Cursor=DesktopChrome.Pointer;
                Region=Mask(r.Size);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Draw(e.Graphics,ClientSize,title,Item==null ? null : Item.Picture,hot,pressed);
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                hot=true;
                Invalidate();
                try { owner.Look(this,true); } catch (Exception) { hot=false; }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                hot=false;
                CancelPress();
                Invalidate();
                owner.Look(this,false);
            }

            internal void CancelPress()
            {
                pressed=false;
                permit=null;
            }

            internal void CheckPress(IntPtr foreground)
            {
                if (permit!=null && permit.Foreground!=foreground) { CancelPress(); Invalidate(); }
            }

            bool Hit(out Point p)
            {
                return GetCursorPos(out p) && WindowFromPoint(p)==Handle && Box.Contains(p) &&
                    ModifierKeys==Keys.None;
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg==0x21) { m.Result=(IntPtr)3; return; } // MA_NOACTIVATE
                // Do not allow WinForms to capture normal desktop drags.
                if (m.Msg==0x201)
                {
                    CancelPress();
                    stamp=Environment.TickCount;
                    try { if (m.WParam.ToInt64()==1 && Hit(out down)) permit=owner.BeginPress(this); }
                    catch (Exception) { CancelPress(); }
                    pressed=permit!=null;
                    Invalidate();
                    return;
                }
                if (m.Msg==0x202)
                {
                    Point p;
                    bool valid=pressed && m.WParam==IntPtr.Zero && unchecked((uint)Since(stamp))<1000 && Hit(out p) &&
                        Math.Abs(down.X-p.X)<SystemInformation.DragSize.Width &&
                        Math.Abs(down.Y-p.Y)<SystemInformation.DragSize.Height;
                    var candidate=permit;
                    CancelPress();
                    Invalidate();
                    if (valid)
                    {
                        try { owner.Press(this,candidate); }
                        catch (Exception) { owner.Clear(); if (!owner.disposed) owner.notice("无法核实本次操作，已撤销选择。"); }
                    }
                    return;
                }
                if (m.Msg>=0x203 && m.Msg<=0x20d && m.Msg!=0x20a)
                {
                    CancelPress();
                    Invalidate();
                    return;
                }
                if (pressed && (m.Msg==0x1f || m.Msg==0x215 || m.Msg==0x2a3 ||
                    (m.Msg==0x200 && (m.WParam.ToInt64()&1)==0))) { CancelPress(); Invalidate(); }
                base.WndProc(ref m);
            }
        }

        // The unused corners and the gap between icon and caption are genuine
        // holes in the native region. Never imitate clicks underneath a tile.
        static GraphicsPath Shape()
        {
            var shape=new GraphicsPath();
            shape.AddEllipse(24,0,58,58);
            shape.StartFigure();
            shape.AddArc(0,62,22,22,90,180);
            shape.AddArc(84,62,22,22,-90,180);
            shape.CloseFigure();
            return shape;
        }
        static Region Mask(Size size)
        {
            using (var path=Shape())
            using (var matrix=new Matrix())
            {
                matrix.Scale(size.Width/106f,size.Height/84f);
                path.Transform(matrix);
                return new Region(path);
            }
        }

        static void Draw(Graphics g,Size size,string title,Bitmap icon,bool hot,bool pressed)
        {
            var old=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(size.Width/106f,size.Height/84f);
            Color edge=hot ? Color.FromArgb(255,222,146) : Color.FromArgb(169,218,241);
            using (var shape=Shape())
            using (var fill=new LinearGradientBrush(new Point(0,-2),new Point(0,86),
                hot ? Color.FromArgb(89,97,104) : Color.FromArgb(68,94,119),Color.FromArgb(22,36,54)))
            using (var rim=new Pen(edge,hot ? 2f : 1f))
            using (var font=new Font("Microsoft YaHei UI",12,FontStyle.Regular,GraphicsUnit.Pixel))
            using (var format=new StringFormat(StringFormatFlags.NoWrap) { Alignment=StringAlignment.Center,
                LineAlignment=StringAlignment.Center, Trimming=StringTrimming.EllipsisCharacter })
            {
                g.FillPath(fill,shape);
                g.DrawEllipse(rim,25,1,56,56);
                if (icon!=null)
                {
                    int radius=pressed ? 18 : hot ? 23 : 21;
                    g.DrawImage(icon,53-radius,29-radius,2*radius,2*radius);
                }
                else
                {
                    rim.Width=2.6f;
                    rim.StartCap=rim.EndCap=LineCap.Round;
                    g.DrawLines(rim,new[]{new Point(48,18),new Point(60,29),new Point(48,40)});
                }
                g.DrawString(title,font,Brushes.White,new RectangleF(5,62,96,22),format);
            }
            g.Restore(old);
        }

        // Called only by the native screenshot harness. Use the same granted
        // stock images, physical layout and GDI+ draw path as the live tiles.
        // No Forms, user profile, personal listing or approval path.
        internal static string CompositeForTest(Graphics canvas, Rectangle work, Rectangle actor,
            float scale, Func<Rectangle,bool> free)
        {
            if (!Program.NativeTest || canvas==null || free==null || !work.IntersectsWith(actor) ||
                !(scale>=.5f && scale<=8)) throw new InvalidOperationException("Expected isolated native canvas.");
            using (var demo=new DesktopShortcuts((x,y)=>{},s=>{}))
            {
                demo.work=work;
                demo.actor=actor;
                demo.scale=scale;
                demo.host=new OrbitHost(demo.origin);
                demo.ids=demo.host.Choose(false).Where(i=>i.kind=="system").Select(i=>i.id).ToArray();
                int count=demo.ids.Length;
                if (count==0 || !demo.LoadSelection()) throw new InvalidOperationException("No verified Windows stock icons.");
                var slots=Layout(work,actor,scale,demo.entries.Count,free);
                if (slots.Length!=demo.entries.Count) throw new InvalidOperationException("Insufficient safe desktop space.");
                for (int i=0; i<slots.Length; ++i)
                {
                    var box=slots[i];
                    if (!work.Contains(box) || box.IntersectsWith(actor) || !free(box) ||
                        slots.Take(i).Any(other=>other.IntersectsWith(box)))
                        throw new InvalidOperationException("Desktop shortcut overlap.");
                    var saved=canvas.Save();
                    try
                    {
                        canvas.TranslateTransform(box.X,box.Y);
                        using (var mask=Mask(box.Size)) canvas.SetClip(mask,CombineMode.Intersect);
                        var item=demo.entries[i];
                        Draw(canvas,box.Size,item.Title,item.Picture,false,false);
                    }
                    finally { canvas.Restore(saved); }
                }
                return "Desktop shortcuts "+slots.Length+"/"+count+
                    " Windows stock items, checked non-overlapping arcs, no personal enumeration, windows or launch";
            }
        }

        internal static string Verify()
        {
            // Pure geometry and GDI+ memory surfaces. No form, cursor, shell,
            // picker, catalog, desktop contents or application is accessed.
            int cases=0;
            foreach (float dpi in new[]{1f,1.25f,1.5f,2f,3f})
            foreach (int count in new[]{1,2,3,5,12,13,64})
            foreach (int anchor in new[]{1,2,3})
            {
                var area=new Rectangle(-3210,28,3200,1760);
                var body=new Rectangle(area.Left+anchor*800-226,190,452,1310);
                var avoid=new Rectangle(body.Right,body.Top+455,275,245);
                var tiles=Layout(area,body,dpi,count,r=>!r.IntersectsWith(avoid));
                if (tiles.Length==0 || tiles.Length>Math.Min(count,12) || (count>1 && tiles.Length<2))
                    throw new InvalidOperationException("Shortcut capacity");
                for (int i=0; i<tiles.Length; ++i)
                {
                    Rectangle r=tiles[i];
                    if (!area.Contains(r) || r.IntersectsWith(body) || r.IntersectsWith(avoid) ||
                        tiles.Take(i).Any(other=>r.IntersectsWith(other))) throw new InvalidOperationException("Shortcut bounds");
                }
                int capacity=tiles.Length<count ? tiles.Length-1 : tiles.Length;
                int pages=(count+capacity-1)/capacity;
                if (capacity*pages<count || capacity*(pages-1)>=count) throw new InvalidOperationException("Shortcut pages");
                ++cases;
            }
            var work=new Rectangle(0,0,1920,1040);
            var actor=new Rectangle(805,100,310,800);
            var arcs=Layout(work,actor,1,8,r=>true);
            if (arcs.Length!=8 || arcs[0].Left<=arcs[2].Left || arcs[1].Right>=arcs[3].Right ||
                arcs[0].Right>=actor.Left || arcs[1].Left<=actor.Right || Layout(work,actor,1,6,r=>false).Length!=0 ||
                (Style(0x40000)&0x08040088)!=0x08000080) throw new InvalidOperationException("Shortcut arcs or styles");
            using (var icon=new Bitmap(32,32))
            using (var sample=new Bitmap(212,168))
            using (var brush=Graphics.FromImage(icon))
            using (var g=Graphics.FromImage(sample))
            using (var region=Mask(sample.Size))
            {
                brush.Clear(Color.Tomato);
                Draw(g,sample.Size,"模拟快捷方式",icon,true,false);
                if (!region.IsVisible(106,56) || !region.IsVisible(106,146) || region.IsVisible(1,1) ||
                    region.IsVisible(106,120) || sample.GetPixel(106,56).ToArgb()!=Color.Tomato.ToArgb() ||
                    sample.GetPixel(1,1).A!=0) throw new InvalidOperationException("Shortcut mask or rendering");
            }
            return "Desktop shortcuts: "+cases+" synthetic DPI, position and paging layouts; native no-activate style, rounded hit regions and memory rendering";
        }

        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int GetClassNameW(IntPtr h,StringBuilder name,int count);
    }
}
