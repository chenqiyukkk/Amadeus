// Built and run only by wrist-preview.ps1 in preview/_wrist-host/<guid>.
// No desktop host, service, capture device, hooks or screen pixels.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal sealed class WristPreview : Form
{
    const string Origin = "https://amadeus.invalid/";
    const string Entry = Origin + "wallpaper.html?view=full&fps=60";
    static readonly Size UHD = new Size(3840, 2160);
    static readonly DirectoryInfo Run = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill, TabStop = false };
    CoreWebView2 Core { get { return view.CoreWebView2; } }
    bool passed, interrupted;

    [STAThread]
    static int Main()
    {
        Guid id;
        if (!Guid.TryParseExact(Run.Name, "N", out id) || Run.Parent.Name != "_wrist-host" ||
            Run.Parent.Parent.Name != "preview" || Run.Parent.Parent.Parent.Name != "kurisu2d" ||
            Directory.Exists(Path.Combine(Run.FullName, "profile"))) return 2;
        try
        {
            // Do not inherit a shared profile, debug pipe or remote debugging
            // flags. These changes apply to this short-lived process only.
            foreach (string name in new[] { "WEBVIEW2_USER_DATA_FOLDER", "WEBVIEW2_BROWSER_EXECUTABLE_FOLDER",
                "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", "WEBVIEW2_PIPE_FOR_SCRIPT_DEBUGGER",
                "WEBVIEW2_WAIT_FOR_SCRIPT_DEBUGGER", "WEBVIEW2_RELEASE_CHANNEL_PREFERENCE" })
                Environment.SetEnvironmentVariable(name, null);
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            using (var window = new WristPreview())
            {
                Application.Run(window);
                return window.passed ? 0 : 1;
            }
        }
        catch (Exception ex) { ReportFailure(ex); return 1; }
    }

    static FileStream NewFile(string name)
    {
        return new FileStream(Path.Combine(Run.FullName, name), FileMode.CreateNew, FileAccess.Write);
    }

    static void ReportFailure(Exception ex)
    {
        using (var writer = new StreamWriter(NewFile("error.txt"))) writer.WriteLine(ex);
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x80; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            return p;
        }
    }

    WristPreview()
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        MaximumSize = new Size(6000, 3600);
        Location = new Point(SystemInformation.VirtualScreen.Left - 5000, 0);
        ClientSize = UHD;
        Controls.Add(view);
        CheckBounds();
    }

    void CheckBounds()
    {
        if (interrupted || ShowInTaskbar || ClientSize != UHD || Bounds.IntersectsWith(SystemInformation.VirtualScreen))
            throw new InvalidOperationException("An off-screen UHD surface is required.");
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            // Set the exact physical size again after WinForms creates the
            // per-monitor-aware handle and chooses its initial device scale.
            Location = new Point(SystemInformation.VirtualScreen.Left - 5000, 0);
            ClientSize = UHD;
            await Record();
            passed = true;
        }
        catch (Exception ex) { ReportFailure(ex); }
        finally { Close(); }
    }

    async Task WaitFor(string expression, string phase, int timeout = 5000)
    {
        var timer = Stopwatch.StartNew();
        do
        {
            CheckBounds();
            string result = await Core.ExecuteScriptAsync(
                "window.__amadeusStageFault || window.trace4k?.error ? -1 : (" + expression + ") ? 1 : 0");
            if (result == "1") return;
            if (result != "0") throw new InvalidOperationException("Stage error during " + phase);
            await Task.Delay(50);
        } while (timer.ElapsedMilliseconds < timeout);
        throw new TimeoutException(phase);
    }

    void Gesture(string action)
    {
        Core.PostWebMessageAsJson(Json.Serialize(new {
            type = "state", detail = new { state = "idle", action, text = "" }
        }));
    }

    async Task Record()
    {
        CheckBounds();
        string module = Run.Parent.Parent.Parent.FullName;
        string desktop = Path.GetFullPath(Path.Combine(module, @"..\..\desktop"));
        byte[] html = File.ReadAllBytes(Path.Combine(module, "index.html"));
        byte[] css = File.ReadAllBytes(Path.Combine(module, "style.css"));
        byte[] js = File.ReadAllBytes(Path.Combine(module, "bundle.js"));
        string bridge = File.ReadAllText(Path.Combine(desktop, "bridge.js"));
        string check = File.ReadAllText(Path.Combine(desktop, @"wallpaper\motion-check.js"));
        string bundle = Encoding.UTF8.GetString(js);
        foreach (string name in new[] { "hands.js", "motion.js", "stage.js", "character.js" })
        {
            string current = File.ReadAllText(Path.Combine(module, name));
            if (String.IsNullOrWhiteSpace(current) || !bundle.Contains(current))
                throw new InvalidDataException("Rebuild bundle.js before recording: " + name);
        }
        string hash;
        using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(js)).Replace("-", "");
        string profile = Path.Combine(Run.FullName, "profile");
        var options = new CoreWebView2EnvironmentOptions();
        options.AdditionalBrowserArguments = "--disable-background-networking --disable-component-update " +
            "--disable-sync --no-pings --no-proxy-server --host-resolver-rules=\"MAP * ~NOTFOUND\"";
        var env = await CoreWebView2Environment.CreateAsync(null, profile, options);
        if (!String.Equals(Path.GetFullPath(env.UserDataFolder).TrimEnd('\\'), profile, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("WebView2 user data path override");
        await view.EnsureCoreWebView2Async(env);
        var core = Core;
        core.IsMuted = true;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDefaultScriptDialogsEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.PermissionRequested += (s, e) => e.State = CoreWebView2PermissionState.Deny;
        core.NewWindowRequested += (s, e) => e.Handled = true;
        core.DownloadStarting += (s, e) => e.Cancel = true;
        core.FrameNavigationStarting += (s, e) => e.Cancel = true;
        core.ProcessFailed += (s, e) => interrupted = true;
        var loaded = new TaskCompletionSource<bool>();
        core.NavigationStarting += (s, e) => e.Cancel = e.Uri != Entry || loaded.Task.IsCompleted;
        core.NavigationCompleted += (s, e) => loaded.TrySetResult(e.IsSuccess && core.Source == Entry);
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All,
            CoreWebView2WebResourceRequestSourceKinds.All);
        // Only serve these three in-memory responses. The page also denies
        // connections via its own CSP. The virtual origin is for bridge.js.
        core.WebResourceRequested += (s, e) => {
            string url = e.Request.Uri;
            byte[] body = url == Entry ? html : url == Origin+"style.css" ? css : url == Origin+"bundle.js" ? js : null;
            if (url.StartsWith("data:", StringComparison.Ordinal)) return;
            if (url == Origin+"favicon.ico") {
                e.Response = env.CreateWebResourceResponse(null, 204, "No Content", "Cache-Control: no-store");
                return;
            }
            if (body == null || e.Request.Method != "GET")
            {
                interrupted = true;
                e.Response = env.CreateWebResourceResponse(null, 403, "Forbidden", "Cache-Control: no-store");
                return;
            }
            string type = body == html ? "text/html" : body == css ? "text/css" : "text/javascript";
            e.Response = env.CreateWebResourceResponse(new MemoryStream(body, false), 200, "OK",
                "Content-Type: " + type + "; charset=utf-8\r\nCache-Control: no-store");
        };
        await core.AddScriptToExecuteOnDocumentCreatedAsync(bridge);
        core.Navigate(Entry);
        if (await Task.WhenAny(loaded.Task, Task.Delay(20000)) != loaded.Task || !await loaded.Task)
            throw new InvalidOperationException("Local navigation did not complete");
        CheckBounds();
        if (view.ClientSize != UHD) throw new InvalidOperationException("WebView2 physical size mismatch");
        core.PostWebMessageAsJson(@"{""type"":""viewport"",""w"":3840,""h"":2160}");
        core.PostWebMessageAsJson(@"{""type"":""rate"",""fps"":12}");
        Gesture("none");
        await WaitFor(@"!document.hidden && document.body.dataset.ready==='true' &&
            document.body.dataset.viewport==='3840x2160' &&
            Math.abs(innerWidth*devicePixelRatio-3840)<2 && Math.abs(innerHeight*devicePixelRatio-2160)<2",
            "initial physical viewport", 12000);
        if (await core.ExecuteScriptAsync(check) != "true")
            throw new InvalidOperationException("4K observation unavailable");
        // Match the desktop acceptance order, preserving both measurements:
        // run from cold without an encoder, then capture the identical events.
        foreach (bool recording in new[] { false, true })
        {
            // Capture the actual selected side alongside the host's unmodified
            // render trace. No overrides of the local clock or random source.
            string arm = @"(() => {
                if (!measure4k(" + (recording ? "true" : "false") + @")) return false;
                const t=window.trace4k, d=document.body.dataset;
                const byFrame=t.handByFrame=Object.create(null);
                const observer=new MutationObserver(()=>{
                    byFrame[d.frames]=d.hand;
                    if (t.result||t.error||window.trace4k!==t) observer.disconnect();
                });
                observer.observe(document.body,{attributeFilter:['data-frames']});
                return true;
            })()";
            if(await core.ExecuteScriptAsync(arm)!="true")
                throw new InvalidOperationException("4K observation failed");
            await Task.Delay(recording ? 3800 : 800);
            Gesture("raise_hand");
            await Task.Delay(2200);
            await WaitFor(@"trace4k.samples.some(s=>s[9]==='raise_hand') &&
                document.body.dataset.action==='none'", "raised hand returned");
            await Task.Delay(650);
            core.PostWebMessageAsJson(@"{""type"":""motion"",""mode"":""collect""}");
            await Task.Delay(2150);
            await WaitFor("trace4k.collected", "stationary pickup");
            await Task.Delay(650);
            Gesture("wave");
            await Task.Delay(2300);
            await WaitFor("trace4k.done", "wave and capture completion", 16000);
            CheckBounds();
            string trace = await core.ExecuteScriptAsync(@"({result:trace4k.result,
                frames:trace4k.samples.map(s=>[...s,trace4k.handByFrame[s[1]]]),
                css:[innerWidth,innerHeight],dpr:devicePixelRatio})");
            using (var writer = new StreamWriter(NewFile(recording?"trace.json":"unrecorded.json"))) writer.Write(trace);
            if (await core.ExecuteScriptAsync(@"(r=>!!(r && r.centered && r.noWalking && r.frontOnly &&
                r.continuous && r.finished && r.tookItem && r.stowed &&
                r.sequence.join(',')==='raise_hand,reach,store,wave' &&
                r.sequence.every(k=>r.metrics[k].frames>=3)))(trace4k.result)") != "true")
                throw new InvalidDataException("Incomplete or off-center gesture sequence");
            if (!recording) {
                await core.ExecuteScriptAsync("delete window.trace4k");
                await Task.Delay(500);
            }
        }
        int length = Int32.Parse(await core.ExecuteScriptAsync("trace4k.bytes.length"));
        if (length <= 0 || length > 67108864 || length % 4 != 0) throw new InvalidDataException("WebM size");
        using (var file = NewFile("capture.webm"))
        {
            const int chunk = 262144;
            for (int i = 0; i < length; i += chunk)
            {
                string part = await core.ExecuteScriptAsync("trace4k.bytes.slice("+i+","+(i+chunk)+")");
                byte[] bytes = Convert.FromBase64String(Json.Deserialize<string>(part));
                file.Write(bytes, 0, bytes.Length);
            }
        }
        using (var writer = new StreamWriter(NewFile("source.json")))
            writer.Write(Json.Serialize(new { bundleSha256 = hash, webView2 = env.BrowserVersionString, entry = Entry }));
    }
}
