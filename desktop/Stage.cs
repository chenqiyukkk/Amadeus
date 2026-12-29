using System;
using System.Drawing;
using Amadeus.Media;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Amadeus
{
    internal sealed partial class Stage : IDisposable
    {
        internal const string Host = "amadeus.invalid";
        internal const string Origin = "https://" + Host;
        internal readonly WebView2 View;
        internal readonly bool Placeholder, Wallpaper, Animated2D;
        internal event Action SummonRequested;
        internal event Action StrollTargetChanged;
        internal event Action<string> MenuRequested;
        internal bool MacAvailable { get; private set; }
        internal readonly string Url;
        internal bool Ready { get; private set; }
        internal bool OrbitAvailable { get; private set; }
        internal bool Paused { get; private set; }
        internal bool FrameHeld { get; private set; }
        internal bool LayerHidden { get {return Paused && !FrameHeld;} }
        internal int Rate { get; private set; }
        // Only the resting pose can receive a body click. Never create a
        // moving native input window or move a chat card around the screen.
        internal bool InStride { get; private set; }
        internal int RestOffset { get; private set; }
        bool? sentClassic;
        internal CoreWebView2 Core { get { return View.CoreWebView2; } }

        readonly TaskCompletionSource<bool> loaded = new TaskCompletionSource<bool>();
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        readonly string file;
        bool disposed;
        Stream bundleStream;
        // A slideshow change can tear down the renderer long after startup.
        // Snapshot only the five project assets, never the desktop or a chat.
        // One temporary file backs the large script. DeleteOnClose also covers
        // an unexpected exit, and leaves the artist's original file unlocked.
        sealed class SceneSession : IDisposable
        {
            internal readonly string Bridge, Layout, Digest;
            internal readonly byte[] Html, Css;
            internal readonly FrameVault Vault;
            readonly MemoryMappedFile bundle;
            readonly long length;
            const string ReviewedOriginal="1BD8F55E3020054E3FF3BE82B81BFE1BC00E296E3096619CD788210D45150F40";
            const string ReviewedAtlas="AE8AD25BF8CE1E24FF55D34FC1DA610AB7D05E4534030CF83BB837F0C75F0998";
            static FileStream MatchingAtlas(FileStream original) {
                // Never shadow a later artist revision. The optional replacement
                // keeps the virtual URL, CSP and five-file allowlist unchanged.
                string path=Path.Combine(Program.Home,"actor-baked.js");
                if(!File.Exists(path) || original.Length!=15708644 ||
                    NativeReport.Digest(original)!=ReviewedOriginal)return null;
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Redirected actor pack.");
                var atlas=File.OpenRead(path);
                try {
                    if(atlas.Length==11982074 && NativeReport.Digest(atlas)==ReviewedAtlas)return atlas;
                } catch {atlas.Dispose();throw;}
                atlas.Dispose();
                return null;
            }

            internal SceneSession(string art)
            {
                string cache=Path.Combine(Program.Home,".cache");
                Directory.CreateDirectory(cache);
                if((File.GetAttributes(cache)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Invalid scene cache.");
                string name=Path.Combine(cache,"scene-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var script=File.OpenRead(Path.Combine(art,"bundle.js")))
                using(var atlas=MatchingAtlas(script))
                using(var html=File.OpenRead(Path.Combine(art,"index.html")))
                using(var css=File.OpenRead(Path.Combine(art,"style.css")))
                using(var api=File.OpenRead(Path.Combine(Program.Home,"bridge.js")))
                using(var layout=File.OpenRead(Path.Combine(Program.Home,"NativeLayout.js"))) {
                    using(var reader=new StreamReader(api))Bridge=reader.ReadToEnd();
                    using(var reader=new StreamReader(layout))Layout=reader.ReadToEnd();
                    using(var bytes=new MemoryStream()){html.CopyTo(bytes);Html=bytes.ToArray();}
                    using(var bytes=new MemoryStream()){css.CopyTo(bytes);Css=bytes.ToArray();}
                    var backing=new FileStream(name,FileMode.CreateNew,FileAccess.ReadWrite,
                        FileShare.None,65536,FileOptions.DeleteOnClose);
                    try {
                        Vault=atlas==null?null:OfflineMotion.Open();
                        using(var playback=Vault==null?null:Vault.DetachScript())
                            (playback??atlas??script).CopyTo(backing);
                        backing.Flush();
                        length=backing.Length;
                        backing.Position=0;
                        Digest=NativeReport.Digest(backing);
                        if(atlas!=null && Digest!=(Vault==null?ReviewedAtlas:EnsembleCatalog.ScriptHash))throw new IOException("Actor snapshot changed.");
                        NativeReport.Write("actor pack="+(Vault!=null?"ensemble.2":atlas!=null?"baked":"original")+" snapshot="+Digest);
                        // Keep the DeleteOnClose handle alive until the last
                        // remount. The mapping owns it, each view has its own cursor.
                        bundle=MemoryMappedFile.CreateFromFile(backing,null,0,MemoryMappedFileAccess.Read,
                            HandleInheritability.None,false);
                    } catch {if(Vault!=null)Vault.Dispose();backing.Dispose();throw;}
                }
            }
            internal Stream Open(){return bundle.CreateViewStream(0,length,MemoryMappedFileAccess.Read);}
            public void Dispose(){bundle.Dispose();if(Vault!=null)Vault.Dispose();}
        }
        static SceneSession session;
        readonly SceneSession snapshot;
        internal bool SupportsEnsemble { get { return snapshot!=null && snapshot.Vault!=null; } }
        internal static void ReleaseSession() {
            if(session!=null){session.Dispose();session=null;}
        }
        internal bool CheckSession() {
            if(!Program.Experience || snapshot==null || snapshot!=session)return false;
            using(var a=session.Open())using(var b=session.Open()) {
                a.ReadByte();
                return b.Position==0 && NativeReport.Digest(b)==session.Digest && a.Position==1;
            }
        }
        State sent;
        Size physical;

        internal Stage(Control parent, bool placeholder, bool preview = false, bool legacyScene = false)
        {
            string index = Path.Combine(Program.Home, @"..\avatar\index.html");
            Placeholder = placeholder || !File.Exists(index);
            Wallpaper = !Placeholder && (preview || parent is Surface);
            string art=Path.Combine(Program.Root, @"avatar\kurisu2d");
            bool pin=Program.Native && !legacyScene && !preview && parent is Surface && !Program.Baseline;
            if(pin && session!=null){Placeholder=false;Wallpaper=true;}
            Animated2D = (pin && session!=null) || ((Wallpaper || (Program.Local && !Placeholder)) && !legacyScene &&
                File.Exists(Path.Combine(art,"index.html")) && File.Exists(Path.Combine(art,"style.css")) &&
                File.Exists(Path.Combine(art,"bundle.js")));
            if(pin && Animated2D) {
                bool reused=session!=null;
                snapshot=session ?? (session=new SceneSession(art));
                NativeReport.Write("native session assets=5 reused="+reused+" source=project-only");
            }
            file = Placeholder ? Path.Combine(Program.Home, "placeholder.html") :
                Animated2D ? Path.Combine(art,"index.html") :
                Wallpaper ? Path.Combine(Program.Home, @"wallpaper\wallpaper.html") : Path.GetFullPath(index);
            Url = Origin + (Placeholder ? "/placeholder.html" :
                // The host owns pacing. Keep the page's standalone limiter above
                // our 30 Hz ceiling so jitter cannot make it drop every other frame.
                Animated2D ? (Wallpaper ? "/wallpaper.html?view=full&fps=60" + (preview ? "&preview=1" : "") :
                    "/portrait.html?view=front&captions=0&fps=60") :
                Wallpaper ? "/wallpaper.html" + (preview ? "?preview=1" : "") : "/index.html?captions=0");
            // Match the initial view in the URL. The first request for a
            // close portrait must reach a wallpaper that started in full.
            if(Animated2D && Wallpaper)portrait=sentPortrait="full";
            if(SupportsEnsemble) {
                var saved=CompanionOptions.Load(Program.Data);
                if(saved!=null&&saved.Classic)Url+="&outfit=classic";
            }
            View = new WebView2 {
                Dock = DockStyle.Fill, TabStop = false, AllowExternalDrop = false,
                DefaultBackgroundColor = Wallpaper ? Color.FromArgb(60,85,105) : Color.FromArgb(16,20,30)
            };
            parent.Controls.Add(View);
            View.BringToFront();
            if (Wallpaper) View.SizeChanged += (s,e) => SendPixels();
        }

        void SendPixels()
        {
            if (!Wallpaper || !Ready || disposed || Paused || View.IsDisposed || View.ClientSize == physical ||
                View.ClientSize.Width < 1 || View.ClientSize.Height < 1) return;
            try
            {
                var size = View.ClientSize;
                Core.PostWebMessageAsJson(json.Serialize(new { type = "viewport", w = size.Width, h = size.Height }));
                physical = size;
            }
            catch (InvalidOperationException) { }
            catch (System.Runtime.InteropServices.COMException) { }
        }

        internal static bool Local(string address)
        {
            Uri uri;
            return Uri.TryCreate(address, UriKind.Absolute, out uri) && uri.Scheme == "https" &&
                uri.Authority == Host && uri.UserInfo.Length == 0;
        }

        string SceneAsset(string url)
        {
            if (!url.StartsWith(Origin + "/", StringComparison.Ordinal)) return null;
            string name = url.Substring(Origin.Length + 1);
            if (Animated2D) return name=="bundle.js" || name=="style.css" ?
                Path.Combine(Path.GetDirectoryName(file), name) : null;
            switch (name)
            {
                case "front.png": case "folded-arms.png":
                    return Path.Combine(Program.Root, @"art-review\Kurisu-2D\portrait", name);
                case "scene.js": case "scene.css": case "movement.js":
                    return Path.Combine(Program.Home, "wallpaper", name);
                case "player.js": case "portrait.js": case "assets/canonical-base.png": case "assets/waving.png":
                    return Path.Combine(Program.Root, "avatar", name);
                default: return null;
            }
        }

        void Resources(object sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            var url = e.Request.Uri;
            if (url == Url && e.Request.Method == "GET")
            {
                // Supply the entry point with a policy header, including for the file-only demo.
                const string policy = "default-src 'self'; script-src 'self' 'unsafe-inline' 'wasm-unsafe-eval'; " +
                    "style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob: data:; " +
                    "font-src 'self' data:; connect-src 'self' data: blob:; worker-src 'self' blob:; " +
                    "object-src 'none'; frame-src 'none'; form-action 'none'; base-uri 'none'";
                try
                {
                    e.Response = Core.Environment.CreateWebResourceResponse(
                        new MemoryStream(snapshot==null ? File.ReadAllBytes(file) : snapshot.Html,false), 200, "OK",
                        "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nContent-Security-Policy: " + policy);
                    return;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            else if(SupportsEnsemble && e.Request.Method=="GET" &&
                    url.StartsWith(Origin+"/cells/",StringComparison.Ordinal))
            {
                int index=FrameVault.Index(url.Substring(Origin.Length));
                if(index>=0)try {
                    var page=snapshot.Vault.Page(index);
                    e.Response=Core.Environment.CreateWebResourceResponse(page,200,"OK",
                        "Content-Type: image/webp\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff");
                    return;
                } catch(IOException){NativeReport.Write("actor rejected page="+index);}
                  catch(UnauthorizedAccessException){}
            }
            else if ((Wallpaper || Animated2D) && e.Request.Method == "GET" && SceneAsset(url) != null)
            {
                string name = url.Substring(Origin.Length + 1);
                try
                {
                    Stream payload;
                    // Avoid a second large managed copy of the embedded artwork.
                    // The entry page has one deferred script and no dynamic imports.
                    // Keep the stream alive until navigation has consumed it.
                    if(snapshot!=null && name=="style.css")payload=new MemoryStream(snapshot.Css,false);
                    else if(snapshot!=null && name=="bundle.js") {
                        if(bundleStream!=null)throw new IOException("Duplicate scene request.");
                        payload=bundleStream=snapshot.Open();
                        NativeReport.Write("served avatar/kurisu2d/bundle.js bytes="+payload.Length+
                            " sha256="+snapshot.Digest);
                    }
                    else if (Animated2D && name=="bundle.js" && !Program.Baseline && bundleStream==null)
                    {
                        bundleStream=new FileStream(SceneAsset(url),FileMode.Open,FileAccess.Read,
                            FileShare.Read|FileShare.Delete,65536,FileOptions.SequentialScan);
                        payload=bundleStream;
                        if(Program.Native)
                            NativeReport.Write("served avatar/kurisu2d/bundle.js bytes="+payload.Length+
                                " sha256="+NativeReport.Digest(payload));
                    }
                    else payload=new MemoryStream(File.ReadAllBytes(SceneAsset(url)));
                    e.Response = Core.Environment.CreateWebResourceResponse(
                        payload, 200, "OK",
                        "Cache-Control: no-store\r\nContent-Type: " +
                        (name.EndsWith(".js") ? "text/javascript; charset=utf-8" : name.EndsWith(".css") ? "text/css" : "image/png"));
                    return;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            else if (!Wallpaper && !Placeholder && !Animated2D && Local(url) && (e.Request.Method == "GET" || e.Request.Method == "HEAD"))
                return; // Let WebView2 serve local avatar assets through the folder mapping.
            else if (url.StartsWith("data:", StringComparison.Ordinal) || url.StartsWith("blob:" + Origin + "/", StringComparison.Ordinal))
                return;
            e.Response = Core.Environment.CreateWebResourceResponse(null, 403, "Forbidden", "Cache-Control: no-store");
        }

        internal async Task OpenAsync(CoreWebView2Environment environment, Action failed)
        {
            await View.EnsureCoreWebView2Async(environment);
            if (disposed) return;
            var core = Core;
            var settings = core.Settings;
            settings.AreHostObjectsAllowed = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultScriptDialogsEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsWebMessageEnabled = true;
            ConnectSheets(core);
            core.IsMuted = true;
            core.PermissionRequested += (s, e) => e.State = CoreWebView2PermissionState.Deny;
            core.NewWindowRequested += (s, e) => e.Handled = true;
            core.DownloadStarting += (s, e) => e.Cancel = true;
            core.FrameNavigationStarting += (s, e) => e.Cancel = true;
            core.NavigationStarting += (s, e) => e.Cancel = e.Uri != Url || Ready;
            core.ProcessFailed += (s, e) => {
                if (disposed) return;
                if (Ready) failed();
                else loaded.TrySetResult(false);
            };
            core.NavigationCompleted += (s, e) => {
                if (bundleStream!=null) {bundleStream.Dispose();bundleStream=null;}
                if (Program.WallCheck) Check.Write("Navigation success=" + e.IsSuccess + " status=" + e.HttpStatusCode + " error=" + e.WebErrorStatus);
                if (!disposed) loaded.TrySetResult(e.IsSuccess && core.Source == Url && (e.HttpStatusCode == 200 || e.HttpStatusCode == 0));
            };
            if (!Placeholder && !Wallpaper && !Animated2D)
                core.SetVirtualHostNameToFolderMapping(Host, Path.Combine(Program.Root, "avatar"), CoreWebView2HostResourceAccessKind.Deny);
            if (Program.Native && Animated2D && Wallpaper)
                core.WebMessageReceived += (s, e) => {
                    if(!Ready || disposed || Paused || e.Source!=Url || core.Source!=Url)return;
                    string msg=e.WebMessageAsJson;
                    if(msg=="\"stride\"" || msg=="\"home\"") {
                        InStride=msg=="\"stride\"";RestOffset=0;
                        if(StrollTargetChanged!=null)StrollTargetChanged();
                        return;
                    }
                    if(!msg.StartsWith("\"rest:",StringComparison.Ordinal) || msg.Length<8 || msg.Length>14 ||
                        msg[msg.Length-1]!='"')return;
                    int dx;
                    if(Int32.TryParse(msg.Substring(6,msg.Length-7),System.Globalization.NumberStyles.AllowLeadingSign,
                        System.Globalization.CultureInfo.InvariantCulture,out dx) &&
                        dx>=-View.ClientSize.Width && dx<=View.ClientSize.Width) {
                        InStride=false;RestOffset=dx;
                        if(StrollTargetChanged!=null)StrollTargetChanged();
                    }
                };
            if (Wallpaper && Url.EndsWith("preview=1",StringComparison.Ordinal))
                core.WebMessageReceived += (s, e) => {
                    if (!Ready || disposed || Paused || e.Source!=Url || core.Source!=Url) return;
                    string message=e.WebMessageAsJson;
                    if (message=="\"summon\"" && SummonRequested!=null) SummonRequested();
                    else if (MenuRequested!=null && MacAvailable && (message=="\"mac.full\"" || message=="\"mac.folded\"" ||
                        message=="\"mac.front\"" || message=="\"mac.orbit\"" || message=="\"mac.pause\""))
                        MenuRequested(message.Substring(5,message.Length-6));
                    else ReceiveOrbit(message);
                };
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All,
                CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested += Resources;
            string bridge=snapshot!=null?snapshot.Bridge:File.ReadAllText(Path.Combine(Program.Home, "bridge.js"));
            await core.AddScriptToExecuteOnDocumentCreatedAsync(bridge);
            if (Program.Native && Animated2D && Wallpaper && !disposed) {
                string layout=snapshot!=null?snapshot.Layout:File.ReadAllText(Path.Combine(Program.Home, "NativeLayout.js"));
                await core.AddScriptToExecuteOnDocumentCreatedAsync(layout);
                NativeReport.Write("injected bridge="+NativeReport.Digest(bridge)+" layout="+NativeReport.Digest(layout));
            }
            string hover=Path.Combine(Program.Home,@"wallpaper\hover.js");
            if (!disposed && Wallpaper && Url.EndsWith("preview=1", StringComparison.Ordinal) && File.Exists(hover))
            {
                await core.AddScriptToExecuteOnDocumentCreatedAsync(OrbitScript()+File.ReadAllText(hover));
                var folder=Path.Combine(Program.Home,@"wallpaper\mac");
                string js=Path.Combine(folder,"shell.js"), css=Path.Combine(folder,"shell.css");
                if (Animated2D && Program.Local && File.Exists(js) && File.Exists(css))
                    await core.AddScriptToExecuteOnDocumentCreatedAsync("window.amadeusMacCSS="+
                        json.Serialize(File.ReadAllText(css))+";\n"+File.ReadAllText(js));
            }
            if (!disposed && Program.Local && !Placeholder && !Animated2D)
                await core.AddScriptToExecuteOnDocumentCreatedAsync(File.ReadAllText(Path.Combine(Program.Home, "pickup.js")));
            if (disposed) return;
            core.Navigate(Url);
            if (await Task.WhenAny(loaded.Task, Task.Delay(20000)) != loaded.Task || !await loaded.Task)
                throw new InvalidOperationException("页面加载失败。");
            if (!disposed && (Wallpaper || Animated2D))
            {
                for (int attempt = 0; !disposed; attempt++)
                {
                    string result = await core.ExecuteScriptAsync(
                        "window.__amadeusStageFault || document.body.dataset.ready==='false' ? -1 : document.body.dataset.ready==='true' ? 1 : 0");
                    if (result == "1") break;
                    if (result == "-1" || attempt >= 120) throw new InvalidDataException("壁纸首帧加载失败。");
                    await Task.Delay(50);
                }
            }
            if (!disposed && !Placeholder && await core.ExecuteScriptAsync(
                "!!window.__amadeusStageFault || document.querySelector('#error')?.hidden === false") == "true")
                throw new InvalidDataException("角色脚本或素材未就绪。");
            if (!disposed && Wallpaper && Url.EndsWith("preview=1",StringComparison.Ordinal))
            {
                OrbitAvailable=await core.ExecuteScriptAsync("typeof window.AmadeusOrbit?.status==='function'")=="true";
                MacAvailable=await core.ExecuteScriptAsync("typeof window.amadeusMac?.hide==='function'")=="true";
            }
            Ready = !disposed;
            SendPixels();
        }

        internal void Pickup(string phase, bool shortcut)
        {
            if (Program.Local && Ready && !Placeholder && !disposed && Core.Source == Url)
                Core.PostWebMessageAsJson(json.Serialize(new { type = "pickup", phase, shortcut }));
        }

        string portrait="front", sentPortrait="front";
        internal void Outfit(bool classic) {
            if(!Animated2D || disposed || !Ready || sentClassic==classic || View.IsDisposed || Core.Source!=Url)return;
            Core.PostWebMessageAsJson(json.Serialize(new {type="outfit",name=classic?"classic":"lab"}));
            sentClassic=classic;
        }
        int strollEpoch;
        static void ObserveStale(Task task) {
            task.ContinueWith(t=>{GC.KeepAlive(t.Exception);},TaskContinuationOptions.OnlyOnFaulted);
        }
        internal async Task<string> Stroll(int direction,bool ambient=false,bool follow=false) {
            if(!Wallpaper || !Animated2D || disposed || !Ready || Paused || View.IsDisposed || Core.Source!=Url ||
                direction < -1 || direction > 1)return "unavailable";
            // The document accepts just a direction, not arbitrary distances
            // or locations. It owns step duration and the available floor.
            string method=follow?"[document.body.dataset.stroll==='rest'?'advance':'start']":"start";
            string script="window.amadeusStroll?."+method+"("+(direction<0?"-1":direction>0?"1":"0")+
                (ambient?",true)":",false)");
            if(follow)script="(()=>{const result="+script+";return result==='started'&&document.body.dataset.stroll==='return'?'returning':result})()";
            // Explicitly expire a request in both processes. A renderer that
            // was unresponsive must not start a stale trip when it recovers.
            int epoch=++strollEpoch;
            long deadline=(DateTime.UtcNow.Ticks-621355968000000000L)/10000L+3200;
            string result;
            try {
                var reply=Core.ExecuteScriptAsync("Date.now()<"+
                    deadline.ToString(System.Globalization.CultureInfo.InvariantCulture)+"?("+script+"):'unavailable'");
                if(await Task.WhenAny(reply,Task.Delay(3400))!=reply){
                    ObserveStale(reply);
                    if(epoch==strollEpoch&&!disposed&&Ready&&!Paused&&!InStride)StopStroll();
                    return "unavailable";
                }
                result=await reply;
                if(epoch!=strollEpoch || disposed || !Ready || Paused || View.IsDisposed || Core.Source!=Url)
                    return "unavailable";
            } catch(InvalidOperationException){return "unavailable";}
              catch(System.Runtime.InteropServices.COMException){return "unavailable";}
              catch(OperationCanceledException){return "unavailable";}
            switch(result) {
                case "\"returning\"":return "returning";
                case "\"started\"":return "started";
                case "\"moving\"":return "moving";
                case "\"blocked\"":return "blocked";
                case "\"reduced\"":return "reduced";
                default:return "unavailable";
            }
        }
        internal void StopStroll() {
            strollEpoch++;
            if(!Animated2D || disposed || !Ready || View.IsDisposed || Core.Source!=Url)return;
            Core.PostWebMessageAsJson("{\"type\":\"stroll-stop\"}");
            InStride=false;RestOffset=0;
        }
        internal void Portrait(string view)
        {
            if (view!="front" && view!="folded" && view!="full") return;
            portrait=view;
            if (portrait!=sentPortrait && Motion(view)) sentPortrait=view;
        }

        internal bool Motion(string mode)
        {
            // Visual cues only. No filenames, screen coordinates, executable strings or callbacks.
            if (!Wallpaper || disposed || !Ready || Paused || Core.Source != Url) return false;
            if (mode != "collect" && mode != "miss" && mode != "reset" && mode != "cancel-gesture" &&
                mode!="front" && mode!="folded" && mode!="full") return false;
            Core.PostWebMessageAsJson(json.Serialize(new { type = "motion", mode }));
            return true;
        }

        internal void Update(State current, bool paused, bool holdFrame=false)
        {
            if (!Ready || disposed || View.IsDisposed || Core.Source != Url) return;
            bool hold=paused && holdFrame && Wallpaper && Program.Native;
            bool resume = Paused && !paused;
            bool wasHidden=LayerHidden;
            if (wasHidden && (!paused || hold))
            {
                Core.Resume();
                View.Visible = true;
            }
            int fps = paused ? 0 : Wallpaper && current.state == "idle" ? 12 : current.Fps;
            if (Rate != fps || (sent == null && !Paused))
            {
                Core.PostWebMessageAsJson(json.Serialize(new { type = "rate", fps }));
                Rate = fps;
            }
            if (!paused && (current != sent || resume))
            {
                Core.PostWebMessageAsJson(json.Serialize(new { type = "state", detail = current, ja = current.Japanese,
                    continuing = current.Continuing }));
                sent = current;
            }
            if (paused && !Paused) {strollEpoch++;InStride=false;RestOffset=0;DismissMenu();}
            FrameHeld=hold;
            Paused=paused;
            // A covered native desktop keeps the last composited frame. Only an
            // explicit suspend (or a non-desktop preview) hides the WebView.
            if (LayerHidden && !wasHidden) {
                View.Visible = false;
                SuspendHidden();
            }
            if (resume) Portrait(portrait);
            SendPixels();
        }

        internal void DismissMenu()
        {
            if (MacAvailable && !Paused && Ready && !disposed && Core.Source==Url)
                Core.PostWebMessageAsJson("{\"type\":\"hideMenu\"}");
        }

        async void SuspendHidden()
        {
            // Never stop the Edge process. JS frame gating remains in place if suspension is refused.
            try
            {
                bool suspended = await Core.TrySuspendAsync();
                if (Program.NativeTest) NativeReport.Write("TrySuspendAsync=" + suspended);
                if (!disposed && !LayerHidden && Core.IsSuspended) Core.Resume();
            }
            catch (InvalidOperationException ex) { if (Program.NativeTest) NativeReport.Write("suspend " + ex.Message); }
            catch (System.Runtime.InteropServices.COMException ex) { if (Program.NativeTest) NativeReport.Write("suspend HRESULT=" + ex.ErrorCode); }
        }

        public void Dispose()
        {
            disposed = true;
            Ready = false;
            loaded.TrySetResult(false);
            View.Dispose();
            if (bundleStream!=null) {bundleStream.Dispose();bundleStream=null;}
        }
    }
}
