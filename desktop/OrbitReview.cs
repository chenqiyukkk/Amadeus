using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Amadeus.Orbit;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        bool orbitReviewing;
        OrbitBounds orbitBounds;

        [DllImport("user32.dll", EntryPoint = "GetForegroundWindow", ExactSpelling = true)]
        static extern IntPtr OrbitForeground();

        struct OrbitBounds
        {
            internal Rectangle Client, Work, Actor;
            internal double Ratio;

            internal bool InWorkArea
            {
                get
                {
                    Rectangle visible = Rectangle.Intersect(Client, Work);
                    return visible.Width > 0 && visible.Height > 0;
                }
            }

            internal string Present(OrbitHost host, string[] ids)
            {
                return host.Present(ids, Client, Work, Actor, Ratio);
            }
        }

        OrbitBounds MeasureOrbit(Stage page)
        {
            var view = page.View;
            Rectangle client = view.RectangleToScreen(view.ClientRectangle);
            // Full-height central exclusion, wider when a portrait is shown.
            double portion = access != null && access.Portrait == "full" ? .24 : .68;
            int width = (int)Math.Ceiling(Math.Min(client.Width, Math.Max(client.Width * .32, client.Height * portion)));
            return new OrbitBounds {
                Client = client, Work = Screen.FromRectangle(client).WorkingArea,
                Actor = new Rectangle(client.Left + (client.Width - width) / 2, client.Top, width, client.Height),
                Ratio = GetDpiForWindow(view.Handle) / 96.0 * view.ZoomFactor
            };
        }

        bool OrbitInteractive(Stage page, OrbitHost owner, long revision, bool opening)
        {
            if (Program.Verify || !Program.Local || closed || failed || switching || manual || covered ||
                !previewWall || surface != null || !IsHandleCreated || !Visible || !Enabled ||
                WindowState == FormWindowState.Minimized || busy || actionRunning || actionOpen ||
                (prompt != null && prompt.Visible) || orbitSuspended ||
                page == null || page != Player || page != orbitPage || revision != orbitRevision ||
                owner != orbitCatalog || !page.Wallpaper || !page.Ready || !page.OrbitAvailable || page.Paused ||
                page.View.IsDisposed || !page.View.Visible) return false;
            try
            {
                if (page.Core == null || page.Core.Source != page.Url) return false;
                return !opening || (owner != null && ringShown && owner.Enabled &&
                    OrbitForeground() == Handle && orbitBounds.Equals(MeasureOrbit(page)));
            }
            catch (InvalidOperationException) { return false; }
            catch (COMException) { return false; }
        }

        internal void ChooseOrbitItems()
        {
            var page = orbitPage;
            var prior = orbitCatalog;
            if (Program.Verify || orbitReviewing || !OrbitInteractive(page, prior, orbitRevision, false)) return;
            // Hide revokes the live session. A cancelled picker can still
            // revalidate the old selection without enumerating the desktop.
            bool restore = orbitWanted;
            orbitWanted = false;
            orbitReviewing = true;
            OrbitHost draft = null;
            try
            {
                HideOrbit();
                long revision = orbitRevision;
                if (!OrbitInteractive(page, prior, revision, false)) return;
                draft = new OrbitHost(page.Url);
                var ids = OrbitPicker.Pick(this, draft);
                if (ids.Length == 0 || !OrbitInteractive(page, prior, revision, false)) return;
                // Keep the prior catalog until a usable selection is validated
                // and submitted. The draft owns the new session exclusively.
                var bounds = MeasureOrbit(page);
                if (!bounds.InWorkArea)
                {
                    OrbitNote(page, "预览窗口不在工作区，已保留原选择。");
                    return;
                }
                string json = bounds.Present(draft, ids);
                if (!OrbitInteractive(page, prior, revision, false) || !bounds.Equals(MeasureOrbit(page))) return;
                if (!draft.Enabled)
                {
                    OrbitNote(page, "没有可显示的已选项目，已保留原选择。");
                    return;
                }
                if (!page.PostOrbit(json)) return;
                orbitCatalog = draft;
                draft = null;
                orbitIds = ids;
                orbitBounds = bounds;
                ++orbitRevision;
                ringShown = orbitWanted = true;
                restore = false;
                if (prior != null) prior.Dispose();
                if (!String.IsNullOrEmpty(orbitCatalog.Warning)) OrbitNote(page, orbitCatalog.Warning);
            }
            catch (Exception) { OrbitNote(page, "无法更新图标，请稍后重新选择。"); }
            finally
            {
                if (draft != null) draft.Dispose();
                orbitReviewing = false;
                if (restore && !closed && orbitPage == page && orbitCatalog == prior)
                {
                    orbitWanted = true;
                    ShowOrbit();
                }
            }
        }

        static bool OrbitDismissal(string message)
        {
            // Exactly orbit.<32 hex>.exit or orbit.<32 hex>.error. A 32-digit
            // item ID cannot enter the branch that bypasses foreground checks.
            const string prefix = "orbit.";
            int end = prefix.Length + 32;
            Guid session;
            return message != null && message.StartsWith(prefix, StringComparison.Ordinal) &&
                ((message.Length == end + 5 && message.EndsWith(".exit", StringComparison.Ordinal)) ||
                 (message.Length == end + 6 && message.EndsWith(".error", StringComparison.Ordinal))) &&
                Guid.TryParseExact(message.Substring(prefix.Length, 32), "N", out session);
        }

        void ReviewOrbit(Stage page, string sender, string message)
        {
            var owner = orbitCatalog;
            long revision = orbitRevision;
            if (Program.Verify || owner == null || !owner.Enabled) return;
            if (OrbitDismissal(message))
            {
                // Even a background mount failure or exit must revoke this
                // exact live session, including any queued native confirmation.
                string source;
                try { source = page.Core == null ? null : page.Core.Source; }
                catch (InvalidOperationException) { return; }
                catch (COMException) { return; }
                if (source != page.Url || sender != source) return;
                bool notify = !orbitReviewing && OrbitInteractive(page, owner, revision, true);
                var result = owner.Review(sender, source, message, true);
                if (owner.Enabled || owner != orbitCatalog || revision != orbitRevision) return;
                orbitWanted = false;
                HideOrbit();
                if (notify && result.Status == "failed") OrbitNote(page, "图标层加载失败，已关闭。");
                return;
            }
            if (orbitReviewing || !OrbitInteractive(page, owner, revision, true)) return;
            orbitReviewing = true;
            try
            {
                // Return from the WebView2 callback before entering a modal loop.
                BeginInvoke((Action)(() => ConfirmOrbit(page, owner, revision, sender, message)));
            }
            catch (InvalidOperationException) { orbitReviewing = false; }
        }

        void ConfirmOrbit(Stage page, OrbitHost owner, long revision, string sender, string message)
        {
            OrbitPlan plan = null;
            try
            {
                bool interactive = OrbitInteractive(page, owner, revision, true);
                if (!interactive) return;
                plan = owner.Review(sender, page.Core.Source, message, interactive);
                if (plan.Status != "confirm")
                {
                    if (plan.Status == "failed") OrbitNote(page, "项目已变化或无法核验，请重新选择图标。");
                    return;
                }
                if (!OrbitInteractive(page, owner, revision, true)) return;
                bool yes = OrbitPicker.Ask(this, plan);
                interactive = OrbitInteractive(page, owner, revision, true);
                var result = owner.Decide(plan, yes, interactive ? page.Core.Source : "", interactive);
                plan = null;
                if (yes && interactive)
                    OrbitNote(page, result.Status == "requested" ? "已请求系统打开，尚未核实窗口是否出现。" :
                        result.Status == "refused" ? "确认已失效，请重新选择。" : "无法核实打开结果，请重新选择图标。");
            }
            catch (Exception) { OrbitNote(page, "无法核实打开结果，请检查后再试。"); }
            finally
            {
                if (plan != null && plan.Status == "confirm") owner.Decide(plan, false, "", false);
                orbitReviewing = false;
            }
        }

        void OrbitNote(Stage page, string message)
        {
            if (closed || switching || Player != page || !previewWall || busy || manual || covered) return;
            current = new State("speaking", "none", message);
            Caption.Text = message;
            idleAt = clock.ElapsedMilliseconds + 4600;
            RefreshState();
        }
    }
}
// <orbit-v3-generated>
// Generated by integration/sync-orbit.py from the frozen v3 units.

// Source: desktop-orbit/orbit-v3/DriftArt.cs
namespace Amadeus.OrbitV3
{
    using System;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Drawing.Imaging;
    using System.Drawing.Text;
    using System.Globalization;
    using System.Runtime.InteropServices;
    using Amadeus.OrbitV2;

    // All coordinates supplied by the host are physical pixels. This painter holds no
    // references to desktop icons or labels after returning its caller-owned bitmap.
    internal static class DriftArt
    {
        const PixelFormat Format = PixelFormat.Format32bppPArgb;

