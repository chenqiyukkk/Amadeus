using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace Amadeus
{
    internal static class Check
    {
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int command);
        static string Log { get { return Path.Combine(Program.Output, Program.PauseCheck ? (Program.Baseline ? "pause-before.txt" : "pause-after.txt") : Program.MotionCheck ? "motion-4k.txt" : Program.WallCheck ? "wallpaper.txt" : Program.ActionCheck ? "actions.txt" : Program.Local ?
            (Program.Seed ? "first-start.txt" : "restart.txt") : Program.ForceDemo ? "placeholder.txt" : "normal.txt"); } }
        internal static bool Passed;
        internal static void Write(string line) {
            if(Program.Experience)NativeReport.Write(line);
            else File.AppendAllText(Log, line + Environment.NewLine);
        }
        internal static void Begin()
        {
            Directory.CreateDirectory(Program.Output);
            File.WriteAllText(Log, DateTimeOffset.Now.ToString("o") + Environment.NewLine);
            Write("OS " + Environment.OSVersion.Version + " / " + Environment.ProcessorCount + " logical CPUs");
        }
        internal static void Error(Exception ex)
        {
            Write("FAIL " + ex.GetType().Name + " " + ex.Message + Environment.NewLine + ex.StackTrace);
        }
        internal static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
            Write("PASS " + message);
        }

        static Dictionary<int, double> Sample(ControlWindow ui, out long bytes)
        {
            var pids = ui.Browser.GetProcessInfos().Select(p => p.ProcessId)
                .Concat(new[] { Process.GetCurrentProcess().Id, ui.ServiceId }).Where(id => id > 0).Distinct().ToArray();
            var result = new Dictionary<int, double>();
            bytes = 0;
            foreach (int id in pids)
            {
                try
                {
                    using (var p = Process.GetProcessById(id))
                    {
                        result[id] = p.TotalProcessorTime.TotalSeconds;
                        bytes += p.PrivateMemorySize64;
                    }
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
            }
            return result;
        }

        internal static async Task<double> Measure(ControlWindow ui, string phase, int duration = 3200)
        {
            await Task.Delay(450);
            var core = ui.Player.Core;
            bool paused = ui.Player.Paused;
            bool suspended = core.IsSuspended;
            long unused;
            // Take both readings on the page. A slow WebView IPC or process
            // snapshot must not add callbacks to the numerator alone.
            string reading = Program.Experience ? "[+document.body.dataset.frames,performance.now()]" :
                "[window.checkFrames, performance.now()]";
            var json = new System.Web.Script.Serialization.JavaScriptSerializer();
            var start = paused ? null : json.Deserialize<double[]>(await core.ExecuteScriptAsync(reading));
            var baseline = Sample(ui, out unused);
            var watch = Stopwatch.StartNew();
            await Task.Delay(duration);
            long bytes;
            var end = Sample(ui, out bytes);
            double time = watch.Elapsed.TotalSeconds;
            var finish = paused ? null : json.Deserialize<double[]>(await core.ExecuteScriptAsync(reading));
            double rate = 0;
            if (!paused)
            {
                if (finish[1] <= start[1] || finish[0] < start[0])
                    throw new InvalidOperationException("Page restarted during frame measurement.");
                rate = (finish[0] - start[0]) * 1000 / (finish[1] - start[1]);
            }
            var delta = end.Where(p => baseline.ContainsKey(p.Key)).Sum(p => p.Value - baseline[p.Key]);
            bool motion=Program.MotionCheck && (phase=="4k-unrecorded" || phase=="4k-captured");
            Write(String.Format(CultureInfo.InvariantCulture,
                "{0} target={1} "+(Program.MotionCheck||Program.PauseCheck||Program.Experience?"draws/s":"rAF/s")+"={2} seconds={3:F2} CPU={4:F2}% private={5:F1}MiB pids={6} suspended={7}",
                phase, motion ? 30 : ui.Player.Rate, paused ? "n/a" : rate.ToString("F2", CultureInfo.InvariantCulture),
                time, 100 * delta / time / Environment.ProcessorCount, bytes / 1048576d, end.Count, suspended));
            if (Program.PauseCheck || Program.Experience)
            {
                var roles=ui.Browser.GetProcessInfos().ToDictionary(p=>p.ProcessId,p=>p.Kind.ToString());
                roles[Process.GetCurrentProcess().Id]="Host";
                roles[ui.ServiceId]="Service";
                var totals=new Dictionary<string,double>();
                foreach (var pid in end.Keys)
                {
                    string role;
                    if(!roles.TryGetValue(pid,out role)) continue;
                    try { using(var proc=Process.GetProcessById(pid)) {
                        if (!totals.ContainsKey(role)) totals[role]=0;
                        totals[role]+=proc.PrivateMemorySize64/1048576d;
                    }} catch (ArgumentException) {} catch(InvalidOperationException) {}
                }
                Write("Private MiB "+String.Join(" ",totals.Select(k=>k.Key+"="+k.Value.ToString("F1",CultureInfo.InvariantCulture))));
            }
            return rate;
        }

        static async Task Preview(ControlWindow ui)
        {
            string name = Program.ForceDemo ? "placeholder" : "normal";
            using (var bitmap = await Capture(ui, name))
                bitmap.Save(Path.Combine(Program.Output, name + "-window.png"), ImageFormat.Png);
        }

        internal static async Task<Bitmap> Capture(ControlWindow ui, string name = null)
        {
            var view = ui.Player.View;
            var bitmap = new Bitmap(ui.ClientSize.Width, ui.ClientSize.Height);
            using (var data = new MemoryStream())
            try
            {
                await ui.Player.Core.CapturePreviewAsync(name == "record"
                    ? CoreWebView2CapturePreviewImageFormat.Jpeg : CoreWebView2CapturePreviewImageFormat.Png, data);
                data.Position = 0;
                using (var image = Image.FromStream(data))
                {
                    if (name != null && name != "record") image.Save(Path.Combine(Program.Output, name + "-page.png"), ImageFormat.Png);
                    // Combine prints of this application's own controls only. No desktop capture.
                    using (var g = Graphics.FromImage(bitmap))
                    {
                        g.Clear(ui.BackColor);
                        foreach (Control c in ui.Controls.Cast<Control>().Reverse())
                        {
                            if (!c.Visible || c == view.Parent || c.Width < 1 || c.Height < 1) continue;
                            using (var print = new Bitmap(c.Width, c.Height))
                            {
                                c.DrawToBitmap(print, c.ClientRectangle);
                                g.DrawImageUnscaled(print, c.Left, c.Top);
                            }
                        }
                        if (image.Size == view.Parent.Size)
                            g.DrawImageUnscaled(image, view.Parent.Location);
                        else
                            g.DrawImage(image, view.Parent.Bounds);
                        if (Program.WallCheck) ui.DrawOwnPrompt(g);
                    }
                }
                return bitmap;
            }
            catch { bitmap.Dispose(); throw; }
        }

        internal static async Task Run(ControlWindow ui)
        {
            Require(!Screen.AllScreens.Any(s => s.Bounds.IntersectsWith(ui.Bounds)) && !ui.ShowInTaskbar,
                "Isolated normal window off screen");
            await ContractChecks.Run(message => Write("PASS " + message));
            var stage = ui.Player;
            var core = stage.Core;
            Write("WebView2 " + ui.Browser.BrowserVersionString + " " + stage.Url);
            Write("Viewport " + await core.ExecuteScriptAsync("JSON.stringify([innerWidth,innerHeight,devicePixelRatio])"));
            Require(stage.Ready && core.Source == stage.Url && !core.Settings.AreHostObjectsAllowed, "Local document / no host objects");
            Require(stage.Placeholder == (Program.ForceDemo || !File.Exists(Path.Combine(Program.Home, @"..\avatar\index.html"))),
                "Avatar selection / demo fallback");
            await core.ExecuteScriptAsync(@"window.checkFrames = 0; window.checkEvents = [];
                addEventListener('amadeus:state', e => checkEvents.push(e.detail));
                (function count(){ checkFrames++; requestAnimationFrame(count); })();");
            var idle = await Measure(ui, "idle");
            ui.Input.Text = "你好";
            ui.Send.PerformClick();
            await Task.Delay(850);
            Require(!ui.busy && ui.current.action == "wave" && ui.Caption.Text == ui.current.text,
                "Send button to offline reply and subtitle");
            var trace = await core.ExecuteScriptAsync("checkEvents.map(x=>x.state+':'+x.action).join(',')");
            Write("Event trace " + trace);
            Require(trace.Contains("listening:none,thinking:none,speaking:wave"), "JS states in order");
            if (!stage.Placeholder)
            {
                Write("Avatar status " + await core.ExecuteScriptAsync(
                    "[document.body.dataset.state,document.body.dataset.action,document.querySelector('#error')?.hidden]"));
                Require(await core.ExecuteScriptAsync(
                    "document.body.dataset.state==='speaking' && document.body.dataset.ready==='true' && document.querySelector('#error')?.hidden!==false && document.querySelector('#caption')?.hidden") == "true",
                    "Avatar code loaded and received speaking state");
            }
            await Preview(ui);
            double active = await Measure(ui, "speaking");
            ui.Pause.PerformClick();
            await Task.Delay(250);
            Require(stage.Paused && !stage.View.Visible && stage.Rate == 0, "Pause hides view and gates frames");
            await Measure(ui, "pause");
            ui.Pause.PerformClick();
            await Task.Delay(300);
            Require(!stage.Paused && stage.View.Visible && !core.IsSuspended, "Resume from pause");
            // Keep the verification HWND hidden from the taskbar, without synthetic mouse or keyboard input.
            ShowWindow(ui.Handle, 7); // SW_SHOWMINNOACTIVE
            await Task.Delay(400);
            Require(stage.Paused && stage.Rate == 0, "Minimize suspends preview");
            ShowWindow(ui.Handle, 4); // SW_SHOWNOACTIVATE
            await Task.Delay(400);
            Require(!stage.Paused && stage.View.Visible, "Window restored");
            ui.current = new State("speaking", "raise_hand", "演示 \"</script>\" \n 🧪");
            ui.RefreshState();
            await Task.Delay(250);
            Require(await core.ExecuteScriptAsync("checkEvents.at(-1).text.includes('</script>') && checkEvents.at(-1).action==='raise_hand'") == "true",
                "JSON encoding preserves literal markup and gesture");
            Require(idle > 0 && idle < 17 && active > idle && active < 33, "Observed idle/interaction callback rate change");
            var bounds = new Rectangle(SystemInformation.VirtualScreen.Left - 2500, 0, 640, 400);
            using (var parent = new Surface(bounds))
            using (var child = new Surface(bounds))
            {
                parent.Show();
                string error;
                bool mounted = Shell.TestMount(parent, child, out error);
                Require(mounted, "Offscreen Win32 parent, child styles and bounds" + error);
                Require(child.IsHandleCreated && child.Visible, "WinForms recognizes native layer");
                using (var layer = new Stage(child, stage.Placeholder))
                {
                    await layer.OpenAsync(ui.Browser, () => { throw new InvalidOperationException("Layer process failed"); });
                    layer.Update(new State("speaking", "nod", "测试"), false);
                    await Task.Delay(650);
                    Require(layer.View.Visible && layer.View.Size == child.ClientSize &&
                        await layer.Core.ExecuteScriptAsync("!document.hidden") == "true", "WebView visible inside test layer");
                    if (!layer.Placeholder)
                        Require(await layer.Core.ExecuteScriptAsync(
                            "document.body.dataset.ready==='true' && document.querySelector('#caption').textContent==='测试' && !document.querySelector('#caption').hidden") == "true",
                            "Layer renders its own caption");
                    var handle = child.Handle;
                    Require(Shell.ShowLayer(handle, false) && Shell.ShowLayer(handle, true) && child.Visible,
                        "Reversible hide and restore of application-owned child");
                }
                var original = child.Handle;
                child.Dispose();
                Require(NativeWitness.Gone(original),"Old child released before remount");
                using (var next = new Surface(bounds))
                {
                    var gate = new LayerRecovery();
                    Require(gate.Observe(true,false,IntPtr.Zero,false) == LayerRecovery.Decision.Wait &&
                        gate.Observe(true,false,parent.Handle,false) == LayerRecovery.Decision.Wait &&
                        gate.Observe(true,false,parent.Handle,false) == LayerRecovery.Decision.Recreate,
                        "Wait for two matching samples before remount");
                    Require(Shell.TestMount(parent,next,out error),"Remount on isolated parent " + error);
                    using (var replacement = new Stage(next,stage.Placeholder))
                    {
                        await replacement.OpenAsync(ui.Browser,()=>{throw new InvalidOperationException("Replacement failed");});
                        replacement.Update(new State("idle"),false);
                        await Task.Delay(450);
                        Require(replacement.View.Visible && replacement.View.Size == next.ClientSize &&
                            await replacement.Core.ExecuteScriptAsync("!document.hidden") == "true",
                            "Replacement WebView2 attached, live and sized to isolated parent");
                    }
                }
            }
            Write("PASS all");
            Passed = true;
        }
    }
}
