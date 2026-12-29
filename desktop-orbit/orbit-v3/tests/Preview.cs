using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Amadeus.OrbitV3
{
    // An ordinary local preview. The controller has only Studio's synthetic entries,
    // a monotonic timestamp and window-relative input. No catalog or launch delegate.
    internal sealed class Preview : Form
    {
        sealed class Demo : IDisposable
        {
            const int Count = 14;
            Studio studio;
            internal CurrentStyle Style { get; private set; }
            internal DriftMotion Motion { get; private set; }
            internal bool Reduced { get; private set; }
            internal double GazeX { get; private set; }
            internal double GazeY { get; private set; }
            internal int Feedback { get; private set; }
            internal bool ShowName { get; private set; }
            long previous, until;
            Point? pointer;
            int lit = -1;
            bool paused;
            readonly bool[] mask;

            internal Demo()
            {
                Switch(CurrentStyle.Tide, 0);
                // Use exactly the same rounded hit footprint as the production artwork.
                int side = Motion.Layout.Size;
                mask = new bool[side*side];
                using (var sample = DriftArt.Tile(studio.Entries[0], side, 0, false))
                    for (int y=0; y<side; y++)
                        for (int x=0; x<side; x++) mask[y*side+x] = sample.GetPixel(x,y).A != 0;
            }

            void Switch(CurrentStyle style, long now)
            {
                if (studio != null && Style == style) return;
                var next = new Studio(style, Count, true);
                if (studio != null) studio.Dispose();
                studio = next;
                Style = style;
                Motion = new DriftMotion(studio.Layout, Count, 132, now);
                Motion.Paused = paused || Reduced;
                pointer = null;
                Feedback = lit = -1;
                ShowName = false;
                GazeX = GazeY = 0;
                previous = now;
            }

            internal bool Key(Keys key, long now)
            {
                switch (key)
                {
                    case Keys.D1: case Keys.NumPad1: Switch(CurrentStyle.Quiet, now); break;
                    case Keys.D2: case Keys.NumPad2: Switch(CurrentStyle.Tide, now); break;
                    case Keys.D3: case Keys.NumPad3: Switch(CurrentStyle.Swell, now); break;
                    case Keys.Left: case Keys.Right:
                        int current = Motion.Attention;
                        int next = key == Keys.Right ? (current+1)%Count : (current<=0 ? Count-1 : current-1);
                        pointer = null;
                        Motion.Select(next, now);
                        break;
                    case Keys.Space:
                        paused = Motion.Focus < 0 && !paused;
                        Motion.Select(-1, now);
                        Motion.Paused = paused || Reduced;
                        break;
                    case Keys.R:
                        Reduced = !Reduced;
                        Motion.CancelPress();
                        Motion.Paused = paused || Reduced;
                        GazeX = GazeY = 0;
                        break;
                    default: return false;
                }
                Feedback = -1;
                Tick(now);
                return true;
            }

            int Hit(Point? point, out Rectangle box)
            {
                box = Rectangle.Empty;
                if (point.HasValue)
                    foreach (var s in Motion.Slots())
                    {
                        Point p = point.Value;
                        Rectangle r = s.Bounds;
                        if (!r.Contains(p) || !mask[(p.Y-r.Y)*r.Width + p.X-r.X]) continue;
                        box = r;
                        return s.Index;
                    }
                return -1;
            }

            internal void Move(Point? point, long now)
            {
                pointer = point;
                Rectangle ignored;
                int hit = Hit(pointer, out ignored);
                if (hit == Motion.Hover) return;
                if (Motion.Hover >= 0) Motion.Leave(Motion.Hover, now);
                if (hit >= 0) { Motion.Enter(hit, now); lit = hit; }
                ShowName = false;
            }

            internal void Down(Point? point, long now)
            {
                Move(point, now);
                Rectangle box;
                int index = Hit(point, out box);
                Motion.CancelPress();
                if (index >= 0) Motion.Down(index, box, point.Value, true, now);
            }

            internal bool Up(Point? point, long now)
            {
                Move(point, now);
                Rectangle box;
                int index = Hit(point, out box);
                if (index < 0) { Motion.CancelPress(); return false; }
                if (!Motion.Up(index, box, point.Value, true, now, new Size(6,6))) return false;
                Feedback = index;
                until = now + 1350;
                return true;
            }

            internal void Leave(long now)
            {
                Motion.CancelPress();
                Move(null, now);
            }

            internal bool Tick(long now)
            {
                int before = Motion.Pressed, oldFeedback = Feedback;
                double time = Motion.Elapsed, glow = Motion.Heat(lit), oldX = GazeX, oldY = GazeY;
                bool named = ShowName;
                if (now >= until) Feedback = -1;
                Motion.Advance(now, Reduced);
                // A moving tile can reach a stationary pointer between WM_MOUSEMOVE events.
                if (pointer.HasValue) Move(pointer, now);
                if (Motion.Attention >= 0) lit = Motion.Attention;
                else if (Motion.Heat(lit) == 0) lit = -1;
                ShowName = Motion.ReadyToLook(now);
                double x = 0, y = 0;
                if (!Reduced && ShowName)
                    foreach (var s in Motion.Slots())
                        if (s.Index == Motion.Attention)
                        {
                            x = s.Bounds.X + s.Bounds.Width*.5 - 800;
                            y = s.Bounds.Y + s.Bounds.Height*.5 - 455;
                            double length = Math.Max(180, Math.Sqrt(x*x+y*y));
                            x /= length; y /= length;
                            break;
                        }
                double mix = 1-Math.Exp(-Math.Max(0,Math.Min(100,now-previous))/86.0);
                previous = now;
                GazeX = Math.Abs(x-GazeX)<.002 ? x : GazeX+(x-GazeX)*mix;
                GazeY = Math.Abs(y-GazeY)<.002 ? y : GazeY+(y-GazeY)*mix;
                return Motion.Elapsed != time || Motion.Pressed != before || oldFeedback != Feedback ||
                    Motion.Heat(lit) != glow || oldX != GazeX || oldY != GazeY || named != ShowName;
            }

            internal void Paint(Graphics g)
            {
                studio.Paint(g, Motion.Slots(), lit, Motion.Heat(lit), Motion.Pressed>=0,
                    GazeX, GazeY, ShowName, null, Reduced);
                string status = Feedback >= 0 ? "已点选「"+studio.Entries[Feedback].Label+"」    ·    仅作演示" :
                    Motion.Focus >= 0 ? "键盘聚焦    ·    空格释放" :
                    Reduced ? "已减少动态效果" : paused ? "已暂停    ·    空格继续" :
                    Motion.Hover >= 0 ? "已停稳    ·    单击试选" : "悬停可查看名称    ·    单击仅作演示";
                Studio.Text(g, status, 42, 937, 18, Color.White, false);
                Studio.Text(g, Reduced ? "R  恢复动态效果" : "R  减少动态效果", 773, 939, 16, Color.White, false);
            }

            public void Dispose() { studio.Dispose(); }
        }

        readonly Demo demo = new Demo();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Timer timer = new Timer { Interval = 33 };
        readonly Bitmap frame = new Bitmap(Studio.Width, Studio.Height, PixelFormat.Format32bppPArgb);

        internal Preview()
        {
            Text = "Amadeus · 漂浮桌面预览";
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(1120,700);
            MinimumSize = new Size(600,400);
            BackColor = Color.FromArgb(16,19,30);
            DoubleBuffered = true;
            ResizeRedraw = true;
            timer.Tick += delegate {
                if (demo.Tick(clock.ElapsedMilliseconds)) RefreshFrame();
            };
        }

        static Rectangle Viewport(Size size)
        {
            double k = Math.Min(size.Width/(double)Studio.Width, size.Height/(double)Studio.Height);
            int width = (int)Math.Round(Studio.Width*k), height = (int)Math.Round(Studio.Height*k);
            return new Rectangle((size.Width-width)/2,(size.Height-height)/2,width,height);
        }

        static Point? Map(Size size, Point p)
        {
            Rectangle r = Viewport(size);
            if (!r.Contains(p)) return null;
            return new Point((int)((p.X-r.X+.5)*Studio.Width/r.Width),
                (int)((p.Y-r.Y+.5)*Studio.Height/r.Height));
        }

        void RefreshFrame()
        {
            Cursor = demo.Motion.Hover >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Rectangle target = Viewport(ClientSize);
            if (target.Width <= 0 || target.Height <= 0) return;
            using (var g = Graphics.FromImage(frame)) demo.Paint(g);
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            e.Graphics.DrawImage(frame, target);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var motion = demo.Motion;
            int previous = motion.Hover;
            demo.Move(Map(ClientSize, e.Location),clock.ElapsedMilliseconds);
            if (previous != motion.Hover) RefreshFrame();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            demo.Leave(clock.ElapsedMilliseconds);
            RefreshFrame();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) demo.Down(Map(ClientSize,e.Location),clock.ElapsedMilliseconds);
            else demo.Motion.CancelPress();
            RefreshFrame();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) demo.Up(Map(ClientSize,e.Location),clock.ElapsedMilliseconds);
            RefreshFrame();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture && demo.Motion.Pressed >= 0) { demo.Motion.CancelPress(); RefreshFrame(); }
            base.OnMouseCaptureChanged(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            bool repeat = (msg.LParam.ToInt64() & (1L<<30)) != 0;
            if (repeat && (keyData==Keys.Space || keyData==Keys.R)) return true;
            if (!demo.Key(keyData, clock.ElapsedMilliseconds)) return base.ProcessCmdKey(ref msg,keyData);
            RefreshFrame();
            return true;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (demo == null) return;
            demo.Leave(clock.ElapsedMilliseconds);
            if (WindowState == FormWindowState.Minimized) timer.Stop();
            else if (ContainsFocus) timer.Start();
            RefreshFrame();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            timer.Start();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            timer.Stop();
            demo.Leave(clock.ElapsedMilliseconds);
            RefreshFrame();
            base.OnDeactivate(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); demo.Dispose(); frame.Dispose(); }
            base.Dispose(disposing);
        }

        static void Check(bool ok, string area)
        {
            if (!ok) throw new InvalidOperationException("Preview: "+area);
        }

        static int Sample(Bitmap image, Rectangle area)
        {
            int result = 0;
            for (int y=area.Top; y<area.Bottom; y+=3)
                for (int x=area.Left; x<area.Right; x+=3)
                    result = unchecked(result*31 + image.GetPixel(x,y).ToArgb());
            return result;
        }

        // Pure synthetic time and client coordinates. No Form, HWND, real cursor or key input.
        internal static void Verify()
        {
            var client = new Size(1200,900);
            Check(!Map(client,new Point(500,30)).HasValue &&
                Map(client,new Point(600,450)) == new Point(800,500), "letterbox mapping");
            using (var scene = new Demo())
            using (var pixels = new Bitmap(Studio.Width,Studio.Height,PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(pixels))
            {
                var m = scene.Motion;
                Check(scene.Style == CurrentStyle.Tide && m.Total == 14, "default style");
                scene.Tick(100);
                var target = m.Slots()[0];
                var p = new Point(target.Bounds.X+34,target.Bounds.Y+34);
                double held = m.Elapsed;
                scene.Move(p,100);
                scene.Tick(175);
                Check(m.Hover == target.Index && !scene.ShowName, "short hover");
                scene.Tick(275);
                Check(m.Elapsed == held && scene.ShowName && m.Heat(target.Index)>0 &&
                    Math.Abs(scene.GazeX)+Math.Abs(scene.GazeY)>.1, "hover freeze and gaze");
                scene.Paint(g);
                int normal = Sample(pixels,target.Bounds);
                var status = new Rectangle(40,936,425,34);
                int before = Sample(pixels,status);
                scene.Down(p,300);
                scene.Paint(g);
                Check(Sample(pixels,target.Bounds)!=normal, "pressed artwork");
                Check(m.Pressed==target.Index && scene.Up(p,350) && scene.Feedback==target.Index,
                    "synthetic selection");
                scene.Paint(g);
                Check(Sample(pixels,status)!=before, "local feedback pixels");
                scene.Down(p,400);
                Check(!scene.Up(p,460), "duplicate");
                scene.Down(p,1050);
                Check(!scene.Up(new Point(p.X+12,p.Y),1080), "drag");
                scene.Down(p,1120); scene.Leave(1130);
                Check(!scene.Up(p,1150), "leave cancels press");
                scene.Leave(1160);
                for (int t=1200; t<=2000; t+=50) scene.Tick(t);
                Check(m.Elapsed>held && scene.Feedback<0 && Math.Abs(scene.GazeX)<.01, "release and reset");
                scene.Key(Keys.Space,2010);
                held=m.Elapsed;
                scene.Tick(2200);
                Check(m.Paused && held==m.Elapsed, "pause");
                scene.Key(Keys.Space,2210);
                scene.Tick(2700);
                Check(!m.Paused && m.Elapsed>held, "resume");
                scene.Key(Keys.Left,2710);
                Check(m.Focus==13, "left focus wrap");
                scene.Key(Keys.Right,2720);
                Check(m.Focus==0, "right focus wrap");
                scene.Key(Keys.Space,2730);
                Check(!m.Held && !m.Paused, "focus release");
                scene.Key(Keys.R,2800);
                held=m.Elapsed;
                scene.Move(p,2820); scene.Tick(3100);
                Check(scene.Reduced && m.Elapsed==held && scene.GazeX==0 && scene.GazeY==0, "reduced");
                foreach (Keys key in new[] { Keys.D1, Keys.D2, Keys.D3 })
                {
                    scene.Key(key,3200);
                    Check((int)scene.Style==(int)key-(int)Keys.D1 && scene.Motion.Paused &&
                        scene.Motion.Attention<0 && scene.Motion.Total==14, "switch style");
                    scene.Paint(g);
                }
                scene.Key(Keys.R,3300);
                scene.Tick(3900);
                Check(!scene.Reduced && scene.Motion.Elapsed>0, "restore motion");
            }
        }
    }
}
