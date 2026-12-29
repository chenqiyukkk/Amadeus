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

internal static class Backdrop
{
    static readonly string Stage = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Root = Path.GetFullPath(Path.Combine(Stage, @"..\..\.."));
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    static string step = "startup";
    static int result = 1;
    const string Policy = "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
        "connect-src 'none'; frame-ancestors 'none'; form-action 'none'; base-uri 'none'";
    static void Log(string message) {
        File.AppendAllText(Path.Combine(Stage,"check.txt"), message + Environment.NewLine, Encoding.UTF8);
    }
    static void Require(bool ok) { if (!ok) throw new InvalidOperationException(step); }
    static void Offscreen(Form owner) {
        Require(!owner.Visible && !owner.ContainsFocus && !owner.TopMost && !owner.ShowInTaskbar &&
            !owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen));
    }

    [STAThread]
    static int Main(string[] args) {
        bool samples=args.Length==1 && args[0]=="--samples";
        if(args.Length>0 && !samples)return 2;
        // A private profile under the disposable build. Ignore inherited WebView overrides.
        foreach (var key in new[]{"USER_DATA_FOLDER","BROWSER_EXECUTABLE_FOLDER",
            "ADDITIONAL_BROWSER_ARGUMENTS","PIPE_FOR_SCRIPT_DEBUGGER","WAIT_FOR_SCRIPT_DEBUGGER"})
            Environment.SetEnvironmentVariable("WEBVIEW2_"+key,null);
        Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR","FF3C5569");
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        EventHandler start = null;
        start = async (s,e) => {
            Application.Idle -= start;
            try {
                var task = Run(samples);
                if (await Task.WhenAny(task, Task.Delay(50000)) != task) throw new TimeoutException();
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

    const string Origin="https://amadeus.invalid";
    const string Url=Origin+"/wallpaper.html?view=full&fps=60";
    static byte[] Asset(string file) { return File.ReadAllBytes(Path.Combine(Root,file)); }
    static async Task CheckPage(CoreWebView2 core, string test) {
        for (int i=0;i<100;i++) {
            if (core.Source==Url && await core.ExecuteScriptAsync("!!("+test+")")=="true") return;
            await Task.Delay(55);
        }
        throw new TimeoutException();
    }

    static string Digest(byte[] bytes) {
        using(var hash=System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","");
    }

    // Read the actual C# verbatim literal, preserving whitespace and line breaks.
    // Refuse a missing/ambiguous definition rather than run a copied JS fallback.
    static string SampleScript() {
        string source=File.ReadAllText(Path.Combine(Root,@"desktop\DesktopGlass.cs"));
        var found=System.Text.RegularExpressions.Regex.Matches(source,
            @"\bconst\s+string\s+capture\s*=\s*@""((?:[^""]|"""")*)""\s*;");
        Require(found.Count==1);
        string code=found[0].Groups[1].Value.Replace("\"\"","\"");
        Require(code.Contains("getElementById('field')") && code.Contains("getElementById('actor')"));
        Log("desktop/DesktopGlass.cs capture verbatim JS SHA256 "+Digest(Encoding.UTF8.GetBytes(code)));
        return code;
    }

    static async Task Sample(CoreWebView2 core, string target, string frame, string script) {
        step="prepare "+target+" sample";
        await CheckPage(core,"document.getElementById('field').width===3200 && "+
            "document.getElementById('field').height===2000 && !document.body.style.backgroundImage");
        if(target=="host") {
            await CheckPage(core,"getComputedStyle(document.body).backgroundColor==='rgb(60, 85, 105)' && "+
                "document.getElementById('field').getContext('2d').getImageData(1600,1000,1,1).data[3]===0");
        } else {
            // Deliberate comparison only. Match the earlier CSS fit, but paint
            // into the local field so the unmodified host sampler can see it.
            string name=target=="light" ? "tidal.svg" : "dusk.png";
            await core.ExecuteScriptAsync("(()=>{window.sampleReady=false;const img=new Image();"+
              "img.onload=()=>{const f=document.getElementById('field'),g=f.getContext('2d'),w=f.width,h=f.height;"+
              "g.save();g.setTransform(1,0,0,1,0,0);g.globalAlpha=1;g.globalCompositeOperation='source-over';"+
              "g.clearRect(0,0,w,h);"+
              (target=="light" ? "g.drawImage(img,0,0,w,h);" :
                "const k=Math.max(w/img.naturalWidth,h/img.naturalHeight),a=img.naturalWidth*k,b=img.naturalHeight*k;"+
                "g.drawImage(img,(w-a)/2,(h-b)/2,a,b);")+
              "g.restore();window.sampleReady=g.getImageData(w/2,h/2,1,1).data[3]===255;};img.src='/"+name+"';})()");
            await CheckPage(core,"window.sampleReady");
        }
        step="DesktopGlass.capture "+target;
        Require(core.Source==Url && await core.ExecuteScriptAsync("Number(document.body.dataset.frames)")==frame);
        string answer=await core.ExecuteScriptAsync(script);
        Require(!String.IsNullOrEmpty(answer) && answer.Length>20 && answer.Length<=2500000 && answer[0]=='"');
        byte[] data=Convert.FromBase64String(answer.Substring(1,answer.Length-2));
        using(var stream=new MemoryStream(data,false))
        using(var bmp=new Bitmap(stream)) {
            Require(bmp.Width==640 && bmp.Height==400);
            var card=new HashSet<int>();
            var center=new HashSet<int>();
            for(int y=96;y<239;y+=2)for(int x=405;x<565;x+=2) {
                card.Add(bmp.GetPixel(x,y).ToArgb());
                center.Add(bmp.GetPixel(x-165,y).ToArgb());
            }
            var edge=bmp.GetPixel(100,100).ToArgb()&0xffffff;
            Log(target+"-sample.png | "+(target=="host"?"existing CSS + field":"comparison in field / "+(target=="light"?"stretch":"center cover"))+
                " | 640x400 | edge #"+edge.ToString("X6")+" | inset card colors "+card.Count+
                " | central colors "+center.Count+" | SHA256 "+Digest(data));
            Require(center.Count>100 && (target=="host" ? edge==0x3c5569 && card.Count<20 : card.Count>100));
        }
        File.WriteAllBytes(Path.Combine(Stage,target+"-sample.png"),data);
    }

    static async Task Run(bool samples) {
        step="local scene assets";
        var assets=new Dictionary<string,byte[]> {
            { Url,Asset(@"avatar\kurisu2d\index.html") },
            { Origin+"/style.css",Asset(@"avatar\kurisu2d\style.css") },
            { Origin+"/bundle.js",Asset(@"avatar\kurisu2d\bundle.js") },
            { Origin+"/tidal.svg",Asset(@"design-system-v1\tidal.svg") },
            { Origin+"/dusk.png",Asset(@"desktop\wallpaper\dusk.png") }
        };
        step="WebView2 environment";
        var options=new CoreWebView2EnvironmentOptions(
            "--disable-background-networking --disable-sync --disable-component-update " +
            "--disable-default-apps --no-first-run --host-resolver-rules=\"MAP * ~NOTFOUND\"");
        var profile=Path.Combine(Stage,"profile");
        var env=await CoreWebView2Environment.CreateAsync(null,profile,options);
        Require(Path.GetFullPath(env.UserDataFolder).TrimEnd('\\').Equals(profile,StringComparison.OrdinalIgnoreCase));
        Log("WebView2 "+env.BrowserVersionString+" | hidden parent, private profile, project files only");
        Log("Document "+Url+" | avatar/kurisu2d/bundle.js "+assets[Origin+"/bundle.js"].Length+" bytes");
        using (var owner = new Form { FormBorderStyle=FormBorderStyle.None, ShowInTaskbar=false,
            AutoScaleMode=AutoScaleMode.None, StartPosition=FormStartPosition.Manual,
            Bounds=new Rectangle(SystemInformation.VirtualScreen.Left-4200,-3200,3200,2000) }) {
            var controller=await env.CreateCoreWebView2ControllerAsync(owner.Handle);
            try {
                Offscreen(owner);
                controller.ShouldDetectMonitorScaleChanges=false;
                controller.RasterizationScale=2;
                controller.Bounds=new Rectangle(0,0,3200,2000);
                controller.DefaultBackgroundColor=Color.FromArgb(60,85,105);
                controller.AllowExternalDrop=false;
                controller.IsVisible=true;
                var core=controller.CoreWebView2;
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
                bool started=false, loaded=false, failed=false;
                core.NavigationStarting += (s,e) => { if (e.Uri!=Url || started) e.Cancel=true; else started=true; };
                core.NavigationCompleted += (s,e) => loaded=e.IsSuccess && core.Source==Url;
                core.ProcessFailed += (s,e) => failed=true;
                core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
                core.WebResourceRequested += (s,e) => {
                    string uri=e.Request.Uri;
                    byte[] bytes;
                    if(e.Request.Method=="GET" && assets.TryGetValue(uri,out bytes)) {
                        string mime=uri==Url ? "text/html; charset=utf-8\r\nContent-Security-Policy: "+Policy :
                            uri.EndsWith(".js") ? "text/javascript; charset=utf-8" :
                            uri.EndsWith(".css") ? "text/css; charset=utf-8" :
                            uri.EndsWith(".svg") ? "image/svg+xml" : "image/png";
                        e.Response=env.CreateWebResourceResponse(new MemoryStream(bytes,false),200,"OK",
                            "Content-Type: "+mime+"\r\nCache-Control: no-store");
                    } else e.Response=env.CreateWebResourceResponse(null,403,"Forbidden","Cache-Control: no-store");
                };
                step="host page";
                foreach(var name in new[]{"bridge.js","NativeLayout.js"})
                    await core.AddScriptToExecuteOnDocumentCreatedAsync(File.ReadAllText(Path.Combine(Root,"desktop",name)));
                core.Navigate(Url);
                for(int i=0;i<180 && !loaded && !failed;i++) await Task.Delay(50);
                Require(started && loaded && !failed && core.Source==Url);
                step="initial frame";
                await CheckPage(core,"!window.__amadeusStageFault && document.body.dataset.ready==='true' && "+
                    "document.body.dataset.art==='full' && innerWidth===1600 && innerHeight===1000 && devicePixelRatio===2");
                core.PostWebMessageAsJson(Json.Serialize(new{type="viewport",w=3200,h=2000}));
                step="native layout";
                await CheckPage(core,"amadeusLayout.set(80,'center',[0,64,0,208],true) && amadeusLayout.measure()?.safe");
                await CheckPage(core,"document.body.dataset.state==='idle' && +document.body.dataset.blink<.05");
                core.PostWebMessageAsJson(Json.Serialize(new{type="rate",fps=0}));
                await Task.Delay(170);
                string frame=await core.ExecuteScriptAsync("Number(document.body.dataset.frames)");
                const string clear="!window.__amadeusStageFault && document.body.dataset.state==='idle' && "+
                    "+document.body.dataset.blink<.18 && ['error','caption','tile'].every(id=>document.getElementById(id).hidden) && "+
                    "!document.querySelector('button,input,textarea,#lab') && !document.body.innerText.trim()";
                await CheckPage(core,clear);
                await CheckPage(core,"(()=>{let m=amadeusLayout.measure();return m.safe && m.centerX===1600 && "+
                    "m.width===3200 && m.height===2000 && m.actualPercent>66 && m.actualPercent<70})()");
                Log("Host CSS "+await core.ExecuteScriptAsync("getComputedStyle(document.body).backgroundColor")+
                    " | field center alpha "+await core.ExecuteScriptAsync("document.querySelector('#field').getContext('2d').getImageData(1600,1000,1,1).data[3]"));
                Log("Layout "+await core.ExecuteScriptAsync("JSON.parse(JSON.stringify(amadeusLayout.measure()))"));
                if(samples) {
                    step="read DesktopGlass.capture";
                    string script=SampleScript();
                    foreach(string target in new[]{"host","light","busy"}) {
                        Offscreen(owner);
                        await Sample(core,target,frame,script);
                        Require(!failed && core.Source==Url && await core.ExecuteScriptAsync(clear)=="true" &&
                            await core.ExecuteScriptAsync("Number(document.body.dataset.frames)")==frame);
                    }
                    Log("PASS | same frozen actor, original host capture script, no screen pixels or user content");
                    return;
                }
                foreach(string target in new[]{"host","light","busy"}) {
                    step="paint "+target;
                    if(target!="host") {
                        string name=target=="light" ? "tidal.svg" : "dusk.png";
                        string fit=target=="light" ? "100% 100%" : "cover";
                        await core.ExecuteScriptAsync("(()=>{const img=new Image();window.sceneReady=false;"+
                          "img.onload=()=>{document.body.style.background='url(/"+name+") center/"+fit+" no-repeat';"+
                          "window.sceneReady=true};img.src='/"+name+"';})()");
                        await CheckPage(core,"window.sceneReady");
                    }
                    await Task.Delay(320);
                    Offscreen(owner);
                    Require(!failed && core.Source==Url && await core.ExecuteScriptAsync(clear)=="true" &&
                        await core.ExecuteScriptAsync("Number(document.body.dataset.frames)")==frame);
                    step="capture "+target;
                    using(var data=new MemoryStream()) {
                        await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,data);
                        data.Position=0;
                        using(var image=new Bitmap(data)) {
                            Require(image.Width==3200 && image.Height==2000);
                            var outside=new HashSet<int>();
                            var portrait=new HashSet<int>();
                            for(int y=20;y<2000;y+=20) for(int x=20;x<3200;x+=20) {
                                Color c=image.GetPixel(x,y);
                                Require(c.A==255);
                                if(x<1100 || x>2100) outside.Add(c.ToArgb());
                                else if (Math.Abs(x-1600)<150) portrait.Add(c.ToArgb());
                            }
                            Log("scene-"+target+".png | 3200x2000 | edge #"+(image.GetPixel(20,20).ToArgb()&0xFFFFFF).ToString("X6")+
                                " | sampled side colors "+outside.Count+" | center colors "+portrait.Count);
                            Require(portrait.Count>100 && (target=="host" || outside.Count>100));
                        }
                        File.WriteAllBytes(Path.Combine(Stage,"scene-"+target+".png"),data.ToArray());
                    }
                }
                Log("PASS | stable full-body idle frame, safe layout, no overlay or desktop sampling");
            } finally { controller.Close(); }
        }
    }
}

