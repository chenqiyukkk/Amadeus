using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Amadeus.OrbitV2;

namespace Amadeus.OrbitV3
{
    // Synthetic studio. Runtime contains none of the assets or recording code.
    internal sealed class Studio : IDisposable
    {
        internal const int Width=1600,Height=1000,Fps=30,Duration=34;
        internal static readonly Rectangle Work=new Rectangle(0,70,1600,820);
        internal static readonly Rectangle Actor=new Rectangle(671,170,258,590);
        internal static readonly Rectangle Chat=new Rectangle(1140,254,440,412);
        readonly Bitmap backdrop=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
        internal readonly OrbitEntry[] Entries;
        readonly Bitmap[] idle;
        readonly CurrentStyle style;
        internal readonly DriftLayout Layout;
        internal static string[] Ids(int n)
        {
            var ids=new string[n];
            for (int i=0;i<n;i++) ids[i]=(i+1).ToString("x32",CultureInfo.InvariantCulture);
            return ids;
        }

        internal Studio(CurrentStyle kind,int count,bool live=false)
        {
            style=kind;
            string[] ids=Ids(count);
            Layout=DriftLayout.Create(Work,Actor,Chat,1,68,ids,style);
            Entries=new OrbitEntry[count]; idle=new Bitmap[count];
            for(int i=0;i<count;i++)
            {
                Entries[i]=new OrbitEntry(ids[i],ExampleIcons.Label(i),ExampleIcons.Draw(i,160));
                idle[i]=DriftArt.Tile(Entries[i],Layout.Size,0,false);
            }
            using(var g=Graphics.FromImage(backdrop))
            using(var bg=Image.FromFile(Path.GetFullPath(@"..\..\desktop\wallpaper\dusk.png")))
            {
                Prepare(g);
                int w=(int)(Height*bg.Width/(double)bg.Height);
                g.DrawImage(bg,(Width-w)/2,0,w,Height);
                using(var tint=new SolidBrush(Color.FromArgb(58,10,16,43))) g.FillRectangle(tint,0,0,Width,Height);
                using(var fade=new LinearGradientBrush(new Point(0,0),new Point(0,212),
                    Color.FromArgb(182,6,10,40),Color.FromArgb(0,6,10,40)))
                    g.FillRectangle(fade,0,0,Width,212);
                using(var bottom=new LinearGradientBrush(new Point(0,840),new Point(0,1000),
                    Color.FromArgb(0,10,14,25),Color.FromArgb(159,10,14,25)))
                    g.FillRectangle(bottom,0,840,Width,160);
                string caption=new[]{"A    微澜","B    缓潮","C    涌流"}[(int)kind];
                Text(g,caption,42,19,25,Color.White,true);
                Text(g,"Amadeus    /    漂浮桌面",195,27,16,Color.FromArgb(218,228,248),false);
                Text(g,count+" 个合成项目     ·     "+(live?"仅演示":"原速"),1354,26,17,Color.White,false);
                if (live) Text(g,"1–3  切换    ·    ← →  聚焦    ·    空格暂停    ·    Esc 退出",1042,939,16,Color.White,false);
                Glass(g,1217,432,286,56,28);
                Text(g,"和我聊聊…",1241,446,18,Color.White,false);
                using(var b=new SolidBrush(Color.FromArgb(228,239,255))) g.FillEllipse(b,1454,440,40,40);
                using(var p=new Pen(Color.FromArgb(30,69,120),2.2f))
                {
                    p.StartCap=p.EndCap=LineCap.Round;
                    g.DrawLine(p,1474,469,1474,451);
                    g.DrawLines(p,new[]{new Point(1467,458),new Point(1474,451),new Point(1481,458)});
                }
                Companion(g);
            }
        }

        static void Prepare(Graphics g)
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        }

        internal static void Text(Graphics g,string s,float x,float y,float size,Color color,bool bold)
        {
            using(var font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var b=new SolidBrush(color)) g.DrawString(s,font,b,x,y);
        }

        static GraphicsPath Shape(float x,float y,float w,float h,float r)
        {
            var path=new GraphicsPath();
            path.AddArc(x,y,r*2,r*2,180,90);
            path.AddArc(x+w-r*2,y,r*2,r*2,270,90);
            path.AddArc(x+w-r*2,y+h-r*2,r*2,r*2,0,90);
            path.AddArc(x,y+h-r*2,r*2,r*2,90,90);
            path.CloseFigure();
            return path;
        }

        static void Glass(Graphics g,float x,float y,float w,float h,float r)
        {
            using(var box=Shape(x,y,w,h,r))
            using(var fill=new LinearGradientBrush(new PointF(x,y),new PointF(x,y+h),
                Color.FromArgb(145,46,55,82),Color.FromArgb(133,12,25,48)))
            using(var p=new Pen(Color.FromArgb(127,255,255,255),1.3f))
            { g.FillPath(fill,box); g.DrawPath(p,box); }
        }

