using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Amadeus.OrbitV2;

namespace Amadeus.OrbitV3
{
    // Offscreen synthetic artwork only. No screen capture, desktop calls or installed app enumeration.
    internal static class ArtChecks
    {
        static void Check(bool passed, string message)
        {
            if (!passed) throw new InvalidOperationException("DriftArt: " + message);
        }

        static int[] Pixels(Bitmap image)
        {
            Check(image.PixelFormat == PixelFormat.Format32bppPArgb, "layered window format");
            var pixels = new int[image.Width * image.Height];
            var data = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, image.PixelFormat);
            try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
            finally { image.UnlockBits(data); }
            foreach (int value in pixels)
            {
                int a = (int)((uint)value >> 24);
                Check(((value >> 16)&255) <= a && ((value >> 8)&255) <= a && (value & 255) <= a,
                    "premultiplied RGB");
            }
            return pixels;
        }

        static Rectangle RedBounds(int[] pixels, int side)
        {
            int x1 = side, y1 = side, x2 = -1, y2 = -1;
            for (int i = 0; i < pixels.Length; i++)
            {
                int color = pixels[i];
                if (((color>>16)&255) < 160 || ((color>>8)&255) > 40) continue;
                x1 = Math.Min(x1,i%side); x2 = Math.Max(x2,i%side);
                y1 = Math.Min(y1,i/side); y2 = Math.Max(y2,i/side);
            }
            return Rectangle.FromLTRB(x1,y1,x2+1,y2+1);
        }

        static void TileChecks(int side)
        {
            using (var icon = new Bitmap(130,90))
            {
                using (var g = Graphics.FromImage(icon)) g.FillRectangle(Brushes.Red,30,15,70,35);
                var entry = new OrbitEntry("fixture","fixture",icon);
                using (var idle = DriftArt.Tile(entry, side, 0, false))
                using (var mid = DriftArt.Tile(entry, side, .5, false))
                using (var hot = DriftArt.Tile(entry, side, 1, false))
                using (var down = DriftArt.Tile(entry, side, 1, true))
                {
                    var cold = Pixels(idle); var warm = Pixels(mid);
                    var raised = Pixels(hot); var press = Pixels(down);
                    var ink = RedBounds(cold,side); var up = RedBounds(raised,side);
                    var pressed = RedBounds(press,side);
                    Check(idle.Size == new Size(side,side) && cold[0] == 0 && cold[cold.Length-1] == 0,
                        "fixed dimensions with clear corners");
                    Check(Math.Abs(ink.Width - 58*side/68.0) <= 1.5 &&
                        Math.Abs(ink.Height - ink.Width*.5) <= 1.5, "full size and original aspect");
                    Check(Math.Abs(up.Width-ink.Width) <= 1 && Math.Abs(pressed.Width-ink.Width) <= 1 &&
                        Math.Abs(up.Height-ink.Height) <= 1 && Math.Abs(pressed.Height-ink.Height) <= 1,
                        "hover and press preserve size");
                    Check(up.Top <= ink.Top && pressed.Bottom >= up.Bottom &&
                        ink.Top-up.Top <= Math.Ceiling(1.5*side/68.0), "contained lift");
                    int sample = side/2 + side*(side/7);
                    Check((uint)cold[sample] < (uint)warm[sample] && (uint)warm[sample] < (uint)raised[sample],
                        "progressively lit glass");
                    for (int i = 0; i < cold.Length; ++i)
                        Check((cold[i]==0)==(warm[i]==0) && (cold[i]==0)==(raised[i]==0) &&
                            (cold[i]==0)==(press[i]==0), "identical hit footprint");
                }
                Check(icon.GetPixel(31,16).ToArgb()==Color.Red.ToArgb(), "source artwork retained");
            }
        }

        static void LabelChecks(int scale)
        {
            var size = new Size(156*scale,30*scale);
            using (var plate = DriftArt.Nameplate(size, "月报 · 资料整理"))
            using (var longName = DriftArt.Nameplate(size, "A very long quarterly report with a suffix.pdf"))
            using (var another = DriftArt.Nameplate(size, "A very long quarterly report with a suffix.png"))
            using (var blank = DriftArt.Nameplate(size, ""))
            {
                var a = Pixels(plate); var b = Pixels(longName); var c = Pixels(another);
                var d = Pixels(blank);
                int letters = 0, extension = 0;
                Check(plate.Size == size && a[0] == 0 && a[a.Length-1] == 0, "tag bounds");
                for (int i = 0; i < a.Length; i++)
                {
                    if (a[i] != d[i] && (a[i]&255) > 190) letters++;
                    if (b[i] != c[i] && i%size.Width > size.Width/2) extension++;
                }
                Check(letters > 25*scale && extension > 10*scale, "readable label and preserved extension");
            }
        }

        internal static void Run()
        {
            foreach (int size in new[] {64,68,85,102,136,204}) TileChecks(size);
            using (var hollow = new Bitmap(128,128))
            {
                using (var g = Graphics.FromImage(hollow))
                using (var pen = new Pen(Color.FromArgb(255,34,121,241),20))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawEllipse(pen,15,15,98,98);
                }
                var item = new OrbitEntry("ring","ring",hollow);
                using (var tile = DriftArt.Tile(item,136,Double.NaN,false))
                    Check(tile.GetPixel(68,68).A > 0 && tile.GetPixel(68,68).A < 44, "hollow icon hit area");
            }
            LabelChecks(1);
            LabelChecks(2);
        }
    }
}
