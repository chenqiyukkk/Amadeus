// .NET Framework 4.8, C# 5. No desktop host, no Form.Show, no user input.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

internal static class GlassCheck
{
    static readonly string Stage = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Dist = Path.GetFullPath(Path.Combine(Stage, @"..\..\dist"));
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    static string step = "startup";
    static int result = 1;
    const string Policy = "default-src 'none'; style-src 'unsafe-inline'; img-src data:; " +
        "connect-src 'none'; frame-ancestors 'none'; form-action 'none'; base-uri 'none'";
    static void Log(string message) {
        File.AppendAllText(Path.Combine(Stage,"result.txt"), message + Environment.NewLine, Encoding.UTF8);
    }
    static void Require(bool ok) { if (!ok) throw new InvalidOperationException(step); }
    static void Offscreen(Form owner) {
        Require(!owner.Visible && !owner.ContainsFocus && !owner.TopMost && !owner.ShowInTaskbar &&
            !owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen));
    }

    [STAThread]
    static int Main() {
        // A private profile under the disposable build. Ignore inherited WebView overrides.
        foreach (var key in new[]{"USER_DATA_FOLDER","BROWSER_EXECUTABLE_FOLDER",
            "ADDITIONAL_BROWSER_ARGUMENTS","PIPE_FOR_SCRIPT_DEBUGGER","WAIT_FOR_SCRIPT_DEBUGGER"})
            Environment.SetEnvironmentVariable("WEBVIEW2_"+key,null);
        Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR","00000000");
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        EventHandler start = null;
        start = async (s,e) => {
            Application.Idle -= start;
            try {
                var task = Run();
                if (await Task.WhenAny(task, Task.Delay(35000)) != task) throw new TimeoutException();
                await task;
                result = 0;
            }
            catch (Exception ex) {
                Log("FAIL " + step + " " + ex.GetType().Name + " 0x" + ex.HResult.ToString("X"));
            }
            finally { Application.ExitThread(); }
        };
        Application.Idle += start;
        Application.Run(new ApplicationContext());
        return result;
    }
    static async Task Run() {
        step = "read dist";
        var html = File.ReadAllBytes(Path.Combine(Dist,"surface.html"));
        var script = File.ReadAllText(Path.Combine(Dist,"amadeus-glass.inject.js"));
        step = "private environment";
        var options = new CoreWebView2EnvironmentOptions(
            "--disable-background-networking --disable-sync --disable-component-update " +
            "--disable-default-apps --no-first-run --host-resolver-rules=\"MAP * ~NOTFOUND\"");
        var profile = Path.Combine(Stage,"profile");
        var env = await CoreWebView2Environment.CreateAsync(null,profile,options);
        Require(Path.GetFullPath(env.UserDataFolder).TrimEnd('\\').Equals(profile,StringComparison.OrdinalIgnoreCase));
        Log("WebView2 " + env.BrowserVersionString + " | private profile, hidden parent, network requests denied");
        await Check(env,html,script,true);
        await Check(env,html,script,false);
    }
    static async Task Check(CoreWebView2Environment env, byte[] html, string script, bool panel) {
        string surface = panel ? "panel" : "dock";
        string session = panel ? "0123456789abcdef0123456789abcdef" : "fedcba9876543210fedcba9876543210";
        string url = "https://amadeus.invalid/glass.html?surface="+surface+"&session="+session;
        int w = 386, h = panel ? 438 : 156;
        step = surface + " controller";
        using (var owner = new Form { FormBorderStyle=FormBorderStyle.None, ShowInTaskbar=false,
            AutoScaleMode=AutoScaleMode.None, StartPosition=FormStartPosition.Manual,
            Bounds=new Rectangle(SystemInformation.VirtualScreen.Left-2048,-1024,2*w,2*h) }) {
            var controller = await env.CreateCoreWebView2ControllerAsync(owner.Handle);
            try {
                Offscreen(owner);
                controller.ShouldDetectMonitorScaleChanges=false;
                controller.RasterizationScale=2;
                controller.Bounds=new Rectangle(0,0,2*w,2*h);
                controller.DefaultBackgroundColor=Color.Transparent;
                controller.AllowExternalDrop=false;
                controller.IsVisible=true; // The parent HWND remains hidden throughout.
                var core = controller.CoreWebView2;
                var settings=core.Settings;
                settings.AreHostObjectsAllowed=settings.AreDefaultContextMenusEnabled=settings.AreDevToolsEnabled=false;
                settings.AreDefaultScriptDialogsEnabled=settings.AreBrowserAcceleratorKeysEnabled=false;
                settings.IsStatusBarEnabled=settings.IsZoomControlEnabled=false;
                settings.IsPasswordAutosaveEnabled=settings.IsGeneralAutofillEnabled=false;
                settings.IsWebMessageEnabled=true;
                core.IsMuted=true;
                core.PermissionRequested += (s,e) => e.State=CoreWebView2PermissionState.Deny;
                core.NewWindowRequested += (s,e) => e.Handled=true;
                core.DownloadStarting += (s,e) => e.Cancel=true;
                core.FrameNavigationStarting += (s,e) => e.Cancel=true;
                bool started=false, served=false, loaded=false, ready=false, failed=false;
                core.NavigationStarting += (s,e) => { if (e.Uri!=url || started) e.Cancel=true; else started=true; };
                core.NavigationCompleted += (s,e) => loaded=e.IsSuccess && core.Source==url;
                core.ProcessFailed += (s,e) => failed=true;
                core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
                core.WebResourceRequested += (s,e) => {
                    if (!served && e.Request.Method=="GET" && e.Request.Uri==url &&
                        e.ResourceContext==CoreWebView2WebResourceContext.Document) {
                        served=true;
                        e.Response=env.CreateWebResourceResponse(new MemoryStream(html,false),200,"OK",
                            "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nContent-Security-Policy: "+Policy);
                    } else e.Response=env.CreateWebResourceResponse(null,403,"Forbidden","Cache-Control: no-store");
                };
                core.WebMessageReceived += (s,e) => {
                    try {
                        if (ready || e.Source!=url || core.Source!=url) { failed=true; return; }
                        var msg=Json.Deserialize<Dictionary<string,object>>(e.TryGetWebMessageAsString());
                        ready=(string)msg["type"]=="glass.v1" && (string)msg["session"]==session &&
                            (string)msg["surface"]==surface && (string)msg["op"]=="ready" &&
                            (int)msg["revision"]==0 && (int)msg["seq"]==1;
                        if(!ready) failed=true;
                    } catch { failed=true; }
                };
                step=surface+" CSP load";
                await core.AddScriptToExecuteOnDocumentCreatedAsync(
                    "if(window===top && location.href==="+Json.Serialize(url)+"){\n"+script+"\n}");
                core.Navigate(url);
                for(int i=0;i<120 && !(loaded && ready) && !failed;i++) await Task.Delay(50);
                Require(started && served && loaded && core.Source==url);
                step=surface+" ready";
                Require(ready && !failed);
                Offscreen(owner);
                const string root="document.querySelector('#glass')";
                Require(await core.ExecuteScriptAsync(root+".hidden && !!"+root+".shadowRoot")=="true");
                step=surface+" render";
                object state=panel ? (object)new { mode="chat", visible=true, connection="offline",
                    turns=new[]{new{question="你好",answer="你好。"}} } : new {mode="chat",visible=true};
                core.PostWebMessageAsJson(Json.Serialize(new {type="glass.v1",session,surface,revision=1,state}));
                string valid="(()=>{const el="+root+", r=el.shadowRoot,g=r.querySelector('"+(panel?".chat":".dock")+"');"+
                    "return !el.hidden && innerWidth==="+w+" && innerHeight==="+h+
                    " && g?.offsetWidth>0 && getComputedStyle(g).backdropFilter.includes('blur') && "+
                    (panel ? "r.querySelector('.answer')?.textContent.includes('你好。') && !!r.querySelector('textarea')" :
                        "r.querySelectorAll('button.slot').length===5 && g.offsetWidth===342 && g.offsetHeight===76")+"})()";
                bool rendered=false;
                for(int i=0;i<60 && !rendered;i++) {
                    await Task.Delay(40);
                    rendered=await core.ExecuteScriptAsync(valid)=="true";
                }
                if(!rendered) Log("viewport="+await core.ExecuteScriptAsync("[innerWidth,innerHeight,devicePixelRatio]"));
                Require(rendered);
                step=surface+" stale state";
                core.PostWebMessageAsJson(Json.Serialize(new {type="glass.v1",session,surface,revision=1,state=new{visible=false}}));
                core.PostWebMessageAsJson(Json.Serialize(new {type="glass.v1",session="invalid",surface,revision=2,state=new{visible=false}}));
                await Task.Delay(350);
                Require(await core.ExecuteScriptAsync(valid)=="true" && !failed);
                Offscreen(owner);
                step=surface+" preview";
                using(var bytes=new MemoryStream()) {
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,bytes);
                    bytes.Position=0;
                    using(var image=new Bitmap(bytes)) {
                        int clear=0, translucent=0, ink=0;
                        for(int y=0;y<image.Height;y+=3) for(int x=0;x<image.Width;x+=3) {
                            var pixel=image.GetPixel(x,y);
                            if(pixel.A<24) clear++;
                            else if(pixel.A<248) translucent++;
                            else ink++;
                        }
                        Log(surface+" PNG "+image.Width+"x"+image.Height+" | sampled alpha <24="+clear+
                            ", 24..247="+translucent+", >=248="+ink);
                        Require(image.Width==w*2 && image.Height==h*2 && clear>0 && translucent>100 && ink>50);
                    }
                    File.WriteAllBytes(Path.Combine(Stage,surface+".png"),bytes.ToArray());
                }
                step=surface+" hide";
                core.PostWebMessageAsJson(Json.Serialize(new {type="glass.v1",session,surface,revision=2,state=new{visible=false,mode="chat"}}));
                await Task.Delay(160);
                Require(!failed && await core.ExecuteScriptAsync(root+".hidden")=="true");
                Offscreen(owner);
                Log("PASS "+surface+" | exact URL + CSP, ready, ShadowRoot, revision/session guard, transparent capture, hide");
            } finally { controller.Close(); }
        }
    }
}
