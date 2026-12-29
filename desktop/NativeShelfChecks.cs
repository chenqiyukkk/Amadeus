using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace Amadeus
{
    internal sealed partial class NativeShelf
    {
        static void CheckReadOnlyPlan(Pane p,string json) {
            RequireTest(p);
            if(p.Host==null || !p.Host.Enabled)throw new InvalidOperationException("Stock icons unavailable");
            var data=new JavaScriptSerializer().Deserialize<System.Collections.Generic.Dictionary<string,object>>(json);
            var items=(System.Collections.ArrayList)data["items"];
            var first=(System.Collections.Generic.Dictionary<string,object>)items[0];
            if((string)first["kind"]!="system")throw new InvalidOperationException("Expected stock item");
            var plan=p.Host.Review(p.Url,p.Core.Source,"orbit."+data["session"]+"."+first["id"],true);
            if(plan.Status!="confirm" || p.Host.Decide(plan,false,p.Core.Source,false).Status!="cancelled")
                throw new InvalidOperationException("Cannot review or cancel");
            NativeReport.Write("PASS stock catalog only count="+items.Count+" personal=false host review -> cancelled, no OS click or launch");
        }
        // No file-backed fixtures, catalog, native stock icon or launch sink.
        static string TestPicture(int index)
        {
            using (var picture = new Bitmap(96,96,PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(picture))
            using (var bytes = new MemoryStream())
            using (var pen = new Pen(Color.White,5))
            using (var brush = new LinearGradientBrush(new Rectangle(4,4,88,88),
                new[]{Color.DeepSkyBlue,Color.MediumAquamarine,Color.CornflowerBlue}[index],
                new[]{Color.RoyalBlue,Color.Teal,Color.SlateBlue}[index],65f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillEllipse(brush,4,4,88,88);
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (index == 0)
                {
                    g.DrawRectangle(pen,22,28,52,33);
                    g.DrawLine(pen,48,62,48,70);
                    g.DrawLine(pen,35,70,61,70);
                }
                else if (index == 1)
                {
                    g.DrawLines(pen,new[]{new Point(31,37),new Point(35,72),new Point(61,72),new Point(65,37)});
                    g.DrawLine(pen,25,32,71,32);
                    g.DrawLine(pen,41,24,55,24);
                    for (int x=44; x<=52; x+=8) g.DrawLine(pen,x,46,x,60);
                }
                else
                {
                    for (int y=32; y<=64; y+=16)
                    {
                        g.DrawLine(pen,25,y,71,y);
                        g.FillEllipse(Brushes.White,y==48 ? 52 : 31,y-6,12,12);
                    }
                }
                picture.Save(bytes, ImageFormat.Png);
                return "data:image/png;base64," + Convert.ToBase64String(bytes.ToArray());
            }
        }

        static string TestOrbit(Pane p, int top, int bottom, double scale)
        {
            RequireTest(p);
            var items = new object[3];
            for (int i=0; i<3; i++)
                items[i] = new { id=Guid.NewGuid().ToString("N"), kind="system", icon=TestPicture(i),
                    name=new[]{"模拟电脑","模拟回收站","模拟设置"}[i] };
            return new JavaScriptSerializer().Serialize(new {
                type="orbit", enabled=true, items, mode="arcs", scale, session=Guid.NewGuid().ToString("N"),
                insets=new { top=top / p.Ratio, bottom=bottom / p.Ratio }
            });
        }

        static void RequireTest(Pane p)
        {
            if (!Program.NativeTest || Program.Verify!=Program.Experience || p==null ||
                !p.Test || !p.Ready || !p.Visible || p.ContainsFocus || p.ShowInTaskbar ||
                p.TopMost || p.Core.Source!=p.Url || p.Bounds!=p.Frame || !p.Area.Contains(p.Frame) ||
                p.Width > .55*p.Area.Width || p.Height > .58*p.Area.Height ||
                SystemInformation.VirtualScreen.IntersectsWith(p.Bounds))
                throw new InvalidOperationException("Shelf verification requires a passive offscreen fixture.");
        }

        static async Task AwaitPage(Pane p, string expression, string label)
        {
            for (int i=0; i<50; ++i)
            {
                RequireTest(p);
                if (await p.Core.ExecuteScriptAsync("!!(" + expression + ")")=="true") return;
                await Task.Delay(55);
            }
            throw new InvalidOperationException("Shelf verification: " + label);
        }

        static async Task PointAt(Pane p, string expression, bool click)
        {
            RequireTest(p);
            string point = await p.Core.ExecuteScriptAsync(
                "(()=>{const b=("+expression+").getBoundingClientRect();return b.width&&b.height?" +
                "{x:b.x+b.width/2,y:b.y+b.height/2}:null})()");
            if (!point.StartsWith("{",StringComparison.Ordinal)) throw new InvalidOperationException("Missing shelf target.");
            await p.Core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent","{\"type\":\"mouseMoved\","+point.Substring(1));
            if (!click) return;
            foreach (var kind in new[]{"mousePressed","mouseReleased"})
            {
                RequireTest(p);
                await p.Core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent","{\"type\":\""+kind+
                    "\",\"button\":\"left\",\"clickCount\":1,"+point.Substring(1));
            }
        }

        static async Task Capture(Pane p, string output, string name)
        {
            RequireTest(p);
            var file = Path.Combine(output,name+".png");
            if ((File.GetAttributes(output) & FileAttributes.ReparsePoint)!=0 ||
                (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint)!=0))
                throw new IOException("Refusing redirected screenshot.");
            using (var bytes = new MemoryStream())
            {
                await p.Core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,bytes);
                RequireTest(p);
                bytes.Position=0;
                using (var bitmap = new Bitmap(bytes))
                    if (bitmap.Width<=0 || bitmap.Height<=0 ||
                        bitmap.GetPixel(14,7)==bitmap.GetPixel(14,bitmap.Height/2))
                        throw new InvalidOperationException("Blank shelf capture.");
                File.WriteAllBytes(file,bytes.ToArray());
            }
        }

        internal async Task<string> VerifyAsync(string outputDir)
        {
            var p = current;
            RequireTest(p);
            string prefix=p.Host==null ? "native-shelf" : Program.Experience?"native-stock":"native-attached-shelf";
            const string root = "document.getElementById('amadeus-mac')";
            const string first = "document.getElementById('amadeus-orbit').shadowRoot.querySelector('.item img')";
            const string menu = root + ".shadowRoot.querySelector('header [data-ui=finder]')";
            try
            {
                await AwaitPage(p, "window.AmadeusOrbit?.status()?.visible>=2 && " +
                    "document.getElementById('amadeus-orbit') && " + first + "?.naturalWidth>0 && " +
                    "!document.querySelector('canvas, video, iframe, script, #actor') && " +
                    root + ".shadowRoot.querySelector('nav').offsetWidth>0", "menu, Dock and fixture icons");
                await PointAt(p, first, false);
                await AwaitPage(p, "document.getElementById('amadeus-orbit')?.dataset.looking==='true'", "hover");
                await Task.Delay(280);
                if (!p.Hovered || p.Entries<1) throw new InvalidOperationException("Shelf hover not relayed.");
                await Capture(p,outputDir,prefix);
                await PointAt(p,menu,true);
                await AwaitPage(p, root+".dataset.state==='finder' && "+root+
                    ".shadowRoot.querySelector('.content [data-post=\"mac.orbit\"]').offsetWidth>0", "menu hit");
                await Task.Delay(160);
                if (p.Hovered || p.Leaves<1) throw new InvalidOperationException("Shelf hover not cleared.");
                await Capture(p,outputDir,prefix+"-menu");
                // A DOM click cannot ask the native host to summon, even in this isolated page.
                await p.Core.ExecuteScriptAsync(root+".shadowRoot.querySelector('.content [data-post=summon]').click()");
                await Task.Delay(75);
                if (p.Blocked!=0 || !Active(p)) throw new InvalidOperationException("Unexpected shelf request.");
                p.ReleaseInFlight = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                try
                {
                    Task close = PointAt(p, root+".shadowRoot.querySelector('#shut')",true);
                    if (await Task.WhenAny(close, Task.Delay(950)) == close) await close;
                }
                finally { p.ReleaseInFlight.TrySetResult(true); }
                for (int i=0; i<40 && current==p; ++i) await Task.Delay(40);
                if (Visible || current!=null || !p.IsDisposed) throw new InvalidOperationException("Shelf did not close.");
                return "native shelf "+p.Frame.Width+"x"+p.Frame.Height+
                    " menu, Dock, "+(p.Host==null?"synthetic":"stock system")+" orbit, hover="+p.Entries+" leave="+p.Leaves+
                    ", script rejection, close, no focus or launch";
            }
            finally { if (current==p) Hide(); }
        }
    }
}
