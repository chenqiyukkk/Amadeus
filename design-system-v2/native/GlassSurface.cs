using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Amadeus.ClearUI
{
    public enum GlassStyle { Clear, Frost, Contrast }

    // All coordinates at this boundary are signed physical pixels on the virtual desktop.
    // No HWND, wallpaper capture, screen DC or dependency on the host process.
    public sealed partial class GlassSurface : IDisposable
    {
        public const int ClearWash = 12, FrostWash = 51;
        public const float EdgeWidth = .68f, Corner = 26f;
        public readonly GlassStyle Style;
        public readonly float Scale;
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
        public GlassSurface(Bitmap texture,Rectangle screen,Rectangle card,float scale,GlassStyle style,bool preblurred=false) {
            if(!(scale>=.5f && scale<=4f)||card.Width<1||card.Height<1||
                card.Width>4096||card.Height>4096||card.Width/scale>1900||card.Height/scale>1400)
                throw new ArgumentOutOfRangeException("card");
            Card=card;Scale=scale;Style=SystemInformationHighContrast()?GlassStyle.Contrast:style;
            HasSource=texture!=null && Valid(screen,card);
            Tint=Style==GlassStyle.Contrast?255:Style==GlassStyle.Clear?ClearWash:FrostWash;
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
                double corner=Math.Min(Corner*.72,Math.Min(nx,ny)/2d), band=Math.Min(8,corner);
                for(int y=0;y<ny;y++)for(int x=0;x<nx;x++){
                    int pos=y*nx+x;
                    int c=pixels[(y+pad)*w+x+pad], gain=Tint;
                    double dx=x+.5-Math.Max(corner,Math.Min(nx-corner,x+.5));
                    double dy=y+.5-Math.Max(corner,Math.Min(ny-corner,y+.5));
                    double q=dx*dx+dy*dy;
                    if(q>(corner-band)*(corner-band)){
                        double len=Math.Sqrt(q), f=Math.Min(1,(len-corner+band)/band);
                        double shift=f*f*1.6/len;
                        c=Fetch(pixels,w,x+pad-dx*shift,y+pad-dy*shift);
                        gain+= (int)(f*f*(16-12*dy/len-7*dx/len));
                    }
                    colors[pos]=Blend(c,0xfdfdfb,gain);
                }
            }
            for(int i=0;i<colors.Length;i++){
                int c=colors[i];
                light[i]=(float)(.2126*linear[(c>>16)&255]+.7152*linear[(c>>8)&255]+.0722*linear[c&255]);
            }
            plate=new Bitmap(card.Width,card.Height,PixelFormat.Format32bppPArgb);
            Raster(plate,colors,Point.Empty);
            using(var g=Graphics.FromImage(plate))
                DrawRim(g,card.Size,Scale,Style);
        }
        static bool SystemInformationHighContrast(){return System.Windows.Forms.SystemInformation.HighContrast;}
        public static void DrawRim(Graphics g,Size size,float k,GlassStyle style) {
            var s=g.Save(); g.SmoothingMode=SmoothingMode.AntiAlias;
            float width=Math.Max(1,EdgeWidth*k), m=width*.6f;
            RectangleF bounds=new RectangleF(m,m,size.Width-2*m,size.Height-2*m);
            if(bounds.Width<2||bounds.Height<2){g.Restore(s);return;}
            using(var edge=Rounded(bounds,Corner*k-m))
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
                using(var edge=Rounded(bounds,Corner*k-m-width))
                using(var p=new Pen(Color.FromArgb(26,53,69,84),Math.Max(1,k*.48f)))g.DrawPath(p,edge);
            }
            g.Restore(s);
        }
        public void Paint(Graphics g, Rectangle bounds) {
            g.DrawImage(plate,new Rectangle(Point.Empty,bounds.Size),bounds,GraphicsUnit.Pixel);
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
