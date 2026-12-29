using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Amadeus.ClearUI;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;

namespace Amadeus
{
    // Only the two canvases owned by the local wallpaper document participate.
    // No screen DC, Explorer surface, captions or application windows are sampled.
    internal static class DesktopGlass
    {
        static Bitmap texture, field;
        static Rectangle screen;
        static int request;
        internal static int Revision { get; private set; }
        internal static bool Ready { get {return texture!=null;} }
        // Borrowed only on the owning UI thread. The caller crops synchronously,
        // never retaining or disposing the wallpaper texture itself.
        internal static KeyValuePair<Rectangle,Bitmap> ClearScene {
            get { return new KeyValuePair<Rectangle,Bitmap>(screen,field??texture); }
        }

        // A cache local to each control, keyed by absolute physical placement.
        // The source scene already has the host blur, so apply only the lens.
        internal sealed class Pane : IDisposable {
            GlassSurface surface;
            int revision;
            internal GlassSurface Get(Rectangle bounds,float scale,float radius,bool sheet=false,bool flat=false) {
                float k=Math.Max(.5f,Math.Min(4f,scale));
                var style=System.Windows.Forms.SystemInformation.HighContrast?GlassStyle.Contrast:
                    sheet?GlassStyle.Sheet:GlassStyle.Clear;
                if(surface!=null && surface.Card==bounds && revision==Revision &&
                    surface.Scale==k && surface.Style==style && surface.Frameless==flat &&
                    surface.Radius==radius)return surface;
                Dispose();
                surface=new GlassSurface(texture,screen,bounds,k,style,true,radius,flat);
                revision=Revision;
                return surface;
            }
            public void Dispose(){if(surface!=null){surface.Dispose();surface=null;}}
        }

        internal static void Clear() {
            ++request;
            if(texture!=null)texture.Dispose();
            if(field!=null)field.Dispose();
            texture=field=null;screen=Rectangle.Empty;++Revision;
        }

