using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using Amadeus.ClearUI;
using Field=Amadeus.ClearUI.GlassSurface.ReadingField;

// Same paint order as ClearTranscript: crop the plate, paint the reading field,
// inspect the pixels before any glyph, focus, selection or scrollbar is drawn.
static class ReadingTests {
    static readonly float[] Scales={.75f,1,1.25f,1.5f,2};
    static readonly string[] Scenes={"solid","daylight","night","mosaic","gray","filtered","contrast"};
    static readonly double[] Y=Linear();
    static int assertions,failures,paints;
    static long covered,outside;
    static int outsideMax;
    static double minimum=21;
    static string worstCase="";
    static void Check(bool ok,string name) {
        assertions++;
        if(!ok && ++failures<12)Console.WriteLine("FAIL "+name);
    }
    static double[] Linear(){
        var lut=new double[256];
        for(int i=0;i<256;i++){
            double v=i/255d;
            lut[i]=v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4);
        }
        return lut;
    }
    static double Light(int c) {return .2126*Y[(c>>16)&255]+.7152*Y[(c>>8)&255]+.0722*Y[c&255];}
    static int Px(int value,float k){return (int)Math.Round(value*k,MidpointRounding.AwayFromZero);}
    static Rectangle Box(int x,int y,int w,int h,float k){
        return new Rectangle(Px(x,k),Px(y,k),Px(w,k),Px(h,k));
    }
    static Rectangle Area(float k){return Box(19,106,400,202,k);}
    static Rectangle Card(float k){return new Rectangle(-1483,-1127,Px(438,k),Px(412,k));}
    static List<Rectangle> Rows(float k){
        return new List<Rectangle>{
            Box(4,-8,249,21,k),Box(4,19,176,21,k),Box(4,57,379,21,k),
            Box(4,83,141,21,k),Box(4,124,326,19,k),Box(4,150,193,19,k),Box(4,190,283,19,k)};
    }
    static Bitmap Bitmap32(int w,int h){return new Bitmap(w,h,PixelFormat.Format32bppPArgb);}
    static int[] Pixels(Bitmap bmp,int[] data=null) {
        bool write=data!=null;
        if(!write)data=new int[bmp.Width*bmp.Height];
        var locked=bmp.LockBits(new Rectangle(Point.Empty,bmp.Size),write?ImageLockMode.WriteOnly:ImageLockMode.ReadOnly,
            PixelFormat.Format32bppPArgb);
        try{
            if(write)Marshal.Copy(data,0,locked.Scan0,data.Length);
            else Marshal.Copy(locked.Scan0,data,0,data.Length);
        } finally {bmp.UnlockBits(locked);}
        return data;
    }
    static Bitmap Scene(string id,float k) {
        // Actual bitmap inputs, generated deterministically at each density.
        var size=Card(k).Size;
        var src=id=="filtered"?Bitmap32(176,165):Bitmap32(size.Width,size.Height);
        var data=new int[src.Width*src.Height];
        int[] hues={0x161a20,0xfffffa,0x102230,0x8a2430,0xebf8ff,0x247bb8,0x17151f,0xe9caa3};
        for(int y=0;y<src.Height;y++)for(int x=0;x<src.Width;x++){
            int u=x*438/src.Width,v=y*412/src.Height;
            int c;
            switch(id) {
                case "solid": c=0x3c5569;break;
                case "daylight":c=((163+u/5)<<16)|((205+v/11)<<8)|248;break;
                case "gray":c=(103+u/17)*0x10101;break;
                case "night":
                    c=((u+v/2)%179<22 || (v%191)<12)?0xfff4cd:0x08121e+(u%31)*0x10101;break;
                case "filtered":
                    int level=(int)(128+69*Math.Sin(u/31d)+55*Math.Cos(v/23d));
                    c=level*0x10101;break;
                default: c=hues[((u+v/3)/59+3*(v/63))%8];break;
            }
            data[y*src.Width+x]=unchecked((int)0xff000000)|c;
        }
        Pixels(src,data);
        return src;
    }
    static int[] Render(Field field,GlassSurface s,Rectangle area,List<Rectangle> lines) {
        using(var view=Bitmap32(area.Width,area.Height)){
            using(var g=Graphics.FromImage(view)) {
                s.Paint(g,area);
                if(field!=null) field.Apply(g,s,area,lines);
            }
            paints++;
            return Pixels(view);
        }
    }
    static int Difference(int a,int b) {
        return Math.Max(Math.Abs((a&255)-(b&255)),Math.Max(
            Math.Abs(((a>>8)&255)-((b>>8)&255)),Math.Abs(((a>>16)&255)-((b>>16)&255))));
    }
    static bool Equal(int[] a,int[] b){
        if(a.Length!=b.Length)return false;
        for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;
        return true;
    }
    static double Inspect(Field field,int[] pixels,Rectangle area,List<Rectangle> lines,string id) {
        double min=21;
        int ink=field.Foreground(false).ToArgb(),sub=field.Foreground(true).ToArgb();
        Check((Light(ink)>.18)==(Light(sub)>.18),id+" mixed polarity");
        for(int i=0;i<lines.Count;i++){
            var r=Rectangle.Intersect(lines[i],new Rectangle(Point.Empty,area.Size));
            int color=field.Foreground(i>=4).ToArgb();
            Check(color==(i>=4?sub:ink),id+" foreground changed");
            double fg=Light(color);
            for(int y=r.Top;y<r.Bottom;y++)for(int x=r.Left;x<r.Right;x++){
                int c=pixels[y*area.Width+x];
                double bg=Light(c);
                double ratio=(Math.Max(fg,bg)+.05)/(Math.Min(fg,bg)+.05);
                if(ratio<min)min=ratio;
                if(ratio<minimum) {
                    minimum=ratio;
                    worstCase=String.Format("{0} row {1} pixel ({2},{3}) #{4:X6} on #{5:X6}",
                        id,i+1,x,y,color&0xffffff,c&0xffffff);
                }
                covered++;
            }
        }
        Check(min>=4.5,id+" actual contrast "+min.ToString("F3"));
        return min;
    }
    static void Local(int[] basis,int[] drawn,Rectangle area,Rectangle text,float k,string id){
        // Conservative envelope for map padding, feather and interpolation support.
        var band=Rectangle.Inflate(text,Px(26,k),Px(22,k));
        int max=0,inside=0;
        for(int y=0,i=0;y<area.Height;y++)for(int x=0;x<area.Width;x++,i++){
            int delta=Difference(basis[i],drawn[i]);
            if(!band.Contains(x,y)){outside++;max=Math.Max(max,delta);}
            else if(delta>2)inside++;
        }
        outsideMax=Math.Max(outsideMax,max);
        Check(max<=2,id+" outside mask delta "+max);
        if(id.StartsWith("mosaic"))Check(inside>0,id+" missing active correction");
    }
    static double Validate(Field field,float k,string name,GlassStyle style){
        if(name=="contrast")style=GlassStyle.Contrast;
        var area=Area(k);var card=Card(k);
        string id=String.Format("{0} {1} {2}%",name,style,k*100);
        using(var source=Scene(name,k))
        using(var s=new GlassSurface(source,card,card,k,style,name=="filtered")){
            var rows=Rows(k);
            var baseline=Render(null,s,area,rows);
            var first=Render(field,s,area,rows);
            int ink=field.Foreground(false).ToArgb(),sub=field.Foreground(true).ToArgb();
            double min=Inspect(field,first,area,rows,id);
            var same=Render(field,s,area,new List<Rectangle>(rows));
            Check(Equal(first,same),id+" repeat");
            rows.Reverse();
            Check(Equal(first,Render(field,s,area,rows)),id+" order-dependent mask");
            rows.Reverse();
            rows.Add(rows[0]);
            Check(Equal(first,Render(field,s,area,rows)),id+" duplicate row changed mask");
            rows=Rows(k);
            for(int j=0;j<rows.Count;j++){
                var r=rows[j];r.Offset(0,-Px(6,k));rows[j]=r;
            }
            var shifted=Render(field,s,area,rows);
            min=Math.Min(min,Inspect(field,shifted,area,rows,id+" scrolled"));
            Check(ink==field.Foreground(false).ToArgb()&&sub==field.Foreground(true).ToArgb(),id+" scrolling changed foreground");
            // Solid Frost's #627686 with #FCFDFF is only 4.63:1, below the
            // component's 4.95:1 correction target. It should receive local shading.
            if(name=="solid"&&style==GlassStyle.Frost)Check(!Equal(first,baseline),id+" missing threshold correction");
            else if(name=="solid"||name=="daylight"||name=="contrast")Check(Equal(first,baseline),id+" unnecessary shade");
            if(name=="contrast")Check(ink==SystemColors.WindowText.ToArgb(),id+" system foreground");
            var single=Box(94,75,208,25,k);
            rows.Clear();rows.Add(single);
            Local(baseline,Render(field,s,area,rows),area,single,k,id);
            rows.Clear();
            Check(Equal(baseline,Render(field,s,area,rows)),id+" empty retained mask");
            rows=Rows(k);
            Check(Equal(first,Render(field,s,area,rows)),id+" changed line list reused stale mask");
            var moved=area;moved.Offset(Px(4,k),-Px(13,k));
            using(var fresh=new Field()) {
                var expected=Render(fresh,s,moved,rows);
                var actual=Render(field,s,moved,rows);
                Check(Equal(expected,actual) && fresh.Foreground(false)==field.Foreground(false),id+" stale viewport");
                min=Math.Min(min,Inspect(field,actual,moved,rows,id+" moved"));
                Check(Equal(first,Render(field,s,area,rows)),id+" stale source or bounds");
            }
            return min;
        }
    }
    static string Profile(double[] times){
        Array.Sort(times);
        return String.Format("{0:F3}/{1:F3}",times[times.Length/2],times[(int)Math.Ceiling(.95*times.Length)-1]);
    }
    static void Timing() {
        var card=Card(2);var area=Area(2);var rows=Rows(2);
        var first=rows[1];var next=first;next.Offset(0,8);
        using(var source=Scene("mosaic",2))
        using(var s=new GlassSurface(source,card,card,2,GlassStyle.Clear))
        using(var dst=Bitmap32(area.Width,area.Height))
        using(var g=Graphics.FromImage(dst))
        using(var field=new Field()){
            s.Paint(g,area);
            var watch=new Stopwatch();
            double[] scroll=new double[61],cached=new double[61];
            for(int i=-5;i<61;i++) {
                rows[1]=i%2==0?first:next;
                foreach(var sample in new[]{scroll,cached}){
                    watch.Restart();field.Apply(g,s,area,rows);g.Flush(FlushIntention.Sync);watch.Stop();
                    if(i>=0)sample[i]=watch.Elapsed.TotalMilliseconds;
                }
            }
            Console.WriteLine("Apply only, Clear mosaic 200%, 800x404 px, 61 warm samples. Median/p95 ms, changed rows {0}, unchanged {1}.",
                Profile(scroll),Profile(cached));
        }
    }
    [STAThread]
    static int Main() {
        System.Threading.Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        try {
            if(System.Windows.Forms.SystemInformation.HighContrast)throw new Exception("OS overrides translucent modes");
            Console.WriteLine("ReadingField | GDI+ memory surfaces | physical pixels before glyphs, no host or screen");
            Console.WriteLine("Minimum ratio computed independently over visible portions of primary and translation rows.");
            Console.WriteLine("Seven rows including partially clipped first/last rows. Initial, scrolled and moved viewport.");
            Console.WriteLine("Source          mode        75%      100%      125%      150%      200%");
            using(var field=new Field())
            foreach(string scene in Scenes) foreach(var style in new[]{GlassStyle.Clear,GlassStyle.Frost}) {
                if(scene=="contrast"&&style==GlassStyle.Frost)continue;
                var values=new List<string>();
                foreach(float scale in Scales) values.Add(Validate(field,scale,scene,style).ToString("F3").PadLeft(9));
                Console.WriteLine("{0,-15} {1,-9} {2}",scene,scene=="contrast"?"Contrast":style.ToString(),String.Join(" ",values));
            }
            Console.WriteLine("Worst actual {0:F3} on {1}.",minimum,worstCase);
            Console.WriteLine("Foreground consistency, duplicate/order invariance, source/area/row invalidation and identical repaint checks.");
            Console.WriteLine("Outside single run + 26x22 DIP margins: max RGB channel delta {0}/255 over {1} pixels.",outsideMax,outside);
            Console.WriteLine("Filtered = synthetic low-frequency 176x165 input on preblurred path. Others use raw input.");
            Timing();
            Console.WriteLine("{0} {1} assertions, {2} offscreen renders, {3} row pixels evaluated.",failures==0?"PASS":"FAIL",assertions,paints,covered);
            return failures==0?0:1;
        } catch(Exception e){Console.WriteLine("FAIL "+e.Message);return 1;}
    }
}
