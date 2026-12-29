using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using System.Collections;
using System.Collections.Generic;
namespace Amadeus{
  static class GalleryProbe{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    static object Get(object o,string name){return o.GetType().GetField(name,F).GetValue(o);}
    static object Call(object o,string fn,params object[] args){return o.GetType().GetMethod(fn,F).Invoke(o,args);}
    static void Need(bool condition,string msg){if(!condition)throw new Exception(msg);}
    static string[] Ids(object gallery){return ((IEnumerable)Get(gallery,"shown")).Cast<object>().Select(x=>(string)Get(x,"Id")).ToArray();}
    static void Save(Form dialog,string name){
       using(var img=new Bitmap(dialog.ClientSize.Width,dialog.ClientSize.Height)){
          using(var g=Graphics.FromImage(img))g.Clear(dialog.BackColor);
          foreach(Control c in dialog.Controls){
             if(c==Get(dialog,"empty")&&Ids(dialog).Length>0)continue;
             if(c==Get(dialog,"view")&&Ids(dialog).Length==0)continue;
             if(c.Width<1||c.Height<1)continue;
             c.CreateControl();c.DrawToBitmap(img,c.Bounds);
             if(c is Panel){
                foreach(Control cell in (IEnumerable)Get(dialog,"shown")){
                  if(cell.Bottom>c.Height||cell.Top<0)continue;
                  var r=cell.Bounds;r.Offset(c.Left,c.Top);
                  cell.DrawToBitmap(img,r);
                }
             }
          }
          img.Save(name);
       }
    }
    static void CheckThumbnails(IList all,string key){
       foreach(Control cell in all){
          using(var img=new Bitmap(cell.Width,cell.Height)){
             cell.DrawToBitmap(img,cell.ClientRectangle);
             int hair=0,allPixels=0;
             float avg=0;
             for(int y=3;y<img.Width*.58;y+=2)
             for(int x=4;x<img.Width-4;x+=2){
               var pix=img.GetPixel(x,y);
               allPixels++;
               if(pix.R>pix.B+20&&pix.R<196&&pix.G<130){hair++;avg+=x/(float)img.Width;}
             }
             if(hair<allPixels*.013||hair>allPixels*.50 || avg/hair<.12||avg/hair>.88)
              throw new Exception(key+" "+Get(cell,"Id")+" thumbnail not centered/visible "+hair+"/"+allPixels+" center="+avg/hair);
          }
       }
    }
    static void Click(Control o){
        typeof(Control).GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(o,new object[]{EventArgs.Empty});
    }
    [STAThread] static int Main(string[] argv){
       Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
       string root=Path.GetFullPath(argv[0]),to=Path.GetFullPath(argv[1]);Directory.CreateDirectory(to);
       try{
       foreach(string key in new[]{"regular","high","laptop","thin","mini","fallback"}){
          float scale=key=="high"?2:key=="laptop"?1.5f:key=="thin"?1.25f:key=="mini"?2:1;
          var work=key=="thin"?new Rectangle(-1100,0,748,760):key=="mini"?new Rectangle(0,0,1280,670):
             key=="laptop"?new Rectangle(0,0,1366,702):new Rectangle(0,0,1920,1010);
          using(var window=new GestureBook(new Point(-26000,-26000),key!="high",key=="fallback"?to:key=="thin"?root+Path.DirectorySeparatorChar:root)){
             var handle=window.Handle;
             Call(window,"Arrange",work,scale);
             Need(work.Contains(window.Bounds),"form outside workarea "+window.Bounds);
             Need((Get(window,"poster")!=null)==(key!="fallback"),"unexpected poster "+key);
             var all=(IList)Get(window,"all");Need(all.Count==49&&Ids(window).Distinct().Count()==49,"short library");
             var search=(TextBox)Get(window,"find");var section=(ComboBox)Get(window,"section");
             var submit=(Button)Get(window,"submit");
             Need(!submit.Enabled&&section.Items.Count>=7,"initial controls");
             foreach(Control c in window.Controls)
                 Need(c.Width>0&&c.Height>0&&window.ClientRectangle.Contains(c.Bounds),"out of bounds "+c.Name+c.Bounds);
             var view=(Panel)Get(window,"view");
             foreach(Control c in all)Need(c.Right<=view.Width&&c.Left>=0,"cell bounds");
             if(key!="fallback")CheckThumbnails(all,key);
             Click((Control)all[2]); Click((Control)all[0]); Click((Control)all[4]); Click((Control)all[0]);
             var order=(List<string>)Get(window,"order");
             Need(order.SequenceEqual(new[]{"wink","explain"})&&submit.Enabled,"sequence mismatch");
             Save(window,Path.Combine(to,key+".png"));
             search.Text="比心";Need(Ids(window).SequenceEqual(new[]{"heart"}),"Chinese filter");
             search.Text="ウインク";Need(Ids(window).SequenceEqual(new[]{"wink"}),"Japanese filter");
             search.Text="转一圈";Need(Ids(window).SequenceEqual(new[]{"spin"}),"missing spin");
       search.Text="no_such_action";Need(!Ids(window).Any(),"unexpected match");
             search.Text="";section.SelectedIndex=1;Need(Ids(window).Length>1&&Ids(window).Length<49,"group filter");
             Click((Control)Get(window,"allResults"));Need(order.Count>2&&order.Count==order.Distinct().Count(),"selection duplicate");
             Click((Control)Get(window,"clear"));Need(order.Count==0&&!submit.Enabled,"clear");
             section.SelectedIndex=0;search.Text="wave";Call(window,"Play");
             Need(window.Plan.SequenceEqual(new[]{"wave"}),"single result play");
             Console.WriteLine(key+" "+window.ClientSize+" "+scale+"x PASS");
          }
       }
       }catch(Exception e){Console.WriteLine("ERROR "+e);return 1;}
       return 0;
    }
  }
}