        // Read a downsampled canvas once per composition change. Do not cross
        // the GPU/CPU boundary on presenter ticks, pointer moves or idle frames.
        const string capture=@"(()=>{
          const f=document.getElementById('field'),a=document.getElementById('actor');
          if(!f || !a || !f.width || !f.height || !window.amadeusLayout)return null;
          const b=f.getBoundingClientRect(),v=a.getBoundingClientRect();
          const k=Math.min(1/3,640/Math.max(f.width,f.height));
          const w=Math.max(1,Math.round(f.width*k)),h=Math.max(1,Math.round(f.height*k));
          const c=document.createElement('canvas'),out=document.createElement('canvas');
          c.width=out.width=w;c.height=out.height=h;
          const g=c.getContext('2d',{alpha:false}),p=out.getContext('2d',{alpha:false});
          if(!g || !p || !('filter' in p) || !b.width || !b.height)return null;
          g.fillStyle=getComputedStyle(document.body).backgroundColor;g.fillRect(0,0,w,h);
          g.drawImage(f,0,0,w,h);
          // The chat text is embedded in the field. Preserve the local colour
          // before adding the moving actor or softening edges for the bars.
          const field=c.toDataURL('image/png').split(',')[1];
          if(!a.hidden && v.width>0) g.drawImage(a,(v.left-b.left)*w/b.width,
            (v.top-b.top)*h/b.height,v.width*w/b.width,v.height*h/b.height);
          p.fillStyle=g.fillStyle;p.fillRect(0,0,w,h);
          p.filter='blur('+Math.max(3,18*w/b.width)+'px)';p.drawImage(c,0,0);
          return field+':'+out.toDataURL('image/png').split(',')[1];
        })()";
        static Bitmap Decode(string encoded) {
            if(encoded.Length<16 || encoded.Length>2500000)throw new InvalidDataException();
            using(var input=new MemoryStream(Convert.FromBase64String(encoded),false))
            using(var image=new Bitmap(input)) {
                if(image.Width>640 || image.Height>640)throw new InvalidDataException();
                return image.Clone(new Rectangle(Point.Empty,image.Size),PixelFormat.Format32bppPArgb);
            }
        }
        internal static async Task Sample(Stage player,Rectangle bounds) {
            if(!Program.Native || !player.Animated2D || player.Paused || !player.Ready ||
                player.Core.Source!=player.Url || bounds.Width<=0 || bounds.Height<=0)return;
            int id=++request;
            var clock=Stopwatch.StartNew();
            try {
                string answer=await player.Core.ExecuteScriptAsync(capture);
                if(id!=request)return;
                if(answer==null || answer.Length<20 || answer.Length>5000003 || answer[0]!='"')
                    throw new InvalidDataException();
                var images=answer.Substring(1,answer.Length-2).Split(':');
                if(images.Length!=2)throw new InvalidDataException();
                if(field!=null)field.Dispose();
                field=Decode(images[0]);
                if(texture!=null)texture.Dispose();
                texture=Decode(images[1]);
                screen=bounds; ++Revision;
                NativeReport.Write("glass source=local-canvases blur=canvas size="+texture.Width+"x"+texture.Height+
                    " bytes="+(texture.Width*texture.Height*4+field.Width*field.Height*4)+" sampleMs="+clock.ElapsedMilliseconds);
            } catch(Exception ex) {
                if(id!=request)return;
                Clear();
                NativeReport.Write("glass fallback=tint reason="+ex.GetType().Name);
            }
        }
        internal static void Paint(Graphics g,Rectangle local,Point screenOrigin,float scale,int tintAlpha=140) {
            if(local.Width<=0||local.Height<=0)return;
            var abs=local;abs.Offset(screenOrigin);
            var state=g.Save();
            g.SetClip(local,CombineMode.Intersect);
            if(texture!=null && screen.Contains(abs)) {
                float sx=texture.Width/(float)screen.Width,sy=texture.Height/(float)screen.Height;
                g.InterpolationMode=InterpolationMode.Bilinear;
                using(var fade=new ImageAttributes()) {
                    fade.SetWrapMode(WrapMode.TileFlipXY);
                    var m=new ColorMatrix();m.Matrix33=.86f;
                    fade.SetColorMatrix(m);
                    g.DrawImage(texture,local,(abs.Left-screen.Left)*sx,(abs.Top-screen.Top)*sy,
                        abs.Width*sx,abs.Height*sy,GraphicsUnit.Pixel,fade);
                }
            } else using(var solid=new SolidBrush(Color.FromArgb(215,60,85,105)))g.FillRectangle(solid,local);
            int a=Math.Max(40,Math.Min(210,tintAlpha));
            using(var wash=new LinearGradientBrush(local,Color.FromArgb(a+34,251,254,255),
                Color.FromArgb(a-10,212,231,248),82f))g.FillRectangle(wash,local);
            using(var sheen=new LinearGradientBrush(local,Color.FromArgb(42,255,255,255),
                Color.FromArgb(0,239,248,255),20f))g.FillRectangle(sheen,local);
            g.Restore(state);
        }
    }
}

// Project source: design-system-v2/native/GlassSurface.cs. Kept in the existing launcher unit.
namespace Amadeus.ClearUI
{
    public enum GlassStyle { Clear, Frost, Contrast, Sheet }

