// Construct controls without displaying them. Only use DCs from our own in-memory bitmaps.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
class PaintFlags {
    class Face:Button {
        internal Face(int variant) {
            if(variant==1) {
                UseVisualStyleBackColor=false;UseMnemonic=false;
                FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
                SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
            }
            if(variant==2) {
                FlatStyle=FlatStyle.Flat;UseVisualStyleBackColor=false;BackColor=Color.Transparent;
                SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
                    ControlStyles.OptimizedDoubleBuffer|ControlStyles.SupportsTransparentBackColor,true);
                FlatAppearance.BorderSize=0;
            }
            if(variant==3) {
                FlatStyle=FlatStyle.Flat;UseVisualStyleBackColor=false;
                SetStyle(ControlStyles.Opaque,false);
            }
        }
        internal bool Inspect(int index){
            bool opaque=GetStyle(ControlStyles.Opaque);
            Console.WriteLine("OBSERVED variant="+index+" Opaque="+opaque+
                " UserPaint="+GetStyle(ControlStyles.UserPaint)+" AllPainting="+GetStyle(ControlStyles.AllPaintingInWmPaint)+
                " optimized="+GetStyle(ControlStyles.OptimizedDoubleBuffer)+" handleCreated="+IsHandleCreated);
            return opaque;
        }
    }
    static void Pattern(Graphics g,int seed) {
        g.Clear(seed==1?Color.FromArgb(221,37,154):Color.FromArgb(24,153,56));
        using(var f=new Font("Microsoft YaHei UI",16,FontStyle.Regular,GraphicsUnit.Pixel)){
            g.DrawString("屏幕 1   3200 × 2000",f,Brushes.White,0,0);
        }
    }
    static Bitmap Draw(bool clear,int seed){
        var b=new Bitmap(210,68,PixelFormat.Format32bppArgb);
        using(var output=Graphics.FromImage(b)) {
            var area=new Rectangle(0,0,b.Width,b.Height);
            var manager=BufferedGraphicsManager.Current;
            using(var prior=manager.Allocate(output,area))Pattern(prior.Graphics,seed);
            using(var next=manager.Allocate(output,area)){
                var g=next.Graphics;
                if(clear)g.Clear(Color.FromArgb(69,92,110));
                g.FillEllipse(Brushes.White,160,22,28,28);
                next.Render(output);
            }
        }
        return b;
    }
    static int Compare(bool clear){
        int diff=0;
        using(var a=Draw(clear,1))
        using(var b=Draw(clear,2)){
            for(int y=0;y<a.Height;y++)for(int x=0;x<a.Width;x++){
                if(a.GetPixel(x,y)!=b.GetPixel(x,y))diff++;
            }
        }
        return diff;
    }
    [STAThread] public static int Main(){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        bool blocked=false;
        for(int i=0;i<4;i++)using(var f=new Face(i)){bool flag=f.Inspect(i);if(i==1)blocked=flag;}
        int untreated=Compare(false),repaint=Compare(true);
        Console.WriteLine("OBSERVED two reused buffers 210x68 changed pixels without base="+untreated+" after opaque fill="+repaint+" modeled chat risk="+(blocked&&untreated>0));
        return repaint==0?0:2;
    }
}
