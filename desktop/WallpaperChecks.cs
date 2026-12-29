using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        // DevTools input is scoped to the application's own offscreen renderer.
        // There is no system cursor movement, activation or keyboard input.
        async Task PreviewClick(bool actorArea)
        {
            if (!Program.WallCheck || !previewWall || SystemInformation.VirtualScreen.IntersectsWith(Bounds))
                throw new InvalidOperationException();
            var core = Player.Core;
            string point = await core.ExecuteScriptAsync(
                "JSON.stringify({x:innerWidth*" + (actorArea ? "0.5" : "0.1") + ",y:innerHeight*0.35})");
            string args = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<string>(point);
            foreach (var kind in new[] { "mousePressed", "mouseReleased" })
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
                    "{\"type\":\"" + kind + "\",\"button\":\"left\",\"clickCount\":1," + args.Substring(1));
            await Task.Delay(170);
        }

        // Composite just our own non-activating test prompt at its actual HWND offset.
        internal void DrawOwnPrompt(Graphics graphics)
        {
            if (!Program.WallCheck || prompt == null || !prompt.Visible) return;
            if (SystemInformation.VirtualScreen.IntersectsWith(prompt.Bounds)) throw new InvalidOperationException();
            using (var box = new Bitmap(prompt.Width,prompt.Height))
            {
                prompt.DrawToBitmap(box,prompt.ClientRectangle);
                graphics.DrawImageUnscaled(box,PointToClient(prompt.Location));
            }
        }

        async Task WaitForMotion(string condition, string note, int timeout=5500)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < timeout)
            {
                if (await Player.Core.ExecuteScriptAsync("((s,t)=>!!("+condition+"))(document.body.dataset,document.getElementById('tile'))")=="true")
                {
                    if(Program.Experience)NativeAssert(true,note);
                    else Check.Require(true, note);
                    return;
                }
                await Task.Delay(45);
            }
            string state=await Player.Core.ExecuteScriptAsync("JSON.stringify(document.body.dataset)");
            throw new InvalidOperationException(note + " timeout " + state);
        }

        const string AtCenter = "s.motion==='home' && +s.centerX===Math.round(document.getElementById('field').width/2) && t.hidden && s.itemVisible!=='true'";

        void TestPrompt(string message)
        {
            access.InvokeForTest();
            Check.Require(prompt!=null && prompt.Visible, "Temporary prompt for motion test");
            prompt.Message.Text=message;
            prompt.SubmitButton.PerformClick();
        }

        async Task CheckMotion(Size size)
        {
            int responses=conversation.Responses;
            if (!Player.Animated2D) return;
            var core=Player.Core;
            const string fixedPose="s.walk==='false'&&s.facing==='front'&&+s.centerX===Math.round(document.getElementById('field').width/2)";
            await WaitForMotion(AtCenter,"Full figure at rest in the center");
            await core.ExecuteScriptAsync(@"window.poseChecks={n:0,bad:0};
              window.poseObserver=new MutationObserver(()=>{const s=document.body.dataset;poseChecks.n++;
              if(!("+fixedPose+@")||!['home','reach','store','miss'].includes(s.motion)) poseChecks.bad++});
              poseObserver.observe(document.body,{attributes:true,attributeFilter:['data-frames']})");
            Check.Require(!Player.Motion("on") && !Player.Motion("off"),"Host rejects obsolete motion options");
            TestPrompt("演示收纳");
            await WaitForMotion("s.motion==='reach' && s.grasp==='true' && s.itemVisible==='true'","Centered hand receives sample");
            Check.Write("Reach " + await WallpaperScaler.Verify(Player,size,Path.Combine(Program.Output,"centered-reach-4k.png")));
            await WaitForMotion("s.motion==='store' && s.itemVisible==='false'","Icon stowed after simulated success");
            await WaitForMotion(AtCenter,"Return to neutral position");
            TestPrompt("演示放回");
            await WaitForMotion("s.motion==='miss' && s.itemVisible==='true' && s.grasp==='false' && s.settled==='true'","Failure releases icon at its original position");
            await WaitForMotion(AtCenter,"Return after failure");
            TestPrompt("演示收纳");
            await WaitForMotion("s.motion==='reach' && s.itemVisible==='true'","Interruptible centered demo");
            ToggleScenePause();
            await Task.Delay(320);
            ToggleScenePause();
            await WaitForMotion(AtCenter,"Pause cancels visual demo without a stale pickup");
            Check.Require(await core.ExecuteScriptAsync("poseObserver.disconnect();poseChecks.n>55&&poseChecks.bad===0")=="true","Every observed frame stays front-facing and centered");
            Check.Require(conversation.Responses==responses && !actionOpen && !actionRunning && plan==null && journal==null,
                "Visual motion created no file plan, journal or conversation");
        }

        async Task RecordWallpaper()
        {
            ClientSize = new Size(1600,900);
            Arrange();
            await Task.Delay(400);
            Check.Write("Recording " + await WallpaperScaler.Verify(Player,ClientSize));
            var frames = Directory.CreateDirectory(Path.Combine(Program.Data, "frames")).FullName;
            int step=0, draft=0, chat=0, local=0, folded=0, done=0;
            int count = conversation.Responses;
            await Recording.Capture(this,frames,Check.Write,ms => {
                if (step==0 && ms>=650) { access.InvokeForTest(); step++; }
                else if (step==1 && ms>=930) { prompt.Message.Text="你好"; step++; }
                else if (step==2 && ms>=1560) { prompt.SubmitButton.PerformClick(); step++; }
                else if (step==3 && ms>=4080 && !busy) { access.InvokeForTest(); step++; }
                else if (step==4 && ms>=4460) { prompt.Message.Text="应用清单"; step++; }
                else if (step==5 && ms>=5240) { prompt.SubmitButton.PerformClick(); step++; }
                else if (step==6 && ms>=7160 && !readingLocal) {
                    if(current.state=="speaking") { current=new State("idle"); idleAt=0; RefreshState(); }
                    access.SelectPortrait("folded"); step++;
                }
                else if (step==7 && ms>=9090) { access.SelectPortrait("front"); step++; }
            },async state=>{
                if (prompt!=null && prompt.Visible) draft++;
                if (step==3 && current.state=="speaking") chat++;
                if (step==6 && current.state=="speaking") local++;
                if (step==7 && await Player.Core.ExecuteScriptAsync("document.body.dataset.art==='folded'")=="true") folded++;
                if (step==8) done++;
                await Task.FromResult(true);
            });
            Check.Require(step==8 && draft>=5 && chat>2 && local>2 && folded>2 && done>2 && conversation.Responses==count+1,
                "Real-time recording includes manual input, one chat, one local result and two 2D portraits");
        }

        async Task RecordSteps()
        {
            access.SelectPortrait("full");
            await WaitForMotion("s.art==='full' && "+AtCenter, "Full pose before centered capture");
            var frames = Directory.CreateDirectory(Path.Combine(Program.Data, "steps")).FullName;
            int step=0, reach=0, store=0, back=0, rest=0;
            int count = conversation.Responses;
            await Recording.Capture(this,frames,Check.Write,ms=>{
                if (step==0 && ms>=470) { access.InvokeForTest(); step++; }
                else if (step==1 && ms>=760) { prompt.Message.Text="演示收纳"; step++; }
                else if (step==2 && ms>=1270) { prompt.SubmitButton.PerformClick(); step++; }
                else if (step==3 && ms>=4650) { access.InvokeForTest(); step++; }
                else if (step==4 && ms>=4950) { prompt.Message.Text="演示放回"; step++; }
                else if (step==5 && ms>=5480) { prompt.SubmitButton.PerformClick(); step++; }
            },async state=>{
                if (step!=3 && step!=6) return;
                string phase=await Player.Core.ExecuteScriptAsync("document.body.dataset.motion");
                if (phase=="\"reach\"") reach++;
                if (phase=="\"store\"") store++;
                if (phase=="\"miss\"") back++;
                if (phase=="\"home\"" && back>0) rest++;
            });
            Check.Require(reach>2 && store>2 && back>2 && rest>2 && conversation.Responses==count,
                "Centered synthetic pickup and failure restore recorded");
        }

        async Task CheckTurnAndTools()
        {
            int count=conversation.Responses;
            TestPrompt("こんにちは");
            await Until(()=>!busy && current.state=="speaking");
            Check.Require(conversation.Responses==count+1 && conversation.LastLanguage=="zh" && !String.IsNullOrEmpty(conversation.LastEmotion) &&
                !String.IsNullOrEmpty(conversation.SpeechJa) && current.text.Contains("你好"),
                "Japanese input returns Chinese subtitles, Japanese voice field and emotion metadata");
            await InterruptTurn();
            TestPrompt("请预览显示设置");
            await Until(()=>!busy && current.state=="speaking");
            Check.Require(conversation.Responses==count+2 && current.text.Contains("未打开页面") && !actionOpen && journal==null,
                "Proposal displayed as a fixed caption only, no system action");
            await InterruptTurn();
            await VerifySpeech();
            await VerifyLocalQueries();
            TestPrompt("应用清单");
            await Until(()=>!readingLocal && current.state=="speaking");
            await Task.Delay(370);
            Check.Write("Local result " + await WallpaperScaler.Verify(Player,new Size(3840,2160),Path.Combine(Program.Output,"local-4k.png")));
            await InterruptTurn();
        }

        async Task VerifyWallpaper()
        {
            if (!Program.WallCheck || !Program.Verify || !Program.Local) throw new InvalidOperationException();
            Check.Require(previewWall && Player.Wallpaper && !ShowInTaskbar && LocalAlive && !backend.Memory &&
                !SystemInformation.VirtualScreen.IntersectsWith(Bounds), "Isolated ordinary preview, local mock, no persistent memory");
            Check.Require(Controls.Cast<Control>().All(c => !c.Visible || c == display) && prompt == null &&
                access != null && !access.HotKeyAvailable, "No native toolbar, tray icon or global key in verification mode");
            Check.Write("WebView2 " + Browser.BrowserVersionString);
            Check.Write(Player.Animated2D ? "Renderer avatar/kurisu2d animated" : "Renderer PNG stills and prior full-body fallback");
            string warning;
            Check.Write(Shell.MayAttach(out warning) ? "Preflight only: no known process detected" :
                "Preflight only: mount blocked / " + warning);
            Check.Write("SKIP real Explorer mount, interactive tray clicks and hotkey registration");
            var core = Player.Core;
            await Task.Delay(550);
            Check.Write("Preview " + await WallpaperScaler.Verify(Player, ClientSize));
            await WaitForMotion(Player.Animated2D ? "s.art==='full'" : "s.art==='front'","Default centered 2D pose");
            Check.Require(ringShown && orbitCatalog==null,"Virtual icons enabled using isolated test fixtures only");
            if (Player.MacAvailable) await MenuImage("close","mac-preview");
            ToggleOrbit();
            await core.ExecuteScriptAsync(@"window.checkFrames=0; (function count(){checkFrames++;requestAnimationFrame(count)})();");
            await Check.Measure(this,"preview-idle-before-capture",2100);
            Check.Require(await core.ExecuteScriptAsync(
                "!document.querySelector('input,.mark,.status,button')&&document.getElementById('caption').hidden&&document.body.dataset.state==='idle'") == "true",
                "No persistent chat controls or replies on artwork");
            await PreviewClick(false);
            Check.Require(prompt == null,"Preview click outside character ignored");
            await PreviewClick(true);
            Check.Require(prompt != null && prompt.Visible,"Trusted in-renderer click in character region invokes native prompt");
            prompt.SimulateLostFocus();
            await VerifyPromptEscape();
            MaximumSize = new Size(5920,3600);
            Location = new Point(SystemInformation.VirtualScreen.Left-6800,0);
            var uhd = new Size(3840,2160);
            ClientSize = uhd;
            Check.Require(!SystemInformation.VirtualScreen.IntersectsWith(Bounds) && ClientSize == uhd,
                "4K client wholly off-screen " + ClientSize);
            await Task.Delay(400);
            // The OS may limit the outer window to monitor size. Validate the actual
            // WebView child HWND after layout, not the frame or the requested size.
            Arrange();
            Check.Write("Host frame " + Bounds.Size + " render panel " + display.ClientSize);
            Check.Write("Native " + await WallpaperScaler.Verify(Player, uhd));
            double idle = await Check.Measure(this, "centered-idle-before-capture", 3600);
            if (Player.Animated2D) await VerifyMenu();
            await ArtOnly(true);
            access.SelectPortrait("front");
            await WaitForMotion("s.art==='front'", "New 2D portrait loaded");
            Check.Write("UHD " + await WallpaperScaler.Verify(Player, uhd, Path.Combine(Program.Output,"front-4k.png")));
            var bg=Color.FromArgb(60,85,105);
            Check.Write("Front " + WallpaperScaler.CheckComposition(Path.Combine(Program.Output,"front-4k.png"),bg,true));
            access.SelectPortrait("folded");
            await WaitForMotion("s.art==='folded'","Switch to the 2D folded pose");
            Check.Write("Folded " + await WallpaperScaler.Verify(Player,uhd,Path.Combine(Program.Output,"folded-4k.png")));
            Check.Write("Folded " + WallpaperScaler.CheckComposition(Path.Combine(Program.Output,"folded-4k.png"),bg,true));
            await ArtOnly(false);
            access.SelectPortrait("front");
            await WaitForMotion("s.art==='front'","Return to front");

            double factor = Player.View.ZoomFactor;
            double density = GetDpiForWindow(Player.View.Handle)/96.0;
            foreach (double ratio in new[] { 1.0, 1.5, 2.0 })
            {
                Player.View.ZoomFactor = ratio / density;
                await Task.Delay(410);
                Check.Write("Scale " + await WallpaperScaler.Verify(Player, uhd));
            }
            Player.View.ZoomFactor = factor;
            await Task.Delay(300);
            Check.Write("Restored " + await WallpaperScaler.Verify(Player, uhd));
            await Check.Measure(this, "centered-idle-after-scale", 2100);
            access.InvokeForTest();
            await Task.Delay(180);
            Check.Require(prompt != null && prompt.Visible && !SystemInformation.VirtualScreen.IntersectsWith(prompt.Bounds)
                && current.state == "listening", "Same summon callback opens local offscreen prompt");
            prompt.Message.Text = "临时草稿";
            prompt.SimulateLostFocus();
            Check.Require(!prompt.Visible && prompt.Message.TextLength == 0 && current.state == "idle" &&
                conversation.Responses == 0, "Deactivate hides and clears draft without sending");
            access.InvokeForTest();
            prompt.Message.Text = "请挥手";
            using (var popup = new Bitmap(prompt.Width,prompt.Height))
            {
                prompt.DrawToBitmap(popup,prompt.ClientRectangle);
                popup.Save(Path.Combine(Program.Output,"centered-input.png"),ImageFormat.Png);
            }
            prompt.SubmitButton.PerformClick();
            await Until(()=>!busy && current.state=="speaking");
            Check.Require(!prompt.Visible && conversation.Responses==1 && current.action=="wave" && LocalAlive,
                "Native transient input sent Chinese text to owned HTTP service and retracted");
            await Task.Delay(460);
            Check.Require(await core.ExecuteScriptAsync(
                "document.body.dataset.action==='wave' && !document.querySelector('#caption').hidden && parseFloat(getComputedStyle(document.querySelector('#caption')).opacity)>.95")=="true",
                "Reply with wave cue and visible subtitle on wallpaper");
            Check.Write("Reply " + await WallpaperScaler.Verify(Player, uhd, Path.Combine(Program.Output,"front-reply-4k.png")));
            await Until(()=>current.state=="idle",17000);
            await Task.Delay(650);
            Check.Require(await core.ExecuteScriptAsync(
                "document.querySelector('#caption').hidden && !document.querySelector('#caption').textContent && document.body.dataset.action==='none'")=="true",
                "Caption fades and clears on idle without persistent labels");
            access.InvokeForTest();
            prompt.Message.Text = "请举手";
            prompt.SubmitButton.PerformClick();
            await Until(()=>!busy && current.state=="speaking");
            double active = await Check.Measure(this,"centered-response",1500);
            await InterruptTurn();
            Check.Require(current.state=="idle" && idle > 0 && active > idle, "Reply animation rate increases and interrupt returns idle");
            ToggleScenePause();
            await Task.Delay(380);
            Check.Require(Player.Paused && !Player.View.Visible && Player.Rate==0, "Pause hides artwork and requests suspension");
            await Check.Measure(this,"centered-paused",2100);
            ToggleScenePause();
            await Task.Delay(300);
            Check.Require(!Player.Paused && Player.View.Visible && !core.IsSuspended, "Resume restores wallpaper");
            Check.Require(Shell.Covers(new Rectangle(-3840,0,3840,2160),new Rectangle(-3840,0,3840,2160)) &&
                !Shell.Covers(new Rectangle(-3840,0,3840,2160),new Rectangle(0,0,1920,1080)),
                "Fullscreen decision covers only selected simulated display");
            await CheckTurnAndTools();
            await InterruptTurn();
            if (Player.Animated2D) await VerifyJapanese();
            access.SelectPortrait("full");
            await WaitForMotion("s.art==='full'","Switch to full-body motion");
            await Task.Delay(780);
            await Check.Measure(this,"full-idle",1800);
            await ArtOnly(true);
            Check.Write("Full " + await WallpaperScaler.Verify(Player,uhd,Path.Combine(Program.Output,"centered-4k.png")));
            Check.Write("Composition " + WallpaperScaler.CheckComposition(Path.Combine(Program.Output,"centered-4k.png"),bg));
            await ArtOnly(false);
            if (Player.Animated2D) await VerifyOrbit(uhd);
            await CheckMotion(uhd);
            ClientSize = new Size(1793,1011);
            await Task.Delay(400);
            Check.Write("Odd size " + await WallpaperScaler.Verify(Player, ClientSize));
            ClientSize = new Size(1080,1920);
            await Task.Delay(400);
            if(Player.MacAvailable) await MenuImage("close","mac-portrait");
            await ArtOnly(true);
            Check.Write("Portrait " + await WallpaperScaler.Verify(Player, ClientSize,Path.Combine(Program.Output,"centered-portrait.png")));
            Check.Write("Portrait composition " + WallpaperScaler.CheckComposition(Path.Combine(Program.Output,"centered-portrait.png"),bg));
            Check.Require(await core.ExecuteScriptAsync("!window.__amadeusStageFault")=="true","Scene remained healthy");
            await ReturnToWindow("调试窗口");
            Check.Require(access==null && prompt==null && !Scene && !Player.Wallpaper && Input.Visible && Send.Visible,
                "Return releases access and restores ordinary debug entry");
            await EnterPreview();
            await Task.Delay(410);
            Check.Write("Orbit preview " + await WallpaperScaler.Verify(Player,ClientSize,Path.Combine(Program.Output,"orbit-preview.png")));
            if (ringShown) ToggleOrbit();
            await Task.Delay(240);
            await ArtOnly(true);
            Check.Write("Preview " + await WallpaperScaler.Verify(Player, ClientSize, Path.Combine(Program.Output,"front-preview.png")));
            Check.Require(previewWall && access!=null && Player.Wallpaper && !Input.Visible,"Reopen clean scene");
            Check.Write("Preview composition " + WallpaperScaler.CheckComposition(Path.Combine(Program.Output,"front-preview.png"),bg,!Player.Animated2D));
            await ArtOnly(false);
            if (Program.Record) {
                if (Player.MacAvailable) await RecordMenu();
                access.SelectPortrait("front");
                await RecordWallpaper();
                if (Player.Animated2D) { await RecordSteps(); await RecordJapanese(); }
            }
            int responsesBeforeHelp=conversation.Responses;
            access.InvokeForTest();
            prompt.Message.Text="桌面助手";
            prompt.SubmitButton.PerformClick();
            await Until(()=>actionOpen && !switching,10000);
            Check.Require(!Scene && activeKind==RequestKind.Help && !applyAction.Visible && conversation.Responses==responsesBeforeHelp,
                "File intent opens native debug preview without chat or a file action");
            backAction.PerformClick();
            Check.Write("PASS all");
            Check.Passed=true;
        }
    }
}