    // All coordinates at this boundary are signed physical pixels on the virtual desktop.
    // No HWND, wallpaper capture, screen DC or dependency on the host process.
    public sealed partial class GlassSurface : IDisposable
    {
        public const int ClearWash = 12, FrostWash = 51;
        public const float EdgeWidth = .68f, Corner = 26f;
        public readonly GlassStyle Style;
        public readonly float Scale;
        public readonly float Radius;
        public readonly bool Frameless;
        public readonly Rectangle Card;
        public readonly bool HasSource;
        public readonly int Tint;
        public int ProtectedRuns {get; private set;}
        public int SampleCount {get; private set;}
        public double LowestRatio {get; private set;}
        readonly Bitmap plate;
        readonly int nx,ny;
        readonly int[] colors;
        readonly float[] light;
        static readonly double[] linear = GammaTable();
        static double[] GammaTable() {
            var table=new double[256];
            for(int i=0;i<table.Length;i++){
                double v=i/255d;
                table[i]=v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4);
            }
            return table;
        }
        public static double Luminance(Color c) {
            return .2126*linear[c.R]+.7152*linear[c.G]+.0722*linear[c.B];
        }
        public static double ContrastRatio(Color a,Color b) {
            double x=Luminance(a),y=Luminance(b);
            return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);
        }
        public static Color Mix(Color a,Color b,int weight) {
            int k=Math.Min(255,Math.Max(0,weight)),j=255-k;
            return Color.FromArgb((a.R*j+b.R*k+127)/255,(a.G*j+b.G*k+127)/255,(a.B*j+b.B*k+127)/255);
        }
        public static GraphicsPath Rounded(RectangleF r,float radius) {
            var path=new GraphicsPath();
            float d=Math.Min(Math.Min(r.Width,r.Height),2*radius);
            if(d<=1){path.AddRectangle(r);return path;}
            path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            path.CloseFigure();return path;
        }
        static int At(int i,int max){return Math.Max(0,Math.Min(max-1,i));}
        // Three separable sliding windows approximate a Gaussian. Include real wallpaper
        // outside the card before the blur, so the edge does not smear the panel itself.
        static void Box(int[] src,int[] dst,int length,int count,int radius,bool across) {
            int step=across?1:count, span=across?length:1, n=2*radius+1;
            for(int line=0;line<count;line++){
                int start=line*span, r=0,g=0,b=0;
                for(int x=-radius;x<=radius;x++){
                    int c=src[start+At(x,length)*step];
                    r+=(c>>16)&255;g+=(c>>8)&255;b+=c&255;
                }
                for(int x=0;x<length;x++){
                    dst[start+x*step]=unchecked((int)0xff000000)|(((r+n/2)/n)<<16)|(((g+n/2)/n)<<8)|((b+n/2)/n);
                    int add=src[start+At(x+radius+1,length)*step],remove=src[start+At(x-radius,length)*step];
                    r+=((add>>16)&255)-((remove>>16)&255);
                    g+=((add>>8)&255)-((remove>>8)&255);b+=(add&255)-(remove&255);
                }
            }
        }
        static int[] Read(Bitmap bmp) {
            var buf=new int[bmp.Width*bmp.Height];
            var data=bmp.LockBits(new Rectangle(Point.Empty,bmp.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try {Marshal.Copy(data.Scan0,buf,0,buf.Length);} finally {bmp.UnlockBits(data);}
            return buf;
        }
        // Pixel centres use the same fixed point coordinates for the full card
        // and every cropped reading area. A sliding pair of scanlines works
        // without allocating a second full-resolution array on every scroll.
        static int Lerp(int a,int b,int w){
            unchecked {
                return (int)0xff000000 |
                    ((((a&0xff00ff)*(256-w)+(b&0xff00ff)*w+0x800080)>>8)&0xff00ff) |
                    ((((a&0xff00)*(256-w)+(b&0xff00)*w+0x8000)>>8)&0xff00);
            }
        }
        void Row(int[] src,int[] dest,int[] u,int y){
            int row=y*nx;
            for(int x=0;x<u.Length;x++){
                int j=row+(u[x]>>8);
                dest[x]=Lerp(src[j],src[j+1],u[x]&255);
            }
        }
        void Raster(Bitmap target,int[] src,Point origin){
            int width=target.Width,height=target.Height,last=-2;
            var u=new int[width];var a=new int[width];var b=new int[width];var output=new int[width];
            for(int x=0;x<width;x++)
                u[x]=Math.Max(0,Math.Min((nx-1)*256-1,(int)((2L*(x+origin.X)+1)*nx*128/Card.Width)-128));
            var data=target.LockBits(new Rectangle(Point.Empty,target.Size),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
            try{
                for(int y=0;y<height;y++){
                    int v=Math.Max(0,Math.Min((ny-1)*256-1,(int)((2L*(y+origin.Y)+1)*ny*128/Card.Height)-128));
                    int j=v>>8,w=v&255;
                    if(last!=j){
                        if(j==last+1){var t=a;a=b;b=t;}
                        else Row(src,a,u,j);
                        Row(src,b,u,j+1);last=j;
                    }
                    for(int x=0;x<width;x++)output[x]=Lerp(a[x],b[x],w);
                    Marshal.Copy(output,0,IntPtr.Add(data.Scan0,y*data.Stride),width);
                }
            }finally{target.UnlockBits(data);}
        }
        static int Blend(int a,int b,int weight) {
            int w=256-weight;
            unchecked {
                return (int)0xff000000 | ((((a&0xff00ff)*w+(b&0xff00ff)*weight)>>8)&0xff00ff) |
                    ((((a&0xff00)*w+(b&0xff00)*weight)>>8)&0xff00);
            }
        }
        static int Fetch(int[] px,int w,double x,double y) {
            int i=(int)x,j=(int)y,p=j*w+i,tx=(int)((x-i)*256),ty=(int)((y-j)*256);
            return Blend(Blend(px[p],px[p+1],tx),Blend(px[p+w],px[p+w+1],tx),ty);
        }
        static bool Valid(Rectangle screen,Rectangle card) {
            return screen.Width>0 && screen.Height>0 && card.X>=screen.X && card.Y>=screen.Y &&
                (long)card.X+card.Width<=(long)screen.X+screen.Width &&
                (long)card.Y+card.Height<=(long)screen.Y+screen.Height;
        }
        public GlassSurface(Bitmap texture,Rectangle screen,Rectangle card,float scale,GlassStyle style,bool preblurred=false,float radiusDip=Corner,bool frameless=false) {
            if(!(scale>=.5f && scale<=4f)||card.Width<1||card.Height<1||
                card.Width>4096||card.Height>4096||card.Width/scale>1900||card.Height/scale>1400)
                throw new ArgumentOutOfRangeException("card");
            Card=card;Scale=scale;Style=SystemInformationHighContrast()?GlassStyle.Contrast:style;
            Radius=radiusDip;Frameless=frameless;
            HasSource=texture!=null && Valid(screen,card);
            Tint=Style==GlassStyle.Contrast?255:Style==GlassStyle.Sheet?222:
                Style==GlassStyle.Clear?(frameless?0:ClearWash):FrostWash;
            nx=Math.Max(4,(int)Math.Ceiling(card.Width/scale*.72));
            ny=Math.Max(4,(int)Math.Ceiling(card.Height/scale*.72));
            colors=new int[nx*ny];light=new float[colors.Length];LowestRatio=Double.PositiveInfinity;
            if(Style==GlassStyle.Contrast||!HasSource){
                int flat=Style==GlassStyle.Contrast?SystemColors.Window.ToArgb():Color.FromArgb(237,242,246).ToArgb();
                for(int i=0;i<colors.Length;i++)colors[i]=flat;
            } else {
                // Input for the host may already be filtered, e.g. DesktopGlass.Sample.
                int radius=preblurred?0:(Style==GlassStyle.Clear?4:9), pad=radius*3+5;
                int w=nx+2*pad,h=ny+2*pad;
                int[] pixels;
                using(var small=new Bitmap(w,h,PixelFormat.Format32bppPArgb)){
                    float sx=texture.Width/(float)screen.Width, sy=texture.Height/(float)screen.Height;
                    float dx=card.Width*sx/nx,dy=card.Height*sy/ny;
                    using(var g=Graphics.FromImage(small))
                    using(var wrap=new ImageAttributes()){
                        wrap.SetWrapMode(WrapMode.TileFlipXY);
                        g.Clear(Color.FromArgb(237,242,246));
                        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode=PixelOffsetMode.Half;
                        g.DrawImage(texture,new Rectangle(0,0,w,h),(card.X-screen.X)*sx-pad*dx,
                            (card.Y-screen.Y)*sy-pad*dy,w*dx,h*dy,GraphicsUnit.Pixel,wrap);
                    }
                    pixels=Read(small);
                }
                if(radius>0){
                    var temp=new int[pixels.Length];
                    for(int i=0;i<3;i++){Box(pixels,temp,w,h,radius,true);Box(temp,pixels,h,w,radius,false);}
                }
                // Weak inward refraction in an 11 DIP strip. The central field is unmoved.
                double corner=Math.Min(radiusDip*.72,Math.Min(nx,ny)/2d), band=Math.Min(8,corner);
                for(int y=0;y<ny;y++)for(int x=0;x<nx;x++){
                    int pos=y*nx+x;
                    int c=pixels[(y+pad)*w+x+pad], gain=Tint;
                    double dx=x+.5-Math.Max(corner,Math.Min(nx-corner,x+.5));
                    double dy=y+.5-Math.Max(corner,Math.Min(ny-corner,y+.5));
                    double q=dx*dx+dy*dy;
                    if(!frameless && q>(corner-band)*(corner-band)){
                        double len=Math.Sqrt(q), f=Math.Min(1,(len-corner+band)/band);
                        double shift=f*f*1.6/len;
                        c=Fetch(pixels,w,x+pad-dx*shift,y+pad-dy*shift);
                        gain+= (int)(f*f*(16-12*dy/len-7*dx/len));
                    }
                    colors[pos]=Blend(c,Style==GlassStyle.Sheet?0xf7f8fb:0xfdfdfb,gain);
                }
            }
            for(int i=0;i<colors.Length;i++){
                int c=colors[i];
                light[i]=(float)(.2126*linear[(c>>16)&255]+.7152*linear[(c>>8)&255]+.0722*linear[c&255]);
            }
            plate=new Bitmap(card.Width,card.Height,PixelFormat.Format32bppPArgb);
            Raster(plate,colors,Point.Empty);
            if(!frameless || Style==GlassStyle.Contrast)
                using(var g=Graphics.FromImage(plate))
                    DrawRim(g,card.Size,Scale,Style,radiusDip);
        }
        static bool SystemInformationHighContrast(){return System.Windows.Forms.SystemInformation.HighContrast;}
        public static void DrawRim(Graphics g,Size size,float k,GlassStyle style,float radiusDip=Corner) {
            var s=g.Save(); g.SmoothingMode=SmoothingMode.AntiAlias;
            float width=Math.Max(1,EdgeWidth*k), m=width*.6f;
            RectangleF bounds=new RectangleF(m,m,size.Width-2*m,size.Height-2*m);
            if(bounds.Width<2||bounds.Height<2){g.Restore(s);return;}
            using(var edge=Rounded(bounds,radiusDip*k-m))
            using(var wash=new LinearGradientBrush(bounds,Color.White,Color.White,63f)){
                wash.InterpolationColors=new ColorBlend {
                    Colors=new[]{Color.FromArgb(226,255,255,255),Color.FromArgb(106,255,255,255),Color.FromArgb(34,255,255,255),
                        Color.FromArgb(68,255,255,255),Color.FromArgb(180,255,255,255)},
                    Positions=new[]{0f,.23f,.61f,.82f,1f}};
                using(var p=new Pen(wash,width)){
                    if(style==GlassStyle.Contrast)p.Color=SystemColors.WindowText;
                    g.DrawPath(p,edge);
                }
            }
            if(style!=GlassStyle.Contrast && Math.Min(size.Width,size.Height)>10){
                bounds.Inflate(-width,-width);
                using(var edge=Rounded(bounds,radiusDip*k-m-width))
                using(var p=new Pen(Color.FromArgb(26,53,69,84),Math.Max(1,k*.48f)))g.DrawPath(p,edge);
            }
            g.Restore(s);
        }
        public void Paint(Graphics g, Rectangle bounds) {
            g.DrawImage(plate,new Rectangle(Point.Empty,bounds.Size),bounds,GraphicsUnit.Pixel);
        }
        internal void FadeToField(Graphics g,Rectangle bounds,int opacity) {
            if(opacity>=255)return;
            using(var fade=new ImageAttributes()) {
                fade.SetColorMatrix(new ColorMatrix{Matrix33=1-opacity/255f});
                g.DrawImage(plate,new Rectangle(Point.Empty,bounds.Size),bounds.X,bounds.Y,
                    bounds.Width,bounds.Height,GraphicsUnit.Pixel,fade);
            }
        }
        public Color Average(Rectangle area){
            int r=0,g=0,b=0,n=0;
            for(int y=Y(area.Top);y<=Y(area.Bottom);y+=2)
                for(int x=X(area.Left);x<=X(area.Right);x+=2){
                    int c=colors[y*nx+x];r+=(c>>16)&255;g+=(c>>8)&255;b+=c&255;n++;
                }
            return n==0?SystemColors.Window:Color.FromArgb(r/n,g/n,b/n);
        }
        int X(int x){return At((int)((long)x*nx/Card.Width),nx);}
        int Y(int y){return At((int)((long)y*ny/Card.Height),ny);}
        // Check the whole run, including the neighbours used for bilinear reconstruction.
        // If neither foreground clears the contrast floor, softly shade only this run.
        public Color ReadInk(Graphics g,Point origin,Rectangle rect,bool secondary) {
            if(Style==GlassStyle.Contrast){
                if(g!=null){SampleCount++;LowestRatio=Math.Min(LowestRatio,ContrastRatio(SystemColors.WindowText,SystemColors.Window));}
                return SystemColors.WindowText;
            }
            var a=rect;a.Offset(origin);
            double lo=1,hi=0;
            int x0=Math.Max(0,X(a.Left)-1),x1=Math.Min(nx-1,X(a.Right)+1);
            int y0=Math.Max(0,Y(a.Top)-1),y1=Math.Min(ny-1,Y(a.Bottom)+1);
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
                double v=light[y*nx+x];
                if(v<lo)lo=v;if(v>hi)hi=v;
            }
            bool dark=(lo+.05)/.055 >= 1.05/(hi+.05);
            Color ink=dark?Color.FromArgb(18,28,37):Color.FromArgb(252,253,255);
            if(secondary){
                Color muted=dark?Color.FromArgb(55,71,84):Color.FromArgb(215,229,239);
                if(Ratio(muted,lo,hi,dark)>=4.85)ink=muted;
            }
            double ratio=Ratio(ink,lo,hi,dark);
            if(ratio<4.85) {
                ink=dark?Color.FromArgb(9,15,21):Color.White;
                ratio=Ratio(ink,lo,hi,dark);
            }
            if(g!=null&&ratio<4.85){
                // Find the weakest neutral backing that clears the measured range.
                int alpha=0;
                for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
                    Color c=Color.FromArgb(colors[y*nx+x]);
                    while(alpha<180&&ContrastRatio(Mix(c,dark?Color.White:Color.Black,alpha),ink)<4.85)alpha+=6;
                }
                Shade(g,rect,Color.FromArgb(alpha,dark?Color.White:Color.Black));
                ProtectedRuns++;
                ratio=21;
                for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
                    Color back=Mix(Color.FromArgb(colors[y*nx+x]),dark?Color.White:Color.Black,alpha);
                    ratio=Math.Min(ratio,ContrastRatio(ink,back));
                }
            }
            if(g!=null){SampleCount++;LowestRatio=Math.Min(LowestRatio,ratio);}
            return ink;
        }
        static double Ratio(Color ink,double lo,double hi,bool dark) {
            double y=Luminance(ink);
            return dark?(lo+.05)/(y+.05):(y+.05)/(hi+.05);
        }
        void Shade(Graphics g,Rectangle text,Color shade){
            if(text.Width<=0||text.Height<=0)return;
            // A text-local feather, without a rim, shadow or second blur.
            int steps=6, prev=0;
            for(int i=steps;i>0;i--){
                int target=(int)Math.Round(shade.A*(steps+1-i)/(double)steps);
                int a=(target-prev)*255/Math.Max(1,255-prev);prev=target;
                float x=Scale*(2+1.6f*i),y=Scale*(1+.55f*i);
                using(var path=Rounded(new RectangleF(text.X-x,text.Y-y,text.Width+2*x,text.Height+2*y),x))
                using(var brush=new SolidBrush(Color.FromArgb(a,shade)))g.FillPath(brush,path);
            }
        }
        public void Dispose(){plate.Dispose();}
    }
}

