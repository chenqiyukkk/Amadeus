// Short-lived, dedicated profile. Off-screen window only.
// No desktop host, service, capture device, hooks or screen pixels.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal sealed partial class Bench : Form
{
    const string Origin = "https://amadeus.invalid/";
    static string Entry = Origin + "wallpaper.html?view=full&fps=60";
    static bool Reused;
    static Size UHD = new Size(3840, 2160);
    static readonly DirectoryInfo Run = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill, TabStop = false };
    CoreWebView2 Core { get { return view.CoreWebView2; } }
    bool passed, interrupted;

    [STAThread]
    static int Main()
    {
        Guid id;
        Reused = File.Exists(Path.Combine(Run.FullName,"reuse.txt"));
        if (!Guid.TryParseExact(Run.Name, "N", out id) || Run.Parent.Name != "runs" ||
            Run.Parent.Parent.Name != "perf-lab" || Run.Parent.Parent.Parent.Name != "kurisu2d" ||
            (Directory.Exists(Path.Combine(Run.FullName,"profile")) != Reused)) return 2;
        if (Reused && (!File.Exists(Path.Combine(Run.FullName,"samples.jsonl")) ||
              File.ReadAllText(Path.Combine(Run.FullName,"reuse.txt"))!=Run.Name ||
              (File.GetAttributes(Path.Combine(Run.FullName,"profile")) & FileAttributes.ReparsePoint)!=0)) return 2;
        try
        {
            // Do not inherit a shared profile, debug pipe or remote debugging
            // flags. These changes apply to this short-lived process only.
            foreach (string name in new[] { "WEBVIEW2_USER_DATA_FOLDER", "WEBVIEW2_BROWSER_EXECUTABLE_FOLDER",
                "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", "WEBVIEW2_PIPE_FOR_SCRIPT_DEBUGGER",
                "WEBVIEW2_WAIT_FOR_SCRIPT_DEBUGGER", "WEBVIEW2_RELEASE_CHANNEL_PREFERENCE" })
                Environment.SetEnvironmentVariable(name, null);
            if (File.ReadAllText(Path.Combine(Run.FullName,"case.txt")).Trim()=="surface") UHD = new Size(2880,1620);
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            using (var window = new Bench())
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

    Bench()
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
            await Measure();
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
                "window.__amadeusStageFault || window.__labFault ? -1 : (" + expression + ") ? 1 : 0");
            if (result == "1") return;
            if (result != "0") throw new InvalidOperationException("Stage error during " + phase);
            await Task.Delay(50);
        } while (timer.ElapsedMilliseconds < timeout);
        throw new TimeoutException(phase);
    }


    CoreWebView2Environment env;
    readonly Stopwatch clock = Stopwatch.StartNew();
    bool blank;
    string family;

    class Readout {
        public Dictionary<int,double> cpu = new Dictionary<int,double>();
        public Dictionary<string,double> byRole = new Dictionary<string,double>();
        public double priv, resident, t;
    }

    Readout Snapshot() {
        var r=new Readout();
        var roles=env.GetProcessInfos().ToDictionary(p=>p.ProcessId,p=>p.Kind.ToString());
        roles[Process.GetCurrentProcess().Id]="Host";
        foreach(var pair in roles){
            try{
                using(var p=Process.GetProcessById(pair.Key)){
                    double bytes=p.PrivateMemorySize64/1048576.0;
                    r.cpu[pair.Key]=p.TotalProcessorTime.TotalSeconds;
                    r.priv+=bytes;
                    r.resident+=p.WorkingSet64/1048576.0;
                    if(!r.byRole.ContainsKey(pair.Value))r.byRole[pair.Value]=0;
                    r.byRole[pair.Value]+=bytes;
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}
        }
        r.t=clock.Elapsed.TotalSeconds;
        if(!r.byRole.ContainsKey("Renderer"))throw new Exception("Renderer missing");
        return r;
    }

    static double R(double n){return Math.Round(n,3);}
    static string Digest(string path){
        using(var sha=SHA256.Create())using(var input=File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
    }
    void Log(object data){
        File.AppendAllText(Path.Combine(Run.FullName,Reused?"again.jsonl":"samples.jsonl"), Json.Serialize(data)+"\n",new UTF8Encoding(false));
    }
    void Post(object payload){Core.PostWebMessageAsJson(Json.Serialize(payload));}
    void Rate(int value){Post(new {type="rate",fps=value});}
    async Task<double[]> Counters(){
        string seq=await Core.ExecuteScriptAsync(@"[performance.now(),Number(document.body.dataset.frames||0),
          window.__lab.held,window.__lab.worst,window.__lab.taps,window.__lab.active]");
        return Json.Deserialize<double[]>(seq);
    }

    async Task Take(string phase,int ms,bool hidden=false){
        CheckBounds();
        if(!hidden)await Core.ExecuteScriptAsync("window.__lab.reset()");
        double[] start=hidden?null:await Counters();
        Readout a=Snapshot();
        await Task.Delay(ms/2);
        Readout b=Snapshot();
        await Task.Delay(ms-ms/2);
        Readout c=Snapshot();
        double[] end=hidden?null:await Counters();
        CheckBounds();
        double busy=0;
        foreach(var pair in c.cpu){
            double old;
            if(a.cpu.TryGetValue(pair.Key,out old))busy+=Math.Max(0,pair.Value-old);
        }
        var ids=c.cpu.Keys.ToArray();
        var gpu=GpuUsage.Read(ids);
        double dt=c.t-a.t;
        int host=Process.GetCurrentProcess().Id;
        double webBusy=busy-Math.Max(0,c.cpu[host]-a.cpu[host]);
        var web=new[]{a,b,c}.Select(s=>s.priv-s.byRole["Host"]).OrderBy(x=>x).ToArray();
        if(!hidden&&!blank){
            bool stopped=phase=="paused"||phase.StartsWith("paused_");
            if((stopped && start[1]!=end[1]) || (!stopped && start[1]>=end[1]))
                throw new Exception("Frame count invalid in "+phase);
            if(phase=="gesture"&&end[5]<2)throw new Exception("Gesture missing");
        }
        Log(new { phase=phase,name=family,startSecond=R(a.t),seconds=R(dt),
            frames=hidden?(int?)null:(int)(end[1]-start[1]),
            fps=hidden?(double?)null:R(1000*(end[1]-start[1])/(end[0]-start[0])),
            maxFrameMs=hidden?(double?)null:R(end[3]),gestureDraws=hidden?(int?)null:(int)end[5],
            privateMiB=R(new[]{a.priv,b.priv,c.priv}.OrderBy(x=>x).ElementAt(1)),
            webMiB=R(web[1]),webRangeMiB=new[]{R(web[0]),R(web[2])},roleMiB=c.byRole,
            workingSetMiB=R(c.resident),processes=ids.Length,stablePids=a.cpu.Keys.OrderBy(x=>x).SequenceEqual(ids.OrderBy(x=>x)),
            cpuSeconds=R(busy),cpuPct=R(100*busy/dt/Environment.ProcessorCount),cpuOneCorePct=R(100*busy/dt),
            webCpuPct=R(100*webBusy/dt/Environment.ProcessorCount),webCpuSeconds=R(webBusy),
            suspended=Core.IsSuspended,gpu=gpu });
    }

    async Task Measure(){
        CheckBounds();
        string lab=Run.Parent.Parent.FullName;
        string module=Run.Parent.Parent.Parent.FullName;
        string desktop=Path.GetFullPath(Path.Combine(module,@"..\..\desktop"));
        family=File.ReadAllText(Path.Combine(Run.FullName,"case.txt")).Trim();
        bool first=File.Exists(Path.Combine(Run.FullName,"first.txt"));
        if(!Regex.IsMatch(family,first?"^(base|atlas|pose|motion|silent|caption|lead|auto|dialog|nocap|ready|soak)$":
            "^(blank|baseline|external|atlas|inline|baked|lean|compact|adaptive|viewport|surface)$"))
            throw new Exception("Unknown test");
        bool layout = File.Exists(Path.Combine(Run.FullName,"layout.txt"));
        string layoutPath = Path.Combine(desktop,"NativeLayout.js");
        string layoutDigest = layout ? Digest(layoutPath) : null;
        blank=family=="blank";
        string dist=Path.Combine(lab,"dist");
        string logic=family=="baseline"||family=="viewport"||family=="surface"||blank?
            module:Path.Combine(dist,family);
        string script=Path.Combine(logic,"bundle.js");
        if(first){
            if(family=="nocap")Entry+="&captions=0";
            script=family=="pose"||family=="atlas" ? Path.Combine(lab,"first-action","dist",family+".js") :
                Path.Combine(desktop,"actor-baked.js");
            if(Digest(Path.Combine(desktop,"actor-baked.js"))!="4f18371a30030ad0511a4fdae7c0b681573520a6d8a43b9bff4c72c4363f0a28")
                throw new Exception("New host atlas detected, verify before comparing");
        }
        string hash=blank?null:Digest(script);
        string bridgePath=Path.Combine(desktop,"bridge.js");
        string bridgeDigest=Digest(bridgePath);
        string bridge=File.ReadAllText(bridgePath);
        var files=new Dictionary<string,string>();
        files.Add(Entry,Path.Combine(module,"index.html"));
        files.Add(Origin+"style.css",Path.Combine(module,"style.css"));
        files.Add(Origin+"bundle.js",script);
        if(family=="external"||family=="compact"||family=="adaptive"||family=="lean"){
            var images = new List<string>{"front","folded","mouth","uniform"};
            for(int i=0;i<(family=="lean"?3:62);i++)images.Add((family=="lean"?"wristAtlas":"wrist")+i);
            foreach(string img in images)
                files.Add(Origin+"assets/"+img+".png",Path.Combine(dist,"assets",img+".png"));
        }
        int width=family=="viewport"?2880:UHD.Width;
        int height=family=="viewport"?1620:UHD.Height;
        string profile = Path.Combine(Run.FullName, "profile");
        var options = new CoreWebView2EnvironmentOptions();
        options.AdditionalBrowserArguments = "--disable-background-networking --disable-component-update " +
            "--disable-sync --no-pings --no-proxy-server --host-resolver-rules=\"MAP * ~NOTFOUND\"";
        env = await CoreWebView2Environment.CreateAsync(null, profile, options);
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

        int requests=0;
        core.WebResourceRequested += (s,e)=>{
            string address=e.Request.Uri;
            if(address.StartsWith("data:",StringComparison.Ordinal))return;
            if(address==Origin+"favicon.ico"){
                e.Response=env.CreateWebResourceResponse(null,204,"No Content","Cache-Control: no-store");return;
            }
            string path;
            if(e.Request.Method!="GET" || !files.TryGetValue(address,out path)){
                interrupted=true;
                e.Response=env.CreateWebResourceResponse(null,403,"Forbidden","Cache-Control: no-store");return;
            }
            requests++;
            Stream stream=blank&&address==Entry?
                (Stream)new MemoryStream(Encoding.UTF8.GetBytes("<!doctype html><style>body{background:#3c5569}</style><body data-ready='true'></body>"),false):
                (Stream)new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            var type=address==Entry?"text/html":address.EndsWith(".js")?"text/javascript":
                address.EndsWith(".css")?"text/css":"image/png";
            e.Response=env.CreateWebResourceResponse(stream,200,"OK","Content-Type: "+type+"\r\nCache-Control: no-store");
        };
        await core.AddScriptToExecuteOnDocumentCreatedAsync(bridge);
        if(layout)await core.AddScriptToExecuteOnDocumentCreatedAsync(File.ReadAllText(layoutPath));
        if(first)await core.AddScriptToExecuteOnDocumentCreatedAsync(File.ReadAllText(Path.Combine(lab,"first-action","probe.js")));
        core.Navigate(Entry);
        if(await Task.WhenAny(loaded.Task,Task.Delay(20000))!=loaded.Task||!await loaded.Task)
            throw new Exception("Navigation failed");
        CheckBounds();
        Post(new {type="viewport",w=width,h=height}); Rate(12);
        await WaitFor("!document.hidden && document.body.dataset.ready==='true'"+
            (blank?"":" && document.body.dataset.viewport==='"+width+"x"+height+"'"),"ready",18000);
        if(view.ClientSize!=UHD)throw new Exception("Bad physical surface");
        if(layout)await WaitFor(@"[58,80,72].every(h=>
          window.amadeusLayout?.set(h,'center',[0,0,0,0]) &&
          window.amadeusLayout.measure()?.safe===true &&
          Math.abs(window.amadeusLayout.measure().centerX-1920)<1)","centered native layout");
        string shape=await core.ExecuteScriptAsync(@"(()=>{
          const d=document.body.dataset,a=document.querySelector('#actor'),rect=a?.getBoundingClientRect();
          const m=window.__lab={t:0,reset(){this.t=this.worst=this.held=this.taps=this.active=0}};m.reset();
          new MutationObserver(()=>{const now=performance.now();
            if(m.t)m.worst=Math.max(m.worst,now-m.t);m.t=now;
            if(d.action==='wave')++m.active;
            if(d.reaction==='tap')++m.taps;
            if(d.reaction==='icon')++m.held;
          }).observe(document.body,{attributeFilter:['data-frames']});
          return {inner:[innerWidth,innerHeight],dpr:devicePixelRatio,
            actor:a?[a.width,a.height]:[],physicalCss:a?[rect.width*devicePixelRatio,rect.height*devicePixelRatio]:[],
            anchors:window.amadeusAvatar?.getAnchors(),layout:window.amadeusLayout?.measure()};
        })()");
        Log(new {phase="info",name=family,reused=Reused,bundleSha256=hash,bridgeSha256=bridgeDigest,layoutSha256=layoutDigest,
            runtime=env.BrowserVersionString,threads=Environment.ProcessorCount,utc=DateTime.UtcNow.ToString("o"),
            webView=new[]{UHD.Width,UHD.Height},viewport=new[]{width,height},geometry=Json.DeserializeObject(shape),
            requests=requests,readySeconds=R(clock.Elapsed.TotalSeconds)});
        if(first){
            await FirstAction();
            if(Digest(script)!=hash||Digest(bridgePath)!=bridgeDigest||Digest(layoutPath)!=layoutDigest)
                throw new Exception("Source changed");
            Log(new{phase="end",name=family,completedSeconds=R(clock.Elapsed.TotalSeconds)});
            return;
        }
        await Task.Delay(1900);
        if(File.Exists(Path.Combine(Run.FullName,"cadence.txt"))){
            Rate(30);await Task.Delay(400);
            await core.ExecuteScriptAsync(@"(()=>{
              const d=document.body.dataset, rows=window.__cadence=[];
              new MutationObserver(()=>rows.push([performance.now(),d.action,d.hand,Number(d.frames)]))
                .observe(document.body,{attributeFilter:['data-frames']});
            })()");
            // Deliberately avoid PDH queries, process snapshots and JS polling
            // until after all four gestures have completed.
            foreach(string kind in new[]{"wave","wave","raise_hand","raise_hand"}){
                Post(new{type="state",detail=new{state="speaking",action=kind,text="Hello."}});
                await Task.Delay(2740);
                Post(new{type="state",detail=new{state="idle",action="none",text=""}});
                await Task.Delay(390);
            }
            string rows=await core.ExecuteScriptAsync("window.__cadence");
            CheckBounds();
            if(Digest(script)!=hash||Digest(bridgePath)!=bridgeDigest||Digest(layoutPath)!=layoutDigest)
                throw new Exception("Source changed");
            Log(new{phase="cadence",name=family,rows=Json.DeserializeObject(rows)});
            Log(new{phase="end",name=family,completedSeconds=R(clock.Elapsed.TotalSeconds)});
            return;
        }
        await Take("idle12",2600);
        if(!blank){
            Rate(30);await Task.Delay(320);
            await Take("idle30",2000);
            Rate(12);await Task.Delay(250);
            bool ok=await core.ExecuteScriptAsync("window.amadeusAvatar.tap(.47,.26)")=="true";
            if(!ok)throw new Exception("Tap rejected");
            await WaitFor("document.body.dataset.reaction==='tap'","tap");
            await Task.Delay(1190);
            Post(new{type="state",detail=new{state="speaking",action="wave",text="Hello."}});
            Rate(30);
            await WaitFor("document.body.dataset.action==='wave'","wave");
            await Take("gesture",1840);
            Post(new{type="state",detail=new{state="idle",action="none",text=""}});
            Rate(12);await Task.Delay(1150);
            await Take("rest12",2100);
            if(layout){
                // ABBA after interactivity to avoid charging startup to one frame rate.
                await Task.Delay(1900);
                await Take("warm12a",4100);
                Rate(30);await Task.Delay(350);
                await Take("warm30a",4100);
                await Take("warm30b",4100);
                Rate(12);await Task.Delay(350);
                await Take("warm12b",4100);
            }
        }
        Rate(0);await Task.Delay(350);
        await Take("paused",layout?5700:1550);
        await core.ExecuteScriptAsync("window.__lab.reset()");
        view.Visible=false;
        bool suspended=await core.TrySuspendAsync();
        await Task.Delay(630);
        await Take("suspend",layout?5700:1680,true);
        var recovery=Stopwatch.StartNew();
        if(suspended)core.Resume();
        view.Visible=true;
        Rate(12);
        if(!blank)await WaitFor("window.__lab.t>0&&document.body.dataset.action==='none'&&!document.hidden","resume");
        long wakeMs=recovery.ElapsedMilliseconds;
        await Task.Delay(670);
        await Take("resume12",2050);
        if(!blank&&Digest(script)!=hash)throw new Exception("Bundle changed");
        if(Digest(bridgePath)!=bridgeDigest||(layout&&Digest(layoutPath)!=layoutDigest))
            throw new Exception("Host scripts changed");
        if(layout)await WaitFor("window.amadeusLayout?.measure()?.safe===true","resumed safe layout");
        Log(new {phase="end",name=family,requestedSuspend=suspended,wakeMs=blank?(long?)null:wakeMs,
            completedSeconds=R(clock.Elapsed.TotalSeconds),requests=requests});
    }
}
