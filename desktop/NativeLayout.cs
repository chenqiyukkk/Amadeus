using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Amadeus
{
    // Explicit native-host calls only. The ordinary preview does not inject the script.
    internal static class NativeLayout
    {
        internal static Task<string> Apply(Stage stage, Screen screen,
            int heightPercent = 72, string position = "center")
        {
            if (screen == null) throw new ArgumentNullException("screen");
            return Apply(stage, screen.Bounds, screen.WorkingArea, heightPercent, position);
        }

        internal static Task<string> Apply(Stage stage, Rectangle bounds, Rectangle work,
            int heightPercent = 72, string position = "center",bool interior=false)
        {
            if (heightPercent != 58 && heightPercent != 72 && heightPercent != 80)
                throw new ArgumentOutOfRangeException("heightPercent");
            if (position != "left" && position != "center" && position != "right")
                throw new ArgumentOutOfRangeException("position");
            if (!bounds.Contains(work) || work.Width < 64 || work.Height < 64 ||
                bounds.Width > 16384 || bounds.Height > 16384)
                throw new ArgumentException("Invalid physical wallpaper work area.");

            var insets = new[] { work.Left - bounds.Left, work.Top - bounds.Top,
                bounds.Right - work.Right, bounds.Bottom - work.Bottom };
            string args = new JavaScriptSerializer().Serialize(new object[] { heightPercent, position, insets, interior });
            // SendPixels may still be in flight on the first host call.
            string script = "(()=>{const f=document.getElementById('field'), a=window.amadeusLayout;" +
                "if(!a || !f || f.width!==" + bounds.Width + " || f.height!==" + bounds.Height +
                ")return null; return a.set(..." + args + ")?a.measure():false;})()";
            return Read(stage, script);
        }

        internal static Task<string> Measure(Stage stage)
        {
            return Read(stage, "window.amadeusLayout?.measure()||null");
        }

        static async Task<string> Read(Stage stage, string script)
        {
            if (stage == null) throw new ArgumentNullException("stage");
            for (int attempt = 0; attempt < 50; ++attempt)
            {
                if (!stage.Wallpaper || !stage.Animated2D || !stage.Ready || stage.Paused ||
                    stage.View.IsDisposed || stage.View.InvokeRequired || stage.Core == null ||
                    stage.Core.Source != stage.Url)
                    throw new InvalidOperationException("Native layout requires an active local full-body view.");
                string result = await stage.Core.ExecuteScriptAsync(script);
                if (result == "false") throw new InvalidOperationException("Native layout rejected.");
                if (!String.IsNullOrEmpty(result) && result != "null") return result;
                await Task.Delay(50);
            }
            throw new TimeoutException("Native layout geometry unavailable.");
        }
    }
}
