using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        async Task CheckNativeSound()
        {
            if(!Program.NativeTest || soundEnabled || conversation.Phrase!="greeting")
                throw new InvalidOperationException("Expected silent local greeting");
            using(var timeout=new CancellationTokenSource(10000)) {
                foreach(string lang in new[]{"ja-JP","zh-CN"}) {
                    var root=Path.Combine(Program.Root,"conversation");
                    // The voice-check auditions used different takes. Compare
                    // the actual v5turbo greeting to independently measured
                    // v11 samples after 6.7 dB (Japanese) / 7.6 dB (Mandarin).
                    var file=Path.Combine(root,@".voice_cache\gsv-v5turbo-v1","greeting."+lang+".wav");
                    NativeAssert(File.Exists(file),"release greeting available "+lang);
                    var line=lang=="ja-JP"?conversation.SpeechJa:conversation.SpeechZh;
                    var audio=await gsv.Next(line,lang,timeout.Token);
                    string expected=lang=="ja-JP"?
                        "FFE1BE7C96689E1E7397CC60C61FF498B246DC18D727470119E06124E5F8D1C8":
                        "9A9AA2DD9CE646F0F362A0912B4EEB189067352371649223BDCA88D06DF0DEB6";
                    using(var pcm=new MemoryStream(audio.Pcm,false))
                        NativeAssert(audio.Rate==48000 && NativeReport.Digest(pcm)==expected &&
                            output==null && audioSource==null,
                            "provider=GPT-SoVITS preset=A/v5turbo asset=greeting."+lang+".wav 48000 Hz matches release PCM at audition gain, no audio device");
                }
            }
            gsv.Reset();
        }

        async Task CheckNativeShelf(Rectangle work)
        {
            if(!Program.NativeTest || (!Program.Experience && !Shell.TestSafe()))
                throw new InvalidOperationException("Offscreen fixture guard");
            await Player.Core.ExecuteScriptAsync(@"window.shelfTrace=[];
              for(const name of ['amadeus:hover','amadeus:leave'])addEventListener(name,e=>{
                if(e.detail?.targetId==='native-orbit')shelfTrace.push(name)});
              new MutationObserver(()=>shelfTrace.push(document.body.dataset.hover))
                .observe(document.body,{attributes:true,attributeFilter:['data-hover']});");
            shelf=new NativeShelf(ShelfAction,ShelfHover);
            if(Program.Experience) {
                await shelf.Open(Browser,work,GetDpiForWindow(Player.View.Handle)/96f,nativeActor,true);
                NativeReport.Write(await shelf.VerifyAsync(Program.Output));
                await Player.Core.ExecuteScriptAsync("window.shelfTrace=[]");
            }
            await shelf.Open(Browser,work,GetDpiForWindow(Player.View.Handle)/96f,nativeActor);
            NativeReport.Write(await shelf.VerifyAsync(Program.Output));
            await Task.Delay(160);
            string focus=await Player.Core.ExecuteScriptAsync("shelfTrace.join(',')");
            NativeReport.Write("Avatar "+focus);
            NativeAssert(focus.Contains("amadeus:hover") && focus.Contains("amadeus:leave") &&
                focus.Contains("true") && focus.Contains("false"),"offscreen orbit hover/leave drove avatar gaze");
        }

        async Task CheckPrivateMemory()
        {
            if(!Program.Experience || !Program.Verify || !Program.NativeTest || optedIn ||
                File.Exists(database) || !Program.Data.StartsWith(Path.Combine(Program.Home,@".cache\acceptance\"),StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Synthetic memory guard");
            Program.SimulatedOnline=false;
            await Reconnect(true);
            NativeAssert(optedIn && LocalAlive && backend.Memory && liveProvider=="mock","synthetic local memory enabled");
            nativeChat.Draft.Text="请举手";
            nativeChat.SendButton.PerformClick();
            await Until(()=>!busy&&!chatBook.Pending);
            NativeAssert(current.action=="raise_hand" && chatBook.Items.Count==1 && File.Exists(database),
                "native chat gesture and isolated SQLite file");
            await InterruptTurn();
            // Gestures stay on the client. Send one synthetic dialogue turn
            // through the isolated loopback service to verify persistence.
            var prior=await backend.Review("events","",0);
            NativeAssert(prior.ok && prior.items.Length==0,"a local gesture never enters worker memory");
            const string question="如何安排周末的阅读时间？";
            nativeChat.Draft.Text=question;
            nativeChat.SendButton.PerformClick();
            await Until(()=>!busy&&!chatBook.Pending);
            NativeAssert(chatBook.Items.Count==2 && conversation.Responses==1 &&
                !String.IsNullOrEmpty(chatBook.Items.Last().Answer),"mock reply is complete");
            await InterruptTurn();
            await Reconnect(null);
            var rows=await backend.Review("events","",0);
            NativeAssert(rows.ok && rows.items.Length==2 && rows.items.Any(x=>x.text==question) &&
                !rows.items.Any(x=>x.text=="请举手"),"synthetic user/assistant review after worker restart");
            await Reconnect(false);
            NativeAssert(!optedIn && !backend.Memory && liveProvider=="mock","recording off after opt-out");
        }

        void ExperienceShot(string name)
        {
            if(!Program.Experience || !nativeChat.Visible || SystemInformation.VirtualScreen.IntersectsWith(nativeChat.Bounds))
                throw new InvalidOperationException("Only the isolated test view can be captured");
            nativeChat.Refresh();
            using(var b=new Bitmap(nativeChat.Width,nativeChat.Height)) {
                nativeChat.DrawToBitmap(b,nativeChat.ClientRectangle);
                b.Save(Path.Combine(Program.Output,"native-"+name+".png"),ImageFormat.Png);
            }
        }

        async Task WaitForContactEnd() {
            // Native tests never install the Explorer health poll. Advance
            // only the same idle timeout used by that poll, on the real clock.
            NativeAssert(Program.Experience && Program.NativeTest && current==contactOwner && idleAt>0,
                "transient contact has a deadline");
            await Until(()=>clock.ElapsedMilliseconds>=idleAt,6700);
            RetireTimedReaction();
            NativeAssert(current!=contactOwner && current.state=="idle","touch returns to idle on the local clock");
            RefreshState();
        }
        async Task CheckAvatarSignals() {
            if(!Program.Experience || !Program.NativeTest)throw new InvalidOperationException();
            const string begin="(()=>{window.tapBase=Number(document.body.dataset.taps||0);return typeof window.amadeusAvatar?.tap==='function'})()";
            NativeAssert(await Player.Core.ExecuteScriptAsync(begin)=="true","new avatar tap interface present");
            RingLook(.86,.48);
            await WaitForMotion("s.reaction==='icon'","desktop ring enter -> icon response");
            ActorLook(.5,.27);
            RingLook(Double.NaN,Double.NaN);
            ShelfHover(Double.NaN,Double.NaN);
            await WaitForMotion("s.reaction==='near'","native hover -> close response");
            await Task.Delay(600);
            NativeAssert(await Player.Core.ExecuteScriptAsync("document.body.dataset.reaction==='near'")=="true",
                "old icon leave does not cancel stationary actor hover");
            RingLook(.82,.32);
            ActorLook(Double.NaN,Double.NaN);
            await WaitForMotion("s.reaction==='icon'","actor to ring gaze transfer");
            await Task.Delay(600);
            NativeAssert(await Player.Core.ExecuteScriptAsync("document.body.dataset.reaction==='icon'")=="true",
                "old actor leave does not cancel stationary icon hover");
            RingLook(Double.NaN,Double.NaN);
            NativeAssert(await Player.Core.ExecuteScriptAsync("Number(document.body.dataset.taps||0)===tapBase")=="true",
                "hover and Dock input never count as a tap");
            TapActor();TapActor();
            await WaitForMotion("s.reaction==='tap' && Number(s.taps)===window.tapBase+1","simulated actor hit through native bridge; double click coalesces");
            await WaitForMotion("s.reaction==='none' && s.state==='speaking' && Number(s.taps)===window.tapBase+1",
                "touch hands off to one local spoken response");
            NativeAssert(current==contactOwner && !String.IsNullOrEmpty(current.text) &&
                JapaneseSource.CachedAside(current.text,"ja-JP")!=null &&
                JapaneseSource.CachedAside(current.text,"zh-CN")!=null &&
                ambientOutput==null && !chatBook.Pending,"tap has a recorded bilingual reply without a chat request");
            if(State.IsGesture(current.action))
                await WaitForMotion(GestureVisible(current.action),"regional tap gesture actually rendered");
            await WaitForContactEnd();
            await WaitForMotion("s.reaction==='none' && s.action==='none' && s.state==='idle'","tap returned to idle");
            // Advance the real scheduler on the isolated desktop, keeping the
            // actual WebView and open transparent chat in the presentation path.
            var editor=nativeChat;
            bool silentSeen=false;
            for(int elapsed=0;elapsed<=18000;elapsed+=750) {
                AdvanceAmbient(elapsed,true,(uint)elapsed,12);
                if(!ambientSchedule.Owns(current))continue;
                if(current.state=="speaking")break;
                if(silentSeen)continue;
                silentSeen=true;
                RefreshState();
                await WaitForMotion("s.state==='idle' && (s.action==='wink'||s.action==='nod') && "+
                    "document.querySelector('#caption').hidden","silent idle gesture before the greeting");
                NativeAssert(ambientLine==null && ambientOutput==null,"silent gesture never starts audio");
            }
            NativeAssert(silentSeen && ambientSchedule.Owns(current) && current.action=="wave" && !soundEnabled,
                "idle wave with empty chat, no audio device");
            RefreshState();
            const string aside="(()=>{const e=document.querySelector('#caption[data-ambient]');"+
                "return !!e && !e.hidden && e.textContent.includes('嗨') && e.getBoundingClientRect().width>0})()";
            await WaitForMotion(aside,"idle caption visible inside real desktop WebView");
            Player.Mouth(true,.3);Player.Mouth(false,0);
            await Task.Delay(100);
            NativeAssert(await Player.Core.ExecuteScriptAsync(aside)=="true" && editor.Visible &&
                !editor.ContainsFocus && editor==nativeChat,"end of cached audio retains idle caption and chat");
            DismissAmbient();
            await WaitForMotion("!document.querySelector('#caption[data-ambient]')","idle caption dismissed");
            foreach(string mode in new[]{"front","folded"}) {
                access.SelectPortrait(mode);
                await WaitForMotion("s.art==='"+mode+"' && window.amadeusAvatar.getAnchors()?.art==='"+mode+"'",
                    "portrait "+mode+" ready for contact");
                NativeReport.Write("before tap "+mode+" "+await Player.Core.ExecuteScriptAsync(
                    "(()=>{const d=document.body.dataset;return [d.state,d.action,d.visibleClip,d.contact,d.taps,amadeusAvatar.getAnchors()?.eyes]})()"));
                var portrait=CurrentActor;
                NativeAssert(portrait!=nativeActor && chromeWork.Contains(portrait) &&
                    Math.Abs(portrait.Left+portrait.Width*.5-(chromeWork.Left+chromeWork.Width*.5))<1,
                    "centered bust click area "+mode);
                double eyeHeight=mode=="folded"?364:409;
                double y=(Player.View.ClientSize.Height*.054+eyeHeight*Player.View.ClientSize.Height*.946/1514) /
                    chromeWork.Height;
                TapActor(.5,y);
                await WaitForMotion("s.contact==='face' && s.reaction==='tap'","physical face response "+mode);
                await WaitForMotion("s.reaction==='none' && s.state==='speaking'","portrait tap settled "+mode);
                await WaitForContactEnd();
            }
            access.SelectPortrait("full");
            await WaitForMotion("s.art==='full' && !!window.amadeusLayout?.measure()","full layout after bust clicks");
            NativeAssert(CurrentActor==nativeActor,"full-body hit target restored");
        }
        async Task CheckFrameHold(Rectangle bounds) {
            if(!Program.Experience || !Program.NativeTest || bounds.IntersectsWith(SystemInformation.VirtualScreen))
                throw new InvalidOperationException("Expected offscreen test");
            var layer=surfaceId;var web=Player.View.Handle;
            var original=nativeChat;
            for(int attempt=0;attempt<3;attempt++) {
                covered=true;
                RefreshState();
                PlaceChrome(false,r=>false);
                TraceControls("covered");
                NativeAssert(!menuBar.Visible&&!dockBar.Visible&&!foldedEntry.Visible&&!nativeChat.Visible&&nativeChat.Expanded,
                    "desktop controls parked together");
                await Task.Delay(100);
                string before=await Player.Core.ExecuteScriptAsync("document.body.dataset.frames");
                await Task.Delay(300);
                NativeAssert(Player.FrameHeld && Player.Paused && Player.Rate==0 &&
                    Player.View.Visible && surface.Visible && !Player.Core.IsSuspended &&
                    before==await Player.Core.ExecuteScriptAsync("document.body.dataset.frames"),
                    "occluded tick count unchanged, parent and WebView remain visible");
                if(attempt==0) {
                    NativeReport.Write(await WallpaperScaler.Verify(Player,bounds.Size,
                        Path.Combine(Program.Output,"native-held.png")));
                    await Check.Measure(this,"isolated-"+bounds.Width+"-held",2200);
                    NativeAssert(before==await Player.Core.ExecuteScriptAsync("document.body.dataset.frames"),
                        "no draws during held resource sample");
                }
                long start=clock.ElapsedMilliseconds;
                covered=false;
                RefreshState();
                PlaceChrome(true,r=>true);
                TraceControls("visible");
                NativeAssert(original==nativeChat && nativeChat.Visible && !nativeChat.ContainsFocus &&
                    Player.View.Handle==web && surfaceId==layer && menuBar.Visible && dockBar.Visible,
                    "offscreen same-HWND return, controls restored after synthetic uncover ms="+(clock.ElapsedMilliseconds-start));
                await NativeFrames("uncovered");
            }
        }

        async Task CheckPrivateSettings() {
            if(!Program.Experience || !Program.NativeTest)throw new InvalidOperationException();
            using(var control=new LocalService(0,null,false,true)) {
                NativeAssert(await control.Ready()==null,"separate authenticated settings child, volatile store and no outbound sockets");
                using(var endpoint=control.Connect()) {
                    var start=await control.AI("status");
                    NativeAssert(start.ok && start.ai.ValidProfiles() && !start.ai.has_key && !start.ai.enabled && start.ai.approval==null &&
                        await endpoint.Mode()=="mock","no saved key, offline by default");
                    var resume=await control.AI("resume");
                    NativeAssert(resume.ok && resume.ai.ValidProfiles() && !resume.ai.enabled,
                        "startup without a prior grant stays offline");
                    var cancelled=await control.AI("cancel_test");
                    NativeAssert(cancelled.ok && !cancelled.ai.enabled && cancelled.ai.test!="running",
                        "test cancellation is independent of the offline preference");
                    var saved=await control.AI("save",start.ai.model,"0.02","sk-"+Guid.NewGuid().ToString("N"));
                    NativeAssert(saved.ok && saved.ai.has_key && !saved.ai.enabled && !saved.ai.verified &&
                        saved.ai.approval!=null && saved.ai.approval.Length==32 && saved.ai.budget!=null,
                        "anonymous pipe saves synthetic settings without enabling or testing");
                    var result=await endpoint.SendAsync("你好",CancellationToken.None);
                    NativeAssert(result.text.Length>0 && endpoint.LastSource=="mock" && endpoint.LastRoute=="fixed",
                        "authenticated settings-capable service keeps greetings local");
                    var deleted=await control.AI("delete");
                    NativeAssert(deleted.ok && !deleted.ai.has_key && !deleted.ai.enabled &&
                        deleted.ai.approval==null,"synthetic credential removed; no test or cloud call");
                }
            }
        }

        // Synthetic permission results only. The separate private desktop
        // harness exercises real native Z-order and WindowFromPoint.
        async Task CheckBarInsets(Rectangle bounds,Rectangle work) {
            if(!Program.Experience || !Program.NativeTest || bounds.IntersectsWith(SystemInformation.VirtualScreen))
                throw new InvalidOperationException("Expected offscreen test");
            var full=LayoutData(await NativeLayout.Measure(Player));
            NativeAssert(!layoutUsesBars && full.safe && Math.Abs(full.actualPercent-72)<2,
                "startup has no inset until two bars are confirmed");
            presentation.Observe(true,"hit","hidden","parked","hidden",0);
            presentation.Observe(true,"hit","behind","parked","hidden",800);
            presentation.Hidden(true);
            presentation.Observe(true,"hit","hit","parked","hidden",1000);
            NativeAssert(!presentation.Reserve,"one absent, buried or briefly present bar cannot shrink the actor");
            presentation.Observe(true,"hit","hit","parked","hidden",1200);
            await ApplyLayout(bounds,work);
            var smaller=LayoutData(await NativeLayout.Measure(Player));
            NativeAssert(layoutUsesBars && smaller.safe && smaller.actualPercent<full.actualPercent-5,
                "synthetic stable hits on both bars reserve space with physical layout measured");
            presentation.Missing(true,true,1300);
            presentation.Missing(true,true,2100);
            NativeAssert(!presentation.Both && presentation.Reserve,"full coverage holds composition without claiming live hits");
            presentation.Observe(true,"hit","obstructed","parked","hidden",2200);
            presentation.Missing(true,false,2500);
            NativeAssert(presentation.Reserve,"brief loss of exposed controls does not cause a size jump");
            presentation.Missing(true,false,2900);
            await ApplyLayout(bounds,work);
            var again=LayoutData(await NativeLayout.Measure(Player));
            NativeAssert(!layoutUsesBars && again.safe && Math.Abs(again.actualPercent-full.actualPercent)<.2,
                "unavailable Dock on exposed desktop releases unused space");
            presentation.Observe(true,"hit","hit","parked","hidden",3000);
            presentation.Observe(true,"hit","hit","parked","hidden",3200);
            await ApplyLayout(bounds,work);
        }
        async Task VerifyCompanion(Rectangle bounds,Rectangle work) {
            if(!Program.Experience || !Program.NativeTest || historicalFixture ||
                bounds.IntersectsWith(SystemInformation.VirtualScreen))throw new InvalidOperationException();
            StartInteraction();
            NativeAssert(!chromeEnabled && !layoutUsesBars && menuBar==null && dockBar==null &&
                desktopRing==null && foldedEntry==null && shortcuts==null && !OrbitEnabled,
                "companion has no bar, taskbar reservation, custom desktop icons, launchpad or orbit");
            // Reproduce the live failure: the wallpaper is healthy, yet a
            // nonactivating overlay makes the global desktop probe fail.
            PlaceChrome(false,r=>false);
            var wasCovered=covered;
            covered=true;
            access.InvokeForTest();
            var card=nativeChat;
            NativeAssert(card!=null && card.Visible && !card.ShowInTaskbar && card.ExplicitSession &&
                !card.TopMost && card.Bounds.Left>nativeActor.Right && work.Contains(card.Bounds),
                "tray path opens a non-topmost, attached chat to the right of the actor");
            card.Draft.Text="今天的实验还顺利吗？";
            var draft=card.DraftVersion;
            var anchor=card.Bounds;
            var editor=card.Draft.Handle;
            for(int i=0;i<17;i++) {
                PlaceChrome(false,r=>false);
                SyncInteraction();
                NativeAssert(card.Visible && card.ExplicitSession && card.Draft.Handle==editor &&
                    card.DraftVersion==draft && card.Bounds==anchor,"blocked poll keeps manually requested editor "+i);
                access.InvokeForTest();
            }
            NativeAssert(nativeChat==card && card.Visible && card.Draft.Handle==editor &&
                card.DraftVersion==draft && !card.ShowInTaskbar && !card.TopMost,
                "seventeen explicit requests reuse the attached editor and draft while covered");
            covered=wasCovered;
            RefreshState();
            card.Park();
            PlaceChrome(false,r=>false);
            NativeAssert(!card.Visible && card.Expanded,"companion hides behind the application");
            PlaceChrome(true,r=>true);
            NativeAssert(card.Visible && card.Bounds==anchor && card.DraftVersion==draft &&
                card.Draft.Text=="今天的实验还顺利吗？" && !card.ContainsFocus,
                "desktop return restores the same anchor and Chinese draft without activation");
            await CompanionFrame(bounds,card,"companion-canvas","companion-preview");
            card.Draft.Text="";
            chatBook.Ask("今天的实验还顺利吗？","本机");
            chatBook.Finish("嗯，数据终于对上了。你那边呢？","本机");
            chatBook.Ask("我还差最后一步。","本机");
            chatBook.Finish("那就一起把它做完吧。","本机");
            card.Latest();
            int before=conversation.Responses;
            card.Draft.Text="红莉栖，给我加油！";
            card.SendButton.PerformClick();
            NativeAssert(!busy && current.action=="cheer" && chatBook.Items.Count==3 &&
                card.Body.Text.Contains("数据终于对上了") && card.Body.Text.Contains("加油") &&
                conversation.Responses==before,"extended gesture via real editor without a model call, three visible turns");
            await WaitForMotion("s.state==='speaking' && !document.querySelector('#caption').hidden",
                "gesture caption visible in production companion");
            await Task.Delay(490);
            var measure=LayoutData(await NativeLayout.Measure(Player));
            NativeAssert(measure.safe && measure.caption!=null && measure.caption.top>measure.feetY &&
                measure.caption.top>card.Bottom-bounds.Top &&
                Math.Abs(measure.caption.left+measure.caption.width*.5-bounds.Width*.5)<1,
                "ordinary desktop: centered gesture subtitle below actor and transcript");
            await CompanionFrame(bounds,card,"companion-reply","companion-conversation");
            await VerifyCompanionActions(bounds,card,before);
            chatBook.Items.Clear();
            current=new State("idle");idleAt=0;
            RefreshState();
            card.Conceal();
            CloseInteraction();
            await ApplyLayout(bounds,work);
        }
        async Task VerifyCompanionActions(Rectangle bounds,NativeChat card,int replies) {
            var home=LayoutData(await NativeLayout.Measure(Player));
            var anchor=card.Bounds;
            card.Draft.Text="换上常服";
            card.SendButton.PerformClick();
            await WaitForMotion("s.outfit==='classic' && s.action==='wink'","classic costume via local editor");
            await Task.Delay(220);
            card.Draft.Text="双手叉腰";
            card.SendButton.PerformClick();
            await WaitForMotion("s.action==='hands_on_hips' && s.outfit==='classic'","hands rest on the waist in classic outfit");
            await Task.Delay(1250);
            await CompanionFrame(bounds,card,"companion-outfit","companion-classic");
            card.Draft.Text="向左走两步";
            card.SendButton.PerformClick();
            await Until(()=>!chatBook.Pending);
            await WaitForMotion("s.stroll==='out' && s.walk==='true' && s.facing==='profile'",
                "turn into a live side stride");
            NativeAssert(Player.InStride && Player.RestOffset==0,"hide the stationary input target while striding");
            await WaitForMotion("s.stroll==='rest' && s.facing==='front'","stand briefly near the destination");
            await Until(()=>!Player.InStride && Player.RestOffset<0);
            var far=LayoutData(await NativeLayout.Measure(Player));
            NativeAssert(far.safe && far.centerX<home.centerX-80 &&
                Math.Abs(far.centerX-home.centerX-Player.RestOffset)<1 && card.Bounds==anchor,
                "shifted body target matches the visible character and editor stays put");
            card.Draft.Text="摇摇头";
            card.SendButton.PerformClick();
            await WaitForMotion("s.stroll==='rest' && s.action==='shake_head' && s.state==='speaking'",
                "a shake interrupts the return while talking");
            await Task.Delay(480);
            var held=LayoutData(await NativeLayout.Measure(Player));
            NativeAssert(Math.Abs(held.centerX-far.centerX)<1 && held.safe && held.caption!=null &&
                Math.Abs(held.caption.left+held.caption.width/2-bounds.Width*.5)<1,"speaking off center keeps subtitles centered");
            await Task.Delay(620);
            card.Draft.Text="摇摇头";
            card.SendButton.PerformClick();
            // Past 1.70 seconds from the first cue, inside the second cue.
            await Task.Delay(870);
            NativeAssert(await Player.Core.ExecuteScriptAsync("document.body.dataset.action==='shake_head'")=="true",
                "a second explicit shake restarts, ordinary frame refreshes do not");
            current=new State("idle");idleAt=0;RefreshState();
            await WaitForMotion("s.stroll==='home' && s.walk==='false'","walk back to the saved composition",7400);
            await Until(()=>!Player.InStride && Player.RestOffset==0);
            card.Draft.Text="换回白大褂";
            card.SendButton.PerformClick();
            await WaitForMotion("s.outfit==='lab'","lab coat restored by local editor");
            var end=LayoutData(await NativeLayout.Measure(Player));
            NativeAssert(end.safe && Math.Abs(end.centerX-home.centerX)<1 && card.Bounds==anchor &&
                conversation.Responses==replies && !classicOutfit && !chatBook.Pending,
                "both outfits, gestures and walk remain local and retain the chosen position");
            card.Draft.Text="先向左走，再向右走";
            card.SendButton.PerformClick();
            await WaitForMotion("s.walk==='true' && s.direction==='-1' && s.facing==='profile'",
                "compound request starts walking left");
            await WaitForMotion("s.stroll==='rest' && s.facing==='front' || s.direction==='1' && s.walk==='true'",
                "finish first leg before turning",8500);
            await WaitForMotion("s.walk==='true' && s.direction==='1' && s.facing==='profile'",
                "compound request really walks right");
            await WaitForMotion("s.stroll==='home' && s.walk==='false'",
                "route returns to the chosen position",18500);
            await Until(()=>routineOwner==null && !chatBook.Pending);
            NativeAssert(chatBook.Items.Last().Routine.SequenceEqual(new[]{"stroll-left","stroll-right"}) &&
                chatBook.Items.Last().Source=="本机动作" && card.Bounds==anchor && conversation.Responses==replies,
                "both legs belong to one local answer and the editor stays put");
            card.Draft.Text="转一圈";
            card.SendButton.PerformClick();
            if(Player.SupportsEnsemble) {
                await WaitForMotion("s.visibleAction==='spin' && s.visibleClip==='spin' && Number(s.frameIndex)>4",
                    "spin from the chat editor has reached the screen");
                await WaitForMotion("s.visibleClip==='spin' && Number(s.frameIndex)>=55",
                    "spin reaches the back view");
                await CompanionFrame(bounds,card,"companion-spin-source","companion-spin");
                await WaitForMotion("s.action==='none' && s.visibleAction==='none'","spin ends",7500);
                NativeAssert(!chatBook.Pending && chatBook.Items.Last().Gesture=="spin" &&
                    chatBook.Items.Last().Source=="本机动作" && conversation.Responses==replies,
                    "spin stays local");
            } else {
                await Until(()=>!chatBook.Pending);
                NativeAssert(chatBook.Items.Last().Source=="未执行" && conversation.Responses==replies &&
                    await Player.Core.ExecuteScriptAsync("document.body.dataset.action!=='spin'")=="true",
                    "original portrait reports that the full turn is unavailable");
            }
            card.Draft.Text="先向左走，再挥手，最后点头";
            card.SendButton.PerformClick();
            await WaitForMotion("s.walk==='true' && s.direction==='-1'","mixed request starts with travel");
            await WaitForMotion("s.stroll==='rest' && s.action==='wave' && s.walk==='false'",
                "waits for planted feet before waving",9000);
            await WaitForMotion("s.stroll==='rest' && s.action==='nod'","nod after the wave");
            await Until(()=>routineOwner==null && !chatBook.Pending);
            card.Draft.Text="先点头，再叉腰";
            card.SendButton.PerformClick();
            await WaitForMotion("s.action==='nod'","first gesture of pair");
            await WaitForMotion("s.action==='hands_on_hips'","second gesture of pair");
            await Until(()=>routineOwner==null && !chatBook.Pending);
            card.Draft.Text="再来一次";
            card.SendButton.PerformClick();
            await WaitForMotion("s.action==='nod'","previous sequence replayed from first gesture");
            await Until(()=>!chatBook.Pending);
            card.Draft.Text="停下";
            card.SendButton.PerformClick();
            await Task.Delay(1450);
            NativeAssert(routineOwner==null && !chatBook.Pending && conversation.Responses==replies &&
                await Player.Core.ExecuteScriptAsync("document.body.dataset.action==='none'")=="true",
                "stop cancels remaining steps and never asks the API");
        }
        async Task CompanionFrame(Rectangle bounds,NativeChat card,string raw,string name) {
            if(!Program.Experience || !Program.NativeTest || historicalFixture || !card.Visible ||
                bounds.IntersectsWith(SystemInformation.VirtualScreen) || !bounds.Contains(card.Bounds))
                throw new InvalidOperationException();
            var background=Path.Combine(Program.Output,raw+".png");
            await WallpaperScaler.Verify(Player,bounds.Size,background);
            using(var frame=new Bitmap(background))
            using(var bitmap=new Bitmap(card.Width,card.Height)) {
                card.DrawToBitmap(bitmap,card.ClientRectangle);
                using(var g=Graphics.FromImage(frame)) {
                    g.TranslateTransform(card.Left-bounds.Left,card.Top-bounds.Top);
                    if(card.Region!=null)g.SetClip(card.Region,System.Drawing.Drawing2D.CombineMode.Intersect);
                    g.DrawImageUnscaled(bitmap,0,0);
                }
                using(var small=new Bitmap(frame,new Size(1440,900)))
                    small.Save(Path.Combine(Program.Output,name+".png"),ImageFormat.Png);
            }
        }

        async Task ClickSession(string action) {
            var panel=nativeChat.Controls.OfType<SessionLibrary>().Single();
            panel.Controls.OfType<Button>().Single(b=>(string)b.Tag==action).PerformClick();
            await Until(()=>!historyBusy);
        }
        async Task CheckPrivateSessions() {
            if(!Program.Experience || !Program.NativeTest || Program.SimulatedOnline || optedIn || soundEnabled ||
                layoutWork.IntersectsWith(SystemInformation.VirtualScreen))throw new InvalidOperationException();
            await StartLocal(0,true);
            NativeAssert(service && LocalAlive && !backend.Memory && configuration!=null &&
                !configuration.enabled && !configuration.Usable && chatBook.Stored && !chatBook.Temporary &&
                chatBook.ActiveId==conversation.ThreadId && chatBook.Items.Count==0,
                "production restore path with isolated private child, no saved model and fresh encrypted thread");
            PlaceChrome(true,r=>true);
            access.InvokeForTest();
            var card=nativeChat;
            NativeAssert(card!=null && card.Visible && !card.Bounds.IntersectsWith(SystemInformation.VirtualScreen),
                "private session editor isolated");
            card.ManageHistory=ManageHistory;
            var first=conversation.ThreadId;
            int saved=0;
            foreach(string question in new[]{"你好","聊聊雨天的实验吧"}) {
                card.Draft.Text=question;card.SendButton.PerformClick();
                await Until(()=>!busy&&!chatBook.Pending);
                saved++;
                NativeAssert(conversation.Responses==saved && conversation.LastHistory=="saved" && conversation.ThreadId==first,
                    "encrypted private editor turn "+conversation.Responses);
            }
            card.Draft.Text="普通会话草稿";
            card.OpenHistory();await Until(()=>!historyBusy);
            NativeAssert(card.ShowingHistory && chatBook.Threads.Length==1 &&
                chatBook.Threads[0].count==2 && chatBook.Threads[0].id==first,"two completed turns in one chat");
            await ClickSession("new");
            NativeAssert(!card.ShowingHistory && chatBook.Items.Count==0 && card.Draft.TextLength==0 &&
                conversation.ThreadId!=first && !chatBook.Temporary,"new chat starts empty");
            card.OpenHistory();await Until(()=>!historyBusy);
            await ClickSession("select-"+first);
            NativeAssert(chatBook.Items.Count==2 && card.Draft.Text=="普通会话草稿" &&
                card.Body.Text.Contains("你好") && card.Body.Text.Contains("聊聊雨天的实验吧") &&
                conversation.ThreadId==first,"switch restores transcript, private channel and unsent draft");
            card.OpenHistory();await Until(()=>!historyBusy);
            await ClickSession("temporary");
            card.Draft.Text="你好";card.SendButton.PerformClick();
            await Until(()=>!busy&&!chatBook.Pending);
            NativeAssert(chatBook.Temporary && conversation.LastHistory=="temporary" && TemporaryRestartWarning!="" &&
                (await backend.Chat("list")).chat.threads.Length==1,"temporary chat stays in RAM and warns before service restart");
            var temporary=chatBook.ActiveId;
            await Reconnect(null);
            NativeAssert(chatBook.ActiveId==temporary && conversation.ThreadId==temporary && chatBook.Items.Count==1,
                "rejecting restart retains temporary conversation");
            card.OpenHistory();await Until(()=>!historyBusy);
            await ClickSession("select-"+first);await ClickSession("confirm");
            NativeAssert(!chatBook.Temporary && chatBook.ActiveId==first && chatBook.Items.Count==2 &&
                card.Draft.Text=="普通会话草稿","temporary content never merged into saved chat");
            card.OpenHistory();await Until(()=>!historyBusy);
            await ClickSession("delete-"+first);
            NativeAssert(chatBook.Items.Count==2 && chatBook.Saved(first),"deletion requires confirmation");
            await ClickSession("confirm");
            NativeAssert(chatBook.Items.Count==0 && !chatBook.Saved(first) && conversation.ThreadId!=first &&
                (await backend.Chat("list")).chat.threads.Length==0,"confirmed deletion clears encrypted topic and context");
            card.Conceal();
            await InterruptTurn();
        }

        async Task VerifyExperience()
        {
            if(!Program.Experience || !Program.Verify || !Program.NativeTest || soundEnabled || optedIn)
                throw new InvalidOperationException("Expected isolated verification");
            NativeReport.Write("Isolated application-owned Win32 parent. No Explorer mount, audio device, external requests or physical input.");
            await CheckPrivateSettings();
            Browser=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Program.Home,".cache","experience-profile"));
            // CapturePreview rounds a fractional CSS viewport up to whole
            // pixels. On a 150% display use a 16:10 fixture with whole CSS
            // coordinates. Preserve strict, unscaled PNG and HWND checks.
            bool fractional=GetDpiForWindow(Handle)==144;
            var bounds=new Rectangle(SystemInformation.VirtualScreen.Left-4240,0,
                fractional?3216:3200,fractional?2010:2000);
            var work=new Rectangle(bounds.X,bounds.Y,bounds.Width,bounds.Height-96);
            NativeReport.Write("Offscreen layout "+bounds.Width+"x"+bounds.Height+" dpi="+GetDpiForWindow(Handle));
            using(var host=new Surface(bounds)) {
                host.Show();
                string error;
                surface=new Surface(bounds);
                if(!Shell.TestMount(host,surface,out error))throw new InvalidOperationException(error);
                surfaceId=surface.Handle;
                await LoadPlayer();
                NativeAssert(Player.SupportsEnsemble==OfflineMotion.CheckFull,"expected full or original actor loaded");
                NativeAssert(Player.CheckSession(),"independent remount streams of the same session artwork SHA-256");
                NativeAssert(Player.Wallpaper && Player.Animated2D && !Player.Placeholder && !previewWall &&
                    !Player.Url.Contains("preview"),"production native document, no preview UI");
                await ApplyLayout(bounds,work);
                await StartLocal(0);
                started=true;
                access.SelectPortrait("full");
                RefreshState();
                await VerifyCompanion(bounds,work);
                historicalFixture=chromeEnabled=true;
                StartInteraction();
                await CheckBarInsets(bounds,work);
                NativeAssert(service && LocalAlive && !backend.Memory && liveProvider=="mock" && LiveMode=="离线规则",
                    "unaided launch: authenticated local health, no key or persistent memory");
                NativeReport.Write(await WallpaperScaler.Verify(Player,bounds.Size,Path.Combine(Program.Output,"native-centered.png")));
                foreach(int n in new[]{58,80,72})foreach(string pos in new[]{"left","right","center"}) {
                    actorPercent=n;actorPosition=pos;
                    await ApplyLayout(bounds,work);
                    var m=LayoutData(await NativeLayout.Measure(Player));
                    NativeAssert(m.safe && Math.Abs(m.actualPercent-n*DesktopChrome.Interior(work,chromeScale).Height/(double)bounds.Height)<2 &&
                        Math.Abs(m.centerX-bounds.Width*(pos=="center"?.5:pos=="left"?.25:.75))<2,
                        "physical work area, feet and position "+pos+" "+n);
                }
                VerifyDesktopControls(bounds);
                await CheckAvatarSignals();
                var sameWeb=Player.View.Handle;
                NativeAssert(Shell.RehearseWorkerSwap(host,surface) && surface.Handle==surfaceId &&
                    Player.View.Handle==sameWeb && nativeChat.Visible && !nativeChat.ContainsFocus,
                    "offscreen Win32 WorkerW sibling swap replay, guard invalid order and geometry, retain layer, WebView and card");
                NativeAssert(nativeChat.Visible && !nativeChat.ContainsFocus &&
                    !nativeChat.Bounds.IntersectsWith(nativeActor) && work.Contains(nativeChat.Bounds),
                    "local input alongside actor; no full-screen input surface");
                nativeChat.Source.PerformClick();
                NativeAssert(nativeChat.ShowingInfo && nativeChat.Body.Text.Contains("云端未启用"),"offline explanation");
                ExperienceShot("status");
                nativeChat.Source.PerformClick();
                nativeChat.Draft.Text="你好";
                nativeChat.SendButton.PerformClick();
                NativeAssert(nativeChat.Visible && busy && chatBook.Pending && nativeChat.Status.Text.Contains("思考") &&
                    nativeChat.SendButton.Text=="取消","immediate non-dismissed waiting state with cancel");
                ExperienceShot("waiting");
                await Until(()=>!busy && !chatBook.Pending);
                NativeAssert(conversation.Responses==1 && current.state=="speaking" && !String.IsNullOrEmpty(current.Japanese) &&
                    nativeChat.Visible && nativeChat.Body.Text.Contains(current.text),"real loopback turn and bilingual display");
                await Task.Delay(450);
                var measured=LayoutData(await NativeLayout.Measure(Player));
                NativeAssert(measured.safe && measured.caption!=null && measured.caption.top>measured.feetY,
                    "captions below feet "+measured.feetY+" -> "+(measured.caption==null?0:measured.caption.top));
                NativeAssert(Math.Abs(measured.caption.left+measured.caption.width/2-bounds.Width/2.0)<1,
                    "bilingual captions stay at physical screen center with the editor open");
                NativeAssert((measured.caption.left+measured.caption.width<nativeChat.Left-bounds.Left ||
                    measured.caption.top>nativeChat.Bottom-bounds.Top) &&
                    measured.caption.top+measured.caption.height<dockBar.Top-bounds.Top,
                    "caption clears expanded chat and Dock");
                NativeReport.Write(await WallpaperScaler.Verify(Player,bounds.Size,Path.Combine(Program.Output,"native-subtitles.png")));
                CompositeDesktop(bounds,"native-subtitles","desktop-chat",false);
                ExperienceShot("answer");
                await CheckNativeSound();
                nativeChat.Draft.Text="测试草稿";
                nativeChat.TestDismiss(false);
                NativeAssert(nativeChat.Visible&&nativeChat.Draft.Text=="测试草稿","desktop blur keeps card and draft");
                await InterruptTurn();
                await Check.Measure(this,"isolated-"+bounds.Width+"-chat-idle",2200);
                await CheckFrameHold(bounds);
                NativeAssert(nativeChat.Visible && nativeChat.Draft.Text=="测试草稿" && !nativeChat.ContainsFocus,
                    "application switch restores same card and draft without activation");
                NativeAssert(nativeChat.Body.Text.Contains(chatBook.Items[0].Answer),"reopen after caption dismissal");
                // Standalone gesture requests now complete locally. Exercise
                // cancellation while the private dialogue service is pending.
                nativeChat.Draft.Text="今天的实验有什么新发现？";
                nativeChat.SendButton.PerformClick();
                NativeAssert(busy && chatBook.Pending && nativeChat.SendButton.Text=="取消",
                    "ordinary reply is pending before cancellation");
                nativeChat.SendButton.PerformClick();
                await Until(()=>!busy);
                await Task.Delay(500);
                NativeAssert(!chatBook.Pending && chatBook.Items[1].Source=="已取消" && conversation.Responses==1,
                    "cancelled, late reply cannot replace history");
                nativeChat.Back.PerformClick();
                NativeAssert(nativeChat.Index==0 && nativeChat.Body.Text.Contains(chatBook.Items[0].Answer),"back to earlier reply");
                ExperienceShot("history");
                nativeChat.Draft.Text="同屏重试";
                var parked=nativeChat;
                CloseInteraction(true);
                CloseInteraction(SameCardTarget("test-screen-a","test-screen-a"));
                NativeAssert(!SameCardTarget(null,null) && !SameCardTarget("test-screen-a","test-screen-b") &&
                    nativeChat==parked && !nativeChat.Visible && nativeChat.Expanded,
                    "failed recovery keeps hidden card only for a known matching display");
                await ApplyLayout(bounds,work);
                StartInteraction();
                PlaceChrome(true,r=>true);
                NativeAssert(nativeChat==parked && nativeChat.Visible && !nativeChat.ContainsFocus &&
                    nativeChat.Draft.Text=="同屏重试" && nativeChat.Index==0,
                    "same-display interaction rebuild preserves draft and previous reply without activation");
                int savedDraft=parked.DraftVersion;
                // Reproduce no safe card location, then disabling chrome while parked.
                PlaceChrome(true,r=>false);
                NativeAssert(!parked.Visible && parked.Expanded,"occupied desktop parks the card");
                ToggleChrome();
                NativeAssert(!chromeEnabled && !parked.Visible && parked.Expanded &&
                    parked.DraftVersion==savedDraft,"disable controls while already hidden keeps the draft");
                PlaceChrome(true,r=>true);
                var oldBox=parked.Bounds;
                NativeAssert(parked.Visible && !parked.ContainsFocus && !menuBar.Visible &&
                    !dockBar.Visible && !foldedEntry.Visible && chromeTimer!=null,
                    "disabled bars keep the independent chat restore path");
                PlaceChrome(false,r=>false);
                NativeAssert(!parked.Visible && parked.Expanded && parked.DraftVersion==savedDraft,
                    "with bars disabled a covering app still parks the card");
                PlaceChrome(true,r=>true);
                NativeAssert(parked.Visible && !parked.ContainsFocus && parked.Index==0 && parked.Bounds==oldBox &&
                    parked.DraftVersion==savedDraft && !menuBar.Visible && !dockBar.Visible,
                    "same location, history and draft restored without bars or focus");
                ToggleChrome();
                PlaceChrome(true,r=>true);
                NativeAssert(parked.Visible && !parked.ContainsFocus && parked.Index==0 &&
                    parked.Draft.Text=="同屏重试","restore desktop controls preserves draft and history");
                // Synthetic display IDs. B passes the initial identity check but fails
                // before reveal. A is the only identity that may recover this card.
                BeginCardTransfer("A");
                CloseInteraction();
                CloseInteraction(true);
                NativeAssert(nativeChat==null && retryCard==parked && !parked.Visible &&
                    retryCardOwner=="A" && !SameCardTarget(retryCardOwner,"B"),
                    "failed B mount cannot expose or release A draft");
                BeginCardTransfer("B");
                CloseInteraction();
                // A real remount re-applies geometry and takes a new, bounded
                // sample of just our own canvases before creating the chrome.
                await ApplyLayout(bounds,work);
                NativeAssert(DesktopGlass.Ready && DesktopGlass.ClearScene.Key==bounds,
                    "glass sampled from the restored screen before rebuilding controls");
                StartInteraction();
                presentation.Observe(true,"hit","hit","parked","hidden",3000);
                presentation.Observe(true,"hit","hit","parked","hidden",3200);
                await ApplyLayout(bounds,work);
                PlaceChrome(true,r=>true);
                NativeAssert(nativeChat==null && retryCard==parked && !parked.Visible,
                    "unverified destination cannot reveal a parked card");
                CommitCardTransfer("A");
                PlaceChrome(true,r=>false);
                NativeAssert(!parked.Visible && nativeChat==parked && retryCard==null,
                    "verified A still requires fresh free space");
                PlaceChrome(true,r=>true);
                NativeAssert(parked.Visible && !parked.ContainsFocus && parked.Index==0 &&
                    parked.DraftVersion==savedDraft && parked.Draft.Text=="同屏重试",
                    "A to failed B to verified A keeps the same private draft and history");
                nativeChat.Draft.Clear();
                nativeChat.Forward.PerformClick();
                NativeAssert(nativeChat.Index==1,"forward to cancellation");
                StopService(); LostService(); SyncInteraction();
                nativeChat.Source.PerformClick();
                NativeAssert(nativeChat.Body.Text.Contains("服务已退出"),"explicit service exit");
                ExperienceShot("stopped");
                Program.SimulatedOnline=true;
                nativeChat.Retry.PerformClick();
                await Until(()=>!switching,15000);
                NativeAssert(service && LiveMode=="模拟在线" && conversation.Responses==0,"authenticated simulated provider; no automatic resend");
                nativeChat.Source.PerformClick();
                nativeChat.Draft.Text="测试模拟在线";
                nativeChat.SendButton.PerformClick();
                await Until(()=>!busy && !chatBook.Pending);
                NativeAssert(conversation.Responses==1 && conversation.LastSource=="simulated" &&
                    nativeChat.Body.Text.Contains("模拟在线回复"),"simulated response, never reported as real cloud");
                NativeAssert(current.action=="hands_on_hips" && conversation.ProposalTurnId==null,
                    "non-legacy gesture survived authenticated reply decoding");
                await WaitForMotion("s.action==='hands_on_hips' && s.state==='speaking'",
                    "provider-selected gesture reached the production renderer");
                ExperienceShot("simulated");
                nativeChat.Draft.Text="测试服务失败";
                nativeChat.SendButton.PerformClick();
                await Until(()=>!busy && !chatBook.Pending);
                NativeAssert(chatBook.Items[3].Source=="发送失败" && nativeChat.Body.Text.Contains("生成失败") &&
                    !nativeChat.Body.Text.Contains("离线演示支持"),"provider failure is explicit, no simulated success");
                ExperienceShot("failure");
                nativeChat.Clear.PerformClick();
                NativeAssert(nativeChat.ShowingHistory,"history button opens the session library");
                var library=nativeChat.Controls.OfType<SessionLibrary>().Single();
                library.Controls.OfType<Button>().Single(b=>(string)b.Tag=="clear").PerformClick();
                NativeAssert(chatBook.Items.Count==4,"clear requires confirmation");
                library.Controls.OfType<Button>().Single(b=>(string)b.Tag=="confirm").PerformClick();
                NativeAssert(chatBook.Items.Count==0,"clear volatile history");
                await InterruptTurn();
                await CheckPrivateMemory();
                nativeChat.TestDismiss(true);
                NativeAssert(!nativeChat.Visible,"Esc hides native input");
                await InterruptTurn();
                foreach(var demo in new[]{"演示收纳","演示放回"}) {
                    access.InvokeForTest();
                    NativeAssert(nativeChat.Visible && current.state=="idle" && Player.Rate==12,
                        "open transcript stays idle, gaze enabled before synthetic motion");
                    nativeChat.Draft.Text=demo;
                    nativeChat.SendButton.PerformClick();
                    await Until(()=>!chatBook.Pending);
                    NativeAssert(chatBook.Items.Last().Source=="本机动作","avatar accepted reach from local chat");
                    nativeChat.TestDismiss(true);
                    Player.Motion("reset");
                }
                await CheckNativeShelf(work);
                PlaceChrome(true,r=>true);
                DesktopLook(.2,.46);
                await Task.Delay(480);
                NativeAssert(await Player.Core.ExecuteScriptAsync("document.body.dataset.hover==='true'")=="true",
                    "direct desktop hover drove current avatar");
                DesktopLook(Double.NaN,Double.NaN);
                await Task.Delay(125);
                NativeAssert(await Player.Core.ExecuteScriptAsync("document.body.dataset.hover==='false'")=="true",
                    "desktop leave cleared gaze");
                dockBar.TriggerForTest("pause");
                await Until(()=>Player.Core.IsSuspended,3500);
                PlaceChrome(true,r=>true);
                NativeAssert(!nativeChat.Visible && !shelf.Visible && Player.Paused && !Player.View.Visible,
                    "Dock pause hides conversation and suspends WebView2");
                NativeAssert(dockBar.Visible && !foldedEntry.Visible,"Dock remains available for resume");
                dockBar.TriggerForTest("pause");
                await NativeFrames("restored");
                if(Program.Record)await RecordProduct(bounds);
                await CheckPrivateSessions();
                PlaceChrome(false,r=>false);
                var emergency=OrbitV2.WallpaperLease.EmergencyDetach;
                var faultLayer=surfaceId;
                var faultWeb=Player.View.Handle;
                NativeAssert(emergency!=null && emergency.GetInvocationList().Length==1 &&
                    !bounds.IntersectsWith(SystemInformation.VirtualScreen) && !desktopRing.Active,
                    "one lease failure handler attached to the isolated surface");
                emergency(host.Handle);
                NativeAssert(rejectedOrbitLayer==null && started,"ignore a different HWND during Orbit withdrawal");
                panelChecked=true;
                emergency(faultLayer);
                NativeAssert(!panelChecked && rejectedOrbitLayer==surface && !CanUseRing(),
                    "failed lease withdraws permission before deferred disposal");
                emergency(faultLayer);
                await Until(()=>surface==null && !switching);
                NativeAssert(Player==null && surfaceId==IntPtr.Zero && desktopRing==null &&
                    OrbitV2.WallpaperLease.EmergencyDetach==null && !host.IsDisposed &&
                    NativeWitness.Gone(faultLayer) && NativeWitness.Gone(faultWeb) && !NativeWitness.Gone(host.Handle),
                    "fault disposed owned layer and renderer exactly once, preserved offscreen parent");
                emergency(faultLayer);
                NativeAssert(rejectedOrbitLayer==null && !started,"retired lease notification ignored");
                CheckStartupFocus("isolated-finish");
                Program.NativePassed=true;
                Shutdown();
                NativeReport.Write(Program.NativePassed?"PASS isolated native experience":"FAIL child shutdown");
            }
        }
    }
}