        // Identical original neutral placeholder in all three comparisons.
        static void Companion(Graphics g)
        {
            var old=g.Save();
            g.TranslateTransform(800,462);
            using(var white=new LinearGradientBrush(new Point(-50,-82),new Point(40,105),
                Color.FromArgb(255,255,255),Color.FromArgb(136,155,205)))
            using(var dark=new LinearGradientBrush(new Point(0,-61),new Point(0,56),
                Color.FromArgb(47,72,112),Color.FromArgb(8,15,36)))
            using(var light=new SolidBrush(Color.FromArgb(147,241,255)))
            using(var accent=new SolidBrush(Color.FromArgb(255,212,139)))
            using(var edge=new Pen(Color.FromArgb(227,252,255),2))
            using(var head=Shape(-96,-78,192,156,70))
            using(var face=Shape(-81,-59,162,111,52))
            {
                g.FillEllipse(dark,-113,-32,226,62);
                g.FillEllipse(accent,-108,-27,216,52);
                g.DrawLine(edge,15,-59,39,-104);
                g.FillEllipse(accent,30,-113,18,18);
                g.FillPath(white,head); g.DrawPath(edge,head);
                g.FillPath(dark,face);
                using(var p=new Pen(Color.FromArgb(152,161,222,255),2.4f))
                {
                    g.DrawPath(p,face);
                    p.Color=Color.FromArgb(144,222,239,255); p.Width=4;
                    g.DrawArc(p,-65,-49,72,68,198,81);
                }
            }
            g.Restore(old);
        }

        internal void Paint(Graphics g,DriftSlot[] slots,int active,double heat,bool down,
            double gazeX,double gazeY,bool showName,Point? marker,bool stationary=false)
        {
            g.DrawImageUnscaled(backdrop,0,0);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var ink=new SolidBrush(Color.FromArgb(144,235,255)))
            using(var edge=new Pen(Color.FromArgb(255,219,152),3))
            {
                int x=(int)(800+gazeX*15), y=(int)(455+gazeY*11);
                foreach(int sign in new[]{-1,1})
                    using(var eye=Shape(x+sign*33-6,y-14,12,28,6)) g.FillPath(ink,eye);
                edge.StartCap=edge.EndCap=LineCap.Round;
                g.DrawArc(edge,x-8,y+3,16,12,12,156);
            }
            foreach(var slot in slots)
            {
                if (slot.Index!=active) g.DrawImageUnscaled(idle[slot.Index],slot.Bounds.Location);
                else using(var img=DriftArt.Tile(Entries[active],slot.Bounds.Width,heat,down,stationary))
                    g.DrawImageUnscaled(img,slot.Bounds.Location);
            }
            if (active>=0 && showName)
            {
                string name=Entries[active].Label;
                var b=DriftLabels.Place(Work,Actor,Chat,Layout.Pager,slots,active,1,name);
                if (!b.IsEmpty) using(var img=DriftArt.Nameplate(b.Size,name)) g.DrawImageUnscaled(img,b.Location);
            }
            if (marker.HasValue) using(var pointer=OrbitVisual.Pointer(1))
                g.DrawImageUnscaled(pointer,marker.Value.X-3,marker.Value.Y-3);
        }

        internal void Plain(Graphics g,double time)
        {
            Paint(g,Layout.Sample(0,time),-1,0,false,0,0,false,null);
        }

        internal void Save(bool video)
        {
            string slug=new[]{"a-quiet","b-tide","c-swell"}[(int)style];
            using(var frame=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb))
            using(var g=Graphics.FromImage(frame))
            {
                Plain(g,0);
                frame.Save("proof/"+slug+".png",ImageFormat.Png);
                if (!video) return;
                using(var encoder=new Video(slug))
                {
                    for(int i=0;i<Fps*Duration;i++)
                    {
                        Plain(g,i/(double)Fps);
                        encoder.Add(frame);
                    }
                }
            }
        }
        public void Dispose()
        {
            foreach(var img in idle) img.Dispose();
            foreach(var item in Entries) item.Icon.Dispose();
            backdrop.Dispose();
        }
    }

    internal sealed class Video : IDisposable
    {
        readonly Process process;
        readonly byte[] bytes=new byte[Studio.Width*Studio.Height*4];
        internal Video(string name)
        {
            if (name!="a-quiet" && name!="b-tide" && name!="c-swell" && name!="interaction")
                throw new ArgumentException();
            var settings=new ProcessStartInfo("ffmpeg.exe","-hide_banner -loglevel error -nostdin -y "+
                "-f rawvideo -pixel_format bgra -video_size 1600x1000 -framerate 30 -i pipe:0 "+
                "-an -c:v libx264 -threads 3 -preset veryfast -crf 16 -pix_fmt yuv420p -movflags +faststart proof/"+name+".mp4") {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true
            };
            process=Process.Start(settings);
        }
        internal void Add(Bitmap image)
        {
            var data=image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.ReadOnly,image.PixelFormat);
            try { Marshal.Copy(data.Scan0,bytes,0,bytes.Length); }
            finally { image.UnlockBits(data); }
            process.StandardInput.BaseStream.Write(bytes,0,bytes.Length);
        }
        public void Dispose()
        {
            process.StandardInput.Close(); process.WaitForExit();
            int code=process.ExitCode;
            process.Dispose();
            if(code!=0) throw new InvalidOperationException("Video encoding failed.");
        }
    }
}
