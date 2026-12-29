using System;
using System.Diagnostics;
using System.Reflection;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections;
using System.Windows.Forms;
using System.Threading;
namespace Amadeus {
 static class GalleryMotionTests {
   const BindingFlags BF=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static|BindingFlags.Instance;
   static object G(object w,string key){return w.GetType().GetField(key,BF).GetValue(w);}
   static object A(object w,string key,params object[] p){return w.GetType().GetMethod(key,BF).Invoke(w,p);}
   static void Set(object w,string key,object value){w.GetType().GetField(key,BF).SetValue(w,value);}
   static void Need(bool pass,string name){if(!pass)throw new Exception(name);}
   static MethodInfo Reader=typeof(GestureBook).GetMethod("LoadReel",BF);
   static Bitmap Load(string root,int index){return (Bitmap)Reader.Invoke(null,new object[]{root,index});}
   static void Pump(int n){var watch=Stopwatch.StartNew();do{Application.DoEvents();Thread.Sleep(6);}while(watch.ElapsedMilliseconds<n);}
   static long Mark(Control c,string dest){
     using(var b=new Bitmap(c.Width,c.Height)){
       c.DrawToBitmap(b,c.ClientRectangle);
       if(dest!=null)b.Save(dest);
       long hash=1;int hair=0,cx=0;
       for(int y=2;y<b.Height*0.57;y+=3)for(int i=3;i<b.Width;i+=4){
          var p=b.GetPixel(i,y);
          if(p.R>p.B+20&&p.G<126){hair++;cx+=i;}
          hash=unchecked(hash*7823+p.ToArgb());
       }
       Need(hair>24&&cx>hair*b.Width*.2&&cx<hair*b.Width*.8,"preview clipped or missing");
       return hash;
     }
   }
   static void Columns(Bitmap image,int slot){
     int w=GesturePosters.TileW,h=GesturePosters.TileH,z=GesturePosters.Bleed,a=GesturePosters.Across;
     for(int index=0;index<GesturePosters.Counts[slot];index++){
       int dx=index%a*(w+2*z)+z,dy=index/a*(h+2*z)+z;
       int ink=0,area=0,total=0,px=0;
       for(int y=0;y<h;y+=6)for(int x=0;x<w;x+=6) {
         var c=image.GetPixel(x+dx,y+dy);total++;
         if(c.A<155)continue;
         Need(x>0&&y>0,"preview outside top or left edge "+slot+"/"+index);
         if(c.R>c.B+22 && c.G<129){ink++;px+=x;}
         area++;
       }
       Need(area>total*.071 && area<total*.76 && ink>total*.007 && px>w*.11*ink&&px<w*.89*ink,
          "wrong image placement "+slot+"/"+index+" "+ink+" "+area+" of "+total);
     }
   }
   static void Timed(Form w,string dest,bool classic){
     var all=(IList)G(w,"all");var one=(Control)all[0];var other=(Control)all[4];
     Need(GetSheet(w)==null,"preloading"); var prior=Mark(one,null);
     Set(w,"allowMotion",false);A(w,"Preview",one);Pump(330);
     Need(G(w,"audition")==null,"reduced motion");
     Set(w,"allowMotion",true);
     A(w,"Preview",one);Pump(55);A(w,"Release",one);
     Need(G(w,"audition")==null&&GetSheet(w)==null,"brief hover");
     A(w,"Preview",one);Pump(50);A(w,"Preview",other);A(w,"Release",one);
     Need(G(w,"audition")==other,"focus was stolen");
     A(w,"Preview",one);var timer=Stopwatch.StartNew();while(GetSheet(w)==null&&timer.ElapsedMilliseconds<4000)Pump(16);
     Need(GetSheet(w)!=null&&timer.ElapsedMilliseconds>=160,"hover loading");
     Need((int)G(w,"slot")== (classic?0:49),"wrong wardrobe");
     Pump(300);
     var during=Mark(one,Path.Combine(dest,classic?"hover.png":"hover-lab.png"));
     Need(during!=prior,"motion not painted");
     Pump(300);Need(Mark(one,null)!=during,"playback froze");
     ((TextBox)G(w,"find")).Text="拍手";
     Need(GetSheet(w)==null&&G(w,"audition")==null,"kept preview after filter");
     ((TextBox)G(w,"find")).Text="";
     Need(((IList)G(w,"order")).Count==0,"changed playback plan");
     A(w,"Preview",one);Pump(260);
     A(w,"Release",one);Pump(60);
     Need(GetSheet(w)==null&&G(w,"audition")==null,"late decoding result");
     Need(Mark(one,null)==prior,"original cover not restored");
   }
   static object GetSheet(object w){return G(w,"strip");}
   [STAThread] static int Main(string[] args){
    try{
     Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
     var root=Path.GetFullPath(args[0]);var dest=Path.GetFullPath(args[1]);Directory.CreateDirectory(dest);
     Need(Reader!=null,"missing signed gallery motion reader");
     var timer=Stopwatch.StartNew();
     Need(GesturePosters.Counts.Length==98,"two costumes and a spin each");
     for(int i=0;i<98;i++){
       using(var image=Load(root,i)){Need(image!=null&&image.Width>150&&image.Height>150,"bad preview "+i);Columns(image,i);}
     }
     Console.WriteLine("PASS all 98 native decodes in "+timer.ElapsedMilliseconds+"ms");
     Need(Load(root,-1)==null&&Load(root,98)==null&&Load(dest,0)==null,"invalid index or path");
     var sub=@"avatar\offline-stage\ensemble\gestures-motion.pak";
     var tamper=Path.Combine(dest,"fixture");
     var f=Path.Combine(tamper,sub);
     Directory.CreateDirectory(Path.GetDirectoryName(f));
     var bytes=File.ReadAllBytes(Path.Combine(root,sub));
     bytes[87]^=4;File.WriteAllBytes(f,bytes);
     Need(Load(tamper,0)==null,"accepted wrong hash");
     using(var ok=Load(tamper,1)){Need(ok!=null,"unrelated sheet was refused");}
     File.WriteAllBytes(f,bytes.Take(32).ToArray());Need(Load(tamper,1)==null,"accepted truncated motion");
     foreach(var classic in new[]{true,false}){
       using(var w=new GestureBook(new Point(-27000,-27000),classic,root)){
        var h=w.Handle;A(w,"Arrange",new Rectangle(0,0,1500,1000),1.25f);
        Timed(w,dest,classic);
        var tile=((IList)G(w,"all"))[2];
        A(w,"Preview",tile);Pump(237);
       }
       Pump(60);
     }
     Console.WriteLine("PASS hover, keyboard focus, reduced motion, switching, cancellation, corruption, suffix check and disposal");
     return 0;
    }catch(Exception e){Console.WriteLine(e.ToString());return 1;}
   }
 }
}
