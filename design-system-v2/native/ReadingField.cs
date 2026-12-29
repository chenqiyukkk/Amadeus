using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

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
