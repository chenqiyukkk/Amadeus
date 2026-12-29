using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Amadeus.OrbitV2
{
    // The production layered windows and the isolated preview use the same paint routines.
    internal static class OrbitVisual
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

        internal static Bitmap Tile(OrbitEntry item, int side, double heat, bool down)
        {
            Bitmap canvas = Canvas(new Size(side,side));
            using (var g = Graphics.FromImage(canvas))
            {
                Prepare(g);
                float h = (float)heat;
                g.ScaleTransform(side / 68f, side / 68f);
                using (var halo = new Pen(Color.FromArgb((int)(58*h), Gold), 5))
                using (var rim = new Pen(Color.FromArgb((int)(90+130*h), Color.White), 1))
                using (var tone = new LinearGradientBrush(new Point(15,0),new Point(52,68),
                    Color.FromArgb((int)(116+70*h),55,78,105),Color.FromArgb((int)(168+40*h),12,22,45)))
                using (var shape = Pill(new RectangleF(3,3,62,62),19))
                {
                    if (h > 0) g.DrawPath(halo,shape);
                    g.FillPath(tone,shape);
                    g.DrawPath(rim,shape);
                }
                // Hover changes the light, not icon dimensions or the hit region.
                using (var accent = new Pen(Color.FromArgb((int)(255*h),Gold), 2.1f))
                {
                    accent.StartCap = accent.EndCap = LineCap.Round;
                    g.DrawArc(accent,3,3,38,38,182,30+46*h);
                    g.DrawArc(accent,27,27,38,38,2,30+46*h);
                }
                using (var attr = new ImageAttributes())
                {
                    attr.SetWrapMode(WrapMode.TileFlipXY);
                    var ink = item.Ink;
                    float fit = (down ? 53 : 56) / (float)Math.Max(1,Math.Max(ink.Width,ink.Height));
                    int w=(int)Math.Round(fit*ink.Width), hgt=(int)Math.Round(fit*ink.Height);
                    g.DrawImage(item.Icon,new Rectangle((68-w)/2,(68-hgt)/2,w,hgt),
                        ink.X,ink.Y,ink.Width,ink.Height,GraphicsUnit.Pixel,attr);
                }
            }
            return canvas;
        }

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

        internal static int Part(Rectangle bar, Point p)
        {
            if (!bar.Contains(p)) return -1;
            double x = 156.0 * (p.X-bar.Left) / bar.Width;
            return x < 25 ? 0 : x < 56 ? 1 : x < 80 ? 2 : x < 104 ? 3 : 4;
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

        internal static string Counter(OrbitMotion motion)
        {
            bool item = motion.Paused || motion.Focus >= 0 || motion.Layout.PageCount == 1;
            if (!item) return (motion.Page+1) + "/" + motion.Layout.PageCount;
            int selected = motion.Attention;
            return selected >= 0 ? (selected+1) + "/" + motion.Total : motion.Total + " 项";
        }

        internal static Bitmap Bar(OrbitMotion motion, int hot)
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

        internal static Rectangle Caption(Rectangle work, Rectangle actor, Rectangle chat,
            Rectangle pager, OrbitSlot[] slots, int index, float scale, string label)
        {
            Rectangle box = Rectangle.Empty;
            foreach (var slot in slots) if (slot.Index == index) box = slot.Bounds;
            if (box.IsEmpty) return box;
            int h = (int)Math.Ceiling(30*scale), gap = (int)Math.Ceiling(6*scale);
            int ideal = (int)Math.Ceiling(Math.Min(306,Math.Max(88,label.Length*13+30))*scale);
            int x = box.Left+box.Width/2, y = box.Top+box.Height/2;
            foreach (int w in new[] { ideal, Math.Min(ideal,(int)(110*scale)) })
            {
                int l = Math.Max(work.Left, Math.Min(x-w/2,work.Right-w));
                foreach (var b in new[] {
                    new Rectangle(l,box.Bottom+gap,w,h), new Rectangle(l,box.Top-gap-h,w,h),
                    new Rectangle(box.Right+gap,y-h/2,w,h), new Rectangle(box.Left-gap-w,y-h/2,w,h),
                    new Rectangle(pager.Left,pager.Top-gap-h,w,h),new Rectangle(pager.Left,pager.Bottom+gap,w,h) })
                {
                    if (!work.Contains(b) || b.IntersectsWith(actor) || b.IntersectsWith(chat) ||
                        b.IntersectsWith(pager)) continue;
                    bool clear = true;
                    foreach (var slot in slots) if (b.IntersectsWith(slot.Bounds)) { clear = false; break; }
                    if (clear) return b;
                }
            }
            return Rectangle.Empty;
        }

        internal static Bitmap Nameplate(Size size, string label)
        {
            Bitmap canvas = Canvas(size);
            using (var g = Graphics.FromImage(canvas))
            {
                Prepare(g);
                float k = size.Height / 30f, w = size.Width / k;
                g.ScaleTransform(k,k);
                Glass(g,w,30);
                using (var b = new SolidBrush(Gold)) g.FillEllipse(b,10,13,4,4);
                Text(g,label,12,new RectangleF(16,0,w-25,30),Color.White);
            }
            return canvas;
        }

        internal static Bitmap Pointer(float scale)
        {
            int side = (int)Math.Round(32 * scale);
            var b = Canvas(new Size(side,side));
            using (var g = Graphics.FromImage(b))
            using (var dark = new Pen(Color.FromArgb(16,34,57),2.8f))
            using (var line = new Pen(Color.White,1.2f))
            using (var light = new SolidBrush(Gold))
            {
                Prepare(g);
                g.ScaleTransform(side/32f,side/32f);
                var arrow = new[]{new Point(3,3),new Point(22,14),new Point(13,16),new Point(8,24)};
                dark.LineJoin = line.LineJoin = LineJoin.Round;
                g.DrawPolygon(dark,arrow);
                g.FillPolygon(light,arrow);
                g.DrawPolygon(line,arrow);
                g.DrawArc(dark,11,9,16,16,18,58);
                line.Color = Ice;
                g.DrawArc(line,11,9,16,16,18,58);
            }
            return b;
        }
    }
}