        internal static Bitmap Tile(OrbitEntry item, int side, double heat, bool down, bool stationary=false)
        {
            if (item == null) throw new ArgumentNullException("item");
            if (side < 16 || side > 1024) throw new ArgumentOutOfRangeException("side");
            double h = Double.IsNaN(heat) ? 0 : Unit(heat);
            var image = new Bitmap(side, side, Format);
            try
            {
                float k = side / 68f;
                var ink = item.Ink;
                float fit = 58f * k / Math.Max(1, Math.Max(ink.Width, ink.Height));
                float width = ink.Width * fit, height = ink.Height * fit;
                float x = (side - width) / 2, y = (side - height) / 2;
                if (!stationary) y+=k*(down ? .35f : -1.4f*(float)h);
                using (var g = Graphics.FromImage(image))
                using (var attributes = new ImageAttributes())
                {
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    // A subpixel lift leaves the Shell artwork and its scale untouched.
                    g.DrawImage(item.Icon, new[] { new PointF(x,y), new PointF(x+width,y), new PointF(x,y+height) },
                        ink, GraphicsUnit.Pixel, attributes);
                }
                Finish(image, down ? h * .55 : h, down);
                return image;
            }
            catch { image.Dispose(); throw; }
        }

        static double Unit(double value) { return Math.Min(1, Math.Max(0, value)); }

        // Horizontal sliding box blur transposed into the output. A second call blurs
        // the other axis and returns to the original orientation. Edges fade to zero.
        static void Blur(int[] input, int[] output, int n, int radius)
        {
            int span = 2 * radius + 1;
            for (int row = 0; row < n; row++)
            {
                int start = row*n, sum = 0;
                for (int i = 0; i < radius; i++) sum += input[start+i];
                for (int i = 0; i < n; ++i)
                {
                    if (i+radius < n) sum += input[start+i+radius];
                    if (i > radius) sum -= input[start+i-radius-1];
                    output[i*n+row] = (sum + radius) / span;
                }
            }
        }

        static int ColorAt(int a, int r, int g, int b)
        {
            return (a << 24) | ((a*r+127)/255 << 16) | ((a*g+127)/255 << 8) | ((a*b+127)/255);
        }

        // Source-over, including alpha. The layered-window uploader expects premultiplied BGRA.
        static int Over(int front, int back)
        {
            int t = 255 - (int)((uint)front >> 24);
            int a = ((int)((uint)back >> 24)*t+127)/255;
            int r = (((back >> 16) & 255)*t+127)/255;
            int g = (((back >> 8) & 255)*t+127)/255;
            int b = ((back & 255)*t+127)/255;
            return unchecked(front + (a << 24) + (r << 16) + (g << 8) + b);
        }

        static void Finish(Bitmap image, double h, bool down)
        {
            int n = image.Width;
            double scale = n / 68.0;
            var pixels = new int[n*n];
            var mask = new int[n*n];
            var temp = new int[n*n];
            var data = image.LockBits(new Rectangle(0,0,n,n), ImageLockMode.ReadWrite, Format);
            try
            {
                if (data.Stride != n*4) throw new InvalidOperationException();
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                for (int i = 0; i < mask.Length; ++i) mask[i] = (int)((uint)pixels[i] >> 24);
                // Shadow follows even hollow, asymmetric and non-square icons.
                int radius = Math.Max(1,(int)Math.Round(scale * (down ? 1.4 : 2.15 + h*.45)));
                for (int i = 0; i < 3; ++i)
                {
                    Blur(mask, temp, n, radius);
                    Blur(temp, mask, n, radius);
                }
                int offset = Math.Max(1,(int)Math.Round(scale * (down ? 1 : 1.85+1.45*h)));
                for (int row = 0; row < n; ++row)
                {
                    double y = (row + .5)/scale - 34;
                    double yy = y*y, y4 = yy*yy, y6 = yy*y4;
                    for (int col = 0; col < n; ++col)
                    {
                        int i = row*n + col;
                        double x = (col + .5)/scale - 34, xx = x*x, x4 = xx*xx;
                        // A fixed nonzero alpha footprint prevents holes in a layered window
                        // from dropping hover or mouse-up as the icon floats within the glass.
                        if (xx*x4 + y6 > 1544804416.0) { pixels[i] = 0; continue; } // 34^6
                        if (((uint)pixels[i] >> 24) == 255) continue;
                        double d = 31.65 - Math.Sqrt(Math.Sqrt(x4 + y4));
                        double cover = Unit(.5 + d*scale);
                        double line = cover - Unit(.5 + (d - .80)*scale);
                        double bevel = Unit(1 - Math.Abs(d - 1.2)/3.3);
                        double north = Unit(.5 - y/64.0), east = Unit(.5 + x/64.0);
                        // Two soft specular highlights travel a little as the pointer settles.
                        double pearl = Unit(1 - Math.Abs(x + .62*y + 34 - 13*h) / 25);
                        double mist = Unit(1 - Math.Abs(x + .58*y - 35 + 8*h) / 23);
                        double glint = pearl*pearl + .8*mist*mist;
                        int baseAlpha = (int)(cover * (6 + 11*north + h*(19+20*north)));
                        int glass = ColorAt(baseAlpha, 205, 224, 243);
                        int shade = (int)(Unit(1 - Math.Abs(d + .45)/2.3) * (9 + 24*(1-north)));
                        glass = Over(glass, ColorAt(shade, 18, 29, 52));
                        int edge = (int)(line * (37 + 49*north + 52*glint + 72*h) +
                            bevel*bevel * (6 + 22*h) * (.35 + glint));
                        // Blush in the lower right, cool reflected skylight at the top.
                        double warmth = (1-north)*east;
                        glass = Over(ColorAt(Math.Min(236,edge), (int)(218+37*warmth+16*pearl),
                            (int)(243-25*warmth+11*pearl), (int)(255-41*warmth)), glass);
                        int shadow = row < offset ? 0 : mask[i-offset*n];
                        int depth = (int)(shadow * (down ? .33 : .40 + .06*h));
                        int back = Over(ColorAt(depth, 12, 21, 39), glass);
                        pixels[i] = Over(pixels[i], back == 0 ? 0x01000000 : back);
                    }
                }
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally { image.UnlockBits(data); }
        }

        static GraphicsPath Capsule(RectangleF box)
        {
            float d = Math.Min(box.Height, box.Width);
            var path = new GraphicsPath();
            path.AddArc(box.Left, box.Top, d, d, 90, 180);
            path.AddArc(box.Right - d, box.Top, d, d, 270, 180);
            path.CloseFigure();
            return path;
        }

        // Retain short extensions on long labels. StringInfo keeps surrogate pairs and
        // combining marks together when the middle of the name needs to be elided.
        static string Fit(Graphics g, Font font, StringFormat format, string text, float width)
        {
            if (g.MeasureString(text, font, Int32.MaxValue, format).Width <= width) return text;
            int dot = text.LastIndexOf('.');
            string end = dot > 0 && dot < text.Length-1 && text.Length-dot <= 9 ?
                text.Substring(dot) : "";
            if (g.MeasureString("…\u2009"+end, font, Int32.MaxValue, format).Width > width*.65f) end = "";
            string stem = text.Substring(0, text.Length-end.Length);
            string suffix = end.Length == 0 ? "…" : "…\u2009" + end;
            int[] units = StringInfo.ParseCombiningCharacters(stem);
            int low = 0, high = units.Length;
            while (low+1 < high)
            {
                int mid = (low+high)/2;
                string candidate = stem.Substring(0,units[mid]) + suffix;
                if (g.MeasureString(candidate, font, Int32.MaxValue, format).Width <= width) low = mid;
                else high = mid;
            }
            return stem.Substring(0,units[low]) + suffix;
        }

        internal static Bitmap Nameplate(Size size, string label)
        {
            if (size.Height < 12 || size.Width < size.Height || size.Width > 8192 || size.Height > 512)
                throw new ArgumentOutOfRangeException("size");
            var plate = new Bitmap(size.Width, size.Height, Format);
            try
            {
                float k = size.Height / 30f;
                label = (label ?? "").Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
                bool latin = true;
                foreach (char c in label) if (c > 255) { latin = false; break; }
                var box = new RectangleF(k, .95f*k, size.Width-2*k, 27.1f*k);
                using (var g = Graphics.FromImage(plate))
                using (var shape = Capsule(box))
                using (var shadow = new Pen(Color.FromArgb(49,9,18,34), 1.5f*k))
                using (var fill = new LinearGradientBrush(box, Color.FromArgb(215,46,56,74),
                    Color.FromArgb(229,23,30,44), LinearGradientMode.Vertical))
                using (var light = new LinearGradientBrush(box, Color.FromArgb(133,255,255,255),
                    Color.FromArgb(43,213,234,255), LinearGradientMode.Vertical))
                using (var rim = new Pen(light,.8f*k))
                using (var font = new Font(latin ? "Segoe UI Semibold" : "Microsoft YaHei UI",
                    k * (latin ? 13.5f : 13f), FontStyle.Regular, GraphicsUnit.Pixel))
                using (var format = StringFormat.GenericTypographic)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.TranslateTransform(0,1.05f*k);
                    g.DrawPath(shadow,shape);
                    g.ResetTransform();
                    g.FillPath(fill,shape);
                    g.DrawPath(rim,shape);
                    format.FormatFlags |= StringFormatFlags.NoWrap;
                    format.Alignment = format.LineAlignment = StringAlignment.Center;
                    float inset = Math.Min(12*k, size.Width*.23f);
                    var text = new RectangleF(inset,0,size.Width-inset*2,29*k);
                    g.SetClip(text);
                    g.DrawString(Fit(g,font,format,label,text.Width),font,Brushes.White,text,format);
                }
                return plate;
            }
            catch { plate.Dispose(); throw; }
        }
    }
}

