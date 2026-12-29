using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amadeus
{
    // Two small layered windows. Empty space between the menu groups is outside
    // the window region. All glass, icons and shadows are drawn from scratch.
    internal sealed class DesktopBar : Form
    {
        readonly bool dock;
        readonly Action<string> command;
        readonly Action<double,double> hover;
        static readonly string[] DockKeys = { "chat","voice","screens","pause","settings" };
        static readonly string[] DockLabels = { "对话","声音","屏幕","暂停","设置" };
        static readonly Color Ink = Color.FromArgb(27,43,61);
        Plan plan;
        string mode, time;
        bool paused, muted, chatOpen, testHover;
        int hot = -1, pressed = -1;
        readonly Timer motion = new Timer { Interval=16 };
        readonly float[] from = new float[8];
        BarSurface backdrop;
        int motionStart, glassRevision = -1;
        const int Duration = 275;

        internal DesktopBar(bool dock, Action<string> command, Action<double,double> hover)
        {
            this.dock = dock;
            this.command = command;
            this.hover = hover;
            motion.Tick += Advance;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AccessibleRole = AccessibleRole.ToolBar;
            AccessibleName = dock ? "Amadeus 快捷栏" : "Amadeus 菜单栏";
            Cursor = DesktopChrome.Pointer;
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get {
                var p = base.CreateParams;
                // NOACTIVATE | TOOLWINDOW | LAYERED, never TOPMOST or APPWINDOW.
                p.ExStyle = (p.ExStyle & ~0x40008) | 0x08080080;
                return p;
            }
        }

        sealed class Cell {
            internal string Key, Label;
            internal Rectangle Rect;
            internal bool CanRaise;
        }
        sealed class Plan {
            internal Rectangle Work, Bounds;
            internal readonly List<Rectangle> Groups = new List<Rectangle>();
            internal readonly List<Cell> Cells = new List<Cell>();
            internal readonly bool Dock;
            internal readonly float Scale;
            internal readonly float[] Lift = new float[8];
            internal int Label = -1;
            internal Plan(bool dock, Rectangle work, float scale) { Dock=dock; Work=work; Scale=scale; }
            internal int P(float n) { return (int)Math.Round(n*Scale); }

            // Project the intersecting reservations onto this row. A valid
            // position nearest to the anchor is either the anchor itself or
            // flush with the edge of one of the merged gaps.
            int? Find(int lo,int hi,int y,int w,int h,int align,Func<Rectangle,bool> free,Rectangle[] obstacles)
            {
                if(lo>hi || y<Work.Top || y+h>Work.Bottom)return null;
                int ideal=align<0 ? lo : align>0 ? hi : lo+(hi-lo)/2;
                Func<int,bool> fits=x=>free(new Rectangle(x,y,w,h));
                if(fits(ideal))return ideal;
                if(obstacles!=null && obstacles.Length!=0) {
                    var row=Rectangle.FromLTRB(lo,y,hi+w,y+h);
                    var cuts=new List<Rectangle>();
                    foreach(var r in obstacles)
                        if(r.Width>0 && r.Height>0 && r.IntersectsWith(row))cuts.Add(r);
                    cuts.Sort((a,b)=>a.Left.CompareTo(b.Left));
                    int left=lo;
                    int? best=null;
                    for(int n=0;n<=cuts.Count && left<=hi;++n) {
                        int right=n==cuts.Count?hi:Math.Min(hi,cuts[n].Left-w);
                        if(left<=right) {
                            int x=Math.Max(left,Math.Min(ideal,right));
                            if((!best.HasValue || Math.Abs(x-ideal)<Math.Abs(best.Value-ideal)) && fits(x))best=x;
                        }
                        if(n<cuts.Count)left=Math.Max(left,cuts[n].Right);
                    }
                    if(best.HasValue || cuts.Count!=0)return best;
                }
                // Compatibility with callers supplying only a live predicate.
                // Sample across the entire row, including both outer margins.
                int step=Math.Max(1,P(18));
                for(int d=step;d<hi-lo;d+=step) {
                    if(ideal+d<=hi && fits(ideal+d))return ideal+d;
                    if(ideal-d>=lo && fits(ideal-d))return ideal-d;
                }
                if(ideal!=lo && fits(lo))return lo;
                if(ideal!=hi && fits(hi))return hi;
                return null;
            }
            internal bool Add(int y,int height,int align,string[] keys,string[] labels,
                int[] widths,Func<Rectangle,bool> free,Rectangle[] obstacles)
            {
                int units=0;
                foreach (int d in widths) units+=d;
                int w=P(units), lo=Work.Left+P(10), hi=Work.Right-P(10)-w;
                if (Groups.Count!=0) lo=Groups[0].Right+P(12);
                int? x=Find(lo,hi,y,w,P(height),align,free,obstacles);
                if(!x.HasValue)return false;
                var r=new Rectangle(x.Value,y,w,P(height));
                Groups.Add(r);
                int offset=0;
                for (int i=0;i<keys.Length;++i) {
                    int left=r.Left+P(offset); offset+=widths[i];
                    Cells.Add(new Cell { Key=keys[i],Label=labels[i],
                        Rect=Rectangle.FromLTRB(left,r.Top,r.Left+P(offset),r.Bottom) });
                }
                Bounds=Groups.Count==1 ? r : Rectangle.Union(Bounds,r);
                return true;
            }
            internal bool RightGroup(int y,Func<Rectangle,bool> free,Rectangle[] obstacles) {
                // Retain an entry to settings even when the left side is blocked.
                string panel=Groups.Count==0?"settings":"dashboard";
                return Add(y,28,1,new[]{"status","voice",panel,"clock"},
                    new[]{"mode","speaker","sliders","time"},new[]{30,32,34,144},free,obstacles) ||
                    Add(y,28,1,new[]{panel,"clock"},new[]{"sliders","time"},new[]{38,101},free,obstacles);
            }
            internal bool CanStay(Rectangle work,float scale,Func<Rectangle,bool> free) {
                if(free==null || Work!=work || Scale!=scale)return false;
                foreach(var group in Groups) {
                    var box=group;box.Offset(Bounds.Location);
                    if(!free(box))return false;
                }
                return true;
            }
            internal bool Clearance(Func<Rectangle,bool> free) {
                bool changed=false;
                if(Dock)for(int i=0;i<Cells.Count;i++) {
                    var extension=new Rectangle(Bounds.Left+(int)Math.Floor(Center(i))-P(32),Bounds.Top,
                        P(64)+1,Groups[0].Top);
                    bool raised=Work.Contains(extension) && free(extension);
                    if(raised!=Cells[i].CanRaise){Cells[i].CanRaise=raised;changed=true;}
                }
                return changed;
            }
            internal void Localize() {
                for (int i=0;i<Groups.Count;++i) Groups[i]=Local(Groups[i]);
                foreach(var c in Cells) c.Rect=Local(c.Rect);
            }
            Rectangle Local(Rectangle rect) { rect.Offset(-Bounds.X,-Bounds.Y);return rect; }
            internal int Hit(Point pt) {
                for (int i=0;i<Cells.Count;i++) if (Cells[i].Rect.Contains(pt)) return i;
                if (Dock && pt.Y<Groups[0].Top) {
                    for(int i=0;i<Cells.Count;i++) {
                        var tile=Tile(i,false);
                        if(tile.Top<Groups[0].Top && Contains(tile,pt,tile.Width*.257f))return i;
                    }
                    if(Label>=0 && Contains(Bubble(),pt,Scale*8))return Label;
                }
                return -1;
            }
            static bool Contains(RectangleF box,Point pt,float radius) {
                if(box.IsEmpty || !box.Contains(pt))return false;
                using(var path=Round(box.X,box.Y,box.Width,box.Height,radius))return path.IsVisible(pt);
            }
            internal float Center(int i) {
                var r=Cells[i].Rect;
                return r.X+r.Width*.5f+(i==0||i==3 ? 3 : i==2||i==4 ? -3 : 0)*Scale;
            }
            internal RectangleF Tile(int i,bool pushed) {
                float lift=Lift[i];
                float side=(43+15.6f*lift-(pushed?3:0))*Scale;
                float bottom=Groups[0].Bottom-(10+2*lift)*Scale;
                if(!Cells[i].CanRaise)side=Math.Min(side,bottom-Groups[0].Top-1.7f*Scale);
                return new RectangleF(Center(i)-side*.5f,bottom-side,side,side);
            }
            internal RectangleF Bubble() {
                if(Label<0 || !Cells[Label].CanRaise || Lift[Label]<.38f)return RectangleF.Empty;
                return new RectangleF(Center(Label)-22*Scale,Scale,44*Scale,18*Scale);
            }
            internal bool Same(Plan other) {
                if (other==null || Work!=other.Work || Bounds!=other.Bounds || Scale!=other.Scale ||
                    Groups.Count!=other.Groups.Count || Cells.Count!=other.Cells.Count) return false;
                for (int i=0;i<Groups.Count;i++) if (Groups[i]!=other.Groups[i]) return false;
                for (int i=0;i<Cells.Count;i++)
                    if (Cells[i].Key!=other.Cells[i].Key || Cells[i].Rect!=other.Cells[i].Rect) return false;
                return true;
            }
            internal Region Shape() {
                var result=new Region(); result.MakeEmpty();
                foreach (var r in Groups) {
                    if(!Dock)result.Union(r);
                    else using(var path=Round(r.X,r.Y,r.Width,r.Height,P(19)))result.Union(path);
                }
                if(Dock) {
                    // Only the painted parts of a raised tile or its local
                    // label can extend above the tray. Never union a full strip.
                    for(int i=0;i<Cells.Count;i++) {
                        RectangleF r=Tile(i,false);
                        if(r.Top<Groups[0].Top)using(var path=Round(r.X,r.Y,r.Width,r.Height,r.Width*.257f))
                            result.Union(path);
                    }
                    var tip=Bubble();
                    if(!tip.IsEmpty)using(var path=Round(tip.X,tip.Y,tip.Width,tip.Height,8*Scale))
                        result.Union(path);
                }
                return result;
            }
        }

        static Plan ArrangeBar(bool dock,Rectangle work,float scale,Func<Rectangle,bool> free,
            Rectangle[] obstacles=null)
        {
            if (free==null || !(scale>=.75f && scale<=6) || work.Width<1 || work.Height<1) return null;
            var p=new Plan(dock,work,scale);
            if (dock) {
                p.Add(work.Bottom-p.P(69),62,0,DockKeys,DockLabels,
                    new[]{70,64,70,70,70},free,obstacles);
                if(p.Groups.Count>0) {
                    var baseRect=p.Bounds;
                    p.Bounds=Rectangle.FromLTRB(baseRect.Left,baseRect.Top-p.P(32),baseRect.Right,baseRect.Bottom);
                    if(!work.Contains(p.Bounds))return null;
                }
            } else {
                int y=work.Top+p.P(2);
                // For a fixed width the leftmost fit leaves the largest
                // possible right-hand range. Prefer a pair over one wide group.
                bool full=p.Add(y,28,-1,new[]{"settings","chat","layout","icons","screens"},
                    new[]{"Amadeus","对话","人物","图标","屏幕"},new[]{107,46,46,46,48},free,obstacles);
                if(!full || !p.RightGroup(y,free,obstacles)) {
                    var compact=new Plan(false,work,scale);
                    bool left=compact.Add(y,28,-1,new[]{"settings","chat"},new[]{"Amadeus","对话"},
                        new[]{113,55},free,obstacles);
                    if(left && compact.RightGroup(y,free,obstacles))p=compact;
                    else if(!full) {
                        if(left)p=compact;
                        else p.RightGroup(y,free,obstacles);
                    }
                }
            }
            if (p.Groups.Count==0) return null;
            p.Localize();
            p.Clearance(free);
            return p;
        }

        // The top bar's middle is deliberately transparent and the Dock
        // includes a flyout strip. Probe real button centres in screen pixels.
        internal Point[] Targets {
            get {
                if(plan==null)return null;
                var points=new Point[plan.Cells.Count];
                for(int i=0;i<points.Length;i++) {
                    Rectangle cell=plan.Cells[i].Rect;
                    points[i]=new Point(plan.Bounds.Left+cell.Left+cell.Width/2,
                        plan.Bounds.Top+cell.Top+cell.Height/2);
                }
                return points;
            }
        }
        internal Rectangle Planned {get{return plan==null?Rectangle.Empty:plan.Bounds;}}
        internal void Place(Rectangle work,float scale,bool visible,Func<Rectangle,bool> free,
            string mode,bool paused,bool muted,bool chatOpen,Rectangle[] obstacles=null)
        {
            if (IsDisposed || Disposing) return;
            // Keep the hit target under the pointer during a click or spring,
            // but recheck the tray and all raised areas against live obstacles.
            bool hold=visible && plan!=null && (hot>=0 || pressed>=0 || motion.Enabled) &&
                plan.CanStay(work,scale,free);
            Plan next=hold ? plan : visible ? ArrangeBar(dock,work,scale,free,obstacles) : null;
            if(next==null) { if(Visible)Hide(); plan=null;DiscardGlass();return; }
            // Win+D may minimize an unowned tool window without changing
            // Visible. Restore only our own bar, once the host allows it.
            bool restoring=DesktopChrome.Minimized(this);
            if(restoring && !DesktopChrome.RestoreTool(this,next.Bounds)){
                if(Visible)Hide();plan=null;DiscardGlass();return;
            }
            DateTime now=DateTime.Now;
            string clock=dock ? "" : now.ToString("M月d日",CultureInfo.InvariantCulture)+"  周"+
                "日一二三四五六"[(int)now.DayOfWeek]+"  "+now.ToString("HH:mm",CultureInfo.InvariantCulture);
            bool moved=!next.Same(plan) || Bounds!=next.Bounds;
            bool changed=hold && plan.Clearance(free);
            if(!moved && !hold && dock)for(int i=0;i<next.Cells.Count;i++)
                if(plan.Cells[i].CanRaise!=next.Cells[i].CanRaise) {
                    plan.Cells[i].CanRaise=next.Cells[i].CanRaise;changed=true;
                }
            if(!restoring && !moved && !changed && Visible && time==clock && this.mode==mode && this.paused==paused &&
               this.muted==muted && this.chatOpen==chatOpen && glassRevision==DesktopGlass.Revision) return;
            if(moved) {
                motion.Stop();
                LeaveCell();
                DiscardGlass();
                plan=next;
                plan.Label=-1;Array.Clear(plan.Lift,0,plan.Lift.Length);
                Bounds=plan.Bounds;
                Region=plan.Shape();
            }
            this.mode=mode; this.paused=paused; this.muted=muted; this.chatOpen=chatOpen; time=clock;
            if(!Present()) { if(Visible)Hide(); plan=null;return; }
            if(!Visible)Show();
        }

        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x21) { m.Result=new IntPtr(3);return; } // MA_NOACTIVATE
            if(m.Msg==0x84 && plan!=null) {
                long value=m.LParam.ToInt64();
                var local=new Point(unchecked((short)value)-Left,unchecked((short)(value>>16))-Top);
                m.Result=new IntPtr(plan.Hit(local)<0 ? -1 : 1);
                return;
            }
            base.WndProc(ref m);
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            if(plan==null)return;
            int index=plan.Hit(e.Location);
            if(index==hot)return;
            if(index<0){LeaveCell();Animate();return;}
            hot=index;testHover=false;
            Rectangle cell=plan.Cells[index].Rect;
            var work=plan.Work;
            Animate();
            if(hover!=null)hover((Left+cell.Left+cell.Width*.5-work.Left)/work.Width,
                                 (Top+cell.Top+cell.Height*.5-work.Top)/work.Height);
        }
        void LeaveCell() {
            pressed=-1;
            if(hot<0)return;
            hot=-1;
            if(!testHover && hover!=null)hover(double.NaN,double.NaN);
            testHover=false;
        }
        static float Target(int i,int active) {
            if(active<0)return 0;
            int d=Math.Abs(i-active);
            return d==0 ? 1f : d==1 ? .49f : d==2 ? .16f : 0;
        }
        static float Spring(float t) {
            if(t>=1)return 1;
            return (float)(1-Math.Exp(-5.6*t)*(Math.Cos(8*t)+.7*Math.Sin(8*t)));
        }
        void Animate() {
            if(plan==null || !Visible || IsDisposed || Disposing)return;
            if(!dock) { Present();return; }
            Array.Copy(plan.Lift,from,from.Length);
            plan.Label=hot;
            motionStart=Environment.TickCount;
            if(!motion.Enabled)motion.Start();
            Present();
        }
        void Advance(object sender, EventArgs args) {
            if(plan==null || !Visible || Disposing || IsDisposed) {motion.Stop();return;}
            float t=unchecked(Environment.TickCount-motionStart)/(float)Duration;
            float amount=Spring(t);
            for(int i=0;i<plan.Lift.Length;i++)
                plan.Lift[i]=Math.Max(0,Math.Min(1.08f,from[i]+(Target(i,hot)-from[i])*amount));
            if(t>=1)motion.Stop();
            if(!Present()) {motion.Stop();Hide();}
        }
        protected override void OnMouseLeave(EventArgs e) {
            base.OnMouseLeave(e);
            if(hot>=0) { LeaveCell();Animate(); }
        }
        protected override void OnVisibleChanged(EventArgs e) {
            if(!Visible){motion.Stop();LeaveCell();}
            base.OnVisibleChanged(e);
        }
        protected override void Dispose(bool disposing) {
            if(disposing){motion.Stop();motion.Tick-=Advance;motion.Dispose();LeaveCell();DiscardGlass();}
            base.Dispose(disposing);
        }
        protected override void OnMouseDown(MouseEventArgs e) {
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left || plan==null)return;
            pressed=plan.Hit(e.Location); Present();
        }
        protected override void OnMouseUp(MouseEventArgs e) {
            base.OnMouseUp(e);
            if(pressed<0 || plan==null || e.Button!=MouseButtons.Left)return;
            int index=pressed; pressed=-1; Present();
            if(Visible && index==plan.Hit(e.Location) && command!=null)command(plan.Cells[index].Key);
        }
        internal void TriggerForTest(string key) {
            if(!Program.NativeTest || !Visible || plan==null || command==null)
                throw new InvalidOperationException("Expected a visible test bar");
            foreach(var cell in plan.Cells)
                if(cell.Key==key && plan.Hit(new Point(cell.Rect.Left+cell.Rect.Width/2,cell.Rect.Top+cell.Rect.Height/2))>=0)
                { command(key);return; }
            throw new InvalidOperationException("No such visible bar command");
        }
        internal void HoverForTest(string key) {
            if(!Program.Experience || plan==null || !Visible || Bounds.IntersectsWith(SystemInformation.VirtualScreen))
                throw new InvalidOperationException("Expected an isolated offscreen bar");
            int index=key==null ? -1 : plan.Cells.FindIndex(cell=>cell.Key==key);
            if(key!=null && index<0)throw new InvalidOperationException("No such visible bar command");
            if(hot==index)return;
            // Visual only: do not send gaze events, clicks, or pointer input.
            hot=index;testHover=index>=0;Animate();
        }

        // Composites only our own art onto the caller's already-owned image.
        internal void Composite(Graphics graphics,Point origin) {
            if(!Visible || plan==null)return;
            var state=graphics.Save();
            try {
                graphics.TranslateTransform(Left-origin.X,Top-origin.Y);
                Draw(graphics,plan,mode,time,paused,muted,chatOpen,hot,pressed,Glass());
            } finally {graphics.Restore(state);}
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) {
            if(plan!=null)Draw(e.Graphics,plan,mode,time,paused,muted,chatOpen,hot,pressed,Glass());
        }

        static GraphicsPath Round(float x,float y,float w,float h,float radius) {
            float d=Math.Min(2*radius,Math.Min(w,h));
            var p=new GraphicsPath();
            p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
            p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);
            p.CloseFigure();return p;
        }
        static void Fill(Graphics g,Color color,float x,float y,float w,float h,float radius) {
            using(var brush=new SolidBrush(color))
            using(var shape=Round(x,y,w,h,radius))g.FillPath(brush,shape);
        }
        static void Dot(Graphics g,Color color,float x,float y,float radius) {
            using(var brush=new SolidBrush(color))g.FillEllipse(brush,x-radius,y-radius,2*radius,2*radius);
        }
        static Pen Stroke(Color color,float width) {
            return new Pen(color,width) {StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        }
        static void TextAt(Graphics g,string text,RectangleF rect,Color color,float size,bool bold=false) {
            using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,
                FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
            using(var brush=new SolidBrush(color))
            using(var font=new Font(bold ? "Segoe UI Semibold" : "Microsoft YaHei UI",size,FontStyle.Regular,GraphicsUnit.Pixel))
                g.DrawString(text,font,brush,rect,format);
        }
        void DiscardGlass() {
            if(backdrop!=null)backdrop.Dispose();
            backdrop=null;glassRevision=-1;
        }
        BarSurface Glass() {
            if(backdrop==null || glassRevision!=DesktopGlass.Revision) {
                DiscardGlass();
                backdrop=Frost(plan);glassRevision=DesktopGlass.Revision;
            }
            return backdrop;
        }
        sealed class BarSurface : IDisposable {
            internal readonly Bitmap Layer;
            internal readonly Color[] Foreground;
            internal bool MatchesScene=true;
            internal readonly DesktopGlass.Pane Tooltip=new DesktopGlass.Pane();
            internal BarSurface(Plan p) {
                Layer=new Bitmap(p.Bounds.Width,p.Bounds.Height,PixelFormat.Format32bppPArgb);
                Foreground=new Color[p.Cells.Count];
            }
            public void Dispose(){Tooltip.Dispose();Layer.Dispose();}
        }
        // Sample only the parts carrying text. The middle remains transparent
        // to the desktop, even though the labels sit on one visual baseline.
        static BarSurface Frost(Plan p) {
            var result=new BarSurface(p);
            float s=p.Scale;
            using(var g=Graphics.FromImage(result.Layer))
            using(var pane=new DesktopGlass.Pane()) {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                foreach(var r in p.Groups) {
                    int radius=p.Dock?19:1;
                    var box=r;box.Offset(p.Bounds.Location);
                    var surface=pane.Get(box,s,radius,false,!p.Dock);
                    using(var path=Round(r.X,r.Y,r.Width,r.Height,radius*s)) {
                        var state=g.Save();
                        g.SetClip(path,CombineMode.Intersect);
                        g.TranslateTransform(r.X,r.Y);
                        surface.Paint(g,new Rectangle(Point.Empty,r.Size));
                        if(!p.Dock)for(int i=0;i<p.Cells.Count;i++) {
                            var cell=p.Cells[i].Rect;
                            if(!r.Contains(cell))continue;
                            cell.Offset(-r.X,-r.Y);
                            cell.Inflate(-p.P(4),-p.P(5));
                            result.Foreground[i]=surface.ReadInk(g,Point.Empty,cell,false);
                        }
                        result.MatchesScene&=surface.HasSource && surface.ProtectedRuns==0 && !SystemInformation.HighContrast;
                        g.Restore(state);
                    }
                }
            }
            return result;
        }
        static void Draw(Graphics g,Plan p,string mode,string clock,bool paused,bool muted,bool open,int hot,int pressed,
            BarSurface frost) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            float s=p.Scale;
            using(var tint=new ImageAttributes()) {
                var matrix=new ColorMatrix();matrix.Matrix33=p.Dock?.85f:frost.MatchesScene?.38f:.94f;
                tint.SetColorMatrix(matrix);
                var layer=frost.Layer;
                g.DrawImage(layer,new Rectangle(0,0,layer.Width,layer.Height),0,0,layer.Width,layer.Height,
                    GraphicsUnit.Pixel,tint);
            }
            if(p.Dock) { DrawDock(g,p,paused,muted,open,pressed,frost.Tooltip); return; }
            for(int i=0;i<p.Cells.Count;++i) {
                var cell=p.Cells[i];var r=cell.Rect;
                var st=g.Save();
                g.TranslateTransform(r.X,r.Y);
                g.ScaleTransform(s,s);
                float w=r.Width/s,h=r.Height/s;
                {
                    Color color=frost.Foreground[i];
                    bool reverse=color.GetBrightness()>.5f;
                    if(i==hot || i==pressed)
                        Fill(g,Color.FromArgb(i==pressed?46:28,color),1,2,w-2,h-4,5);
                    switch(cell.Label) {
                        case "Amadeus":
                            using(var pen=Stroke(color,2.25f)) {
                                g.DrawLines(pen,new[]{new PointF(10,20),new PointF(16,7.8f),new PointF(22,20)});
                                g.DrawLine(pen,14,16.2f,21.9f,16.2f);
                            }
                            TextAt(g,"Amadeus",new RectangleF(26,0,w-32,h),color,14f,true);
                            break;
                        case "mode":
                            bool issue=mode!=null && (mode.Contains("中断")||mode.Contains("异常"));
                            using(var pen=Stroke(color,1.55f)) {
                                g.DrawEllipse(pen,w/2-7,h/2-7,14,14);
                                if(paused) {
                                    for(int k=-2;k<=2;k+=4)g.DrawLine(pen,w/2+k,h/2-2.7f,w/2+k,h/2+2.7f);
                                } else {
                                    Dot(g,color,w/2,h/2+(issue?3:-3),1.08f);
                                    g.DrawLine(pen,w/2,h/2+(issue?-3:-.5f),w/2,h/2+(issue?.5f:3));
                                }
                            }
                            if(issue)Dot(g,Color.FromArgb(255,74,68),w/2+6,h/2-5.5f,2.5f);
                            break;
                        case "speaker": Speaker(g,w/2,h/2,muted,color);break;
                        case "sliders":
                            using(var pen=Stroke(color,1.6f)) {
                                g.DrawLine(pen,w/2-7.6f,10,w/2+7.6f,10);g.DrawLine(pen,w/2-7.6f,18,w/2+7.6f,18);
                                Dot(g,color,w/2-3,10,3.15f);Dot(g,color,w/2+3,18,3.15f);
                                Dot(g,reverse?Ink:Color.White,w/2-3,10,1.4f);Dot(g,reverse?Ink:Color.White,w/2+3,18,1.4f);
                            }
                            break;
                        case "time":
                            if(String.IsNullOrEmpty(clock))break;
                            int split=clock.IndexOf('周');
                            TextAt(g,w<120&&split>0?clock.Substring(split):clock,new RectangleF(0,0,w,h),color,12.5f);
                            break;
                        default:
                            TextAt(g,cell.Label,new RectangleF(0,0,w,h),color,12.5f);
                            break;
                    }
                }
                g.Restore(st);
            }
        }

        static void DrawDock(Graphics g,Plan p,bool paused,bool muted,bool open,int pressed,DesktopGlass.Pane tooltip) {
            float s=p.Scale;
            Rectangle tray=p.Groups[0];
            float split=p.Cells[3].Rect.Left;
            using(var dark=Stroke(Color.FromArgb(64,Ink),s*.8f))
            using(var light=Stroke(Color.FromArgb(133,Color.White),s*.8f)) {
                g.DrawLine(dark,split,tray.Top+11*s,split,tray.Bottom-11*s);
                g.DrawLine(light,split+s,tray.Top+11*s,split+s,tray.Bottom-11*s);
            }
            for(int i=0;i<p.Cells.Count;i++) {
                float t=p.Lift[i],cx=p.Center(i);
                var cell=p.Cells[i];
                var tile=p.Tile(i,i==pressed);
                if(t>0) {
                    var glow=new RectangleF(cx-28*s,tray.Top+2*s,56*s,tray.Height-4*s);
                    using(var wash=new LinearGradientBrush(glow,Color.FromArgb((int)(105*t),255,255,255),
                        Color.FromArgb((int)(33*t),177,233,255),90f))
                    using(var shape=Round(glow.X,glow.Y,glow.Width,glow.Height,16*s))g.FillPath(wash,shape);
                }
                using(var shade=new SolidBrush(Color.FromArgb(30,22,43,78)))
                    g.FillEllipse(shade,cx-tile.Width*.43f,tile.Bottom-3.8f*s,tile.Width*.86f,5.6f*s);
                var at=g.Save();
                g.TranslateTransform(tile.Left,tile.Top);g.ScaleTransform(tile.Width/48,tile.Height/48);
                string asset=cell.Key=="screens"?"screen":cell.Key=="pause"&&paused?"play":cell.Key;
                g.DrawImage(GlassArt.Get(asset),0,0,48,48);
                float emphasis=Math.Max(0,Math.Min(1,t));
                if(pressed==i)Fill(g,Color.FromArgb(54,19,34,62),1,.7f,46,46,11.8f);
                else if(emphasis>0)Fill(g,Color.FromArgb((int)(26*emphasis),Color.White),1,.7f,46,46,11.8f);
                g.Restore(at);
                if((cell.Key=="chat"&&open)||(cell.Key=="pause"&&paused)||(cell.Key=="voice"&&!muted)) {
                    Dot(g,Color.FromArgb(130,Color.White),cx,tray.Bottom-4.8f*s,2.5f*s);
                    Dot(g,Color.FromArgb(28,64,92),cx,tray.Bottom-4.8f*s,1.8f*s);
                }
            }
            var tip=p.Bubble();
            if(!tip.IsEmpty) {
                var cell=p.Cells[p.Label];
                string text=cell.Key=="pause"&&paused?"恢复":cell.Label;
                using(var path=Round(tip.X,tip.Y,tip.Width,tip.Height,8*s)) {
                    var state=g.Save();
                    g.SetClip(path,CombineMode.Intersect);
                    var local=Rectangle.Round(tip);
                    var abs=local;abs.Offset(p.Bounds.Location);
                    var surface=tooltip.Get(abs,s,8);
                    g.TranslateTransform(local.X,local.Y);
                    var area=new Rectangle(Point.Empty,local.Size);
                    surface.Paint(g,area);
                    area.Inflate(-p.P(3),-p.P(3));
                    var ink=surface.ReadInk(g,Point.Empty,area,false);
                    g.Restore(state);
                    TextAt(g,text,tip,ink,11.5f*s);
                }
            }
        }

        static void Speaker(Graphics g,float x,float y,bool muted,Color color) {
            using(var brush=new SolidBrush(color))
                g.FillPolygon(brush,new[]{new PointF(x-9,y-3),new PointF(x-5,y-3),new PointF(x,y-7),
                    new PointF(x,y+7),new PointF(x-5,y+3),new PointF(x-9,y+3)});
            using(var pen=Stroke(color,1.55f)){
                if(muted){g.DrawLine(pen,x+3,y-2.3f,x+8,y+2.3f);g.DrawLine(pen,x+3,y+2.3f,x+8,y-2.3f);}
                else {g.DrawArc(pen,x-3,y-4,8,8,-52,104);g.DrawArc(pen,x-6,y-7,15,14,-47,94);}
            }
        }

        internal static Bitmap FixtureIcon(int index) {
            if(!Program.Experience)throw new InvalidOperationException();
            var b=new Bitmap(144,144);
            using(var g=Graphics.FromImage(b)) {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.ScaleTransform(3,3);
                DrawTile(g,new[]{"icons","chat","history","layout","voice","screens","settings","pause"}[index%8],false,false);
            }
            return b;
        }
        static void DrawTile(Graphics g,string key,bool paused,bool muted)
        {
            int a,b;
            switch(key) {
                case "chat": a=0x68eea0;b=0x03ab76;break;
                case "history": a=0xffc650;b=0xf66a31;break;
                case "layout": a=0x64d6fb;b=0x0569f1;break;
                case "voice": a=0xff8490;b=0xdf1e64;break;
                case "icons": a=0x64c1ff;b=0x1764e2;break;
                case "screens": a=0xb595ff;b=0x5640d5;break;
                case "settings": a=0xf2f6fa;b=0x8c9bab;break;
                default:a=0x5367af;b=0x171d45;break;
            }
            var white=Color.White;
            Fill(g,Color.FromArgb(32,10,31,63),.6f,2.2f,46.8f,46.8f,12.8f);
            Fill(g,Color.FromArgb(38,10,31,63),1.6f,2.1f,44.8f,45.8f,11.7f);
            using(var path=Round(1,.7f,46,46,11.8f))
            using(var bg=new LinearGradientBrush(new RectangleF(0,0,48,48),
                Color.FromArgb(a|unchecked((int)0xff000000)),Color.FromArgb(b|unchecked((int)0xff000000)),72f))
            using(var edge=new Pen(Color.FromArgb(151,255,255,255),.8f)){
                g.FillPath(bg,path);
                var clip=g.Save();g.SetClip(path,CombineMode.Intersect);
                using(var reflection=new LinearGradientBrush(new RectangleF(0,0,48,25),
                    Color.FromArgb(64,255,255,255),Color.FromArgb(5,250,251,255),90f))
                    g.FillEllipse(reflection,-10,-24,70,48);
                using(var depth=Stroke(Color.FromArgb(37,0,24,73),1.4f))
                    g.DrawArc(depth,1.5f,23,45,23,30,120);
                using(var light=Stroke(Color.FromArgb(113,255,255,255),1.05f))
                    g.DrawLine(light,11,2.1f,36,2.1f);
                g.Restore(clip);
                g.DrawPath(edge,path);
            }
            using(var pen=Stroke(white,2.6f))
            using(var brush=new SolidBrush(white)) {
                switch(key) {
                    case "icons":
                        // A stack of coloured cards inside a translucent folder.
                        Fill(g,Color.FromArgb(158,230,255),7,11,16,12,3.5f);
                        Fill(g,Color.FromArgb(158,230,255),7,14,34,22,3.5f);
                        Fill(g,Color.FromArgb(253,193,88),14,15,23,14,2);
                        Fill(g,white,11,17,25,12,2);
                        using(var front=Round(6.7f,20,34.6f,17,3.5f))
                        using(var fill=new LinearGradientBrush(new RectangleF(6,20,35,18),
                            Color.FromArgb(231,252,255),Color.FromArgb(107,208,255),90f)) g.FillPath(fill,front);
                        g.DrawLine(pen,10,21,38,21);
                        break;
                    case "chat":
                        g.FillEllipse(brush,7,9,34,27);
                        using(var tail=new GraphicsPath()){
                            tail.AddBezier(15,31,15,35,13,37,10,39);
                            tail.AddBezier(10,39,16,39,21,36,23,33);tail.CloseFigure();g.FillPath(brush,tail);
                        }
                        for(int i=0;i<3;i++) Dot(g,Color.FromArgb(36,195,104),17+i*7,22.5f,2.1f);
                        break;
                    case "history":
                        pen.Width=3.1f;g.DrawArc(pen,10,10,28,28,-155,294);
                        g.DrawLines(pen,new[]{new PointF(10,11),new PointF(10,19),new PointF(18,19)});
                        pen.Width=2.6f;g.DrawLines(pen,new[]{new PointF(24,15),new PointF(24,24),new PointF(30,28)});
                        Dot(g,white,24,24,2);
                        break;
                    case "layout":
                        for(int i=0;i<4;i++) {
                            var st=g.Save();g.TranslateTransform(24,24);g.RotateTransform(i*90);
                            g.DrawLines(pen,new[]{new PointF(-8,-14),new PointF(-14,-14),new PointF(-14,-8)});
                            g.Restore(st);
                        }
                        Dot(g,white,24,19.2f,5.1f);
                        using(var bust=new GraphicsPath()) {
                            bust.AddBezier(14,33,14,23,34,23,34,33);
                            bust.AddBezier(34,33,33,35,15,35,14,33);g.FillPath(brush,bust);
                        }
                        break;
                    case "voice":
                        float[] radii={3,8,5,13,9,6,3};
                        pen.Width=2.8f;
                        for(int i=0;i<radii.Length;i++) g.DrawLine(pen,9+i*5,23-radii[i],9+i*5,23+radii[i]);
                        if(muted){
                            Dot(g,Color.FromArgb(172,26,72),37,36,8);
                            pen.Width=1.9f;g.DrawLine(pen,34,33,40,39);g.DrawLine(pen,40,33,34,39);
                        }
                        break;
                    case "screens":
                        Fill(g,Color.FromArgb(181,195,255),15,9,27,20,3.5f);
                        Fill(g,Color.FromArgb(72,41,173),17,11,23,15,2);
                        Fill(g,white,6,15,28,20,3.2f);
                        using(var display=Round(8,17,24,14,1.6f))
                        using(var blue=new LinearGradientBrush(new RectangleF(8,17,24,14),
                            Color.FromArgb(39,226,244),Color.FromArgb(39,65,194),45f))g.FillPath(blue,display);
                        g.DrawLine(pen,20,34,20,38);g.DrawLine(pen,14,38,26,38);
                        break;
                    case "settings":
                        Dot(g,Color.FromArgb(76,91,110),24,24,18.5f);
                        using(var tooth=Stroke(Color.FromArgb(216,228,238),3.5f)) {
                            for(int i=0;i<12;i++) {
                                var st=g.Save();g.TranslateTransform(24,24);g.RotateTransform(i*30);
                                g.DrawLine(tooth,0,-14,0,-11);g.Restore(st);
                            }
                        }
                        Dot(g,Color.FromArgb(222,232,242),24,24,12);
                        Dot(g,Color.FromArgb(61,76,91),24,24,7.7f);
                        Dot(g,Color.FromArgb(179,194,211),24,24,4.7f);
                        Dot(g,white,24,23.5f,2.7f);
                        break;
                    case "pause":
                        if(paused)g.FillPolygon(brush,new[]{new PointF(17,11),new PointF(38,24),new PointF(17,37)});
                        else {
                            using(var moon=new GraphicsPath()){
                                moon.AddBezier(23,10,5,11,5,38,24,38);
                                moon.AddBezier(24,38,31,38,36,34,38,28);
                                moon.AddBezier(38,28,26,32,16,21,23,10);
                                g.FillPath(brush,moon);
                            }
                            using(var star=Stroke(Color.FromArgb(255,229,143),2f)) {
                                g.DrawLine(star,31,10,31,18);g.DrawLine(star,27,14,35,14);
                            }
                            Dot(g,white,37,21,1.6f);
                        }
                        break;
                }
            }
        }

        // A private top-down DIB keeps premultiplied alpha, without a desktop
        // DC, colour key, capture, or any changes to the desktop's Z order.
        [StructLayout(LayoutKind.Sequential)]
        struct Header {
            internal int Size,Width,Height;
            internal ushort Planes,Bits;
            internal int Compression,Length,X,Y,Used,Important;
        }
        [StructLayout(LayoutKind.Sequential,Pack=1)]
        struct Blend { internal byte Operation,Flags,Opacity,Format; }
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref Header header,
            uint usage,out IntPtr bits,IntPtr section,uint offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr window,IntPtr dst,
            ref Point point,ref Size size,IntPtr src,ref Point offset,uint key,ref Blend blend,uint flags);
        bool Present() {
            if(plan==null || IsDisposed || Disposing)return false;
            if(dock)Region=plan.Shape();
            var size=plan.Bounds.Size;
            var point=plan.Bounds.Location;
            var offset=Point.Empty;
            var header=new Header {Size=40,Width=size.Width,Height=-size.Height,Planes=1,Bits=32};
            var blend=new Blend {Opacity=255,Format=1};
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero), dib=IntPtr.Zero, old=IntPtr.Zero, bits;
            if(dc==IntPtr.Zero)return false;
            try {
                dib=CreateDIBSection(dc,ref header,0,out bits,IntPtr.Zero,0);
                if(dib==IntPtr.Zero || bits==IntPtr.Zero)return false;
                using(var bitmap=new Bitmap(size.Width,size.Height,size.Width*4,PixelFormat.Format32bppPArgb,bits))
                using(var g=Graphics.FromImage(bitmap)) {
                    g.Clear(Color.Transparent);
                    Draw(g,plan,mode,time,paused,muted,chatOpen,hot,pressed,Glass());
                }
                old=SelectObject(dc,dib);
                bool accepted=old!=IntPtr.Zero && UpdateLayeredWindow(Handle,IntPtr.Zero,ref point,ref size,
                    dc,ref offset,0,ref blend,2);
#if VISIBILITY_LAB
                if(accepted)GlassCheck.Submission(this,point,size,bits);
#endif
                return accepted;
            } finally {
                if(old!=IntPtr.Zero)SelectObject(dc,old);
                if(dib!=IntPtr.Zero)DeleteObject(dib);
                DeleteDC(dc);
            }
        }

        static Bitmap Snapshot(Plan p,int selected)
        {
            p.Label=selected;
            for(int i=0;i<p.Lift.Length;i++)p.Lift[i]=Target(i,selected);
            var image=new Bitmap(p.Bounds.Width,p.Bounds.Height,PixelFormat.Format32bppPArgb);
            using(var frost=Frost(p))
            using(var g=Graphics.FromImage(image))
                Draw(g,p,"离线规则","12月25日  周五  19:26",false,true,true,selected,-1,frost);
            return image;
        }

        internal static Bitmap RenderForTest(bool dock,int selected)
        {
            var work=new Rectangle(-3600,80,2560,1440);
            return Snapshot(ArrangeBar(dock,work,2f,r=>true),selected);
        }

        static int VerifyGaps()
        {
            int count=0;
            foreach(float scale in new[]{1f,1.25f,1.5f,1.75f,2f,2.25f,2.5f,3f})
            foreach(var origin in new[]{Point.Empty,new Point(-6301,71),new Point(803,-3904)}) {
                Func<int,int> px=n=>(int)Math.Round(n*scale);
                var work=new Rectangle(origin,new Size(px(1600),px(952)));
                var blocks=new List<Rectangle>();
                foreach(int x in new[]{80,250,420,1060,1220,1380})
                    blocks.Add(new Rectangle(work.Left+px(x),work.Top,px(80),px(80)));
                foreach(int x in new[]{600,920})
                    blocks.Add(new Rectangle(work.Left+px(x),work.Top+px(860),px(80),px(80)));
                var obstacles=blocks.ToArray();
                Func<Rectangle,bool> free=r=>work.Contains(r) && !blocks.Exists(b=>b.IntersectsWith(r));
                foreach(bool dock in new[]{false,true}) {
                    var result=ArrangeBar(dock,work,scale,free,obstacles);
                    var legacy=ArrangeBar(dock,work,scale,free);
                    if(result==null || legacy==null || !result.CanStay(work,scale,free) ||
                        result.Groups.Count!=(dock?1:2) || legacy.Groups.Count!=result.Groups.Count ||
                        (dock && (result.Bounds.Width!=px(344) || result.Cells.Count!=5)) ||
                        (!dock && result.Groups[1].Left-result.Groups[0].Right<px(12)))
                        throw new InvalidOperationException("Missed a valid full-row desktop gap");
                    ++count;
                }

                // A one-coordinate fit not on a grid. The wide left group
                // fits by itself, but only two compact groups fit as a pair.
                foreach(bool dock in new[]{false,true}) {
                    int x=work.Left+px(731)+1;
                    int w=dock?px(344):px(168)+px(12)+px(139);
                    blocks.Clear();
                    blocks.Add(Rectangle.FromLTRB(work.Left,work.Top,x,work.Bottom));
                    blocks.Add(Rectangle.FromLTRB(x+w,work.Top,work.Right,work.Bottom));
                    var exact=ArrangeBar(dock,work,scale,free,blocks.ToArray());
                    if(exact==null || exact.Bounds.Left!=x || exact.Bounds.Width!=w ||
                        exact.Cells.Count!=(dock?5:4) || !exact.CanStay(work,scale,free))
                        throw new InvalidOperationException("Exact bar gap, scaled width or compact pair");
                    if(dock) {
                        exact.Label=2;exact.Lift[2]=1;
                        blocks.Add(new Rectangle(x,exact.Bounds.Top,w,exact.Groups[0].Top));
                        if(!exact.CanStay(work,scale,free) || !exact.Clearance(free) ||
                            exact.Cells[2].CanRaise || exact.Label!=2 || exact.Lift[2]!=1)
                            throw new InvalidOperationException("Clearance change reset the hover");
                        blocks.RemoveAt(2);
                    }
                    blocks[1]=Rectangle.FromLTRB(x+w-1,work.Top,work.Right,work.Bottom);
                    var narrow=ArrangeBar(dock,work,scale,free,blocks.ToArray());
                    if(exact.CanStay(work,scale,free) || (dock ? narrow!=null :
                        narrow==null || narrow.Groups.Count!=1 || !narrow.Cells.Exists(c=>c.Key=="settings")))
                        throw new InvalidOperationException("Unsafe click target or missing compact fallback");
                    ++count;
                }
            }
            return count;
        }

        internal static string Verify(string output)
        {
            // No Form, HWND, real display, pointer or input needed for this check.
            int checkedCells=0,gaps=VerifyGaps();
            foreach(float scale in new[]{1f,1.25f,1.5f,1.75f,2f})
            foreach(bool dock in new[]{false,true}) {
                var work=new Rectangle(-3600,80,2560,1440);
                var blocked=new Rectangle(work.Left,work.Top,180,116);
                var p=ArrangeBar(dock,work,scale,r=>!blocked.IntersectsWith(r));
                if(p==null || !work.Contains(p.Bounds) || p.Bounds.Height>p.P(dock?96:30) ||
                    (dock && p.Bounds.Top<work.Bottom-p.P(104)) ||
                    p.Cells.Count!=(dock?5:9) || ArrangeBar(dock,work,scale,r=>false)!=null)
                    throw new InvalidOperationException("Invalid desktop menu bounds");
                using(var region=p.Shape()) {
                    for(int i=0;i<p.Cells.Count;++i) {
                        Rectangle r=p.Cells[i].Rect;
                        var center=new Point(r.Left+r.Width/2,r.Top+r.Height/2);
                        if(!region.IsVisible(center) || p.Hit(center)!=i)
                            throw new InvalidOperationException("Invalid button hit area");
                        r.Offset(p.Bounds.Location);
                        if(blocked.IntersectsWith(r))throw new InvalidOperationException("Icon overlap");
                        ++checkedCells;
                    }
                    if(!dock && (region.IsVisible(p.Bounds.Width/2,p.Bounds.Height/2) ||
                       p.Hit(new Point(p.Bounds.Width/2,p.Bounds.Height/2))!=-1))
                        throw new InvalidOperationException("Empty title space is interactive");
                    if(dock && (region.IsVisible(p.Bounds.Width/2,2) || p.Hit(new Point(p.Bounds.Width/2,2))!=-1))
                        throw new InvalidOperationException("Empty dock headroom is interactive");
                }
                if(dock) {
                    var narrow=ArrangeBar(true,work,scale,r=>r.Top>=work.Bottom-p.P(69));
                    narrow.Label=4;narrow.Lift[4]=1.08f;
                    if(!narrow.Bubble().IsEmpty || narrow.Tile(4,false).Top<narrow.Groups[0].Top)
                        throw new InvalidOperationException("Hover extension must avoid reserved space");
                    for(int n=0;n<DockKeys.Length;n++) {
                        p.Label=n;
                        for(int i=0;i<DockKeys.Length;i++)p.Lift[i]=Target(i,n)*1.08f;
                        RectangleF tip=p.Bubble(),tile=p.Tile(n,false);
                        var label=new Point((int)p.Center(n),(int)(tip.Top+tip.Height/2));
                        using(var region=p.Shape())
                            if(tip.IsEmpty || tip.Bottom>=tile.Top || !region.IsVisible(label) || p.Hit(label)!=n ||
                                region.IsVisible(3,3) || tile.Left<0 || tile.Right>p.Bounds.Width)
                                throw new InvalidOperationException("Hover bubble outside safe region");
                    }
                    if(Spring(0)!=0 || Spring(.4f)<=1 || Spring(1)!=1 ||
                        !(Target(4,4)>Target(3,4) && Target(3,4)>Target(2,4) && Target(2,4)>Target(1,4)))
                        throw new InvalidOperationException("Dock spring or magnification");
                }
                if(scale!=2f)continue;
                using(var image=Snapshot(p,-1)) {
                    if(!dock && image.GetPixel(image.Width/2,image.Height/2).A!=0)
                        throw new InvalidOperationException("Top gap must be transparent");
                    int alpha=image.GetPixel(p.P(6),p.Groups[0].Top+p.Groups[0].Height/2).A;
                    if(alpha<50 || alpha>248)throw new InvalidOperationException("Expected translucent glass");
                    if(output!=null)image.Save(Path.Combine(output,dock?"desktop-dock.png":"desktop-top.png"),ImageFormat.Png);
                }
                if(dock)using(var image=Snapshot(p,4)) {
                    if(image.GetPixel(p.P(40),p.P(6)).A!=0 ||
                        image.GetPixel((int)p.Center(4),p.P(8)).A==0)
                        throw new InvalidOperationException("Local hover label and transparent surround");
                    if(output!=null)image.Save(Path.Combine(output,"desktop-dock-hover.png"),ImageFormat.Png);
                }
            }
            return "Desktop bars "+checkedCells+" button centers at 100–200%, "+gaps+
                " obstacle layouts at 100–300%, glass alpha, local hover, spring, icon avoidance and transparent gaps";
        }
    }
}
