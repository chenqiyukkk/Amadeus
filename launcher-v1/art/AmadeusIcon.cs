using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

// Original vector artwork. Coordinates are in a 256 x 256 design space.
// The launcher embeds only the resulting ICO, never this build-time code.
internal static class AmadeusIcon
{
    static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };

    static Color Rgb(int rgb) { return Color.FromArgb(255, rgb >> 16, rgb >> 8 & 255, rgb & 255); }

    static GraphicsPath Tile(float inset)
    {
        float a = inset, b = 256-a, r = 78-inset, d = r*.31f;
        var p = new GraphicsPath();
        p.AddLine(a+r,a,b-r,a);
        p.AddBezier(b-r,a,b-d,a,b,a+d,b,a+r);
        p.AddLine(b,a+r,b,b-r);
        p.AddBezier(b,b-r,b,b-d,b-d,b,b-r,b);
        p.AddLine(b-r,b,a+r,b);
        p.AddBezier(a+r,b,a+d,b,a,b-d,a,b-r);
        p.AddLine(a,b-r,a,a+r);
        p.AddBezier(a,a+r,a,a+d,a+d,a,a+r,a);
        p.CloseFigure();
        return p;
    }

    static void Background(Graphics g, int size)
    {
        float inset = size <= 20 ? 0 : size <= 40 ? 4 : 7;
        using (var tile = Tile(inset))
        using (var fill = new LinearGradientBrush(new Point(26,-34), new Point(230,290), Color.White, Color.Black))
        {
            fill.InterpolationColors = new ColorBlend {
                Colors = new[] { Rgb(0x35c3fa), Rgb(0x147df0), Rgb(0x2852d6), Rgb(0x162783) },
                Positions = new[] { 0f, .34f, .66f, 1f }
            };
            g.FillPath(fill, tile);
            if (size < 32) return;
            var state = g.Save();
            g.SetClip(tile);
            using (var gleam = new GraphicsPath())
            using (var polish = new LinearGradientBrush(new Point(36,-30), new Point(203,263),
                Color.FromArgb(58,227,254,255), Color.FromArgb(0,172,232,255)))
            {
                gleam.AddBezier(-1,190,51,113,178,176,263,39);
                gleam.AddLine(263,39,263,-1);
                gleam.AddLine(263,-1,-1,-1);
                gleam.CloseFigure();
                g.FillPath(polish,gleam);
            }
            using (var sheen = new LinearGradientBrush(new Point(128,0), new Point(128,256),
                Color.FromArgb(140,224,255,255), Color.FromArgb(46,15,13,118)))
            using (var edge = new Pen(sheen,3.5f)) g.DrawPath(edge,tile);
            g.Restore(state);
        }
    }

    static GraphicsPath Letter()
    {
        var p = new GraphicsPath();
        p.AddBezier(44,184,40,193,47,202,57,202);
        p.AddBezier(57,202,66,202,71,199,75,190);
        p.AddLine(75,190,126,85);
        p.AddBezier(126,85,127,83,129,83,130,85);
        p.AddLine(130,85,181,190);
        p.AddBezier(181,190,185,199,190,202,199,202);
        p.AddBezier(199,202,209,202,216,193,212,184);
        p.AddLine(212,184,149,57);
        p.AddBezier(149,57,140,39,116,39,107,57);
        p.CloseFigure();
        return p;
    }

    static GraphicsPath Signal()
    {
        var p = new GraphicsPath();
        p.AddBezier(43,173,76,107,151,168,205,107);
        p.AddBezier(205,107,212,100,218,106,214,115);
        p.AddBezier(214,115,184,181,104,145,70,186);
        p.AddBezier(70,186,57,203,33,193,43,173);
        p.CloseFigure();
        return p;
    }

    static void Emblem(Graphics g, int size)
    {
        bool small = size < 32;
        var state = g.Save();
        if (small) { g.TranslateTransform(-10,-10); g.ScaleTransform(1.078125f,1.078125f); }
        using (var letter = Letter())
        using (var wave = Signal())
        using (var face = new LinearGradientBrush(new Point(0,40),new Point(0,206), Color.White, Rgb(0xd9f4ff)))
        using (var sea = new LinearGradientBrush(new Point(28,186),new Point(222,113),
            Rgb(0x66eeff), Rgb(0x89ffda)))
        using (var shadow = new SolidBrush(Color.FromArgb(56,3,33,118)))
        {
            if (!small)
            {
                var offset = g.Save();
                g.TranslateTransform(0,5);
                g.FillPath(shadow,letter);
                g.Restore(offset);
            }
            g.FillPath(face,letter);
            if (small)
            {
                using (var edge = new Pen(Color.White,4)) g.DrawPath(edge,letter);
                using (var edge = new Pen(Rgb(0x6efdea),6)) g.DrawPath(edge,wave);
            }
            else
            {
                var offset = g.Save();
                g.TranslateTransform(1,4);
                g.FillPath(shadow,wave);
                g.Restore(offset);
            }
            g.FillPath(sea,wave);
            float radius = small ? 17 : 14;
            using (var point = new LinearGradientBrush(new Point(128,168),new Point(128,211),
                Rgb(0xf4fff5),Rgb(0x83ffe0)))
                g.FillEllipse(point,128-radius,191-radius,radius*2,radius*2);
        }
        g.Restore(state);
    }

    // Box sampling in premultiplied alpha keeps the edges clean on both
    // dark and light desktops, including the non-standard 125% DPI sizes.
    static Bitmap Render(int size)
    {
        int scale = size <= 48 ? 16 : 6;
        int n = size*scale;
        using (var canvas = new Bitmap(n,n,PixelFormat.Format32bppPArgb))
        {
            using (var g = Graphics.FromImage(canvas))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.ScaleTransform(n/256f,n/256f);
                Background(g,size);
                Emblem(g,size);
            }
            var pixels = new byte[n*n*4];
            var data = canvas.LockBits(new Rectangle(0,0,n,n),ImageLockMode.ReadOnly,canvas.PixelFormat);
            try { Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
            finally { canvas.UnlockBits(data); }
            var image = new Bitmap(size,size,PixelFormat.Format32bppArgb);
            for (int y=0;y<size;y++)
                for (int x=0;x<size;x++)
                {
                    int r=0,g=0,b=0,a=0;
                    for (int v=0;v<scale;v++)
                        for (int u=0;u<scale;u++)
                        {
                            int i = ((y*scale+v)*n+x*scale+u)*4;
                            b += pixels[i]; g += pixels[i+1]; r += pixels[i+2]; a += pixels[i+3];
                        }
                    if (a>0) image.SetPixel(x,y,Color.FromArgb((a+scale*scale/2)/(scale*scale),
                        (255*r+a/2)/a,(255*g+a/2)/a,(255*b+a/2)/a));
                }
            return image;
        }
    }

    static byte[] Encode(Bitmap image)
    {
        int n = image.Width;
        using (var memory = new MemoryStream())
        using (var w = new BinaryWriter(memory))
        {
            // System.Drawing on .NET Framework expects DIB frames in ToBitmap.
            // Only the Explorer-specific 256px frame uses PNG.
            if (n==256) image.Save(memory,ImageFormat.Png);
            else
            {
                int stride = (n+31)/32*4;
                w.Write(40); w.Write(n); w.Write(2*n); w.Write((short)1); w.Write((short)32);
                w.Write(0); w.Write(n*n*4); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
                var and = new byte[stride*n];
                for (int row=0;row<n;row++)
                    for (int x=0;x<n;x++)
                    {
                        var pixel=image.GetPixel(x,n-1-row);
                        w.Write(pixel.ToArgb());
                        if (pixel.A==0) and[row*stride+x/8]|=(byte)(128>>(x%8));
                    }
                w.Write(and);
            }
            return memory.ToArray();
        }
    }

    static void SaveIcon(string path, Bitmap[] images)
    {
        var frames = Array.ConvertAll(images,Encode);
        using (var w = new BinaryWriter(File.Create(path)))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)frames.Length);
            int offset=6+16*frames.Length;
            for (int i=0;i<frames.Length;i++)
            {
                int n=images[i].Width;
                w.Write((byte)(n&255)); w.Write((byte)(n&255)); w.Write((short)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(frames[i].Length); w.Write(offset); offset+=frames[i].Length;
            }
            foreach (byte[] frame in frames) w.Write(frame);
        }
    }

    static void Preview(string path, Bitmap[] images)
    {
        using (var sheet = new Bitmap(1080,592))
        using (var g = Graphics.FromImage(sheet))
        using (var font = new Font("Segoe UI",14,FontStyle.Regular,GraphicsUnit.Pixel))
        using (var centered = new StringFormat { Alignment=StringAlignment.Center })
        {
            int[] centers = { 46,112,178,244,310,382,470,586,732,920 };
            g.Clear(Rgb(0xf0f4fa));
            using (var dark = new SolidBrush(Rgb(0x121829))) g.FillRectangle(dark,0,296,1080,296);
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            for (int row=0;row<2;row++)
                for (int i=0;i<images.Length;i++)
                {
                    int n=images[i].Width;
                    g.DrawImageUnscaled(images[i],centers[i]-n/2,296*row+138-n/2);
                    g.DrawString(n.ToString(),font,row==0?Brushes.SlateGray:Brushes.LightSteelBlue,
                        centers[i],296*row+268,centered);
                }
            sheet.Save(path,ImageFormat.Png);
        }
    }

