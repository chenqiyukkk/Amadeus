using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Amadeus
{
    internal static class DockArt
    {
        internal const int Strip=74, Height=118;
        internal sealed class Layout
        {
            internal Rectangle Box;
            internal RectangleF Glass;
            internal RectangleF[] Centers;
            internal int Capacity;
            internal float Scale, Step;
            internal int At(Point point) {
                if(point.Y<Glass.Y-Scale*15 || point.Y>Glass.Bottom+Scale*2 || !Glass.Contains(point.X,Glass.Y))return -1;
                int n=(int)Math.Floor((point.X-Glass.Left-Scale*6)/Step);
                return Math.Min(Centers.Length-1,Math.Max(0,n));
            }
        }
        internal static Layout Arrange(Rectangle screen,float s,int apps) {
            int max=Math.Max(4,(int)Math.Floor((screen.Width/s-64)/43));
            int n=Math.Min(max,apps+3);
            float step=Math.Min(57*s,(screen.Width-60*s)/n);
            float w=n*step+s*12;
            int width=(int)Math.Ceiling(Math.Min(screen.Width,w+112*s)),height=(int)Math.Ceiling(Height*s);
            var layout=new Layout{Scale=s,Step=step,Capacity=n-3,
                Box=new Rectangle(screen.Left+(screen.Width-width)/2,screen.Bottom-height,width,height),
                Glass=new RectangleF((width-w)/2f,height-69*s,w,62*s),Centers=new RectangleF[n]};
            for(int i=0;i<n;i++) {
                float d=Math.Min(46*s,step*.82f);
                layout.Centers[i]=new RectangleF((width-n*step)/2+(i+.5f)*step-d*.5f,height-40*s-d*.5f,d,d);
            }
            return layout;
        }
        internal static GraphicsPath Round(RectangleF r,float radius) {
            float d=Math.Min(Math.Min(r.Width,r.Height),Math.Max(1,radius*2));
            var p=new GraphicsPath();
            p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
            p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            p.CloseFigure();return p;
        }
        internal static void Fill(Graphics g,RectangleF r,float radius,Color color) {
            using(var p=Round(r,radius))using(var b=new SolidBrush(color))g.FillPath(b,p);
        }
        internal static void Gradient(Graphics g,RectangleF r,float radius,Color a,Color b) {
            using(var p=Round(r,radius))using(var ink=new LinearGradientBrush(r,a,b,90f))g.FillPath(ink,p);
        }
        static void Glyph(Graphics g,RectangleF slot,int which) {
            var state=g.Save();
            g.TranslateTransform(slot.X,slot.Y);g.ScaleTransform(slot.Width/48f,slot.Height/48f);
            var r=new RectangleF(1,1,46,46);
            if(which==0) {
                Gradient(g,r,12,Color.FromArgb(65,87,113),Color.FromArgb(27,36,54));
                Color[] tones={Color.FromArgb(89,210,255),Color.FromArgb(245,248,254),Color.FromArgb(255,180,110),
                   Color.FromArgb(147,137,255),Color.FromArgb(84,221,191),Color.FromArgb(96,172,255),
                   Color.FromArgb(255,130,149),Color.FromArgb(116,178,255),Color.FromArgb(255,218,116)};
                for(int n=0;n<9;n++)Fill(g,new RectangleF(9.5f+(n%3)*10.6f,9.5f+(n/3)*10.6f,7.6f,7.6f),2.5f,tones[n]);
            } else if(which==1) {
                Gradient(g,r,12,Color.FromArgb(255,253,250),Color.FromArgb(225,232,247));
                g.DrawImage(GlassArt.Get("brand"),5,5,38,38);
            } else {
                Gradient(g,r,12,Color.FromArgb(130,151,176),Color.FromArgb(55,69,93));
                for(int j=0;j<2;j++) {
                    int y=13+13*j,x=12+11*j;
                    Fill(g,new RectangleF(8,y,32,10),5,Color.FromArgb(232,248,251,255));
                    using(var b=new SolidBrush(Color.FromArgb(70,98,140)))g.FillEllipse(b,x,y+1.35f,7.3f,7.3f);
                }
            }
            g.Restore(state);
        }
        internal static void AppIcon(Graphics g,DockItem item,RectangleF r) {
            if(item.Icon!=null) {
                var src=item.Icon;
                g.DrawImage(src,r,new RectangleF(0,0,src.Width,src.Height),GraphicsUnit.Pixel);return;
            }
            var color=(item.Id.GetHashCode()&0x3f);
            Gradient(g,r,r.Width*.24f,Color.FromArgb(105+color,164,220),Color.FromArgb(48+color,86,151));
            using(var f=new Font("Segoe UI",r.Width*.50f,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var sf=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
                g.DrawString(String.IsNullOrEmpty(item.Name)?"·":System.Globalization.StringInfo.GetNextTextElement(item.Name),f,Brushes.White,r,sf);
        }
        internal static void Draw(Graphics g,Layout layout,IList<DockItem> apps,float hover,float lift,int down,bool more,int drag) {
            g.Clear(Color.Transparent);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            float s=layout.Scale;
            var glass=layout.Glass;
            int n=layout.Centers.Length;
            bool contrast=System.Windows.Forms.SystemInformation.HighContrast;
            // Spread neighboring icons without moving the underlying hit slots.
            float spread=Math.Min((layout.Box.Width-glass.Width)/2-2*s,22*s)*lift;
            glass.Inflate(spread,0);
            for(int pass=6;pass>=1;pass--) {
                var halo=glass;halo.Y+=s*2;halo.Inflate(s*pass,s*pass*.75f);
                Fill(g,halo,(18+pass)*s,Color.FromArgb(4+(6-pass),16,26,40));
            }
            Gradient(g,glass,18*s,contrast?SystemColors.Window:Color.FromArgb(197,231,240,250),
                contrast?SystemColors.Window:Color.FromArgb(164,184,200,222));
            using(var path=Round(glass,18*s))
            using(var edge=new Pen(contrast?SystemColors.WindowText:Color.FromArgb(186,255,255,255),Math.Max(1,.72f*s)))g.DrawPath(edge,path);
            for(int i=0;i<n;i++) {
                var slot=layout.Centers[i];
                float dx=i-hover;
                float strength=lift*(float)Math.Exp(-dx*dx/1.72);
                float mid=slot.Left+slot.Width*.5f+spread*(float)Math.Tanh(dx*.78);
                float d=slot.Width*(1+.36f*strength)*(down==i?.93f:1);
                float bottom=slot.Bottom-1.1f*strength*s;
                var r=new RectangleF(mid-d*.5f,bottom-d,d,d);
                var shadow=r;shadow.Inflate(-s,-s);shadow.Y+=1.8f*s;
                Fill(g,shadow,d*.245f,Color.FromArgb(28,11,22,38));
                bool running=false,active=false;
                if(i==0 || i>=n-2) {
                    if(i==n-2) {
                        using(var line=new Pen(Color.FromArgb(67,32,49,73),Math.Max(1,.66f*s))) {
                            float x=mid-layout.Step/2-spread*.28f*(float)Math.Exp(-dx*dx/3);
                            g.DrawLine(line,x,glass.Top+11*s,x,glass.Bottom-11*s);
                        }
                    }
                    Glyph(g,r,i==0?0:i==n-2?1:2);
                } else if(more && i==n-3) {
                    Fill(g,r,d/4,Color.FromArgb(105,126,155));
                    for(int j=0;j<3;j++)g.FillEllipse(Brushes.White,r.X+d*(.24f+.20f*j),r.Y+d*.44f,d*.115f,d*.115f);
                } else {
                    var item=apps[i-1];
                    AppIcon(g,item,r);
                    running=item.Running;active=item.Current;
                }
                if(running) {
                    float a=active?9:4;
                    Fill(g,new RectangleF(mid-a*s/2,glass.Bottom-6.5f*s,a*s,3.6f*s),1.8f*s,
                        contrast?SystemColors.WindowText:active?Color.FromArgb(27,78,155):Color.FromArgb(61,76,94));
                }
                if(i==drag)Fill(g,new RectangleF(mid-layout.Step/2,glass.Top+8*s,2*s,46*s),s,Color.DodgerBlue);
            }
        }
        [StructLayout(LayoutKind.Sequential,Pack=1)]
        struct Blend {internal byte Operation,Flags,Opacity,Format;}
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr window,IntPtr dst,
            ref Point point,ref Size size,IntPtr src,ref Point offset,uint key,ref Blend blend,uint flags);
        internal static bool Present(IntPtr window,Point location,Bitmap image) {
            var size=image.Size;var offset=Point.Empty;
            var blend=new Blend{Opacity=255,Format=1};
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero),dib=IntPtr.Zero,old=IntPtr.Zero;
            if(dc==IntPtr.Zero)return false;
            try {
                dib=image.GetHbitmap(Color.FromArgb(0));
                old=SelectObject(dc,dib);
                return old!=IntPtr.Zero && UpdateLayeredWindow(window,IntPtr.Zero,ref location,ref size,
                    dc,ref offset,0,ref blend,2);
            } finally {
                if(old!=IntPtr.Zero)SelectObject(dc,old);
                if(dib!=IntPtr.Zero)DeleteObject(dib);
                DeleteDC(dc);
            }
        }
    }
}
