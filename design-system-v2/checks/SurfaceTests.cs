using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using Amadeus.ClearUI;

#if LEGACY
// Compile the unchanged legacy painter in this test executable. No host, renderer,
// log, personal profile or live window exists. The capture path is never called.
namespace Amadeus {
    static class Program { public static bool Native { get { return false; } } }
    static class NativeReport { public static void Write(string message) { throw new NotSupportedException(); } }
    sealed class Stage {
        public bool Animated2D {get;set;}
        public bool Paused {get;set;}
        public bool Ready {get;set;}
        public string Source {get;set;}
        public string Url {get;set;}
        public Stage Core { get { throw new NotSupportedException(); } }
        public System.Threading.Tasks.Task<string> ExecuteScriptAsync(string script) { throw new NotSupportedException(); }
    }
}
#endif

static class SurfaceTests {
    static readonly float[] Dpi={.75f,1f,1.25f,1.5f,2f};
    static readonly GlassStyle[] Styles={GlassStyle.Clear,GlassStyle.Frost};
    static readonly Rectangle Screen=new Rectangle(-3467,-2113,3200,2000);
    static int checks;
    static void Check(bool condition,string label) {
        checks++;
        if(!condition) throw new Exception(label);
    }
    static Bitmap Image(int w,int h) { return new Bitmap(w,h,PixelFormat.Format32bppPArgb); }
    static int P(double d,float k) { return (int)Math.Round(d*k,MidpointRounding.AwayFromZero); }
    static Rectangle Card(float k) { return new Rectangle(Screen.Left+1913,Screen.Top+577,P(438,k),P(412,k)); }
    static Bitmap Paint(GlassSurface surface,Rectangle crop) {
        var bmp=Image(crop.Width,crop.Height);
        using(var g=Graphics.FromImage(bmp)) surface.Paint(g,crop);
        return bmp;
    }
    static Bitmap Paint(GlassSurface surface) { return Paint(surface,new Rectangle(Point.Empty,surface.Card.Size)); }
    static int[] Read(Bitmap bmp) {
        var data=bmp.LockBits(new Rectangle(Point.Empty,bmp.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try {
            var px=new int[bmp.Width*bmp.Height];
            Marshal.Copy(data.Scan0,px,0,px.Length);
            return px;
        } finally {bmp.UnlockBits(data);}
    }
    static void EqualCrop(Bitmap reference,Bitmap part,Point offset) {
        int[] a=Read(reference), b=Read(part);
        for(int y=0;y<part.Height;y++) for(int x=0;x<part.Width;x++)
            if(a[(offset.Y+y)*reference.Width+offset.X+x]!=b[y*part.Width+x])
                throw new Exception("Subregion or origin changed a reconstructed pixel");
        checks++;
    }
    static double Edge(Bitmap bmp,bool across) {
        int length=across?bmp.Width:bmp.Height;
        Func<int,int> sample=x=>across?bmp.GetPixel(x,bmp.Height/2).R:bmp.GetPixel(bmp.Width/2,x).G;
        double middle=(sample(38)+sample(length-39))/2.0;
        int x0=39;
        while(x0<length-38 && sample(x0)<middle)x0++;
        Check(x0<length-38 && sample(x0)>sample(x0-1),"Edge missing");
        return x0-.5+(middle-sample(x0-1))/(sample(x0)-sample(x0-1));
    }
    static void Crops() {
        Console.WriteLine("\nMapping: signed screen (-3467,-2113) 3200x2000. X/Y step midpoint error in physical px.");
        Console.WriteLine("Scale   raw 3200x2000    host 640x400    whole vs subcrop / translated origin");
        using(var full=Image(3200,2000)) using(var small=Image(640,400)) {
            foreach(var src in new[]{full,small}) using(var g=Graphics.FromImage(src)) {
                int dx=2075*src.Width/3200,dy=720*src.Height/2000;
                g.Clear(Color.FromArgb(24,26,100));
                using(var red=new SolidBrush(Color.FromArgb(224,26,100)))g.FillRectangle(red,dx,0,src.Width,dy);
                using(var green=new SolidBrush(Color.FromArgb(24,226,100)))g.FillRectangle(green,0,dy,dx,src.Height);
                using(var both=new SolidBrush(Color.FromArgb(224,226,100)))g.FillRectangle(both,dx,dy,src.Width,src.Height);
            }
            foreach(float k in Dpi) {
                var card=Card(k);
                double[] errors={0,0};
                foreach(var style in Styles) for(int i=0;i<2;i++) {
                    var src=i==0?full:small;
                    var local=new Rectangle(1913,577,card.Width,card.Height);
                    var crop=new Rectangle(P(17,k),P(83,k),P(381,k),P(225,k));
                    using(var surface=new GlassSurface(src,Screen,card,k,style,i==1))
                    using(var reference=Paint(surface))
                    using(var part=Paint(surface,crop))
                    using(var moved=new GlassSurface(src,new Rectangle(0,0,3200,2000),local,k,style,i==1))
                    using(var shifted=Paint(moved)) {
                        Check(surface.HasSource && surface.Style==style,"Source or mode");
                        errors[i]=Math.Max(errors[i],Math.Max(Math.Abs(Edge(reference,true)-162),Math.Abs(Edge(reference,false)-143)));
                        EqualCrop(reference,part,crop.Location);
                        EqualCrop(reference,shifted,Point.Empty);
                    }
                }
                Console.WriteLine("{0,4}%      {1,6:F3}            {2,6:F3}        exact / exact",k*100,errors[0],errors[1]);
                Check(errors[0]<=1.5 && errors[1]<=3,"Step offset");
            }
            var off=Card(1);off.X=Screen.Left-1;
            using(var a=new GlassSurface(full,Screen,off,1,GlassStyle.Clear))
            using(var b=new GlassSurface(null,Screen,Card(1),1,GlassStyle.Clear))
            using(var v=Paint(a))using(var z=Paint(b)){
                Check(!a.HasSource&&!b.HasSource,"Out-of-bounds must not read another monitor");
                EqualCrop(v,z,Point.Empty);
            }
        }
    }
    static double Mean(Color c) { return (c.R+c.G+c.B)/3d; }
    static Color Solid(Color color,int kind) {
        var card=Card(2);
        using(var source=Image(640,400)) {
            using(var g=Graphics.FromImage(source))g.Clear(color);
#if LEGACY
            if(kind==3) {
                // Synthetic texture only. These are private fields on our own test assembly.
                var legacy=typeof(Amadeus.DesktopGlass);
                const System.Reflection.BindingFlags priv=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic;
                legacy.GetField("texture",priv).SetValue(null,source);
                legacy.GetField("screen",priv).SetValue(null,Screen);
                using(var result=Image(card.Width,card.Height)) {
                    using(var g=Graphics.FromImage(result)) {
                        g.Clear(Color.FromArgb(251,253,255));
                        Amadeus.DesktopGlass.Paint(g,new Rectangle(Point.Empty,card.Size),card.Location,2,149);
                    }
                    legacy.GetField("texture",priv).SetValue(null,null);
                    return result.GetPixel(card.Width/2,card.Height/2);
                }
            }
#endif
            using(var surface=new GlassSurface(source,Screen,card,2,(GlassStyle)kind))
            using(var result=Paint(surface))return result.GetPixel(card.Width/2,card.Height/2);
        }
    }
    static void Transmission() {
        Console.WriteLine("\nCenter sRGB response (not optical alpha): mean RGB slope between grays 16 and 240.");
        Console.WriteLine("Mode       gray16   gray128  gray240  #3C5569 ->  measured   nominal  delta(pp)");
        int count=3;
#if LEGACY
        count=4;
#endif
        for(int i=0;i<count;i++){
            double[] y=new double[3];
            int[] levels={16,128,240};
            for(int j=0;j<3;j++) {
                int v=levels[j];
                var sample=Solid(Color.FromArgb(v,v,v),i);
                y[j]=Mean(sample);
                if(i==2)Check(sample.ToArgb()==SystemColors.Window.ToArgb(),"Contrast background");
                if(i<2) {
                    double wash=(i==0?12:51)/256d;
                    Check(Math.Abs(sample.R-v*(1-wash)-253*wash)<1.5 && Math.Abs(sample.G-v*(1-wash)-253*wash)<1.5 &&
                        Math.Abs(sample.B-v*(1-wash)-251*wash)<1.5,"Unexpected tint");
                }
            }
            var host=Solid(Color.FromArgb(60,85,105),i);
            double measured=100*(y[2]-y[0])/224,nominal=i==0?100*244/256d:i==1?100*205/256d:0;
            Console.WriteLine("{0,-9} {1,6:F2}   {2,6:F2}   {3,6:F2}    #{4:X6}     {5,5:F2}%    {6}",
                i==3?"Legacy149":((GlassStyle)i).ToString(),y[0],y[1],y[2],host.ToArgb()&0xffffff,measured,
                i==3?"n/a":String.Format("{0,5:F2}%    {1:+0.00;-0.00;0.00}",nominal,measured-nominal));
            if(i<3)Check(Math.Abs(measured-nominal)<1,"Center transmission error above 1 pp");
        }
#if LEGACY
        Console.WriteLine("Legacy149 directly calls DesktopGlass.Paint with its own 149 tint on #FBFDFF. Paint only.");
#endif
    }
    static double Band(float k,GlassStyle style,int period,bool prefiltered) {
        int w=P(512,k),h=P(100,k),a=P(64,k);
        using(var src=Image(w,h)) {
            using(var g=Graphics.FromImage(src)) for(int x=0;x<w;x++) {
                int c=(int)Math.Round(128+100*Math.Sin(2*Math.PI*(x+.5)/(k*period)));
                using(var brush=new SolidBrush(Color.FromArgb(c,c,c)))g.FillRectangle(brush,x,0,1,h);
            }
            var extent=new Rectangle(-1248,-384,w,h);
            using(var s=new GlassSurface(src,extent,extent,k,style,prefiltered))
            using(var result=Paint(s)) {
                double input=0,output=0;
                for(int x=a;x<w-a;x++) {
                    double basis=Math.Sin(2*Math.PI*(x+.5)/(k*period));
                    input+=basis*src.GetPixel(x,h/2).R;
                    output+=basis*result.GetPixel(x,h/2).R;
                }
                return Math.Abs(output/input);
            }
        }
    }
    static void Frequency() {
        Console.WriteLine("\nSinusoidal modulation retained, including tint. Low = 192 DIP period, high = 24 DIP.");
        Console.WriteLine("Scale      Clear low/high     Frost low/high    preblurred path high (Clear/Frost)");
        foreach(float k in Dpi) {
            double cl=Band(k,GlassStyle.Clear,192,false),ch=Band(k,GlassStyle.Clear,24,false);
            double fl=Band(k,GlassStyle.Frost,192,false),fh=Band(k,GlassStyle.Frost,24,false);
            double cp=Band(k,GlassStyle.Clear,24,true),fp=Band(k,GlassStyle.Frost,24,true);
            Console.WriteLine("{0,4}%       {1,5:F1}% /{2,5:F1}%       {3,5:F1}% /{4,5:F1}%       {5,5:F1}% /{6,5:F1}%",
                k*100,cl*100,ch*100,fl*100,fh*100,cp*100,fp*100);
            Check(cl>.85&&fl>.60&&ch<.42&&fh<.1&&fh<ch&&cp>.8&&fp>.65,"Frequency separation");
        }
    }
    // Independent check from actual reconstructed, composited pixels, not LowestRatio.
    static double Linear(int level) {
        double s=level/255d;
        return s<=.04045?s/12.92:Math.Pow((s+.055)/1.055,2.4);
    }
    static double L(Color c) {return .2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);}
    static void Ink() {
        Console.WriteLine("\nReadInk on dark, bright and mixed spans. Min actual ratio over every run pixel after local shading.");
        Console.WriteLine("Scale     Clear / Frost   protected runs / total (both styles)");
        foreach(float k in Dpi) {
            double[] min={21,21};int shaded=0,runs=0;
            var card=Card(k);
            var crop=new Rectangle(P(17,k),P(48,k),P(400,k),P(280,k));
            using(var src=Image(card.Width,card.Height)) {
                using(var g=Graphics.FromImage(src)) {
                    g.Clear(Color.FromArgb(15,22,34));
                    g.FillRectangle(Brushes.White,card.Width/2,0,card.Width,card.Height);
                }
                foreach(var style in Styles)
                using(var s=new GlassSurface(src,card,card,k,style))
                using(var dst=Paint(s,crop)) {
                    var outside=dst.GetPixel(2,2);
                    for(int n=0;n<6;n++){
                        int region=n%3;
                        var run=new Rectangle(P(region==0?20:region==1?260:76,k),P(12+43*n,k),P(region==2?250:114,k),P(21,k));
                        Color ink;
                        using(var g=Graphics.FromImage(dst))ink=s.ReadInk(g,crop.Location,run,n>=3);
                        double fg=L(ink);
                        if(region<2) Check(region==0?fg>.5:fg<.15,"Ink polarity");
                        for(int y=run.Top;y<run.Bottom;y++)for(int x=run.Left;x<run.Right;x++){
                            double bg=L(dst.GetPixel(x,y));
                            min[(int)style]=Math.Min(min[(int)style],(Math.Max(fg,bg)+.05)/(Math.Min(fg,bg)+.05));
                        }
                    }
                    Check(s.ProtectedRuns==2&&s.SampleCount==6,"Only mixed runs need backing");
                    Check(outside==dst.GetPixel(2,2),"Shading must stay local");
                    shaded+=s.ProtectedRuns;runs+=s.SampleCount;
                }
            }
            Console.WriteLine("{0,4}%      {1,5:F2} / {2,5:F2}        {3} / {4}",k*100,min[0],min[1],shaded,runs);
            Check(min[0]>=4.5&&min[1]>=4.5,"Measured text backing below 4.5");
        }
    }
    static string Timing(double[] ms) {
        Array.Sort(ms);
        return String.Format("{0,7:F3} / {1,7:F3}",ms[ms.Length/2],ms[(int)Math.Ceiling(.95*ms.Length)-1]);
    }
    static void GraySweep() {
        // Dense small swatches exercise the transition where foreground selection flips.
        // The prefiltered path retains sharp changes between the two halves of each run.
        const int cols=16,cell=64,rows=16,high=40;
        var card=new Rectangle(-2150,-1760,cols*cell,rows*high);
        bool passed=true;
        using(var src=Image(card.Width,card.Height)) {
            foreach(var style in Styles) {
                double min=21;
                string worst="";
                int backed=0;
                foreach (int spread in new[]{0,96,224}){
                    using(var g=Graphics.FromImage(src))for(int n=0;n<256;n++) {
                        int x=n%cols*cell,y=n/cols*high;
                        int lo=Math.Max(0,n-spread/2),hi=Math.Min(255,n+spread/2);
                        using(var a=new SolidBrush(Color.FromArgb(lo,lo,lo)))
                        using(var b=new SolidBrush(Color.FromArgb(hi,hi,hi))) {
                            g.FillRectangle(a,x,y,cell/2,high);
                            g.FillRectangle(b,x+cell/2,y,cell/2,high);
                        }
                    }
                    using(var s=new GlassSurface(src,card,card,1,style,true))
                    using(var dst=Paint(s)){
                        for(int n=0;n<256;n++){
                            var rect=new Rectangle(n%cols*cell+14,n/cols*high+12,36,16);
                            Color ink;
                            using(var g=Graphics.FromImage(dst))ink=s.ReadInk(g,Point.Empty,rect,false);
                            double fg=L(ink);
                            for(int y=rect.Top;y<rect.Bottom;y++) for(int x=rect.Left;x<rect.Right;x++) {
                                double bg=L(dst.GetPixel(x,y));
                                double ratio=(Math.Max(fg,bg)+.05)/(Math.Min(fg,bg)+.05);
                                if(ratio<min){
                                    min=ratio;
                                    worst=String.Format("gray pair {0}/{1}, ink #{2:X6}, composited #{3:X6}",
                                        Math.Max(0,n-spread/2),Math.Min(255,n+spread/2),
                                        ink.ToArgb()&0xffffff,dst.GetPixel(x,y).ToArgb()&0xffffff);
                                }
                            }
                        }
                        backed+=s.ProtectedRuns;
                    }
                }
                Console.WriteLine("{0} host-path gray sweep, 768 runs: min {1:F3} ({2}), {3} protected",style,min,worst,backed);
                passed&=min>=4.5;
            }
        }
        Check(passed,"Gray sweep below 4.5");
    }
    static void Bench() {
        Console.WriteLine("\nLocal GDI+ bitmap only, 438x412 DIP at 200% (876x824). ms median / p95, nearest rank.");
        Console.WriteLine("Warmup 3 builds + 12 paints. No input generation, disposal, host sampling, text or window cost.");
        Console.WriteLine("Input                       build n=31          cached full paint n=101");
        var card=Card(2);
        using(var target=Image(card.Width,card.Height))
        using(var g=Graphics.FromImage(target))
        foreach(bool pre in new[]{false,true})
        using(var src=Image(pre?640:3200,pre?400:2000)){
            using(var source=Graphics.FromImage(src))
            using(var gradient=new LinearGradientBrush(new Rectangle(Point.Empty,src.Size),Color.Navy,Color.Beige,43f))
                source.FillRectangle(gradient,0,0,src.Width,src.Height);
            foreach(var style in Styles){
                var watch=new Stopwatch();
                var build=new double[31];var cached=new double[101];
                var rect=new Rectangle(Point.Empty,card.Size);
                for(int i=-3;i<build.Length;i++){
                    watch.Restart();
                    using(var layer=new GlassSurface(src,Screen,card,2,style,pre)){
                        watch.Stop();
                        if(i>=0)build[i]=watch.Elapsed.TotalMilliseconds;
                        if(i==build.Length-1) {
                            for(int j=-12;j<cached.Length;j++) {
                                watch.Restart();
                                layer.Paint(g,rect);g.Flush(FlushIntention.Sync);
                                watch.Stop();
                                if(j>=0)cached[j]=watch.Elapsed.TotalMilliseconds;
                            }
                            using(var repeat=Paint(layer))EqualCrop(target,repeat,Point.Empty);
                        }
                    }
                }
                Console.WriteLine("{0,-24} {1}        {2}",style+(pre?" preblurred 640x400":" raw 3200x2000"),Timing(build),Timing(cached));
            }
        }
    }
    [STAThread]
    static int Main() {
        System.Threading.Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        try {
            Console.WriteLine("GlassSurface | isolated .NET Framework x64 | synthetic memory bitmaps only");
            Check(!System.Windows.Forms.SystemInformation.HighContrast,"OS high contrast overrides both translucent styles");
            Crops();Transmission();Frequency();Ink();GraySweep();Bench();
            Console.WriteLine("\nPASS {0} assertions. No physical display changes, screen pixels or running host used.",checks);
            return 0;
        } catch(Exception ex) {Console.WriteLine("FAIL: "+ex.Message);return 1;}
    }
}
