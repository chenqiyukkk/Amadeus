using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        readonly ChatBook chatBook = new ChatBook();
        NativeChat nativeChat;
        bool DirectSession {get{return nativeChat!=null && !nativeChat.IsDisposed &&
            nativeChat.ExplicitSession && (nativeChat.Visible || chatBook.Pending);}}
        bool DirectChatOpen {get{return DirectSession && nativeChat.Visible;}}
        // Never bind an uncommitted target to an existing draft. The parked
        // card stays private even if the requested display fails repeatedly.
        NativeChat retryCard;
        string retryCardOwner;
        void BeginCardTransfer(string original) {
            if(nativeChat==null || !nativeChat.Expanded || String.IsNullOrEmpty(original))return;
            if(retryCard!=null)throw new InvalidOperationException("Pending desktop card transfer");
            nativeChat.Park();
            retryCard=nativeChat;
            retryCardOwner=original;
            nativeChat=null;
        }
        void CommitCardTransfer(string verified) {
            if(retryCard==null)return;
            var card=retryCard;
            bool same=SameCardTarget(retryCardOwner,verified);
            retryCard=null;
            retryCardOwner=null;
            if(same && nativeChat==null && !closed) {
                nativeChat=card;
                // PlaceChrome separately checks available space and never
                // activates this card during automatic recovery.
                SyncInteraction();
            } else card.Dispose();
        }
        NativeShelf shelf;
        NativeInvite invite;
        int actorPercent=72;
        string actorPosition="center",liveProvider,serviceFault;
        bool allowInvite=true,layoutPending,firstHint=true;
        Rectangle nativeActor, layoutWork;
        // The two bust views stay centered even if the user normally keeps
        // the full figure at one side. Match stage.js geometry for that view.
        internal static Rectangle BustArea(Rectangle screen,Rectangle work) {
            double zoom=Math.Min(screen.Height*.946/1514.0,screen.Width/999.0);
            int height=(int)Math.Round(1514*zoom);
            int half=(int)Math.Round(386*zoom);
            return Rectangle.Intersect(work,new Rectangle(screen.Left+screen.Width/2-half,screen.Bottom-height,
                2*half,height));
        }
        Rectangle CurrentActor {
            get {
                if(access==null || access.Portrait=="full" || Player==null || layoutWork.IsEmpty ||
                    (!Program.Experience && selected==null))return nativeActor;
                var bounds=Program.Experience?new Rectangle(layoutWork.Location,Player.View.ClientSize):selected.Bounds;
                return BustArea(bounds,layoutWork);
            }
        }
        internal sealed class Geometry {
            public int width {get;set;} public int height {get;set;}
            public double centerX {get;set;} public double top {get;set;} public double feetY {get;set;}
            public bool safe {get;set;} public double actualPercent {get;set;}
            public Box actor {get;set;} public Box caption {get;set;}
        }
        internal sealed class Box {
            public double left {get;set;} public double top {get;set;}
            public double width {get;set;} public double height {get;set;}
        }
        static Geometry LayoutData(string json) {
            return new JavaScriptSerializer().Deserialize<Geometry>(json);
        }
        async Task ApplyLayout(Rectangle bounds,Rectangle work) {
            Stage page=Player;
            if(page==null || !page.Ready || !page.Animated2D || page.Paused || closed)return;
            float scale=Math.Max(1f,GetDpiForWindow(page.View.Handle)/96f);
            if(!Program.NativeTest && page.Core.Source==page.Url) {
                await page.Core.ExecuteScriptAsync("window.amadeusLayout?.setBackdrop("+(plainBackdrop?"true":"false")+")");
                if(closed || Player!=page)return;
                pendingBackdrop=false;
            }
            bool inset=chromeEnabled && presentation.Reserve;
            var available=inset?DesktopChrome.Interior(work,scale):work;
            var data=LayoutData(await NativeLayout.Apply(page,bounds,available,actorPercent,actorPosition,inset));
            if(closed || Player!=page)return;
            if(data==null || data.actor==null || data.width!=bounds.Width || data.height!=bounds.Height)
                throw new InvalidDataException("Unknown wallpaper layout");
            int half=(int)Math.Round(data.actor.width*(page.SupportsEnsemble ? .1852 : .38));
            nativeActor=new Rectangle(bounds.Left+(int)data.centerX-half,bounds.Top+(int)data.top,
                half*2,Math.Max(1,(int)(data.feetY-data.top)));
            layoutWork=work;
            layoutUsesBars=inset;
            chromeScale=scale;
            NativeReport.Write("layout "+actorPosition+" target="+actorPercent+" actual="+data.actualPercent+
                " centerX="+data.centerX+" feetY="+data.feetY+" safe="+data.safe+" barInset="+inset);
            await DesktopGlass.Sample(page,bounds);
            if(nativeChat!=null && nativeChat.Visible)nativeChat.Invalidate();
            if(foldedEntry!=null && foldedEntry.Visible)foldedEntry.Invalidate();
        }
        async void SetComposition(int percent,string side) {
            if(!Program.Native || closed || switching || layoutPending || Player==null)return;
            if(Player.Paused){
                actorPercent=percent;actorPosition=side;pendingBackdrop=true;
                SaveCompanion();
                if(side!="center")ReturnToExplorer();
                NativeReport.Write("layout queued percent="+percent+" side="+side);return;
            }
            if(side!="center")ReturnToExplorer();else SuspendTheme();
            actorPercent=percent;actorPosition=side;
            layoutPending=true;
            SyncInteraction();
            try {
                if(access.Portrait!="full"){access.SelectPortrait("full");await Task.Delay(150);}
                await ApplyLayout(selected.Bounds,selected.WorkingArea);
                SaveCompanion();
            } catch(Exception){if(!closed && access!=null)access.Notice("构图暂不可用，请在恢复后重试。");}
            finally {layoutPending=false;SyncInteraction();}
        }
        string LiveMode {
            get {
                if(serviceFault=="connecting")return "连接中";
                if(!service||!LocalAlive||liveProvider==null)return "服务中断";
                if(serviceFault!=null)return "回复异常";
                if(liveProvider=="mock" && configuration!=null) {
                    if(configuration.reason=="storage_error")return "配置异常";
                    if(configuration.Usable && configuration.budget.stopped)return "预算受限";
                    if(configuration.auto_resume)return "恢复受限";
                }
                return liveProvider=="simulated"?"模拟在线":liveProvider=="local"?
                    (cloudVerified?"本机模型":"本机已启用"):Conversation.IsModelSource(liveProvider)?
                    (cloudVerified?"已联网":"模型已启用"):"离线规则";
            }
        }
        string ConnectionReason {
            get {
                string reason;
                switch(serviceFault) {
                    case "dependency":reason="缺少 Python 3.11+ 或 aiohttp，按项目说明补齐本机依赖。";break;
                    case "port_busy":reason="本机端口无法绑定，未接管已有服务。";break;
                    case "memory_unavailable":reason="本机记忆库无法打开。请检查目录或从托盘关闭记录。";break;
                    case "connecting":return "正在核对本机服务，请稍候。";
                    case "timeout":reason="回复超时。请重试，或重新连接本机服务。";break;
                    case "busy":reason="服务正在忙，请稍后再试。";break;
                    case "provider_error":reason="本次生成失败。请重新发送，或点重连本机。";break;
                    case "stopped":reason="本机对话服务已退出。";break;
                    case null:
                        if(liveProvider=="simulated")return "验收使用本机模拟在线响应，未连接云端，未扣费。";
                        if(Conversation.IsModelSource(liveProvider))return ActiveModelName+
                            (configuration==null?"":" · "+configuration.model)+
                            (cloudVerified?" 已收到有效回复。":" 已启用，发送普通提问即可使用。")+
                            "问候和固定动作由本机处理。";
                        if(configuration!=null && configuration.reason=="storage_error")
                            return "本机加密配置暂时无法读取。请检查权限，恢复后点「重连本机」。";
                        if(configuration!=null && configuration.Usable) {
                            if(configuration.budget.stopped)
                                return "模型配置已保留。"+ConfigError(configuration.reason!=null &&
                                    configuration.reason.StartsWith("budget_")?configuration.reason:"budget");
                            if(configuration.auto_resume)
                                return "模型配置已保留，自动恢复暂时受限。请点「重连本机」重试，或到设置 → AI 模型查看。";
                            return "模型已保存，当前处于离线模式。到设置 → AI 模型启用后，再次启动会自动恢复。";
                        }
                        if(service&&LocalAlive)return "本机规则正常，支持问候和动作。云端未启用。需要复杂问答时，打开设置 → AI 模型。请勿把密钥发到聊天里。";
                        reason="未连接本机服务。";break;
                    default:reason="本机服务没有返回有效结果。";break;
                }
                return reason+" 点「重连本机」恢复，不会自动重发消息。";
            }
        }
        void SyncInteraction() {
            if(!Program.Native || closed)return;
            bool active=!switching && !manual && !covered && started && surface!=null && Player!=null &&
                Player.Ready && !Player.Paused;
            if(!active) {
                if(shelf!=null && shelf.Visible)shelf.Hide();
                if(nativeChat!=null && nativeChat.Visible && (!switching || covered || manual) && (!DirectChatOpen || manual || !started))nativeChat.Park();
            }
            if(nativeChat!=null)nativeChat.State(LiveMode,ConnectionReason+"\r\n"+lastVoiceStatus,
                useMiniVoice?"MiniMax · 普通话":VoiceLabel(soundEnabled,useGsv,voiceLocale),busy||switching||historyBusy||pendingOwner!=null,audioSource!=null||
                (preparingVoice!=null && !preparingVoice.IsCancellationRequested),
                soundEnabled && lastVoiceStatus.Contains("失败") ? lastVoiceStatus : "",LocalWaitLabel);
            if(invite!=null && (!active || !allowInvite || busy || layoutPending ||
                (shelf!=null && shelf.Visible)))invite.Hide();
        }
        void CloseInteraction(bool retainCard=false) {
            StopChrome();

            DesktopGlass.Clear();
            if(invite!=null){invite.Dispose();invite=null;}
            if(shelf!=null){shelf.Dispose();shelf=null;}
            if(nativeChat!=null) {
                if(retainCard && nativeChat.Expanded)nativeChat.Park();
                else {nativeChat.Dispose();nativeChat=null;}
            }
            if(closed)CommitCardTransfer(null);
            if(chatBook.Pending)chatBook.Finish("桌面状态变化，已停止等待。","已停止");
        }
        void StartInteraction() {
            if(!Program.Native || Player==null)return;
            if(invite==null)invite=new NativeInvite(Summon,ActorLook,TapActor,BodyDropFeedback,BodyDropReady);
            StartChrome();
            SyncInteraction();
            if(firstHint&&!Program.NativeTest && access!=null) {
                firstHint=false;
                if(!access.HotKeyAvailable)
                    access.Notice("Alt+Shift+A 不可用。请点击人物或托盘图标。");
            }
        }

        void ShowNativeChat(bool explain=false,bool deliberate=true) {
            if(!Scene||closed||!Program.Native||switching||!started||Player==null)return;
            DismissAmbient();
            if(manual)ToggleScenePause();
            if(shelf!=null && shelf.Visible)shelf.Hide();
            CheckCoverage();if(covered||Player.Paused)RefreshState();
            bool explicitRequest=deliberate && (!Program.NativeTest || (Program.Experience && !historicalFixture));
            if((covered||Player.Paused) && !explicitRequest)return;
            if(deliberate)WarmLocalVoice();
            if(!Program.NativeTest) {
                ClosePreferences();
                if(chromeTimer==null)StartChrome();
            }
            if(shelf!=null)shelf.Hide();
            if(nativeChat==null) {
                nativeChat=new NativeChat(chatBook,AskNative,CancelNative,
                    async ()=>{await Reconnect(null);SyncInteraction();},OpenCompanionPreferences,()=>{
                        if(!closed&&!busy&&current.state=="listening"){current=new State("idle");idleAt=0;RefreshState();}
                    });
                nativeChat.SkipVoice=SkipLocalVoice;
                if(!Program.NativeTest)nativeChat.ManageHistory=ManageHistory;
                nativeChat.Draft.TextChanged+=(s,e)=>{
                    DismissAmbient();
                    if(nativeChat!=null && nativeChat.Visible && nativeChat.Draft.Focused && nativeChat.Draft.TextLength>0)
                        WarmLocalVoice();
                    if(closed || busy || switching || covered || manual || routineOwner!=null || nativeChat==null || !nativeChat.Visible ||
                        (current.state!="idle" && current.state!="listening"))return;
                    // A pinned transcript is idle. Only live typing should
                    // temporarily switch the actor out of its gaze/idle state.
                    bool typing=nativeChat.Draft.TextLength>0 && nativeChat.Draft.Focused;
                    idleAt=typing?clock.ElapsedMilliseconds+2500:0;
                    if(typing!=(current.state=="listening")) {
                        current=new State(typing?"listening":"idle");RefreshState();
                    }
                };
                // Supply the real status before the first synchronous card
                // paint, including a missing service or an in-flight reply.
                SyncInteraction();
            }
            var area=Program.Experience ? layoutWork : Screen.FromHandle(Player.View.Handle).WorkingArea;
            var actor=CurrentActor;
            if(Program.NativeTest && SystemInformation.VirtualScreen.IntersectsWith(area)) {
                int offset=SystemInformation.VirtualScreen.Left-area.Right-400;
                area.Offset(offset,0); actor.Offset(offset,0);
            }
            try {
                float dpi=Math.Max(1f,GetDpiForWindow(Player.View.Handle)/96f);
                var card=chromeVisible && area.Contains(composerCard)?composerCard:Rectangle.Empty;
                if(explicitRequest) {
                    // A toast, input candidate or helper can make DesktopVisibility
                    // reject the entire screen. Only automatic UI needs that gate.
                    if(card.IsEmpty)card=ChatSpace(area,actor,dpi,r=>true,inset:layoutUsesBars);
                    if(card.IsEmpty)dpi=Math.Min(dpi,Math.Min(area.Width/396f,area.Height/305f));
                    if(!Program.NativeTest)NativeReport.Write("chat request=manual anchor="+card+" actor="+actor+
                        " covered="+covered+" monitor="+(desktopVisibility==null?"pending":desktopVisibility.Reason));
                } else if(!Program.NativeTest && card.IsEmpty)return;
                nativeChat.ExplicitSession=explicitRequest;
                if(foldedEntry!=null)foldedEntry.Place(Rectangle.Empty,"");
                if(invite!=null)invite.Hide();
                if(chromeVisible && shortcuts!=null)shortcuts.Update(DesktopChrome.Interior(chromeWork,chromeScale),
                    nativeActor,chromeScale,false,r=>false);
                if(!ShowCardAt(area,actor,dpi,card,explain,deliberate)){
                    if(explicitRequest && !Program.NativeTest)access.Notice("对话暂时无法显示，请从托盘重新选择壁纸屏幕。");
                    return;
                }
                if(!Program.NativeTest)NativeReport.Write("chat shown="+nativeChat.Visible+" taskbar="+nativeChat.ShowInTaskbar+
                    " focus="+nativeChat.Draft.Focused+" bounds="+nativeChat.Bounds);
                CaptionRoom();
                if(!Program.NativeTest)CheckPresentation(chromeVisible);
                TraceControls("request");
            }
            catch(InvalidOperationException){access.Notice("此屏工作区太小，请在托盘选择另一屏。");}
            SyncInteraction();
        }
        async void AskNative(string text) {
            if(closed||switching||manual||(covered&&!DirectSession)||busy||historyBusy||pendingOwner!=null||chatBook.Pending||!Scene){
                if(!closed && nativeChat!=null && !nativeChat.IsDisposed && nativeChat.Draft.TextLength==0)
                    nativeChat.Draft.Text=text;
                return;
            }
            chatBook.Ask(text,LiveMode);
            nativeChat.Latest();
            try {await SubmitPrompt(text);}
            catch(Exception) {if(!closed)FinishNative("发送失败。请查看连接状态并重新连接。","发送失败");}
        }
        string ReplySource {get{return conversation.LastRoute=="cloud"?ActiveModelName:
            conversation.LastSource=="simulated"?"模拟在线":conversation.LastRoute=="fixed"?"本机固定回复":"本机规则";}}

        ChatBook.Turn spokenTurn;
        int spokenStart,spokenEnd;
        // Bind the transcript to the same submitted PCM buffer as the mouth.
        // Never reveal a prefetched part before the output device starts it.
        void StartSpokenPart(State answer,int part,int count,string line) {
            if(!Program.Native || closed)return;
            if(part==0) {
                if(!chatBook.Pending)return;
                chatBook.Finish(answer.text,ReplySource,answer.Japanese);
                spokenTurn=chatBook.Items[chatBook.Items.Count-1];
                if(conversation.ProposalTurnId==null)spokenTurn.Gesture=conversation.GestureHint??answer.action;
                spokenEnd=0;
            }
            if(spokenTurn==null)return;
            spokenStart=spokenEnd;
            int pos=String.IsNullOrEmpty(line)?-1:answer.text.IndexOf(line,spokenStart,StringComparison.Ordinal);
            spokenEnd=part+1==count ? answer.text.Length :
                pos>=0 && pos+line.Length<answer.text.Length ? pos+line.Length :
                spokenStart+(answer.text.Length-spokenStart)/(count-part);
            AdvanceSpokenPart(0);
            if(part==0 && nativeChat!=null)nativeChat.Latest();
        }
        void AdvanceSpokenPart(int ms) {
            if(spokenTurn!=null && audioSource!=null &&
                spokenTurn.Advance(spokenStart,spokenEnd,ms,audioSource.DurationMs) && nativeChat!=null)
                nativeChat.ShowSpoken(spokenTurn);
        }
        void EndSpokenTurn() {
            var item=spokenTurn;spokenTurn=null;
            if(item==null)return;
            item.Spoken=-1;
            if(!closed && nativeChat!=null && !nativeChat.IsDisposed)nativeChat.ShowSpoken(item);
        }

        void FinishNative(string text,string source,string ja=null,string gesture=null) {
            if(!Program.Native || !chatBook.Pending || closed)return;
            chatBook.Items[chatBook.Items.Count-1].Gesture=gesture;
            chatBook.Finish(text,source,ja);
            if(nativeChat!=null){nativeChat.Latest();SyncInteraction();}
        }
        async void CancelNative() {
            CancelRoutine();
            FinishNative("已取消本次等待。","已取消");
            if(readingLocal){current=new State("idle");RefreshState();}
            await InterruptTurn();
        }
        async void OpenShelf() {
            if(!Program.Native || !Scene || closed || busy || switching || !started || manual)return;
            SuspendTheme();
            CheckCoverage();
            if(covered||Player.Paused)RefreshState();
            if(covered||Player.Paused){access.Notice("显示桌面后可打开快捷栏。");return;}
            if(nativeChat!=null)nativeChat.Park();
            if(shelf==null)shelf=new NativeShelf(ShelfAction,ShelfHover);
            try {await shelf.Open(Browser,Program.Experience ? layoutWork : Screen.FromHandle(Player.View.Handle).WorkingArea,
                                  Math.Max(1f,GetDpiForWindow(Player.View.Handle)/96f),nativeActor);}
            catch(Exception ex){NativeReport.Write("shelf "+ex.GetType().Name);if(!closed)access.Notice("快捷栏暂不可用，仍可从托盘输入。");}
            SyncInteraction();
        }
        void ShelfAction(string command) {
            if(!Program.Native||closed||switching||!Scene||Player==null)return;
            if(command=="summon") {shelf.Hide();BeginInvoke((Action)(()=>ShowNativeChat()));return;}
            if(busy||manual||covered||Player.Paused)return;
            if(command=="pause")ToggleScenePause();
            else if(command=="front"||command=="full"||command=="folded")access.SelectPortrait(command);
        }
        void ShelfHover(double x,double y) {SendLook("shelf",x,y);}
        void RingLook(double x,double y) {SendLook("ring",x,y);}
        void ActorLook(double x,double y) {
            if(selected==null && !Program.Experience)return;
            if(!Double.IsNaN(x))DismissAmbient();
            ambientSchedule.Watch(clock.ElapsedMilliseconds,ambientEnabled && !Double.IsNaN(x));
            var b=Program.Experience?new Rectangle(chromeWork.Location,Player.View.ClientSize):selected.Bounds;
            SendLook("actor",(chromeWork.Left-b.Left+x*chromeWork.Width)/Math.Max(1,b.Width),
                (chromeWork.Top-b.Top+y*chromeWork.Height)/Math.Max(1,b.Height));
        }
        // A local demonstration can yield to a verified drop. Never confuse
        // it with the reply, microphone or a proposal owned by a real turn.
        State contactOwner,demonstrationOwner;
        long contactAt=-10000;
        bool LocalPerformance {
            get { return current!=null && (current==contactOwner || current==demonstrationOwner ||
                    (routineOwner!=null && current.state=="speaking" && State.IsGesture(current.action))); }
        }
        bool EndContact() {
            if(!LocalPerformance || routineOwner!=null)return false;
            StopCompanionAudio();
            contactOwner=demonstrationOwner=null;
            current=new State("idle");idleAt=0;
            RefreshState();
            return true;
        }
        bool BodyDropReady(bool presented) {
            if(!Program.Native || Program.Verify || Program.NativeTest || !started || !Scene ||
                closed || manual || covered || switching || failed || !allowInvite || OrbitEnabled ||
                screensChanged || layoutPending || busy || historyBusy || actionOpen || interrupting ||
                pendingOwner!=null || conversation.ProposalTurnId!=null || chatBook.Pending ||
                Player==null || !Player.Ready || !Player.Animated2D || Player.Paused || Player.LayerHidden ||
                Player.View.IsDisposed || Player.InStride || (speech!=null && speech.Busy) ||
                preparingVoice!=null || output!=null || audioSource!=null || preferences!=null ||
                (VisibleChatHandle!=IntPtr.Zero && (nativeChat==null || nativeChat.ContainsFocus ||
                    nativeChat.EditingOrComposing || nativeChat.InputGrace || nativeChat.Draft.TextLength!=0)) ||
                (shelf!=null && shelf.Visible))return false;
            // The menu's own prompt and device release must not invalidate
            // the menu. A new busy operation or pause must still block it.
            if(presented)return routineOwner==null && current.state=="idle" && current.action=="none" && idleAt==0;
            if((!chromeVisible && !actorOnly) || dropCue!=null || trayExpanded)return false;
            // Passive cues and asides are revocable. A real chat turn,
            // recording or permission prompt remains exclusive above.
            return LocalPerformance || ambientSchedule.Owns(current) || (current.state=="idle" &&
                (routineOwner!=null || (current.action=="none" && idleAt==0)));
        }
        void BodyDropFeedback(DropStage stage,bool shortcut) {
            if(stage==DropStage.Received) {
                // Revoke the asynchronous owner before showing the pickup
                // so no later step or lead voice can overwrite this request.
                bool cancel=CancelRoutine() || EndContact();
                if(!cancel && current.state=="idle" && current.action=="none" && current.Continuing!=null) {
                    // The last spoken turn left a gesture hint on idle.
                    // A verified drop supersedes that hint, not its transcript.
                    current=new State("idle");idleAt=0;
                    RefreshState();
                    cancel=true;
                }
                if(cancel)CancelGesture(Player);
            } else if(routineOwner!=null)return;
            DropFeedback(stage,shortcut);
        }
        // Explicit, short-lived desktop QA. The normal launcher never supplies
        // this environment marker. No file paths, captions, desktop pixels,
        // user inputs or voice samples are collected. Only the actor canvas is
        // eligible for a still, never the WebView or its surrounding desktop.
        static readonly Stopwatch dropWindow=new Stopwatch();
        static readonly string reviewId=Environment.GetEnvironmentVariable("AMADEUS_DROP_REVIEW");
        static string reviewFolder;
        static int dropSampleCount, dropImages;
        async partial void ObserveDrop(DropStage stage,Stage player,int sequence)
        {
            Guid id;
            if(!Program.Native || Program.NativeTest || Program.Verify ||
                invite==null || !invite.ReviewingFixture || !Guid.TryParseExact(reviewId,"N",out id) ||
               dropWindow.Elapsed.TotalMinutes>6 ||
                dropSampleCount>=1200 || stage==DropStage.Clear)return;
            try {
                if(reviewFolder==null){
                    dropWindow.Start();
                    var cache=Path.Combine(Program.Home,".cache");
                    if(!Directory.Exists(cache) || (File.GetAttributes(cache)&FileAttributes.ReparsePoint)!=0)return;
                    var folder=Path.Combine(cache,"drop-review-"+id.ToString("N"));
                    if(Directory.Exists(folder))return;
                    Directory.CreateDirectory(folder);
                    reviewFolder=folder;
                }
                var elapsed=Stopwatch.StartNew();
                string prior=null;
                while(!closed && Player==player && !player.View.IsDisposed && sequence==dropSequence &&
                      dropSampleCount<1200 && elapsed.ElapsedMilliseconds<7400){
                    string js=@"(()=>{const d=document.body.dataset;
                       return [d.visibleClip,d.frameIndex,d.frames,d.lips,d.audioClock,
                               d.itemVisible,d.grasp,d.action,d.visibleAction,d.pickup,d.state,
                               !document.getElementById('caption')?.hidden].join('|')})()";
                    var sample=await player.Core.ExecuteScriptAsync(js);
                    if(closed || sequence!=dropSequence || Player!=player)return;
                    if((File.GetAttributes(reviewFolder)&FileAttributes.ReparsePoint)!=0)return;
                    var cue=dropCue;
                    var audio=cue==null?null:cue.Output;
                    var at=audio==null?-1:audio.PositionMs;
                    var log=Path.Combine(reviewFolder,"events.txt");
                    if(File.Exists(log) && (File.GetAttributes(log)&FileAttributes.ReparsePoint)!=0)return;
                    File.AppendAllText(log,DateTime.UtcNow.ToString("HH:mm:ss.fff")+" "+stage+" "+
                        elapsed.ElapsedMilliseconds+" "+at+" "+sample+Environment.NewLine);
                    dropSampleCount++;
                    string clip=sample.Trim('"').Split('|')[0];
                    if(dropImages<24 && clip!=prior && clip.Length>0 && !clip.StartsWith("idle") && elapsed.ElapsedMilliseconds>280){
                        var encoded=await player.Core.ExecuteScriptAsync(
                            "document.getElementById('actor')?.toDataURL('image/png')?.split(',')[1]||''");
                        prior=clip;
                        if(encoded.Length>1024 && encoded.Length<12582912 &&
                           (File.GetAttributes(reviewFolder)&FileAttributes.ReparsePoint)==0){
                            var bytes=Convert.FromBase64String(encoded.Trim('"'));
                            using(var stream=new FileStream(Path.Combine(reviewFolder,
                                (++dropImages).ToString("D2")+"-"+stage+".png"),FileMode.CreateNew,FileAccess.Write))
                                stream.Write(bytes,0,bytes.Length);
                        }
                    }
                    await Task.Delay(94);
                }
            }catch(Exception){} // a closed WebView or missing proof must never affect the operation
        }

        int dropSequence;
        partial void ObserveDrop(DropStage stage,Stage player,int sequence);
        async void DropFeedback(DropStage stage,bool shortcut) {
            int sequence=++dropSequence;
            if(closed||Player==null||actionOpen||switching)return;
            var player=Player;
            try {
                if(stage==DropStage.Received){DismissAmbient();StopCompanionAudio();}
                ObserveDrop(stage,player,sequence);
                if(stage==DropStage.Clear){
                    player.Pickup("clear",shortcut);
                    StopDropSpeech();
                    return;
                }
                // A fast shell response can arrive in this very stack. Never
                // wait before handing off to Windows, and never play a stale
                // 'starting' line over the result or cut off a word of speech.
                bool begin=stage==DropStage.Opening || stage==DropStage.Locating || stage==DropStage.Running;
                bool receiving=stage==DropStage.Received;
                bool admin=stage==DropStage.RequestingAdmin;
                bool accepted=stage==DropStage.Accepted || stage==DropStage.Recycled;
                bool send=stage==DropStage.OpenAccepted || stage==DropStage.AdminAccepted ||
                    stage==DropStage.LocateAccepted;
                bool failed=stage==DropStage.Failed || stage==DropStage.OpenUncertain ||
                    stage==DropStage.AdminUncertain || stage==DropStage.LocateUncertain;
                if(receiving)player.Pickup("preview",shortcut);
                else if(begin)player.Pickup(stage==DropStage.Running?"reach":"clear",shortcut);
                else if(!admin) {
                    if(accepted)player.Pickup("store",shortcut);
                    else if(send)player.Pickup("clear",shortcut); // give the item to Windows
                    else player.Pickup("return",shortcut);
                }
                State owner=current;
                var last=dropCue;
                if(begin)await Task.Delay(240);
                if(sequence!=dropSequence || player!=Player || closed || current!=owner)return;
                // Prefer the menu's answer to an unvoiced prompt, but finish
                // a line the listener has already begun to hear.
                if(last!=null && last==dropCue && last.Playback!=null && last.Output!=null)
                    await last.Playback;
                if(sequence!=dropSequence || player!=Player || closed || current!=owner ||
                    actionOpen || switching || manual || busy || player.Paused)return;
                SpeakDropFeedback(stage);
                if(receiving || begin || admin || send)return;
                // A failed request and an explicit cancel both hand the item
                // back. Leave time for the returning hand to come to rest.
                await Task.Delay(failed?1950:1700);
                if(sequence==dropSequence&&!closed&&!actionOpen&&player==Player)player.Pickup("clear",shortcut);
            }catch(Exception){}
        }
        async void TapActor(double x=Double.NaN,double y=Double.NaN) {
            if(closed || !Program.Native || (!chromeVisible && !actorOnly) || !allowInvite || switching || layoutPending || routineOwner!=null ||
                covered || manual || busy || Player==null || !Player.Ready || Player.Paused || !Player.Animated2D ||
                current.state=="thinking" || (current.state=="speaking" && !ambientSchedule.Owns(current) && current!=contactOwner))return;
            long stamp=clock.ElapsedMilliseconds;
            if(stamp-contactAt<870)return;
            if(current==contactOwner)EndContact();
            DismissAmbient();
            try {
                if(Player.Core.Source!=Player.Url)return;
                // An idle state lets a pre-rendered wave finish. A real tap
                // takes priority over its tail, even just after a view switch.
                if(current.state=="idle" && current.action=="none" && !Player.InStride && dropCue==null)
                    CancelGesture(Player);
                if(x>=0 && x<=1 && y>=0 && y<=1) {
                    var b=Program.Experience?new Rectangle(chromeWork.Location,Player.View.ClientSize):selected.Bounds;
                    Player.Core.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new {
                        type="actor-tap", x=(chromeWork.Left-b.Left+x*chromeWork.Width)/Math.Max(1,b.Width),
                        y=(chromeWork.Top-b.Top+y*chromeWork.Height)/Math.Max(1,b.Height)}));
                } else Player.Core.PostWebMessageAsJson("{\"type\":\"actor-tap\"}");
                if(current.state=="idle" && !Player.InStride && dropCue==null && current.action=="none") {
                    var box=CurrentActor;
                    if(box==nativeActor)box.Offset(Player.RestOffset,0);
                    double u=x>=0?(chromeWork.Left+x*chromeWork.Width-box.Left)/Math.Max(1,box.Width):.5;
                    bool portrait=access!=null && access.Portrait!="full";
                    double v=y>=0?(chromeWork.Top+y*chromeWork.Height-box.Top)/Math.Max(1,box.Height):(portrait?.29:.12);
                    // Give the local gaze and blink their own visible beat.
                    // A speaking state resets the touch in the attention layer.
                    // A new prompt or a drop may supersede this beat at any time.
                    var stage=Player;
                    var initial=current;
                    int turn=generation,drop=dropSequence;
                    contactAt=stamp;
                    Func<bool> valid=()=>!closed && !covered && !switching && !manual && !busy &&
                        allowInvite && !layoutPending && !chatBook.Pending && !actionOpen && !historyBusy &&
                        !interrupting && generation==turn && dropSequence==drop && routineOwner==null &&
                        dropCue==null && stage==Player && stage.Ready && !stage.Paused && !stage.InStride &&
                        !stage.View.IsDisposed && contactAt==stamp;
                    bool reacted=await AwaitFrame(stage,"s.reaction==='tap'",370,()=>valid() && current==initial);
                    if(reacted)await Task.Delay(180);
                    if(!valid() || current!=initial)return;
                    // End only the generic response to this touch before
                    // starting the gesture that owns its recorded line.
                    if(reacted)CancelGesture(stage);
                    ambientSchedule.LegacyActions=!stage.SupportsEnsemble;
                    var reply=ambientSchedule.Contact(u,v,portrait);
                    // No chat turn or service request. Keep the matching gesture,
                    // subtitle and local voice on the same cancellation owner.
                    int animate;
                    if(!ReadClientMotion(0x1042,0,out animate,0) || animate==0)
                        reply=new State("speaking","none",reply.text);
                    current=contactOwner=reply;
                    idleAt=clock.ElapsedMilliseconds+Math.Max(2550,CompanionGesture.Duration(reply.action)+200);
                    RefreshState();
                    if(stage.SupportsEnsemble && !portrait && State.IsGesture(reply.action)) {
                        bool seen=await AwaitFrame(stage,GestureVisible(reply.action),2200,
                            ()=>valid() && current==reply);
                        if(!valid() || current!=reply)return;
                        if(seen)idleAt=Math.Max(idleAt,clock.ElapsedMilliseconds+
                            CompanionGesture.Duration(reply.action)+200);
                    }
                    if(valid() && current==reply)PlayCompanionCue(reply,reply.text,true);
                }
            }catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}
            catch(OperationCanceledException){}
        }
        void SendLook(string kind,double x,double y) {
            if(closed || Player==null||!Player.Ready||Player.Paused||!Player.Animated2D||!Program.Native)return;
            try {
                if(Player.Core.Source!=Player.Url)return;
                var payload= x>=0&&x<=1&&y>=0&&y<=1 ? new JavaScriptSerializer().Serialize(
                    new {type=kind+"-hover",x,y}) : "{\"type\":\""+kind+"-leave\"}";
                Player.Core.PostWebMessageAsJson(payload);
            }catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}
        }
        void InteractionMenu(ContextMenuStrip menu) {
            menu.Items.Add("Amadeus 设置…",null,(s,e)=>BeginInvoke((Action)OpenCompanionPreferences));
            menu.Opened+=(s,e)=>{trayExpanded=true;SuspendTheme();};
            menu.Closed+=(s,e)=>{trayExpanded=false;};

            var history=menu.Items.Add("继续对话",null,(s,e)=>BeginInvoke((Action)(()=>ShowNativeChat())));
            var records=menu.Items.Add("会话记录…",null,(s,e)=>BeginInvoke((Action)ShowHistory));
            var modeItem=menu.Items.Add("连接状态",null,(s,e)=>BeginInvoke((Action)(()=>ShowNativeChat(true))));
            var entry=new ToolStripMenuItem("点击人物与视线跟随",null,(s,e)=>ToggleActorInput());
            menu.Items.Add(entry);
            var size=new ToolStripMenuItem("全身大小与位置");
            foreach(int amount in new[]{58,72,80}) {
                int v=amount;
                var item=new ToolStripMenuItem((v==72?"标准":v==58?"小":"大")+"   "+v+"%",null,(s,e)=>SetComposition(v,actorPosition));
                size.DropDownItems.Add(item); size.DropDownOpening+=(s,e)=>item.Checked=actorPercent==v;
            }
            size.DropDownItems.Add(new ToolStripSeparator());
            foreach(string key in new[]{"left","center","right"}) {
                string side=key;
                var item=new ToolStripMenuItem(key=="center"?"居中":key=="left"?"靠左":"靠右",null,(s,e)=>SetComposition(actorPercent,side));
                size.DropDownItems.Add(item);size.DropDownOpening+=(s,e)=>item.Checked=actorPosition==side;
            }
            menu.Items.Add(size);
            var memory=new ToolStripMenuItem("本地记忆");
            memory.DropDownOpening+=(s,e)=>{
                while(memory.DropDownItems.Count>0){var old=memory.DropDownItems[0];memory.DropDownItems.RemoveAt(0);old.Dispose();}
                AddMemoryItems(memory.DropDownItems);
            };
            memory.DropDownItems.Add("…");
            menu.Items.Add(memory);
            menu.Opening+=(s,e)=>{
                SuspendTheme();
                entry.Enabled=surface!=null && !switching;
                modeItem.Text=LiveMode+" · 连接说明";

                modeItem.Enabled=history.Enabled=surface!=null && !switching && !manual;
                records.Enabled=history.Enabled&&!busy&&!historyBusy;
                size.Enabled=history.Enabled&&!busy;
                memory.Enabled=!busy&&!switching&&surface!=null;
                memory.Text="本地记忆 · "+(!optedIn?"关":LocalAlive&&backend.Memory&&!inhibitMemory?"开":"记录已停");
                entry.Checked=allowInvite;
            };
        }
    }
}
