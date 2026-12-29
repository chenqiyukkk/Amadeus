using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Amadeus.OrbitV3
{
    // Synthetic artwork for the offline examples. All coordinates use a 128-unit artboard.
    internal static class ExampleIcons
    {
        static readonly string[] Names = {
            "文件", "日历", "指南针", "信息", "设置", "手记", "天气", "计算器", "相机",
            "邮件", "相册", "时钟", "终端", "图表", "地图", "废纸篓", "代码", "声纹"
        };
        static readonly int[] Top = {
            0x45cdff, 0xfffefe, 0x215a99, 0x77f199, 0xecf4ff, 0xffda51,
            0x1577f6, 0x444c61, 0xe7edf6, 0x45c6ff, 0xff9180, 0xfffffe,
            0x363a56, 0x293e85, 0x8fdf95, 0xecf8ff, 0x9174ff, 0xff8064
        };
        static readonly int[] Bottom = {
            0x1267df, 0xdfe6f2, 0x0d193c, 0x00ac78, 0x94a7c4, 0xf68a16,
            0x67cef9, 0x121726, 0x8395b1, 0x2455ea, 0xbc46a5, 0xdde5f0,
            0x070f22, 0x111840, 0x47ba89, 0xa2c4e1, 0x4d28cb, 0xcc156e
        };

        static int Pick(int index) { return (index % Names.Length + Names.Length) % Names.Length; }
        internal static string Label(int index) { return Names[Pick(index)]; }

        internal static Bitmap Draw(int index, int side)
        {
            if (side < 1 || side > 2048) throw new ArgumentOutOfRangeException("side");
            int source = Math.Max(320, side);
            using (var art = new Bitmap(source, source, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(art))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.ScaleTransform(source / 128f, source / 128f);
                new Painter(g).Paint(Pick(index));
                var result = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
                using (var scaled = Graphics.FromImage(result))
                using (var edges = new ImageAttributes())
                {
                    scaled.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    scaled.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    edges.SetWrapMode(WrapMode.TileFlipXY);
                    scaled.DrawImage(art, new Rectangle(0, 0, side, side), 0, 0, source, source,
                        GraphicsUnit.Pixel, edges);
                }
                return result;
            }
        }

        sealed class Painter
        {
            const int White = 0xffffff, Navy = 0x152342;
            readonly Graphics g;
            internal Painter(Graphics canvas) { g = canvas; }

            static Color Hue(int rgb, int alpha = 255)
            {
                return Color.FromArgb(alpha, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
            }

            static PointF[] Points(params float[] xy)
            {
                var p = new PointF[xy.Length / 2];
                for (int i = 0; i < p.Length; ++i) p[i] = new PointF(xy[2*i], xy[2*i+1]);
                return p;
            }

            // The corner approaches the horizontal and vertical sides gradually.
            static GraphicsPath Round(float x, float y, float w, float h, float radius)
            {
                float r = Math.Min(radius, Math.Min(w, h) / 2), k = r * .31f;
                float a = x + w, b = y + h;
                var path = new GraphicsPath();
                path.AddBezier(x+r,y, x+k,y, x,y+k, x,y+r);
                path.AddBezier(x,b-r, x,b-k, x+k,b, x+r,b);
                path.AddBezier(a-r,b, a-k,b, a,b-k, a,b-r);
                path.AddBezier(a,y+r, a,y+k, a-k,y, a-r,y);
                path.CloseFigure();
                return path;
            }

            void Outline(GraphicsPath path, int color, float width, int alpha)
            {
                using (var pen = new Pen(Hue(color,alpha),width) { LineJoin = LineJoin.Round })
                    g.DrawPath(pen,path);
            }

            void Fill(GraphicsPath path, int top, int bottom, bool lift = false)
            {
                if (lift)
                {
                    var state = g.Save();
                    g.TranslateTransform(0,2.6f);
                    using (var shadow = new SolidBrush(Hue(0x071d46,65))) g.FillPath(shadow,path);
                    for (int i = 3; i > 0; --i) Outline(path,0x071d46,2*i,10);
                    g.Restore(state);
                }
                var b = path.GetBounds();
                using (var brush = new LinearGradientBrush(new PointF(0,b.Top-1),new PointF(0,b.Bottom+1),
                    Hue(top), Hue(bottom))) g.FillPath(brush,path);
            }

            void Box(float x, float y, float w, float h, float r, int top, int bottom, bool lift = false)
            {
                using (var p = Round(x,y,w,h,r)) Fill(p,top,bottom,lift);
            }

            void Disc(float x, float y, float r, int top, int bottom, bool lift = false)
            {
                using (var p = new GraphicsPath())
                {
                    p.AddEllipse(x-r,y-r,2*r,2*r);
                    Fill(p,top,bottom,lift);
                }
            }

            void Poly(int top, int bottom, params float[] xy)
            {
                using (var p = new GraphicsPath()) { p.AddPolygon(Points(xy)); Fill(p,top,bottom); }
            }

            void Line(int color, float width, params float[] xy)
            {
                using (var pen = new Pen(Hue(color),width))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen,Points(xy));
                }
            }

            void Numerals(string text, float x, float y, float height, int color)
            {
                using (var path = new GraphicsPath())
                using (var transform = new Matrix())
                using (var family = FontFamily.GenericSansSerif)
                using (var format = StringFormat.GenericTypographic)
                {
                    path.AddString(text,family,(int)FontStyle.Bold,100,PointF.Empty,format);
                    var b = path.GetBounds();
                    float s = height / b.Height;
                    transform.Translate(x,y);
                    transform.Scale(s,s);
                    transform.Translate(-b.Left-b.Width/2,-b.Top-b.Height/2);
                    path.Transform(transform);
                    Fill(path,color,color);
                }
            }

            internal void Paint(int index)
            {
                using (var tile = Round(3,2,122,122,38))
                {
                    Fill(tile,Top[index],Bottom[index],true);
                    var state = g.Save();
                    g.SetClip(tile);
                    switch (index)
                    {
                        case 0: Folder(); break;
                        case 1: Calendar(); break;
                        case 2: Compass(); break;
                        case 3: Messages(); break;
                        case 4: Gear(); break;
                        case 5: Notebook(); break;
                        case 6: Weather(); break;
                        case 7: Calculator(); break;
                        case 8: Camera(); break;
                        case 9: Mail(); break;
                        case 10: Photos(); break;
                        case 11: Clock(); break;
                        case 12: Terminal(); break;
                        case 13: Chart(); break;
                        case 14: Map(); break;
                        case 15: Bin(); break;
                        case 16: Code(); break;
                        default: Wave(); break;
                    }
                    using (var light = new LinearGradientBrush(new Point(0,0),new Point(0,64),
                        Hue(White,48),Hue(White,0))) g.FillEllipse(light,-24,-58,176,112);
                    Outline(tile,White,3,92);
                    g.Restore(state);
                    Outline(tile,0x13223d,.8f,50);
                }
            }

            void Folder()
            {
                Box(17,26,44,34,9,0xdafaff,0x6fcdff);
                Box(17,35,94,65,10,0x93e0ff,0x1d6ad7);
                Box(25,42,78,41,6,White,0xcfeaff);
                Line(0x99cfed,3,34,49,94,49);
                using (var flap = new GraphicsPath())
                {
                    flap.AddBezier(14,63,13,57,17,54,23,54);
                    flap.AddBezier(105,54,111,54,115,57,114,63);
                    flap.AddBezier(110,92,109,98,106,101,99,101);
                    flap.AddBezier(29,101,22,101,19,98,18,92);
                    flap.CloseFigure();
                    Fill(flap,0x88e7ff,0x38a0fa,true);
                    Outline(flap,White,1.8f,146);
                }
            }

            void Calendar()
            {
                Box(-2,-3,132,40,4,0xff6955,0xe82c45);
                for (int x=31;x<110;x+=66)
                {
                    Disc(x,21,6,0xa4273d,0xbd3743);
                    Line(White,6,x,10,x,21);
                }
                Numerals("26",64,76,52,Navy);
                Line(0xd5dbe6,2,26,113,102,113);
            }

            void Ticks(int count, float radius, int major, int minor)
            {
                var saved = g.Save();
                g.TranslateTransform(64,63);
                for (int i=0;i<count;++i)
                {
                    bool longMark = i % (count/12) == 0;
                    Line(longMark ? major : minor,longMark ? 3.2f : 1.5f,
                        0,-radius,0,-radius+(longMark ? 5 : 2));
                    g.RotateTransform(360f/count);
                }
                g.Restore(saved);
            }

            void Compass()
            {
                Disc(64,63,51,White,0xa2c6de,true);
                Disc(64,63,46,0x1160a8,0x32b7e9);
                Ticks(36,41,White,0xa3e3fa);
                var state = g.Save();
                g.TranslateTransform(64,63);
                g.RotateTransform(33);
                Poly(0xff3857,0xf75347,0,-44,-12,0,12,0);
                Poly(0xff8863,0xff8e83,0,-44,0,0,12,0);
                Poly(White,0xc8e9ff,0,44,-12,0,12,0);
                Poly(0xafd4ef,0xa5d6fc,0,44,0,0,12,0);
                g.Restore(state);
                Disc(64,63,7,0x184f8e,0x0d335d);
                Disc(64,63,4,White,0xc8e6f8);
            }

            void Messages()
            {
                Poly(0x087d75,0x057773,27,62,22,87,51,72);
                Box(15,24,81,57,27,0x23bb9e,0x087d75,true);
                Box(34,43,79,55,27,White,0xe6fff8,true);
                Poly(0xeafffa,0xe6fff8,85,94,106,107,100,85);
                for (int x=57;x<=89;x+=16) Disc(x,70,4.5f,0x14bc94,0x06a782);
            }

            void Gear()
            {
                Disc(64,63,52,0x586983,0x39435b,true);
                Disc(64,63,47,0x1d304a,0x71839d);
                using (var cog = new GraphicsPath(FillMode.Alternate))
                {
                    var teeth = new PointF[36];
                    for (int i=0;i<teeth.Length;++i)
                    {
                        double a = (i-.5)*Math.PI/18;
                        float r = (i%4 < 2) ? 44 : 34;
                        teeth[i] = new PointF(64+(float)Math.Cos(a)*r,63+(float)Math.Sin(a)*r);
                    }
                    cog.AddPolygon(teeth);
                    cog.AddEllipse(43,42,42,42);
                    Fill(cog,White,0xaec5df,true);
                    Outline(cog,White,1.5f,145);
                }
                Disc(64,63,14,0x99b1ce,White);
                Disc(64,63,9,0x182940,0x476181);
            }

            void Notebook()
            {
                Box(27,17,78,92,11,0xe8ad4b,0xc16b21,true);
                Box(25,15,80,90,10,White,0xfff8dc);
                for (int y=42;y<92;y+=15) Line(0xbcd4eb,2.7f,41,y,91,y);
                for (int y=30;y<98;y+=16)
                {
                    Disc(31,y,4,0x744432,0xb77d35);
                    Line(0x554035,4.5f,20,y,31,y);
                }
                Poly(0xff7362,0xe23754,77,15,94,15,94,54,85.5f,47,77,54);
            }

            void Weather()
            {
                Disc(81,45,25,0xfff476,0xffab21,true);
                using (var clouds = new GraphicsPath())
                {
                    clouds.AddBezier(35,99,9,99,9,62,32,60);
                    clouds.AddBezier(32,60,37,31,75,29,83,58);
                    clouds.AddBezier(83,58,115,55,121,99,92,99);
                    clouds.CloseFigure();
                    Fill(clouds,White,0xd0edff,true);
                }
            }

            void Calculator()
            {
                Box(18,15,92,28,8,0x101929,0x242c39);
                Numerals("42",88,29,15,0xcbf7ff);
                for (int y=0;y<3;++y)
                    for (int x=0;x<3;++x)
                        Box(18+x*32,49+y*21,27,17,7,x==2 ? 0xffbe54 : 0xf4f8ff,
                            x==2 ? 0xf68323 : 0xb6c8dc,true);
                Line(White,2.8f,90,57,101,57);
                Line(White,2.8f,95.5f,52,95.5f,62);
                Line(White,2.8f,90,78,101,78);
                Line(White,2.5f,90,97,101,97);
                Line(White,2.5f,90,102,101,102);
            }

            void Camera()
            {
                Line(0x65728b,5,18,18,33,18);
                Disc(105,19,5,0xff6c67,0xc8324b);
                Disc(64,65,46,0x445371,0x0f1427,true);
                Disc(64,65,40,0x0d1526,0x656e82);
                Disc(64,65,35,0x42557a,0x0b1024);
                Disc(64,65,30,0x15224a,0x5275d4);
                Disc(64,65,23,0x36256e,0x174e94);
                Disc(64,65,17,0x040e26,0x0d1234);
                Disc(52,51,7,0xc8fcff,0x60d3ff);
                Disc(75,79,4,0xdaabff,0x6d64ed);
                Disc(65,47,2.8f,White,0x89edff);
            }

            void Mail()
            {
                Box(16,28,96,70,11,White,0xc1dfff,true);
                Poly(0xafd1f6,White,21,94,64,55,107,94);
                Line(0x4694ef,4,18,38,59,71,64,73,69,71,110,38);
                Poly(White,0xecf8ff,20,35,108,35,64,70);
            }

            void Photos()
            {
                var state = g.Save();
                g.TranslateTransform(59,59);
                g.RotateTransform(-13);
                Box(-38,-37,76,74,8,0xffebcc,0xf7c7e0,true);
                g.Restore(state);
                state = g.Save();
                g.TranslateTransform(68,66);
                g.RotateTransform(9);
                Box(-39,-40,78,82,8,White,0xffedf1,true);
                Box(-32,-33,64,60,3,0x3b92f6,0xa0ecff);
                Disc(14,-17,8,0xfff99a,0xffbf27);
                Poly(0xa8e35a,0x41a669,-32,6,-14,-12,24,27,-32,27);
                Poly(0x22bfab,0x0b857f,-24,27,18,-3,32,9,32,27);
                g.Restore(state);
            }

            void Clock()
            {
                Disc(64,63,52,0x374867,0x14203a,true);
                Disc(64,63,47,0xf9fbff,White);
                Ticks(60,41,Navy,0x9aaabd);
                Line(Navy,6.5f,64,63,45,49);
                Line(Navy,5,64,63,88,44);
                Line(0xff5044,2.5f,59,55,83,95);
                Disc(64,63,5,0xff7343,0xf0383a);
            }

            void Terminal()
            {
                Box(-2,-2,132,35,3,0x5e687e,0x39465b);
                Disc(23,19,5,0xff8882,0xff5146);
                Disc(39,19,5,0xffef86,0xffb637);
                Disc(55,19,5,0xa0ef92,0x4ccf75);
                Line(0x73ffd4,8.5f,27,49,51,68,27,87);
                Line(0xe2f3ff,7,63,88,95,88);
            }

            void Chart()
            {
                Box(22,75,20,29,6,0x80ecff,0x278bff,true);
                Box(54,58,20,46,6,0x6dffcb,0x18bba8,true);
                Box(86,38,20,66,6,0xffdf79,0xff823f,true);
                Line(White,5,22,57,48,33,65,39,90,17);
                Line(White,5,76,17,90,17,90,30);
            }

            void Map()
            {
                Line(0x46b8fc,29,-7,92,53,102,104,58,142,59);
                Line(White,10,25,-8,59,129);
                Line(White,17,-4,71,135,18);
                Line(0xffcd63,9,-4,71,135,18);
                Line(White,9,82,56,110,133);
                using (var pin = new GraphicsPath())
                {
                    pin.AddBezier(66,97,55,81,38,61,38,48);
                    pin.AddBezier(38,48,38,10,94,10,94,48);
                    pin.AddBezier(94,48,94,61,77,81,66,97);
                    pin.CloseFigure();
                    Fill(pin,0xff6954,0xcb184f,true);
                    Outline(pin,White,3.5f,244);
                }
                Disc(66,48,11,White,0xffe9e8);
            }

            void Bin()
            {
                using (var body = new GraphicsPath())
                {
                    body.AddBezier(30,42,35,104,37,108,46,108);
                    body.AddBezier(82,108,91,108,93,104,98,42);
                    body.CloseFigure();
                    Fill(body,0x6caef8,0x235ebd,true);
                }
                for (int i=-1;i<=1;i++) Line(0xdbf5ff,5,64+i*17,54,64+i*14,95);
                Box(48,18,32,23,8,0x4187dc,0x255db1);
                Box(55,24,18,10,3,0xe4f6ff,0xbad7ee);
                Box(24,31,80,10,5,0x438ddd,0x1c60b6,true);
            }

            void Code()
            {
                Line(White,8,40,42,19,63,40,84);
                Line(White,8,88,42,109,63,88,84);
                Line(0xffda72,8,74,31,54,95);
            }

            void Wave()
            {
                int[] sizes = { 6,17,30,12,41,24,34,14,6 };
                for (int i=0;i<sizes.Length;++i)
                {
                    int x=20+11*i;
                    Line(White,7,x,63-sizes[i],x,63+sizes[i]);
                }
            }
        }
    }
}