#if PROBE
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern uint PrivateExtractIcons(string path,int index,int width,int height,
        out IntPtr handle,out uint resource,uint count,uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);

    static int Main()
    {
        try
        {
            string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            using (var icon=Icon.ExtractAssociatedIcon(exe)) if (icon==null) return 1;
            foreach (int n in Sizes)
            {
                // The legacy Icon(file, size) selector interprets 256 (stored as
                // 0 in the ICO directory) as the smallest dimension. Check the
                // Explorer frame with the native Windows extractor below.
                if (n<256)
                    using (var icon = new Icon("Amadeus.ico",n,n))
                    using (var image = icon.ToBitmap())
                        if (image.Width!=n || image.Height!=n) return 1000+n;
                IntPtr handle;
                uint resource;
                if (PrivateExtractIcons(exe,0,n,n,out handle,out resource,1,0)!=1 ||
                    handle==IntPtr.Zero) return 2000+n;
                try
                {
                    using (var icon=Icon.FromHandle(handle))
                    using (var image=icon.ToBitmap())
                    {
                        if (image.Width!=n || image.Height!=n) return 3000+n;
                        if (image.GetPixel(0,0).A!=0 || image.GetPixel(n/2,n/2).A!=255) return 4000+n;
                    }
                }
                finally { DestroyIcon(handle); }
            }
            return 0;
        }
        catch (Exception) { return 2; }
    }
#else
    static int Main(string[] args)
    {
        var images = Array.ConvertAll(Sizes,Render);
        try
        {
            SaveIcon(Path.Combine(args[0],"Amadeus.ico"),images);
            Preview(Path.Combine(args[0],"Preview.png"),images);
        }
        finally { foreach (var image in images) image.Dispose(); }
        return 0;
    }
#endif
}
