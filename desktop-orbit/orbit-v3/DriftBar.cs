using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Amadeus.OrbitV3
{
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