// Project source: design-system-v2/native/ReadingField.cs. Kept in the existing launcher unit.
namespace Amadeus.ClearUI
{
    public sealed partial class GlassSurface
    {
        // Composite the unaltered material at the scroll viewport's trailing edges.
        // The gradient belongs to this cached surface, never to the top-level HWND.
        internal Bitmap ScrollEdge(Rectangle viewport,bool top){
            int rows=Math.Min(viewport.Height/5,(int)Math.Round(17*Scale));
            var bounds=new Rectangle(viewport.Left,top?viewport.Top:viewport.Bottom-rows,viewport.Width,rows);
            var fade=plate.Clone(bounds,PixelFormat.Format32bppPArgb);
            int[] pixels=Read(fade);
            for(int y=0;y<rows;y++){
                double f=(top?rows-1-y:y)/(double)Math.Max(1,rows-1);
                int alpha=(int)Math.Round(255*f*f*(3-2*f));
                for(int x=0;x<viewport.Width;x++){
                    int p=y*viewport.Width+x,c=pixels[p];
                    pixels[p]=alpha<<24|(((c>>16)&255)*alpha/255)<<16|(((c>>8)&255)*alpha/255)<<8|(c&255)*alpha/255;
                }
            }
            var data=fade.LockBits(new Rectangle(Point.Empty,fade.Size),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
            try{Marshal.Copy(pixels,0,data.Scan0,pixels.Length);}finally{fade.UnlockBits(data);}
            return fade;
        }
        // The polarity belongs to the reading viewport, not to individual lines.
        // A single softly feathered mask covers the union of the visible text runs.
        // Per-pixel correction retains the light and colour variations of the source.
        internal sealed class ReadingField : IDisposable
        {
            GlassSurface source;
            Rectangle area;
            readonly List<Rectangle> saved=new List<Rectangle>();
            Bitmap layer;
            int[] corrected,buffer;
            byte[] weights;
            bool dark;
            Color ink,secondary;
            double worst;
            internal Color Foreground(bool translation){return translation?secondary:ink;}
            static double Yrgb(int c){
                return .2126*linear[(c>>16)&255]+.7152*linear[(c>>8)&255]+.0722*linear[c&255];
            }
            static int Prepare(int c,double value,bool dark) {
                // Compress only extreme values. Keep the local gradient even inside text.
                double target=dark?.23+.16*value:.102+.045*value;
                if(dark?value>=target:value<=target)return c;
                int towards=dark?0xffffff:0;
                int lo=0,hi=256;
                while(lo+1<hi) {
                    int mid=(lo+hi)/2;
                    double next=Yrgb(Blend(c,towards,mid));
                    if(dark?next>=target:next<=target)hi=mid;
                    else lo=mid;
                }
                return Blend(c,towards,hi);
            }
            void Reset(GlassSurface s,Rectangle rect){
                Dispose();
                source=s;area=rect;
                if(s==null||s.Style==GlassStyle.Contrast){
                    ink=secondary=SystemColors.WindowText;return;
                }
                int n=0;double total=0,lo=1,hi=0;
                int left=s.X(rect.Left),right=s.X(rect.Right);
                int top=s.Y(rect.Top),bottom=s.Y(rect.Bottom);
                for(int y=top;y<=bottom;y++)for(int x=left;x<=right;x++){
                    double value=s.light[y*s.nx+x];
                    total+=value;n++;
                    if(value<lo)lo=value;
                    if(value>hi)hi=value;
                }
                dark=total/Math.Max(1,n)>.18;
                ink=dark?Color.FromArgb(12,20,26):Color.FromArgb(252,253,255);
                secondary=dark?Color.FromArgb(51,66,81):Color.FromArgb(220,231,241);
                worst=Ratio(ink,lo,hi,dark);
                if(worst>=4.95) {
                    if(Ratio(secondary,lo,hi,dark)<4.95)secondary=ink;
                    worst=Math.Min(worst,Ratio(secondary,lo,hi,dark));
                    return;
                }
                // The actual blur is already cached. Changing text never samples the monitor.
                corrected=new int[s.colors.Length];weights=new byte[corrected.Length];buffer=new int[corrected.Length];
                for(int y=Math.Max(0,top-2);y<=Math.Min(s.ny-1,bottom+2);y++)
                    for(int x=Math.Max(0,left-2);x<=Math.Min(s.nx-1,right+2);x++){
                        int p=y*s.nx+x;
                        corrected[p]=Prepare(s.colors[p],s.light[p],dark);
                    }
                secondary=ink;
                layer=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppPArgb);
            }
            static int Feather(int v,int a,int b,int radius){
                int offset=Math.Max(0,Math.Max(a-v,v-b));
                if(offset==0)return 255;
                double t=Math.Min(1,offset/(double)radius);
                return (int)Math.Round(255*(1-t*t*(3-2*t)));
            }
            void Compose(List<Rectangle> lines){
                var s=source;Array.Clear(weights,0,weights.Length);
                saved.Clear();saved.AddRange(lines);
                foreach(var row in lines){
                    int l=s.X(area.Left+row.Left)-2,r=s.X(area.Left+row.Right)+2;
                    int t=s.Y(area.Top+row.Top)-2,b=s.Y(area.Top+row.Bottom)+2;
                    for(int y=Math.Max(0,t-11);y<=Math.Min(s.ny-1,b+11);y++){
                        int fy=Feather(y,t,b,11);
                        for(int x=Math.Max(0,l-10);x<=Math.Min(s.nx-1,r+10);x++){
                            int p=y*s.nx+x;
                            int amount=Feather(x,l,r,10)*fy/255;
                            if(weights[p]<amount)weights[p]=(byte)amount;
                        }
                    }
                }
                double min=1,max=0;
                for(int i=0;i<buffer.Length;i++){
                    int original=s.colors[i],adjusted=corrected[i],w=weights[i];
                    if(w==0||adjusted==0)buffer[i]=original;
                    else if(w==255) {
                        buffer[i]=adjusted;
                        double value=Yrgb(adjusted);
                        if(value<min)min=value;
                        if(value>max)max=value;
                    }else buffer[i]=Blend(original,adjusted,w);
                }
                worst=Ratio(ink,min,max,dark);
                s.Raster(layer,buffer,area.Location);
            }
            internal void Apply(Graphics g,GlassSurface s,Rectangle rect,List<Rectangle> lines){
                if(source!=s||rect!=area)Reset(s,rect);
                if(s==null||s.Style==GlassStyle.Contrast||lines.Count==0)return;
                if(layer!=null) {
                    bool same=saved.Count==lines.Count;
                    for(int i=0;same&&i<lines.Count;i++)same=saved[i]==lines[i];
                    if(!same)Compose(lines);
                    g.DrawImageUnscaled(layer,0,0);
                    s.ProtectedRuns+=lines.Count;
                }
                s.LowestRatio=Math.Min(s.LowestRatio,worst);
            }
            public void Dispose(){
                if(layer!=null)layer.Dispose();
                layer=null;source=null;corrected=buffer=null;weights=null;saved.Clear();
            }
        }
    }
}
