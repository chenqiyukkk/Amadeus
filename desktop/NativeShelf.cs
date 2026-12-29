using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Amadeus.Orbit;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Amadeus
{
    internal sealed partial class Stage
    {
        // Use the existing pointer, layout, CSS and orbit bundle only.
        internal static string ShelfOrbitScript() { return OrbitScript(); }
    }

    internal sealed partial class NativeShelf : IDisposable
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);

        sealed class Pane : Form
        {
            internal readonly bool Test = Program.NativeTest;
            internal readonly WebView2 View;
            internal readonly string Url = Stage.Origin + "/wallpaper.html?preview=1&shelf=" + Guid.NewGuid().ToString("N");
            internal readonly TaskCompletionSource<bool> Loaded = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            internal CoreWebView2 Core { get { return View.CoreWebView2; } }
            internal Rectangle Area { get; set; }
            internal Rectangle Frame { get; set; }
            internal OrbitHost Host;
            internal bool Ready, Orbit, Asking, Hovered;
            internal TaskCompletionSource<bool> ReleaseInFlight;
            internal int Entries, Leaves, Blocked;
            internal double Ratio;
            protected override bool ShowWithoutActivation { get { return Test; } }
            protected override CreateParams CreateParams
            {
                get {
                    var p = base.CreateParams;
                    p.ExStyle = (p.ExStyle & ~0x40000) | 0x80; // WS_EX_TOOLWINDOW
                    if (Test) p.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                    return p;
                }
            }

            internal Pane()
            {
                Text = "Amadeus · 快捷面板";
                FormBorderStyle = FormBorderStyle.None;
                AutoScaleMode = AutoScaleMode.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = MaximizeBox = MinimizeBox = TopMost = false;
                BackColor = Color.FromArgb(49,72,93);
                View = new WebView2 { Dock = DockStyle.Fill, TabStop = false,
                    DefaultBackgroundColor = BackColor, AllowExternalDrop = false };
                Controls.Add(View);
            }
        }

        readonly Action<string> command;
        readonly Action<double,double> hover;
        Pane current;
        bool disposed;

        internal NativeShelf(Action<string> command, Action<double,double> hover)
        {
            if (command == null || hover == null) throw new ArgumentNullException();
            this.command = command;
            this.hover = hover;
        }

        internal bool Visible { get { return current != null && current.Visible; } }

        static bool Allowed()
        {
            return Program.Native && (!Program.Verify || (Program.Experience && Program.NativeTest));
        }

        bool Active(Pane p)
        {
            if (disposed || current != p || !Allowed() || !p.Ready || !p.Visible || !p.Enabled ||
                p.IsDisposed || p.View.IsDisposed || p.Core == null || p.Core.Source != p.Url ||
                p.Bounds != p.Frame || !p.Area.Contains(p.Frame)) return false;
            if (p.Test) return !SystemInformation.VirtualScreen.IntersectsWith(p.Frame);
            return GetForegroundWindow() == p.Handle && Screen.FromHandle(p.Handle).WorkingArea == p.Area &&
                p.Ratio == GetDpiForWindow(p.View.Handle) / 96.0 * p.View.ZoomFactor;
        }

        internal async Task Open(CoreWebView2Environment env, Rectangle workArea, float dpiScale, Rectangle actor, bool fixture=false)
        {
            if (disposed || current != null || !Allowed()) return;
            if (fixture && !Program.Experience) throw new InvalidOperationException();
            if (env == null || !(dpiScale >= .5f && dpiScale <= 8)) throw new ArgumentException();
            int w = Math.Min((int)(760 * dpiScale), (int)(workArea.Width * .55));
            int h = Math.Min((int)(468 * dpiScale), (int)(workArea.Height * .58));
            if (w < 300 * dpiScale || h < 225 * dpiScale) throw new InvalidOperationException("快捷面板空间不足。");
            if (Program.NativeTest && SystemInformation.VirtualScreen.IntersectsWith(workArea)) {
                int dx=SystemInformation.VirtualScreen.Left-workArea.Right-300;
                workArea.Offset(dx,0);actor.Offset(dx,0);
            }
            int gap=Math.Min((int)(20*dpiScale),workArea.Width/20);
            int left=actor.Left-workArea.Left, right=workArea.Right-actor.Right;
            bool onLeft=left>right;
            int room=Math.Max(left,right)-2*gap;
            if(room>=300*dpiScale)w=Math.Min(w,room);
            var p = current = new Pane { Area = workArea };
            p.Frame = new Rectangle(onLeft?workArea.Left+gap:workArea.Right-w-gap,
                workArea.Top + (workArea.Height - h) / 2, w, h);
            if(p.Test)NativeReport.Write("shelf clear of actor="+!p.Frame.IntersectsWith(actor));
            try
            {
                p.Bounds = p.Frame;
                p.Deactivate += (s,e) => { if (!p.Asking && current == p) Hide(); };
                p.FormClosing += (s,e) => {
                    if (current == p && e.CloseReason == CloseReason.UserClosing) {
                        e.Cancel = true;
                        Queue(p, Hide);
                    }
                };
                p.KeyPreview = true;
                p.KeyDown += (s,e) => {
                    if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Queue(p,Hide); }
                };
                if (p.Test && SystemInformation.VirtualScreen.IntersectsWith(p.Frame)) throw new InvalidOperationException();
                p.Show();
                if (p.Bounds != p.Frame) p.Bounds = p.Frame;
                if (p.Bounds != p.Frame || !p.Area.Contains(p.Bounds)) throw new InvalidOperationException();
                await p.View.EnsureCoreWebView2Async(env);
                if (current != p) return;
                Configure(p);
                var assets = Path.Combine(Program.Home, "wallpaper");
                Func<string,string> read = file => File.ReadAllText(Path.Combine(assets,file));
                var js = new JavaScriptSerializer();
                var css = read(@"mac\shell.css") + "\n" + read(@"native-shelf\menu.css");
                var scripts = Stage.ShelfOrbitScript() +
                    "window.amadeusMacCSS=" + js.Serialize(css) + ";\n" +
                    read(@"mac\shell.js") + "\n;\n" + read(@"native-shelf\shelf.js");
                await p.Core.AddScriptToExecuteOnDocumentCreatedAsync(
                    "if(window===window.top && location.href===" + js.Serialize(p.Url) + "){\n" + scripts + "\n}");
                if (current != p) return;
                p.Core.Navigate(p.Url);
                if (await Task.WhenAny(p.Loaded.Task, Task.Delay(9000)) != p.Loaded.Task || !await p.Loaded.Task)
                    throw new InvalidDataException("快捷面板未加载。");
                if (current != p) return;
                if (await p.Core.ExecuteScriptAsync("document.body.dataset.shelf==='ready' && !!window.AmadeusOrbit") != "true")
                    throw new InvalidDataException("快捷面板脚本未加载。");
                if (current != p) return;
                p.Ratio = GetDpiForWindow(p.View.Handle) / 96.0 * p.View.ZoomFactor;
                p.Ready = true;
                if (!Active(p)) throw new InvalidOperationException("未确认快捷栏的前台状态。");
                NativeReport.Write("loaded native-shelf Mac+Orbit js/css sha256="+NativeReport.Digest(scripts));
                if (!fixture) p.Host = new OrbitHost(p.Url);
                Present(p);
            }
            catch
            {
                if (current != p) return;
                Hide();
                throw;
            }
        }

        void Configure(Pane p)
        {
            var c = p.Core;
            var settings = c.Settings;
            settings.AreHostObjectsAllowed = settings.AreDefaultContextMenusEnabled = settings.AreDevToolsEnabled = false;
            settings.AreDefaultScriptDialogsEnabled = settings.AreBrowserAcceleratorKeysEnabled = false;
            settings.IsStatusBarEnabled = settings.IsZoomControlEnabled = false;
            settings.IsWebMessageEnabled = true;
            c.IsMuted = true;
            c.PermissionRequested += (s,e) => e.State = CoreWebView2PermissionState.Deny;
            c.NewWindowRequested += (s,e) => e.Handled = true;
            c.DownloadStarting += (s,e) => e.Cancel = true;
            c.FrameNavigationStarting += (s,e) => e.Cancel = true;
            bool started = false;
            c.NavigationStarting += (s,e) => {
                if (current != p || e.Uri != p.Url || started) e.Cancel = true;
                else started = true;
            };
            c.ProcessFailed += (s,e) => { p.Loaded.TrySetResult(false); Queue(p, Hide); };
            c.NavigationCompleted += (s,e) => p.Loaded.TrySetResult(current == p && e.IsSuccess && c.Source == p.Url);
            var html = File.ReadAllBytes(Path.Combine(Program.Home,@"wallpaper\native-shelf\index.html"));
            c.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
            c.WebResourceRequested += (s,e) => {
                string uri = e.Request.Uri;
                if (current == p && e.Request.Method == "GET" && uri == p.Url &&
                    e.ResourceContext == CoreWebView2WebResourceContext.Document)
                    e.Response = c.Environment.CreateWebResourceResponse(new MemoryStream(html,false),200,"OK",
                        "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\n" +
                        "Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; img-src data:; " +
                        "connect-src 'none'; frame-ancestors 'none'; form-action 'none'; base-uri 'none'");
                else if (!uri.StartsWith("data:image/",StringComparison.Ordinal))
                    e.Response = c.Environment.CreateWebResourceResponse(null,403,"Forbidden","Cache-Control: no-store");
            };
            c.WebMessageReceived += (s,e) => {
                if (current != p || !p.Ready || p.Asking || e.Source != p.Url || c.Source != p.Url) return;
                string text;
                try { text = e.TryGetWebMessageAsString(); }
                catch (Exception) { return; }
                if (String.IsNullOrEmpty(text) || text.Length > 85) return;
                // Native dialogs must never be opened inside a WebView callback.
                string sender = e.Source;
                Queue(p, () => Receive(p, sender, text));
            };
        }

        void Queue(Pane p, Action action)
        {
            if (current != p || p.IsDisposed) return;
            try {
                p.BeginInvoke((Action)(() => {
                    if (current != p) return;
                    try { action(); }
                    catch (Exception) { if (current == p) Hide(); }
                }));
            }
            catch (InvalidOperationException) { }
        }

        void Present(Pane p)
        {
            if (!Active(p)) return;
            var r = p.Frame;
            int top = (int)Math.Ceiling(32 * p.Ratio), bottom = (int)Math.Ceiling(77 * p.Ratio);
            var safe = new Rectangle(r.Left,r.Top+top,r.Width,r.Height-top-bottom);
            var center = new Rectangle(r.Left + r.Width/3,r.Top,r.Width/3,r.Height);
            double scale = r.Height < 335*p.Ratio ? .72 : .96;
            string json;
            if (p.Test && p.Host==null)
                json = TestOrbit(p,top,bottom,scale);
            else
            {
                var ids = p.Host.Choose(false).Where(item => item.kind == "system").Select(i => i.id).ToArray();
                json = p.Host.Present(ids, r, safe, center, p.Ratio, false, scale);
                if(p.Test)CheckReadOnlyPlan(p,json);
            }
            p.Orbit = p.Host==null ? p.Test : p.Host.Enabled;
            p.Core.PostWebMessageAsJson(json);
            if (!p.Orbit) Notice(p,"系统图标不可用，可继续使用菜单。");
            else if(p.Host!=null && !String.IsNullOrEmpty(p.Host.Warning))Notice(p,"部分系统图标无法核验，已略过。");
        }

        static void Notice(Pane p, string text)
        {
            p.Core.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new { type="shelf-note", text }));
        }

        void Leave(Pane p)
        {
            if (!p.Hovered) return;
            p.Hovered = false;
            ++p.Leaves;
            hover(Double.NaN, Double.NaN);
        }

        void DismissOrbit(Pane p)
        {
            p.Orbit = false;
            Leave(p);
            p.Core.PostWebMessageAsJson(p.Host==null ? "{\"type\":\"orbit\",\"enabled\":false}" : p.Host.Hide());
        }

        void Receive(Pane p, string sender, string text)
        {
            if (text == "shelf.close")
            {
                if (p.Test && p.ReleaseInFlight != null)
                {
                    // A WebView may never finish the CDP mouseReleased promise
                    // if disposed before its callback. Keep only this test view
                    // alive until the dispatch completes or its deadline passes.
                    CloseAfterDispatch(p,p.ReleaseInFlight.Task);
                }
                else Hide();
                return;
            }
            if (text == "shelf.leave") { Leave(p); return; }
            if (p.Asking || !Active(p)) return;
            if (text.StartsWith("shelf.hover.",StringComparison.Ordinal) && p.Orbit)
            {
                string[] values = text.Split('.');
                int x,y;
                if (values.Length != 4 ||
                    !Int32.TryParse(values[2],NumberStyles.None,CultureInfo.InvariantCulture,out x) ||
                    !Int32.TryParse(values[3],NumberStyles.None,CultureInfo.InvariantCulture,out y) ||
                    x<0 || y<0 || x>10000 || y>10000) return;
                p.Hovered = true;
                ++p.Entries;
                hover((p.Frame.Left - p.Area.Left + x * .0001 * p.Frame.Width) / p.Area.Width,
                      (p.Frame.Top - p.Area.Top + y * .0001 * p.Frame.Height) / p.Area.Height);
                return;
            }
            if (text == "mac.orbit") { if (p.Orbit) DismissOrbit(p); else Present(p); return; }
            if (p.Test) { ++p.Blocked; return; }
            if (text == "summon" || text == "mac.front" || text == "mac.folded" ||
                text == "mac.full" || text == "mac.pause")
            {
                Hide();
                command(text == "summon" ? text : text.Substring(4));
                return;
            }
            if (!text.StartsWith("orbit.",StringComparison.Ordinal) || !p.Orbit || !p.Host.Enabled) return;
            var plan = p.Host.Review(sender,p.Core.Source,text,true);
            if (!p.Host.Enabled) { DismissOrbit(p); return; }
            if (plan.Status != "confirm")
            {
                if (plan.Status == "failed") Notice(p,"无法核验目标，请稍后重试。");
                return;
            }
            p.Asking = true;
            try
            {
                bool yes = Active(p) && OrbitPicker.Ask(p,plan);
                bool valid = Active(p) && p.Host.Enabled;
                var result = p.Host.Decide(plan,yes,valid ? p.Core.Source : "",valid);
                plan = null;
                if (yes && valid && result.Status == "requested") Hide();
                else if (current == p && !valid) Hide();
                else if (yes && current == p) Notice(p,"项目已变更或确认过期，未核实打开结果。");
            }
            finally
            {
                p.Asking = false;
                if (plan != null && current == p && p.Host.Enabled) p.Host.Decide(plan,false,"",false);
            }
        }

        async void CloseAfterDispatch(Pane p, Task sent)
        {
            await Task.WhenAny(sent, Task.Delay(1200));
            if (current == p) Hide();
        }

        internal void Hide()
        {
            var p = current;
            if (p == null) return;
            current = null;
            p.Ready = false;
            p.Loaded.TrySetResult(false);
            if (p.Host != null) p.Host.Dispose();
            try { Leave(p); }
            finally {
                p.Hide();
                p.Dispose();
            }
        }

        public void Dispose()
        {
            disposed = true;
            Hide();
        }
    }
}
