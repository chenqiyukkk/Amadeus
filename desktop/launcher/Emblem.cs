using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace Amadeus.Design
{
    // Original monogram. All geometry is in a 256-unit square. At small sizes
    // remove the secondary highlight, thicken the stems and enlarge the gold point.
    public static class Emblem
    {
        static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };

        static GraphicsPath Tile()
        {
            var path = new GraphicsPath();
            path.AddArc(5, 5, 116, 116, 180, 90);
            path.AddArc(135, 5, 116, 116, 270, 90);
            path.AddArc(135, 135, 116, 116, 0, 90);
            path.AddArc(5, 135, 116, 116, 90, 90);
            path.CloseFigure();
            return path;
        }

        static Bitmap Paint(int size)
        {
            bool compact = size <= 24;
            int resolution = size < 64 ? size * 12 : size * 4;
            using (var source = new Bitmap(resolution, resolution, PixelFormat.Format32bppArgb)) {
                using (var g = Graphics.FromImage(source))
                using (var tile = Tile()) {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.ScaleTransform(resolution / 256f, resolution / 256f);
                    using (var baseColor = new LinearGradientBrush(new Point(46, 0), new Point(198, 256),
                        Color.FromArgb(46, 87, 175), Color.FromArgb(8, 19, 54))) {
                        baseColor.InterpolationColors = new ColorBlend {
                            Positions = new float[] { 0, .54f, 1 },
                            Colors = new Color[] { Color.FromArgb(42, 97, 188), Color.FromArgb(21, 48, 110), Color.FromArgb(7, 19, 52) }
                        };
                        g.FillPath(baseColor, tile);
                    }
                    if (!compact) {
                        using (var pen = new Pen(Color.FromArgb(90, 179, 232, 255), 2f)) g.DrawPath(pen, tile);
                        g.SetClip(tile);
                        using (var arc = new Pen(Color.FromArgb(43, 123, 193, 251), 1.8f)) {
                            g.DrawArc(arc, -20, -56, 304, 280, 25, 135);
                            g.DrawArc(arc, -42, -44, 322, 282, 39, 99);
                        }
                        g.ResetClip();
                    }
                    var start = new PointF(59, 194);
                    var peak = new PointF(126, 59);
                    var end = new PointF(195, 194);
                    using (var sky = new LinearGradientBrush(new Point(115, 39), new Point(208, 216),
                        Color.FromArgb(238, 251, 255), Color.FromArgb(67, 214, 248)))
                    using (var right = new Pen(sky, compact ? 35 : 31))
                    using (var left = new Pen(Color.FromArgb(250, 253, 255), compact ? 35 : 31)) {
                        right.StartCap = right.EndCap = left.StartCap = left.EndCap = LineCap.Round;
                        g.DrawLine(right, peak, end);
                        g.DrawLine(left, start, peak);
                    }
                    // The floating point crosses the stroke like a small satellite.
                    int d = compact ? 36 : 30;
                    using (var track = new Pen(Color.FromArgb(251, 253, 255), compact ? 16 : 12)) {
                        track.StartCap = track.EndCap = LineCap.Round;
                        g.DrawBezier(track, 56, 194, 46, 169, 89, 149, 129, 146);
                    }
                    using (var dot = new SolidBrush(Color.FromArgb(255, 190, 91)))
                        g.FillEllipse(dot, 129 - d / 2, 146 - d / 2, d, d);
                }
                var icon = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(icon)) {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(source, new Rectangle(0, 0, size, size));
                }
                return icon;
            }
        }

        static byte[] Encode(Bitmap image)
        {
            int size = image.Width;
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream)) {
                if (size >= 128) {
                    image.Save(stream, ImageFormat.Png);
                } else {
                    int stride = 4 * size;
                    int maskStride = ((size + 31) / 32) * 4;
                    writer.Write(40); writer.Write(size); writer.Write(2 * size);
                    writer.Write((short)1); writer.Write((short)32); writer.Write(0);
                    writer.Write(size * stride); writer.Write(new byte[16]);
                    var data = image.LockBits(new Rectangle(0, 0, size, size),
                        ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try {
                        var row = new byte[stride];
                        var mask = new byte[maskStride * size];
                        for (int y = 0; y < size; y++) {
                            Marshal.Copy(IntPtr.Add(data.Scan0, (size - 1 - y) * data.Stride), row, 0, stride);
                            writer.Write(row);
                            for (int x = 0; x < size; x++)
                                if (row[4 * x + 3] == 0) mask[y * maskStride + x / 8] |= (byte)(128 >> (x % 8));
                        }
                        writer.Write(mask);
                    } finally { image.UnlockBits(data); }
                }
                return stream.ToArray();
            }
        }

        public static void Save(string path)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream)) {
                writer.Write((short)0); writer.Write((short)1); writer.Write((short)Sizes.Length);
                int offset = 6 + Sizes.Length * 16;
                byte[][] frames = new byte[Sizes.Length][];
                for (int i = 0; i < Sizes.Length; i++) {
                    int n = Sizes[i];
                    using (var bitmap = Paint(n)) frames[i] = Encode(bitmap);
                    writer.Write((byte)(n % 256)); writer.Write((byte)(n % 256)); writer.Write((short)0);
                    writer.Write((short)1); writer.Write((short)32);
                    writer.Write(frames[i].Length); writer.Write(offset);
                    offset += frames[i].Length;
                }
                foreach (var frame in frames) writer.Write(frame);
                File.WriteAllBytes(path, stream.ToArray());
            }
        }
    }
}