// Source: desktop-orbit/orbit-v3/DriftBar.cs
namespace Amadeus.OrbitV3
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Drawing.Imaging;
    using System.Drawing.Text;

    // The production layered windows and the isolated preview use the same paint routines.
    internal static class DriftBar
    {
        internal static Bitmap Canvas(Size size)
        {
            return new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        }

        static GraphicsPath Pill(RectangleF b, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2;
            path.AddArc(b.X, b.Y, d, d, 180, 90);
            path.AddArc(b.Right-d, b.Y, d, d, 270, 90);
            path.AddArc(b.Right-d, b.Bottom-d, d, d, 0, 90);
            path.AddArc(b.X, b.Bottom-d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        static void Prepare(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }

        static readonly Color Gold = Color.FromArgb(255,221,152);
        static readonly Color Ice = Color.FromArgb(178,232,255);

        static void Glass(Graphics g, float width, float height)
        {
            using (var shape = Pill(new RectangleF(1,1,width-2,height-2),(height-2)/2))
            using (var fill = new LinearGradientBrush(new Point(0,0),new Point(0,(int)height),
                Color.FromArgb(238,46,64,88),Color.FromArgb(244,16,28,52)))
            using (var rim = new Pen(Color.FromArgb(150,191,226,255),1))
            {
                g.FillPath(fill,shape);
                g.DrawPath(rim,shape);
            }
        }

        static void Text(Graphics g, string text, float size, RectangleF r, Color color)
        {
            using (var font = new Font("Microsoft YaHei UI",size,FontStyle.Regular,GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat(StringFormatFlags.NoWrap) {
                Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(text,font,brush,r,format);
        }

        internal static string Counter(DriftMotion motion)
        {
            bool item = motion.Paused || motion.Focus >= 0 || motion.Layout.PageCount == 1;
            if (!item) return (motion.Page+1) + "/" + motion.Layout.PageCount;
            int selected = motion.Attention;
            return selected >= 0 ? (selected+1) + "/" + motion.Total : motion.Total + " 项";
        }

        internal static Bitmap Bar(DriftMotion motion, int hot)
        {
            Size size = motion.Layout.Pager.Size;
            Bitmap canvas = Canvas(size);
            using (var g = Graphics.FromImage(canvas))
            using (var pen = new Pen(Color.White,1.7f))
            {
                Prepare(g);
                g.ScaleTransform(size.Width/156f,size.Height/36f);
                Glass(g,156,36);
                pen.StartCap = pen.EndCap = LineCap.Round;
                for (int i=0;i<2;++i)
                {
                    pen.Color = hot == 2*i ? Gold : Ice;
                    int x = i==0 ? 12 : 69, sign = i==0 ? 1 : -1;
                    g.DrawLines(pen,new[]{ new Point(x+sign*4,14),new Point(x,18),new Point(x+sign*4,22) });
                }
                string label = Counter(motion);
                Text(g,label,label.Length > 5 ? 8 : 10.5f,new RectangleF(20,0,41,36),hot==1?Gold:Color.White);
                pen.Color = hot==3 || motion.Paused || motion.Focus>=0 ? Gold : Ice;
                if (motion.Paused || motion.Focus>=0)
                    g.DrawPolygon(pen,new[]{ new Point(88,13),new Point(96,18),new Point(88,23) });
                else { g.DrawLine(pen,89,14,89,22); g.DrawLine(pen,94,14,94,22); }
                pen.Width = 1;
                pen.Color = Color.FromArgb(90,Ice);
                g.DrawLine(pen,104,10,104,26);
                Text(g,"原桌面",11.5f,new RectangleF(104,0,47,36),hot==4?Gold:Color.White);
            }
            return canvas;
        }

    }
}

// Source: desktop-orbit/orbit-v3/DriftGuard.cs
namespace Amadeus.OrbitV3
{
    using System;

    // Prepared on the host's UI thread. Construction must not raise a window.
    // The host owns its disposable wallpaper surface; no operation on Explorer.
    internal interface IDriftCover
    {
        bool ConfirmOutput();         // Fresh active path, monitor identity, desktop and consent.
        bool Raise();                 // Block click-through before raising. May fail partway.
        bool Intact();                // Own surface, tree, bounds, order and blocked input.
        bool SelectionClear();
        bool ContainsWindow(IntPtr window);
        bool Restore();               // Only confirmed lower/hide permits restoring click-through.
        bool Retire();                // Destroy own still-blocking layer and verify withdrawal.
    }

    // A grant is one-shot, even after a transient output change. Never keep a
    // previous positive result after a failed, expired or re-entrant inspection.
    internal sealed class DriftGuard
    {
        readonly IDriftCover cover;
        readonly Func<long> time;
        long sampled;
        bool attempted, live, closed, restored;
        internal bool Fault { get; private set; }
        internal bool Live { get { return live; } }

        internal DriftGuard(IDriftCover layer,Func<long> elapsed)
        {
            if (layer==null || elapsed==null) throw new ArgumentNullException();
            cover=layer; time=elapsed;
        }

        internal bool Raise()
        {
            if (attempted || closed) return false;
            attempted=true;
            long start=time();
            try
            {
                if (cover.ConfirmOutput() && !closed && time()-start<=380 && cover.Raise() && !closed)
                {
                    live=true;
                    if (Check(true) && SelectionClear() && time()-start<=380 && live) return true;
                }
            }
            catch(Exception) { }
            Withdraw();
            return false;
        }

        internal bool Check(bool fresh)
        {
            if (!live) return false;
            long start=time();
            try
            {
                if (fresh || start-sampled>=1500)
                {
                    if (!cover.ConfirmOutput() || !live) return Revoke();
                    sampled=start;
                }
                if (cover.Intact() && live && time()-start<=380) return true;
            }
            catch(Exception) { }
            return Revoke();
        }

        internal bool SelectionClear()
        {
            if (!live) return false;
            try { if (cover.SelectionClear() && live) return true; }
            catch(Exception) { }
            return Revoke();
        }

        internal bool ContainsWindow(IntPtr window)
        {
            if (!live) return false;
            try { return cover.ContainsWindow(window) && live; }
            catch(Exception) { return Revoke(); }
        }

        bool Revoke() { live=false; return false; }

        internal bool Withdraw()
        {
            if (closed) return restored;
            closed=true;
            live=false;
            if (!attempted) return restored=true;
            try { if (cover.Restore()) return restored=true; }
            catch(Exception) { }
            Fault=true; // force host remount and fresh consent, even if retirement succeeds
            try { return restored=cover.Retire(); }
            catch(Exception) { return false; }
        }
    }
}

// Source: desktop-orbit/orbit-v3/DriftLabels.cs
namespace Amadeus.OrbitV3
{
    using System;
    using System.Drawing;

    internal static class DriftLabels
    {
        internal static Rectangle Place(Rectangle work,Rectangle actor,Rectangle card,Rectangle pager,
            DriftSlot[] slots,int active,float scale,string text)
        {
            var tile=Rectangle.Empty;
            foreach (var slot in slots) if (slot.Index==active) tile=slot.Bounds;
            if (tile.IsEmpty) return tile;
            int gap=(int)Math.Ceiling(5*scale), h=(int)Math.Ceiling(30*scale);
            int desired=(int)Math.Ceiling(Math.Min(335,Math.Max(70,text.Length*14+26))*scale);
            int cx=tile.X+tile.Width/2,cy=tile.Y+tile.Height/2;
            foreach (int w in new[]{desired,Math.Min(desired,(int)Math.Ceiling(132*scale))})
            {
                int x=Math.Max(work.Left,Math.Min(cx-w/2,work.Right-w));
                int y=cy-h/2;
                foreach (var box in new[]{
                    new Rectangle(x,tile.Bottom+gap,w,h),new Rectangle(x,tile.Top-gap-h,w,h),
                    new Rectangle(tile.Right+gap,y,w,h),new Rectangle(tile.Left-gap-w,y,w,h),
                    new Rectangle(pager.Left,pager.Top-gap-h,w,h),new Rectangle(pager.Left,pager.Bottom+gap,w,h),
                    new Rectangle(pager.Right-w,pager.Top-gap-h,w,h),new Rectangle(pager.Right-w,pager.Bottom+gap,w,h)})
                    if (Clear(box,work,actor,card,pager,slots)) return box;
                // Rare dense-page case. Search nearby free space on a DIP grid once per hover.
                int stride=Math.Max(1,(int)Math.Round(8*scale));
                long best=long.MaxValue;
                Rectangle result=Rectangle.Empty;
                for(int l=work.Left;l<=work.Right-w;l+=stride)
                    for(int t=work.Top;t<=work.Bottom-h;t+=stride)
                    {
                        long dx=l+w/2-cx,dy=t+h/2-cy,score=dx*dx+dy*dy;
                        if(score>=best) continue;
                        var b=new Rectangle(l,t,w,h);
                        if (!Clear(b,work,actor,card,pager,slots)) continue;
                        best=score; result=b;
                    }
                if(!result.IsEmpty) return result;
            }
            return Rectangle.Empty;
        }

        static bool Clear(Rectangle b,Rectangle work,Rectangle actor,Rectangle card,Rectangle pager,DriftSlot[] slots)
        {
            if (!work.Contains(b) || b.IntersectsWith(actor) || (!card.IsEmpty && b.IntersectsWith(card)) ||
                b.IntersectsWith(pager)) return false;
            foreach(var slot in slots) if (slot.Bounds.IntersectsWith(b)) return false;
            return true;
        }
    }
}

// Source: desktop-orbit/orbit-v3/DriftLayout.cs
namespace Amadeus.OrbitV3
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;

    internal enum CurrentStyle { Quiet, Tide, Swell }

    internal struct DriftSlot
    {
        internal readonly int Index;
        internal readonly Rectangle Bounds;
        internal DriftSlot(int index, Rectangle box) { Index=index; Bounds=box; }
    }

    // Pure, seekable motion. No frame-to-frame solver, wall-clock dependence,
    // random draws at render time, or changes to the ordering of a page.
    internal sealed class DriftLayout
    {
        const double Cycle=2*Math.PI, Quarter=Math.PI/2;
        internal int Capacity { get; private set; }
        internal int PageCount { get; private set; }
        internal int Size { get; private set; }
        internal Rectangle Pager { get; private set; }
        internal bool OpenWater { get { return pools==null; } }
        readonly Particle[] seeds;
        readonly CurrentStyle style;
        readonly double unit,pace,bob;
        double left,right,top,bottom,radius,horizontal,vertical,perimeter,spacing;
        double xRoom1,xRoom2,yRoom1,yRoom2,headroom;
        Rectangle[] pools;
        Rectangle[] eddies=new Rectangle[0];
        readonly Rectangle actor,chat,work;
        readonly int pad;
        readonly double inset;

        struct Particle
        {
            internal readonly double A,B,C,D,E,F,Range,Gap,Period;
            internal Particle(string id)
            {
                uint bits=2166136261;
                foreach(char c in id) bits=unchecked((bits^c)*16777619);
                A=Cycle*Next(ref bits); B=Cycle*Next(ref bits);
                C=Cycle*Next(ref bits); D=Cycle*Next(ref bits);
                E=Cycle*Next(ref bits); F=Cycle*Next(ref bits);
                Range=Next(ref bits); Gap=.13+2.1*Math.Pow(Next(ref bits),2);
                Period=.83+.34*Next(ref bits);
            }
            static double Next(ref uint s)
            {
                uint x=unchecked(s+=0x9e3779b9u);
                x=unchecked((x^(x>>16))*0x21f0aaad);
                x=unchecked((x^(x>>15))*0x735a2d97);
                return (x^(x>>15))/4294967296.0;
            }
        }

        DriftLayout(Rectangle interior,Rectangle portrait,Rectangle card,float scale,
            int dip,string[] ids,CurrentStyle kind)
        {
            work=interior; actor=portrait; chat=card; unit=scale; style=kind;
            Size=(int)Math.Round(dip*(double)scale);
            pad=(int)Math.Ceiling(4*unit);
            inset=Size*.5+pad;
            pace=kind==CurrentStyle.Quiet?.83:kind==CurrentStyle.Tide?1:1.09;
            bob=2.6*unit;
            seeds=new Particle[ids.Length];
            for (int i=0;i<seeds.Length;i++) seeds[i]=new Particle(ids[i]);
        }

        static bool Valid(Rectangle r)
        {
            return r.Width>0 && r.Height>0 && r.Width<=65536 && r.Height<=65536 &&
                r.X>=-131072 && r.Y>=-131072 && (long)r.Left+r.Width<=131072 && (long)r.Top+r.Height<=131072;
        }

        internal static DriftLayout Create(Rectangle work,Rectangle actor,Rectangle chat,
            float scale,int sizeDip,string[] ids,CurrentStyle style)
        {
            if (!(scale>=.5f && scale<=8) || sizeDip<64 || sizeDip>72 || !Valid(work) ||
                !Valid(actor) || !work.Contains(actor) || (!chat.IsEmpty && !Valid(chat)) ||
                ids==null || ids.Length<1 || ids.Length>32768 ||
                (int)style<0 || (int)style>2) return null;
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(string id in ids) if (String.IsNullOrEmpty(id) || id.Length>128 || !seen.Add(id)) return null;
            var model=new DriftLayout(work,actor,chat,scale,sizeDip,ids,style);
            if (!model.PlaceBar() || (!model.Channel() && !model.Pockets())) return null;
            model.PageCount=1+(ids.Length-1)/model.Capacity;
            return model;
        }

        bool PlaceBar()
        {
            int x=(int)Math.Round(156*unit), y=(int)Math.Round(36*unit), m=3*pad;
            foreach (int row in new[]{work.Bottom-y-m,work.Top+m})
                foreach (int col in new[]{work.Left+m,work.Right-x-m})
                {
                    var b=new Rectangle(col,row,x,y);
                    if (work.Contains(b) && !actor.IntersectsWith(b) && (chat.IsEmpty || !chat.IntersectsWith(b)))
                    { Pager=b; return true; }
                }
            return false;
        }

        // A convex inner clearance boundary, never drawn. At any position the
        // whole outward normal segment belongs to free space. Projecting the
        // moving centers back to this convex set cannot increase their distance.
        bool Channel()
        {
            double x0=work.Left+inset, x1=work.Right-inset;
            double y0=work.Top+inset, y1=work.Bottom-inset;
            foreach(var obstacle in new[]{chat,Pager})
            {
                if (obstacle.IsEmpty || !work.IntersectsWith(obstacle)) continue;
                if (obstacle.Left>=actor.Right) x1=Math.Min(x1,obstacle.Left-inset);
                else if (obstacle.Right<=actor.Left) x0=Math.Max(x0,obstacle.Right+inset);
                else if (obstacle.Bottom<=actor.Top) y0=Math.Max(y0,obstacle.Bottom+inset);
                else if (obstacle.Top>=actor.Bottom) y1=Math.Min(y1,obstacle.Top-inset);
                else return false;
            }
            left=actor.Left-inset; right=actor.Right+inset;
            top=actor.Top-inset; bottom=actor.Bottom+inset;
            yRoom1=top-y0; yRoom2=y1-bottom;
            if (yRoom1<0 || yRoom2<0) return false;
            radius=Math.Min((style==CurrentStyle.Quiet?76:style==CurrentStyle.Tide?54:43)*unit,
                Math.Min((bottom-top)*.21,Math.Min(left-x0,x1-right)*.72));
            if (radius<38*unit) return false;
            xRoom1=Math.Min(left-radius-x0,Math.Min(work.Height*.57,(bottom-top)*.61));
            xRoom2=Math.Min(x1-right-radius,Math.Min(work.Height*.57,(bottom-top)*.61));
            headroom=Math.Min(22*unit,Math.Min(Math.Min(xRoom1,xRoom2),Math.Min(yRoom1,yRoom2)));
            horizontal=right-left;
            vertical=bottom-top-2*radius;
            // For an arc straddling a quarter bend, the shortest chord spans
            // equal arc distances either side. Past the bend that chord is
            // (d + (2 - pi/2) * radius) / sqrt(2). Include bob and rounding.
            double clearance=Size+pad+2*bob+2;
            spacing=Math.Max(1.59*clearance,2*clearance-.42*radius);
            if (Math.Min(horizontal,vertical)<spacing) return false;
            perimeter=2*horizontal+2*vertical+Cycle*radius;
            Capacity=Math.Min(24,(int)(perimeter/(spacing+5*unit)));
            if (style!=CurrentStyle.Quiet && seeds.Length>=4 && Capacity>=4)
            {
                eddies=FarField();
                Capacity+=eddies.Length;
            }
            return Capacity>=2;
        }

        // The broad, outer currents occupy the free bays beside the faster
        // through-flow. They turn back before the chat card rather than drifting
        // through it. The partition is constant for the lifetime of the layout.
        Rectangle[] FarField()
        {
            var west=new List<Rectangle>();
            var east=new List<Rectangle>();
            foreach(bool a in new[]{true,false})
            {
                var output=a?west:east;
                bool blocked=!chat.IsEmpty && work.IntersectsWith(chat) &&
                    (a?chat.Right<=actor.Left:chat.Left>=actor.Right);
                double limit=a?left-radius:right+radius;
                double space=a?xRoom1:xRoom2;
                double margin=Math.Min(space,(style==CurrentStyle.Tide?2.96:2.26)*Size);
                int boundary=(int)Math.Round(limit+(a?-1:1)*(margin+inset+pad));
                int l=a?work.Left:boundary, r=a?boundary:work.Right;
                if (r-l<Size*2.2) continue;
                int topEdge=work.Top, baseEdge=work.Bottom;
                if (l<Pager.Right && r>Pager.Left)
                {
                    if (Pager.Top>work.Top+work.Height/2) baseEdge=Pager.Top;
                    else topEdge=Pager.Bottom;
                }
                int count=style==CurrentStyle.Swell?4:3;
                if (blocked)
                {
                    AddBays(output,l,topEdge,r,Math.Min(baseEdge,chat.Top),1);
                    AddBays(output,l,Math.Max(topEdge,chat.Bottom),r,baseEdge,1);
                }
                else AddBays(output,l,topEdge,r,baseEdge,count);
                if (output.Count>0)
                {
                    if (a) xRoom1=margin;
                    else xRoom2=margin;
                }
            }
            var result=new List<Rectangle>();
            for(int i=0;i<Math.Max(west.Count,east.Count);i++)
            {
                if (i<west.Count) result.Add(west[(i+west.Count/2)%west.Count]);
                if (i<east.Count) result.Add(east[i]);
            }
            return result.ToArray();
        }

        void AddBays(List<Rectangle> output,int l,int t,int r,int b,int count)
        {
            for(int j=0;j<count;j++)
            {
                var area=Rectangle.FromLTRB(l,t+(b-t)*j/count,r,t+(b-t)*(j+1)/count);
                area.Inflate(-pad*2,-pad*2);
                if (area.Width<Size*1.5 || area.Height<Size*1.25 || !work.Contains(area) ||
                    area.IntersectsWith(actor) || area.IntersectsWith(Pager) ||
                    (!chat.IsEmpty && area.IntersectsWith(chat))) continue;
                output.Add(area);
            }
        }

        // When even one full-size tile cannot traverse the top or bottom, a
        // complete revolution is impossible. Divide the free side areas into
        // irregular pools instead. Each one contains a local eddy and a soft
        // bias toward the same direction of flow, with no teleport or fade.
        bool Pockets()
        {
            var zones=new List<Rectangle>();
            foreach (bool west in new[]{true,false})
            {
                int l=west?work.Left:actor.Right+pad, r=west?actor.Left-pad:work.Right;
                if (!chat.IsEmpty && chat.IntersectsWith(work))
                {
                    if (west && chat.Right<=actor.Left) l=Math.Max(l,chat.Right+pad);
                    if (!west && chat.Left>=actor.Right) r=Math.Min(r,chat.Left-pad);
                }
                int t=work.Top, b=work.Bottom;
                if (Pager.Left<r && Pager.Right>l)
                {
                    if (Pager.Top>work.Top+work.Height/2) b=Pager.Top-pad;
                    else t=Pager.Bottom+pad;
                }
                var rect=Rectangle.FromLTRB(l+pad,t+pad,r-pad,b-pad);
                if (rect.Width>=Size && rect.Height>=Size &&
                    (chat.IsEmpty || !chat.IntersectsWith(rect))) zones.Add(rect);
            }
            var parts=new List<Rectangle>();
            foreach (var zone in zones)
            {
                int cols=Math.Min(3,Math.Max(1,(int)(zone.Width/(2.8*Size))));
                int rows=Math.Min(6,Math.Max(1,(int)(zone.Height/(1.75*Size))));
                for (int c=0;c<cols;c++)
                    for (int r=0;r<rows;r++)
                    {
                        var b=Rectangle.FromLTRB(zone.Left+c*zone.Width/cols,zone.Top+r*zone.Height/rows,
                            zone.Left+(c+1)*zone.Width/cols,zone.Top+(r+1)*zone.Height/rows);
                        b.Inflate(-pad,-pad);
                        if (b.Width>=Size && b.Height>=Size) parts.Add(b);
                    }
            }
            if (parts.Count==0) return false;
            // Fill the largest spatial holes first, interleaving the two sides.
            var ordered=new List<Rectangle>();
            while (parts.Count>0 && ordered.Count<24)
            {
                int best=0;
                double far=-1;
                for (int i=0;i<parts.Count;i++)
                {
                    var box=parts[i];
                    double score=ordered.Count==0 ? 1.0/(1+Distance2(box,actor)):double.MaxValue;
                    foreach (var prior in ordered) score=Math.Min(score,Distance2(box,prior));
                    if (score>far) { best=i; far=score; }
                }
                ordered.Add(parts[best]); parts.RemoveAt(best);
            }
            pools=ordered.ToArray(); Capacity=pools.Length;
            return true;
        }

        static double Distance2(Rectangle a,Rectangle b)
        {
            double x=a.X-b.X+(a.Width-b.Width)*.5, y=a.Y-b.Y+(a.Height-b.Height)*.5;
            return x*x+y*y;
        }

        static double Blend(double x) { return x*x*(3-2*x); }

        double Layer(Particle p,double t)
        {
            double wave=.53*Math.Sin(.100*t+p.A)+.31*Math.Sin(.187*t+p.B)+.16*Math.Sin(.293*t+p.C);
            // Distinct depth envelopes, with slow exchange between near and far.
            double reach=style==CurrentStyle.Quiet?.105:style==CurrentStyle.Tide?.24:.36;
            double level=.5+(p.Range-.5)*(1.66-1.65*reach)+reach*wave;
            return .025+.95*Blend(Math.Max(0,Math.Min(1,level)));
        }

        DriftSlot At(int i,double x,double y)
        {
            return new DriftSlot(i,new Rectangle((int)Math.Round(x-Size*.5),
                (int)Math.Round(y-Size*.5),Size,Size));
        }

        DriftSlot Pool(int i,Rectangle q,double time)
        {
            var p=seeds[i];
            double t=time*p.Period*pace;
            double w=.5*(q.Width-Size),h=.5*(q.Height-Size);
            t*=Math.Min(1,205*unit/Math.Max(w,h));
            double theta=t*.126+p.B+.26*Math.Sin(t*.17+p.F);
            double sign=q.Right<actor.Left?1:-1;
            double x=.64*Math.Cos(theta)+.29*Math.Sin(.094*t+p.E);
            double y=.72*sign*Math.Sin(theta)+.24*Math.Sin(.26*t+p.A);
            return At(i,q.Left+q.Width*.5+w*x,q.Top+q.Height*.5+h*y);
        }

        DriftSlot Flow(int i,double progress,double time)
        {
            var p=seeds[i];
            double t=time*p.Period;
            double z=Layer(p,t);
            double d=progress-Math.Floor(progress/perimeter)*perimeter;
            double half=perimeter*.5;
            bool lower=d>=half;
            if (lower) d-=half;
            double x,y,nx,ny,room=headroom,curve=radius*Quarter;
            if (d<horizontal)
            {
                double u=d/horizontal;
                x=left+d; y=top; nx=0; ny=-1;
                double v=Math.Sin(Math.PI*u);
                room+=((lower?yRoom2:yRoom1)-headroom)*v*v;
            }
            else if ((d-=horizontal)<curve)
            {
                double a=d/radius;
                nx=Math.Sin(a); ny=-Math.Cos(a);
                x=right+radius*nx; y=top+radius*(1+ny);
            }
            else if ((d-=curve)<vertical)
            {
                x=right+radius; y=top+radius+d; nx=1; ny=0;
                double u=d/vertical;
                double v=Math.Sin(Math.PI*u);
                double broad=v*v*(1.46-.46*v*v);
                room+=((lower?xRoom1:xRoom2)-headroom)*broad;
            }
            else
            {
                double a=(d-vertical)/radius;
                nx=Math.Cos(a); ny=Math.Sin(a);
                x=right+radius*nx; y=bottom-radius*(1-ny);
            }
            double r=room*z;
            x+=nx*r; y+=ny*r;
            if (lower) { x=left+right-x; y=top+bottom-y; }
            double amplitude=style==CurrentStyle.Quiet?.56:style==CurrentStyle.Tide?.86:1;
            y+=bob*amplitude*(.68*Math.Sin(t*.75+p.F)+.32*Math.Sin(t*1.14+p.C));
            x+=.47*bob*amplitude*Math.Sin(t*.54+p.A);
            return At(i,x,y);
        }

        internal DriftSlot[] Sample(int zeroBasedPage,double seconds)
        {
            if (zeroBasedPage<0 || zeroBasedPage>=PageCount || !(seconds>=0 && seconds<1e10))
                return new DriftSlot[0];
            int start=zeroBasedPage*Capacity,n=Math.Min(Capacity,seeds.Length-start);
            var slots=new DriftSlot[n];
            if (pools!=null)
            {
                for(int j=0;j<n;j++) slots[j]=Pool(start+j,pools[j],seconds);
                return slots;
            }
            int distant=Math.Min(eddies.Length,(int)Math.Floor(n*(style==CurrentStyle.Swell?.48:.34)));
            distant=Math.Max(distant,n-(Capacity-eddies.Length));
            n-=distant;
            for(int j=0;j<distant;j++) slots[n+j]=Pool(start+n+j,eddies[j],seconds);
            double t=seconds*pace;
            // Only the spare arc length varies. Neighbor ordering and a hard
            // minimum gap are independent of the individual seeded speed waves.
            double slack=perimeter-n*spacing, total=0;
            double variation=style==CurrentStyle.Quiet?.22:style==CurrentStyle.Tide?.48:.65;
            // A sparse last page may have thousands of unused pixels. Bound
            // their changing share or a pair of distant items can surge.
            variation*=Math.Min(1,360*unit/Math.Max(1,slack));
            var weights=new double[n];
            for(int j=0;j<n;j++)
            {
                Particle p=seeds[start+j];
                double v=.65*Math.Sin(t*.074*p.Period+p.D)+.35*Math.Sin(t*.131+p.E);
                total+=weights[j]=p.Gap*(1+variation*v);
            }
            var first=seeds[start];
            double s=perimeter*(t/132.0+.018*Math.Sin(t*.057+first.D)+first.E/Cycle);
            for(int j=0;j<n;j++)
            {
                slots[j]=Flow(start+j,s,t);
                s+=spacing+slack*weights[j]/total;
            }
            return slots;
        }
    }
}

// Source: desktop-orbit/orbit-v3/DriftMotion.cs
namespace Amadeus.OrbitV3
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;

    // No wall clock or HWND dependencies. All timestamps are monotonic milliseconds.
    internal sealed class DriftMotion
    {
        internal const int None = -1, Controls = -2;
        internal readonly DriftLayout Layout;
        internal readonly int Total;
        internal double Elapsed { get; private set; }
        internal int Page { get; private set; }
        internal int Hover { get; private set; }
        internal int Focus { get; private set; }
        internal int Pressed { get; private set; }
        internal bool Paused;
        internal bool Busy;
        internal int Attention { get { return Hover >= 0 ? Hover : Focus; } }
        internal bool Held { get { return Hover != None || Focus >= 0 || Pressed != None || Busy; } }
        internal int Seconds { get; private set; }
        long previous, released, since, pressedAt, accepted = -1000;
        Point origin;
        Rectangle button;
        readonly Dictionary<int,double> heat = new Dictionary<int,double>();

        internal DriftMotion(DriftLayout layout, int count, int seconds, long now)
        {
            if (layout == null || seconds < 90 || seconds > 150 || count < 1)
                throw new ArgumentOutOfRangeException();
            Layout = layout;
            Total = count;
            Hover = Pressed = Focus = None;
            Seconds = seconds;
            previous = now;
            released = now - 1000;
        }

        DriftSlot[] positions;
        int preparedPage=-1;
        double preparedTime=-1;
        internal DriftSlot[] Slots()
        {
            if (preparedPage!=Page || preparedTime!=Elapsed)
            {
                positions=Layout.Sample(Page,Elapsed);
                preparedPage=Page;
                preparedTime=Elapsed;
            }
            return positions;
        }

        internal void Enter(int index, long now)
        {
            if (index == Hover || index < Controls || index >= Total ||
                (index >= 0 && index / Layout.Capacity != Page)) return;
            Hover = index;
            since = now;
            if (index != Pressed) Pressed = None;
        }

        internal void Leave(int index, long now)
        {
            if (Hover != index) return;
            Enter(None, now);
            released = now;
        }

        // Focus never changes motion time or shifts a tile to center it.
        internal void Select(int index, long now)
        {
            if (Busy || index < None || index >= Total) return;
            ClearInput(now);
            Focus = index;
            if (index < 0) return;
            Page = index / Layout.Capacity;
        }

        internal void Step(int direction, long now)
        {
            if (Busy || (direction != -1 && direction != 1)) return;
            if (Paused || Layout.PageCount == 1)
            {
                int start = Focus >= 0 ? Focus : (direction > 0 ? Page * Layout.Capacity - 1 : Page * Layout.Capacity);
                Select((start + Total + direction) % Total, now);
                return;
            }
            ClearInput(now);
            Page = (Page + direction + Layout.PageCount) % Layout.PageCount;
        }

        internal void ClearInput(long now)
        {
            Focus = Hover = Pressed = None;
            since = released = now;
        }

        internal bool ReadyToLook(long now) { return Attention >= 0 && now - since >= 85 && !Busy; }
        internal double Heat(int index)
        {
            double value;
            return heat.TryGetValue(index, out value) ? value : 0;
        }

        internal void Advance(long now, bool reduced)
        {
            long elapsed = Math.Max(0, Math.Min(100, now - previous));
            previous = now;
            if (Pressed != None && now - pressedAt > 1100) Pressed = None;
            bool stop = reduced || Paused || Held;
            if (stop) released = now;
            else
            {
                // Hold the last hit for 160 ms, then smoothly regain speed.
                double x = Math.Min(1, Math.Max(0, (now - released - 160) / 430.0));
                // Time remains continuous through the reference revolution.
                Elapsed += x*x*(3-2*x)*elapsed*.001*(132.0/Seconds);
            }
            int target = Attention;
            if (target >= 0 && !heat.ContainsKey(target)) heat.Add(target, 0);
            if (heat.Count == 0) return;
            var keys = new int[heat.Count];
            heat.Keys.CopyTo(keys, 0);
            foreach (var key in keys)
            {
                double goal = key == target ? 1 : 0;
                double amount = reduced ? 1 : 1 - Math.Exp(-elapsed / (goal > 0 ? 69.0 : 84.0));
                double v = heat[key] + (goal - heat[key]) * amount;
                if (Math.Abs(v - goal) < .012) v = goal;
                if (v == 0 && goal == 0) heat.Remove(key);
                else heat[key] = v;
            }
        }

        internal bool Down(int index, Rectangle box, Point p, bool trusted, long now)
        {
            Pressed = None;
            if (!trusted || Busy || index == None || index != Hover || !box.Contains(p)) return false;
            button = box;
            origin = p;
            Pressed = index;
            pressedAt = now;
            return true;
        }

        internal bool Up(int index, Rectangle box, Point p, bool trusted, long now, Size threshold)
        {
            int down = Pressed;
            Pressed = None;
            if (!trusted || Busy || down == None || index != down || index != Hover ||
                now - pressedAt > 1100 || now < pressedAt || box != button || !box.Contains(p) ||
                Math.Abs(p.X - origin.X) >= threshold.Width || Math.Abs(p.Y - origin.Y) >= threshold.Height)
                return false;
            if (index >= 0)
            {
                if (now - accepted < 550) return false;
                accepted = now;
            }
            return true;
        }

        internal void CancelPress() { Pressed = None; }
    }
}

// Source: desktop-orbit/orbit-v3/DriftTheme.cs
namespace Amadeus.OrbitV3
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.Threading;
    using System.Windows.Forms;
    using System.Linq;
    using Amadeus.OrbitV2;

    // One instance per native host, STA UI thread. Only the native menu opts in.
    // No public open-by-id, web message, serialization or command execution API.
    internal sealed partial class DriftTheme : IDisposable
    {
        readonly Func<bool> permitted;
        readonly Func<IntPtr,Rectangle,IDriftCover> prepare;
        readonly Action<double,double> gaze;
        readonly Action<string> notice;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly System.Windows.Forms.Timer animation = new System.Windows.Forms.Timer();
        readonly Dictionary<int,OrbitWindow> tiles = new Dictionary<int,OrbitWindow>();
        readonly object gate = new object();
        ShellCatalog catalog, ready;
        DriftGuard lease;
        bool preparing, fault;
        int generation;
        DriftMotion motion;
        OrbitWindow bar, plate;
        IntPtr pointer, wallpaper;
        Rectangle monitor, work, actor, chat;
        float scale;
        int sizeDip = 68, seconds = 132, part = -1, downPart = -1, looking = -1, epoch;
        long observed, loaded, started;
        bool powerSave, loading, completed, disposed, painting, stopping, paused;

        CurrentStyle style=CurrentStyle.Tide;
        bool reduceMotion;
        DriftSlot[] labelFrame, lastFrame;
        Rectangle caption;
        int labelled=-1, lastTarget=-1, lastPress=-1, lastPart=-1;
        bool lastReady, lastPaused;
        long settled;

        internal bool Enabled { get; private set; }
        internal bool Active { get { return lease != null; } }
        internal bool Healthy { get { return Active && !fault && lease.Check(false); } }
        internal bool ContainsWindow(IntPtr h) { return Active && lease.ContainsWindow(h); }
        internal IntPtr[] Handles
        {
            get
            {
                var result = new List<IntPtr>();
                foreach (var tile in tiles.Values) if (tile.Shown) result.Add(tile.Handle);
                if (bar != null && bar.Shown) result.Add(bar.Handle);
                if (plate != null && plate.Shown) result.Add(plate.Handle);
                return result.ToArray();
            }
        }

        internal DriftTheme(Func<bool> allowed, Action<double,double> look, Action<string> message,
            Func<IntPtr,Rectangle,IDriftCover> prepareCover)
        {
            if (allowed == null || look == null || message == null || prepareCover==null)
                throw new ArgumentNullException();
            prepare=prepareCover;
            permitted = allowed;
            gaze = look;
            notice = message;
            animation.Interval = 32;
            animation.Tick += Tick;
        }

        internal void Configure(int iconDip, int secondsPerTurn)
        {
            if (iconDip < 64 || iconDip > 72 || secondsPerTurn < 90 || secondsPerTurn > 150)
                throw new ArgumentOutOfRangeException();
            if (sizeDip == iconDip && seconds == secondsPerTurn) return;
            sizeDip = iconDip;
            seconds = secondsPerTurn;
            Refresh();
        }

        // Local UI preference. Toggling reduced motion preserves the frame.
        internal void ConfigureMotion(CurrentStyle current, bool reduced)
        {
            if ((int)current<0 || (int)current>2) throw new ArgumentOutOfRangeException();
            if (reduced && !reduceMotion) Look(-1,Rectangle.Empty);
            if (reduced!=reduceMotion)
            {
                lastTarget=-3;
                if (motion!=null) motion.CancelPress();
            }
            reduceMotion=reduced;
            if (style!=current)
            {
                Suspend();
                style=current;
                motion=null;
            }
            if (motion!=null) motion.Paused=paused || powerSave || reduceMotion;
        }

        internal void EnableFromMenu()
        {
            if (!disposed && !fault && !stopping && !Enabled) Enabled = true;
        }

        internal void Disable()
        {
            Enabled = paused = false;
            Refresh();
        }

        internal void Refresh()
        {
            Suspend();
            lock (gate)
            {
                ++epoch;
                completed = false;
                if (ready != null) ready.Dispose();
                ready = null;
            }
            if (catalog != null) catalog.Dispose();
            catalog = null;
            motion = null;
        }

        internal void Suspend()
        {
            if (stopping) return;
            stopping = true;
            ++generation;
            var previous=lease;
            lease=null;
            animation.Stop();
            try
            {
                if (motion != null) motion.ClearInput(clock.ElapsedMilliseconds);
                foreach (var tile in tiles.Values) tile.Dispose();
                tiles.Clear();
                if (plate != null) plate.Dispose();
                if (bar != null) bar.Dispose();
                plate = bar = null;
                OrbitWindow.ReleasePointer(pointer);
                pointer = IntPtr.Zero;
                part = downPart = -1;
                lastFrame=labelFrame=null;
                labelled=-1;
            }
            finally
            {
                if (previous!=null) Withdraw(previous);
                stopping = false;
                Look(-1,Rectangle.Empty);
            }
        }

        void Withdraw(DriftGuard guard)
        {
            bool clear=guard.Withdraw();
            if (clear && !guard.Fault) return;
            fault=true;
            Enabled=false;
            if (!disposed) notice(clear ? "已撤下异常壁纸层。请重新载入壁纸。" :
                "无法确认壁纸层已经撤下，交互已停用。请退出壁纸程序。");
        }

        bool Acquire(IntPtr surface,Rectangle screen)
        {
            int identity=generation;
            preparing=true;
            DriftGuard candidate=null;
            try
            {
                var cover=prepare(surface,screen);
                if (cover==null || identity!=generation || !Enabled || !permitted()) return false;
                candidate=new DriftGuard(cover,()=>clock.ElapsedMilliseconds);
                if (!candidate.Raise() || !permitted() || !OrbitWindow.DesktopOrHost() ||
                    identity!=generation || !Enabled || clock.ElapsedMilliseconds-observed>380) return false;
                lease=candidate;
                return true;
            }
            finally
            {
                if (candidate!=null && candidate!=lease) Withdraw(candidate);
                preparing=false;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Disable();
            animation.Dispose();
        }

        void Fail(string text)
        {
            Disable();
            if (!disposed) notice(text);
        }

        // At most one worker can be inside a Shell provider. The UI polls its
        // result rather than posting a callback to a potentially retired window.
        bool Load(int pixels, long now)
        {
            if (catalog != null) return true;
            lock (gate)
            {
                if (completed)
                {
                    catalog = ready;
                    ready = null;
                    completed = false;
                    loaded = now;
                    if (catalog == null || catalog.Items.Count == 0)
                        throw new InvalidOperationException();
                    return true;
                }
                if (loading)
                {
                    if (now - started > 12000) throw new TimeoutException();
                    return false;
                }
                int token = epoch;
                var worker = new Thread(new ThreadStart(delegate {
                    ShellCatalog data = null;
                    try { data = ShellCatalog.Read(pixels,()=>{ lock(gate) return token==epoch; }); }
                    catch (Exception) { }
                    lock (gate)
                    {
                        loading = false;
                        if (token == epoch) { ready = data; completed = true; }
                        else if (data != null) data.Dispose();
                    }
                }));
                worker.IsBackground = true;
                worker.SetApartmentState(ApartmentState.STA);
                started = now;
                worker.Start();
                loading = true;
                return false;
            }
        }

        // Host exposure, power and app state come through the existing chrome
        // poll. Missing heartbeats revoke the layer even when rotation is paused.
        internal void Update(IntPtr surface, Rectangle screen, Rectangle interior, Rectangle portrait,
            Rectangle card, float dpiScale, bool exposed, bool savingPower)
        {
            if (disposed || !Enabled || stopping || preparing || fault) return;
            try
            {
                if (!exposed || surface == IntPtr.Zero || !permitted() || !OrbitWindow.DesktopOrHost() ||
                    !screen.Contains(interior) ||
                    !interior.Contains(portrait) || portrait.Width<=0 || portrait.Height<=0 ||
                    !(dpiScale>=.5f && dpiScale<=8)) { Suspend(); return; }
                long now = clock.ElapsedMilliseconds;
                observed = now;
                if (wallpaper != surface || monitor != screen || dpiScale != scale)
                {
                    Refresh();
                    monitor = screen;
                    wallpaper = surface;
                    scale = dpiScale;
                }
                if (work!=interior || actor!=portrait || chat!=card)
                {
                    Suspend();
                    motion = null;
                    work=interior; actor=portrait; chat=card;
                }
                if (Active && !Healthy) { Fail("壁纸层发生变化，已退出环绕。"); return; }
                if (Active && !lease.SelectionClear()) { Fail("请先在原桌面处理已选项目，再开启环绕。"); return; }
                if (Active && !ControlsIntact()) { Suspend(); return; }
                if (!Active && catalog!=null && now-loaded>30000) Refresh();
                if (!Load(Math.Min(512,(int)Math.Ceiling(sizeDip*scale)),now)) return;
                if (motion==null)
                {
                    int count = catalog.Items.Count;
                    var layout=DriftLayout.Create(work,actor,chat,scale,sizeDip,
                        catalog.Items.Select(i=>i.Id).ToArray(),style);
                    if (layout==null) { Fail("空间不足，已保留 Windows 原桌面。"); return; }
                    motion=new DriftMotion(layout,count,seconds,now);
                }
                powerSave=savingPower;
                motion.Paused=paused || powerSave || reduceMotion;
                if (!Active)
                {
                    if (!permitted() || !OrbitWindow.DesktopOrHost()) return;
                    if (!Acquire(surface,screen))
                    {
                        if (!fault && Enabled) Fail("请先取消桌面选择并确认内屏无遮挡。已退出漂浮。");
                        return;
                    }
                    CreateWindows();
                    Paint(now);
                    if (!ControlsIntact()) { Fail("图标控件位置异常，已退出环绕。"); return; }
                    animation.Start();
                }
                animation.Interval=motion.Paused ? 90 : 32;
            }
            catch (Exception) { Fail("本次桌面读取或布置未完成，已退出环绕。"); }
        }

        void CreateWindows()
        {
            pointer=OrbitWindow.CreatePointer(scale);
            bar=new OrbitWindow(DriftMotion.Controls,pointer,Receive);
            plate=new OrbitWindow(DriftMotion.None,IntPtr.Zero,null);
        }

        bool ControlsIntact()
        {
            if (bar==null || !bar.Intact()) return false;
            foreach (var tile in tiles.Values) if (!tile.Intact()) return false;
            return true;
        }

        void Tick(object sender,EventArgs e)
        {
            if (stopping || !Active || painting) return;
            try
            {
                long now = clock.ElapsedMilliseconds;
                if (!lease.Live) { Enabled=false; Suspend(); return; }
                if (now-observed>380) { Suspend(); return; }
                if (motion.Busy) return;
                OrbitWindow hot;
                if (motion.Hover!=DriftMotion.None)
                {
                    hot = motion.Hover==DriftMotion.Controls ? bar :
                        tiles.ContainsKey(motion.Hover) ? tiles[motion.Hover] : null;
                    if (hot==null || !hot.UnderPointer()) Leave(motion.Hover,now);
                }
                Paint(now);
            }
            catch (Exception) { Fail("图标层不可用，已退出环绕。"); }
        }

        void Look(int index, Rectangle box)
        {
            if (reduceMotion) index=-1;
            if (looking==index) return;
            looking=index;
            if (index<0 || reduceMotion) gaze(double.NaN,double.NaN);
            else gaze((box.Left+box.Width*.5-monitor.Left)/monitor.Width,
                      (box.Top+box.Height*.5-monitor.Top)/monitor.Height);
        }

        void Paint(long now)
        {
            if (painting || stopping) return;
            painting=true;
            try
            {
                motion.Advance(now,powerSave || reduceMotion);
                DriftSlot[] slots=motion.Slots();
                int target=motion.Attention;
                bool readyForLook=motion.ReadyToLook(now);
                if (slots!=lastFrame || lastTarget!=target || lastPress!=motion.Pressed ||
                    lastPart!=part || lastReady!=readyForLook || lastPaused!=motion.Paused)
                    settled=now+550;
                else if (now>=settled) return;
                if (lastFrame!=null && slots[0].Index!=lastFrame[0].Index)
                {
                    foreach (var retired in tiles.Values) retired.Dispose();
                    tiles.Clear();
                }
                lastFrame=slots; lastTarget=target; lastPress=motion.Pressed;
                lastPart=part; lastReady=readyForLook; lastPaused=motion.Paused;
                Rectangle focus=Rectangle.Empty;
                foreach (var slot in slots)
                {
                    int i=slot.Index;
                    OrbitWindow tile;
                    if (!tiles.TryGetValue(i,out tile)) tiles.Add(i,tile=new OrbitWindow(i,pointer,Receive));
                    const byte alpha=255;
                    bool down=motion.Pressed==i;
                    int glow=(int)Math.Round(motion.Heat(i)*16);
                    tile.Interactive=true;
                    tile.Present(slot.Bounds,glow+"-"+down+"-"+reduceMotion,
                        ()=>DriftArt.Tile(catalog.Items[i],slot.Bounds.Width,glow/16.0,down,reduceMotion),alpha);
                    if (i==target) focus=slot.Bounds;
                }
                var pager=motion.Layout.Pager;
                bar.Interactive=true;
                bar.Present(pager,DriftBar.Counter(motion)+"-"+part+"-"+motion.Paused+"-"+(motion.Focus>=0),
                    ()=>DriftBar.Bar(motion,part),255);
                if (readyForLook && !focus.IsEmpty)
                {
                    string text=catalog.Items[target].Label;
                    if (labelFrame!=slots || labelled!=target)
                    {
                        caption=DriftLabels.Place(work,actor,chat,pager,slots,target,scale,text);
                        labelFrame=slots;
                        labelled=target;
                    }
                    var area=caption;
                    if (!area.IsEmpty)
                    {
                        byte fade=(byte)Math.Max(1,Math.Round(255*motion.Heat(target)));
                        plate.Present(area,target+"-"+fade,()=>DriftArt.Nameplate(area.Size,text),fade);
                    }
                    else plate.Hide();
                    Look(target,focus);
                }
                else { plate.Hide(); Look(-1,Rectangle.Empty); }
            }
            finally { painting=false; }
        }

        void Leave(int index,long now)
        {
            if (index==DriftMotion.Controls) part=downPart=-1;
            motion.Leave(index,now);
        }

        void Receive(OrbitWindow tile,int message,Point p,bool hardware)
        {
            if (stopping || !Active || disposed || motion==null || motion.Busy) return;
            try
            {
                long now=clock.ElapsedMilliseconds;
                int index=tile.Index;
                if (message==0x2a3) { Leave(index,now); return; }
                if (!lease.Live) { Enabled=false; Suspend(); return; }
                if (now-observed>380) { Suspend(); return; }
                if (!Current(tile)) { motion.CancelPress(); return; }
                motion.Enter(index,now);
                if (tile==bar) part=OrbitVisual.Part(tile.Box,p);
                if (message==0x200) return;
                bool trusted=hardware && Authorized(tile);
                if (!Active || !Current(tile)) return;
                now=clock.ElapsedMilliseconds;
                if (message==0x201)
                {
                    motion.Down(index,tile.Box,p,trusted,now);
                    downPart=part;
                }
                else if (message==0x202 && motion.Up(index,tile.Box,p,trusted,now,SystemInformation.DragSize))
                {
                    if (tile==bar)
                    {
                        if (part!=downPart) return;
                        if (part==4) { Disable(); return; }
                        if (part==0 || part==2) motion.Step(part==0 ? -1 : 1,now);
                        else if (part==1) Refresh();
                        else if (part==3)
                        {
                            paused=motion.Focus<0 && !paused;
                            motion.Select(-1,now);
                            motion.Paused=paused || powerSave || reduceMotion;
                        }
                    }
                    else OpenFromClick(tile);
                }
            }
            catch (Exception) { Fail("无法核实本次操作，已退出环绕。"); }
        }

        bool Current(OrbitWindow tile)
        {
            OrbitWindow actual;
            return tile==bar || (tiles.TryGetValue(tile.Index,out actual) && actual==tile);
        }

        bool Authorized(OrbitWindow tile)
        {
            var grant=lease;
            if (!Enabled || disposed || grant==null || stopping || fault) return false;
            if (!permitted() || !grant.Check(true) || !grant.SelectionClear() ||
                clock.ElapsedMilliseconds-observed>380)
            {
                if (grant==lease) { Enabled=false; Suspend(); }
                return false;
            }
            return permitted() && grant==lease && grant.Live && Current(tile) &&
                tile.UnderPointer() && OrbitWindow.DesktopOrHost();
        }

        void OpenFromClick(OrbitWindow tile)
        {
            // COM may pump messages. Never carry authorization to a replacement
            // view, a different tile, a moved pointer, or an expired host poll.
            var source=catalog;
            var state=motion;
            var grant=lease;
            long at=clock.ElapsedMilliseconds;
            state.Busy=true;
            try
            {
                string id=source.Items[tile.Index].Id;
                bool sent=source.Open(id,tile.Handle,()=>source==catalog && state==motion && grant==lease &&
                    clock.ElapsedMilliseconds-at<1800 && Authorized(tile));
                if (!sent && Enabled && source==catalog)
                    notice("无法核对或打开该项目。请刷新图标，或切回原桌面。");
            }
            finally { state.Busy=false; }
        }
    }
}

// Source: desktop-orbit/orbit-v3/HostCover.cs
namespace Amadeus.OrbitV2
{
    using System;
    using System.Drawing;
    using Amadeus.OrbitV3;

    // Compile beside the host's recovery-patched OrbitV2.g.cs. The old,
    // unpatched WallpaperLease deliberately cannot satisfy this bridge.
    internal sealed partial class WallpaperLease
    {
        internal static IDriftCover PrepareDrift(IntPtr hwnd,Rectangle screen)
        {
            if (EmergencyDetach==null || hwnd==IntPtr.Zero) return null;
            return new HostCover(hwnd,screen,EmergencyDetach);
        }

        sealed class HostCover : IDriftCover
        {
            readonly IntPtr hwnd;
            readonly Rectangle bounds;
            readonly Action<IntPtr> emergency;
            WallpaperLease current;
            bool attempted,returned;
            internal HostCover(IntPtr handle,Rectangle screen,Action<IntPtr> callback)
            {
                hwnd=handle; bounds=screen; emergency=callback;
            }
            public bool ConfirmOutput()
            {
                // The acquisition path performs both a pre- and post-raise
                // path check. Later clicks must always force a fresh probe.
                return emergency==EmergencyDetach && (!attempted ||
                    (current!=null && current.ConfirmInput()));
            }
            public bool Raise()
            {
                if (attempted || emergency!=EmergencyDetach) return false;
                attempted=true;
                current=TryAcquire(hwnd,bounds);
                returned=true;
                return current!=null;
            }
            public bool Intact() { return current!=null && current.Healthy; }
            public bool SelectionClear() { return current!=null && current.SelectionClear(); }
            public bool ContainsWindow(IntPtr window) { return current!=null && current.ContainsWindow(window); }

            public bool Restore()
            {
                // A rejected TryAcquire releases any partial raise itself.
                if (current==null) return !attempted || returned;
                current.Dispose();
                return current.released && !current.faulted && current.Lowered();
            }
            public bool Retire()
            {
                // Fault() normally notified the owning UI before reaching us.
                // Do not equate a queued detach request with a visible desktop.
                if (current==null || !current.faulted) emergency(hwnd);
                return current!=null && (current.Lowered() || current.Hidden());
            }
        }
    }
}
namespace Amadeus.OrbitV3
{
    using System;
    using System.Drawing;
    using Amadeus.OrbitV3;

    internal sealed partial class DriftTheme
    {
        internal DriftTheme(Func<bool> allowed,Action<double,double> look,Action<string> message)
            : this(allowed,look,message,Amadeus.OrbitV2.WallpaperLease.PrepareDrift) { }
    }
}
// </orbit-v3-generated>
