using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using Amadeus.OrbitV2;

namespace Amadeus.OrbitV3
{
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
