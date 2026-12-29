using System;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Reflection;

namespace Amadeus {
    // A separate entry point. Create only the settings control; never show or mount it.
    static class VoicePreferenceLayout {
        [STAThread] static int Main(){
            try {
                foreach(bool cloud in new[]{false,true})
                    foreach(double scale in new[]{.8,1,1.25,1.5,2})Layout(scale,cloud);
                Console.WriteLine("PASS volume and idle voice settings in ten offscreen layouts");
                return 0;
            } catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
        static void Layout(double scale,bool cloud){
            var bounds=new Rectangle(-15000,-10000,(int)Math.Round(772*scale),(int)Math.Round(536*scale));
            string clicked="";
            using(var page=new DesktopSettings(bounds,id=>clicked=id)){
                page.Page=1;page.Voice="日语";page.MiniSpeechAllowed=cloud;
                page.Build();
                var buttons=page.Controls.OfType<Button>().Where(b=>b.Tag is string).ToArray();
                foreach(string id in new[]{"silent","ja","zh","voice-volume-25","voice-volume-50","voice-volume-75","voice-volume-100","voice-asides"}){
                    var b=buttons.SingleOrDefault(item=>(string)item.Tag==id);
                    if(b==null || !b.Enabled || !page.ClientRectangle.Contains(b.Bounds))throw new Exception("unavailable "+id);
                    if(buttons.Any(other=>other!=b && b.Bounds.IntersectsWith(other.Bounds)))throw new Exception("overlap "+id);
                    typeof(Button).GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(b,new object[]{EventArgs.Empty});
                    if(clicked!=id)throw new Exception("wrong callback "+id);
                }
                if(buttons.Any(item=>(string)item.Tag=="mini-voice")!=cloud)throw new Exception("cloud choice changed");
                if(page.Visible)throw new Exception("settings should remain hidden");
            }
        }
    }
}
