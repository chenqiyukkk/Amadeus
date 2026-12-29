using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Timer = System.Windows.Forms.Timer;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int RegisterWindowMessage(string message);
        static readonly int ExplorerMessage = RegisterWindowMessage("TaskbarCreated");

        internal Stage Player { get; private set; }
        internal CoreWebView2Environment Browser { get; private set; }
        internal State current = new State("idle");
        internal bool busy;
        Conversation conversation = new Conversation();
        int generation;
        bool interrupting, interruptedOnServer, wasPaused;
        CancellationTokenSource turn;
        readonly CancellationTokenSource cancel = new CancellationTokenSource();
        readonly Timer poll = new Timer { Interval = 750 };
        readonly Stopwatch clock = Stopwatch.StartNew();
        long idleAt;
        volatile bool closed;
        bool started, switching, manual, covered, screensChanged, demo, failed, restoreSize;
        readonly LayerContinuity continuity = new LayerContinuity();
        Surface surface;
        IntPtr surfaceId;
        string fingerprint;

        async Task StartAsync()
        {
            try
            {
                switching = true;
                RefreshState();
                var profile = Path.Combine(Program.Home, ".cache", Program.Verify ? "test-profile" : "profile");
                Browser = await CoreWebView2Environment.CreateAsync(null, profile);
                if (closed) return;
                demo = Program.ForceDemo;
                await LoadPlayer();
                if (closed) return;
                if (Program.Local) await StartLocal();
                if (closed) return;
                started = true;
                switching = false;
                if (previewWall && !Player.Placeholder) EnableSceneAccess();
                else if (previewWall) RestoreControls();
                RefreshState();
                if (Program.Verify)
                {
                    if (Program.Local)
                    {
                        poll.Tick += OnTick;
                        poll.Start();
                        if (Program.PauseCheck) await VerifyPauseRun();
                        else if (Program.MotionCheck) await VerifyMotionRun();
                        else if (Program.WallCheck) await VerifyWallpaper();
                        else if (Program.ActionCheck) await VerifyActions();
                        else await Acceptance();
                    }
                    else await Check.Run(this);
                    Close();
                    return;
                }
                poll.Tick += OnTick;
                poll.Start();
            }
            catch (Exception ex)
            {
                if (closed) return;
                if (Program.Verify) { Check.Error(ex); Close(); return; }
                switching = false;
                if (!started && previewWall)
                {
                    RestoreControls();
                    Caption.Text = "壁纸预览不可用，正在载入调试窗口。";
                    ScheduleStartupRetry();
                    return;
                }
                if (Scene) ScheduleReturn("桌面显示失败，已恢复普通窗口。");
                else ReportError(ex);
            }
        }

        void ScheduleStartupRetry()
        {
            if (!closed) BeginInvoke((Action)(async () => { if (!closed) await StartAsync(); }));
        }

        void ReportError(Exception ex)
        {
            if (closed) return;
            if (Player != null) Player.Dispose();
            Player = null;
            backdrop.Text = ex is WebView2RuntimeNotFoundException ? "请安装 Microsoft Edge WebView2 Runtime。" :
                "画面加载失败，可在「选项」中重试。\n" + ex.GetType().Name;
            RefreshState();
        }

        async Task LoadPlayer(bool legacyScene=false)
        {
            if (Player != null) Player.Dispose();
            backdrop.Text = "正在载入本机画面…";
            failed = false;
            var next = new Stage(surface == null ? (Control)display : surface, demo, previewWall, legacyScene);
            next.StrollTargetChanged+=()=>{if(!closed && Player==next && invite!=null)invite.Hide();};
            next.SummonRequested += () => {
                if (Player == next && previewWall && (Program.Verify || OrbitForeground()==Handle)) Summon();
            };
            next.MenuRequested += command => {
                if (Player!=next || !previewWall || surface!=null || closed || switching || manual || covered || busy ||
                    !Enabled || actionOpen || orbitReviewing || access==null || (prompt!=null && prompt.Visible) ||
                    (!Program.Verify && OrbitForeground()!=Handle)) return;
                CheckCoverage();
                if (covered) { RefreshState(); return; }
                if (command=="pause") ToggleScenePause();
                else if (command=="orbit")
                {
                    // Enabling an empty set must never summon a desktop picker
                    // from WebView. A new selection belongs to the tray.
                    if (ringShown || Program.Verify || (orbitIds!=null && orbitIds.Length>0)) ToggleOrbit();
                }
                else if (command=="full"||command=="folded"||command=="front")
                    access.SelectPortrait(command);
            };
            Player = next;
            bool useFallback = false;
            try { await next.OpenAsync(Browser, () => { if (Player == next && !closed) failed = true; }); }
            catch (InvalidDataException) { useFallback = !closed; }
            if(Program.Native && !useFallback && !closed && Player==next)next.Outfit(classicOutfit);
            if (useFallback)
            {
                if (next.Animated2D)
                {
                    if (Program.WallCheck) Check.Write("Animated 2D unavailable, loading PNG fallback");
                    await LoadPlayer(true);
                    return;
                }
                demo = true;
                Caption.Text = "角色页尚未就绪，已切换到占位页。可在「选项」中重新载入。";
                await LoadPlayer();
            }
        }

        async Task Reload()
        {
            if (switching || closed) return;
            if (!started || Browser == null) { await StartAsync(); return; }
            switching = true;
            CancelForModeChange();
            RefreshState();
            try
            {
                demo = Program.ForceDemo;
                await LoadPlayer();
            }
            catch (Exception ex)
            {
                if (surface != null) ScheduleReturn("画面重载失败，已退出桌面模式。");
                else ReportError(ex);
            }
            finally { switching = false; RefreshState(); }
        }

        async Task AttachDesktop(Screen target, string expected)
        {
            if (Program.Verify || Scene || switching || closed || busy || actionOpen || demo) return;
            switching = true;
            CancelForModeChange();
            RefreshState();
            var layer = new Surface(selected.Bounds);
            try
            {
                if (target.Bounds != selected.Bounds || target.DeviceName != selected.DeviceName ||
                    !Screen.AllScreens.Any(s => s.Bounds == target.Bounds && s.DeviceName == target.DeviceName &&
                        Login.Target(s) == expected))
                {
                    Caption.Text = "所选屏幕不可用，请重新选择。";
                    return;
                }
                string error;
                if (!Shell.Attach(layer, selected.Bounds, out error))
                {
                    Caption.Text = error + " 已保留普通窗口。";
                    return;
                }
                surface = layer;
                if (!layer.IsHandleCreated || !layer.Visible) throw new InvalidOperationException();
                surfaceId = layer.Handle;
                fingerprint = expected;
                if (!Shell.Healthy(surfaceId, selected.Bounds) || Login.Target(selected) != expected)
                    throw new InvalidOperationException();
                previous = ClientSize;
                display.Visible = false;
                if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
                await LoadPlayer();
                if (closed) return;
                if (!Player.Wallpaper) throw new InvalidOperationException();
                await WallpaperScaler.Verify(Player, selected.Bounds.Size);
                EnableSceneAccess();
            }
            catch (Exception)
            {
                if (surface != null) ScheduleReturn("桌面显示失败，已恢复普通窗口。");
                else Caption.Text = "无法挂载到此桌面，已保留普通窗口。";
            }
            finally
            {
                if (surface != layer) layer.Dispose();
                switching = false;
                RefreshState();
            }
        }

        void ScheduleReturn(string note)
        {
            if (!closed) BeginInvoke((Action)(async () => await ReturnToWindow(note)));
        }

        async Task ReturnToWindow(string note)
        {
            if (!Scene || closed) return;
            if (Program.Native) {
                NativeDetach("桌面层、显示器或渲染进程发生变化。已撤下壁纸，请在托盘重新选屏。");
                return;
            }
            switching = true;
            CancelForModeChange();
            StopVoice(true);
            StopOrbit();
            if (Player != null) Player.Dispose();
            Player = null;
            if (surface != null) surface.Dispose();
            surface = null;
            surfaceId = IntPtr.Zero;
            RestoreControls();
            Caption.Text = note;
            RefreshState();
            try { await LoadPlayer(); }
            catch (Exception ex) { ReportError(ex); }
            finally { switching = false; RefreshState(); }
        }

        // WM_ACTIVATE can arrive and disappear between the external samples.
        // Record only activation of the invisible manager, never other HWNDs.
        int managerActivations;
        protected override void WndProc(ref Message m)
        {
            if(Program.Native && m.Msg==6 && (m.WParam.ToInt64() & 0xffff)!=0)managerActivations++;
            bool waking=m.Msg==0x218 && (m.WParam==(IntPtr)7 || m.WParam==(IntPtr)18 || m.WParam==(IntPtr)6);
            if ((ExplorerMessage != 0 && m.Msg == ExplorerMessage) || m.Msg == 0x7e || m.Msg == 0x02e0 ||
                (Program.Native && (waking || m.Msg==0x219 || m.Msg==0x2b1))) {
                screensChanged=true;
                if(Program.Native && OrbitEnabled)orbitDisplayInvalidated=true;
            }
            base.WndProc(ref m);
        }

        void RetireTimedReaction()
        {
            if (!busy && idleAt > 0 && clock.ElapsedMilliseconds >= idleAt && !CompanionCuePlaying(current))
            {
                idleAt = 0;
                current = new State(String.IsNullOrWhiteSpace(Input.Text) ? "idle" : "listening");
            }
        }

        async void OnTick(object sender, EventArgs args)
        {
            if (switching || closed || (Program.Native && surface == null)) return;
            if(Program.Native) {
                RetireInvalidDisplay();
                if(rejectedOrbitLayer!=null){DrainOrbitFailure();return;}
            }
            if (failed)
            {
                failed = false;
                if (Program.Native) await RecoverNative("renderer");
                else if (Scene) await ReturnToWindow("显示进程中断，已返回调试窗口。");
                else ReportError(new InvalidOperationException());
                return;
            }
            var found = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == selected.DeviceName);
            if (Program.Native && surface != null) {
                if (found == null || found.Bounds != selected.Bounds ||
                    (screensChanged && (!SameScreen(found,fingerprint) || (requireInternal && !PanelIdentity.IsInternal(found))))) {
                    NativeDetach("原屏幕已改变。请从托盘重新选屏。");
                    return;
                }
                if (OtherWallpaperStarted()) {
                    NativeDetach("检测到其他动态壁纸，已撤下 Amadeus。");
                    return;
                }
                if (RingRaised && !desktopRing.Healthy) ReturnToExplorer();
                if(rejectedOrbitLayer!=null){DrainOrbitFailure();return;}
                if (!RingRaised) {
                    bool healthy = Shell.Healthy(surfaceId,found.Bounds) || TryPreserveLayer();
                    bool waiting = !healthy && raised && Shell.CanWaitForBackground(surfaceId,found.Bounds);
                    if (continuity.Observe(surfaceId,clock.ElapsedMilliseconds,healthy,waiting) ==
                        LayerContinuity.Decision.Recover) {
                        NativeReport.Write("layer check="+(waiting ? "worker-timeout" : "host-lost"));
                        await RecoverNative("shell");
                        return;
                    }
                }
            }
            else if (surface != null && (found == null || found.Bounds != selected.Bounds ||
                !Shell.Healthy(surfaceId, selected.Bounds) || OtherWallpaperStarted() ||
                (screensChanged && fingerprint != null && Login.Target(found) != fingerprint)))
            {
                selected = found ?? Smallest();
                monitor.Text = Description(selected) + "  ▾";
                await ReturnToWindow("桌面层或显示器发生变化，已退出桌面模式。");
                return;
            }
            if (screensChanged || found == null)
            {
                screensChanged = false;
                selected = found ?? Smallest();
                monitor.Text = Description(selected) + "  ▾";
                scale = Math.Max(1f, GetDpiForWindow(Handle) / 96f);
                Arrange();
            }
            CheckCoverage();
            if (Program.Native && !Program.NativeTest && !covered && !manual && Player!=null &&
                !Player.Paused && Player.Animated2D && access!=null && access.Portrait=="full" &&
                !layoutWork.IsEmpty && (pendingBackdrop || selected.WorkingArea!=layoutWork))
                SetComposition(actorPercent,actorPosition);
            if (Program.Local && service && !LocalAlive && !busy) LostService();
            RetireTimedReaction();
            if(Program.Native && !Program.NativeTest)PollAmbientLines();
            RefreshState();
        }

        void CheckCoverage()
        {
            if (Program.Verify || Program.NativeTest) return; // Acceptance probes drive the pause cycle directly.
            bool layer=surface!=null;
            var target=layer ? selected : Screen.FromHandle(Handle);
            covered=ScreenCoverage.Blocked(target,layer ? IntPtr.Zero : Handle);
        }

        internal void RefreshState()
        {
            if (closed) return;
            bool desktop = surface != null;
            bool hidden = !desktop && WindowState == FormWindowState.Minimized;
            bool paused = manual || covered || hidden;
            if(ambientLine!=null && (paused || switching || current!=ambientLine))AmbientPlayback(null);
            if(Program.Native && (paused || switching || failed || current.state=="speaking"))SuspendTheme();
            if(Program.Native && rejectedOrbitLayer!=null)return;
            bool chatWhileCovered=Program.Native && DirectSession && covered && !manual && !switching && !hidden;
            if(Program.Native && paused && !chatWhileCovered)FinishNative("壁纸暂停，本次等待已停止。","已停止");
            bool enteringPause = paused && !wasPaused;
            wasPaused = paused;
            if (enteringPause && !chatWhileCovered) CancelForModeChange();
            if ((paused && !(chatWhileCovered && DirectChatOpen)) || switching ||
                (captionFrame!=null && current!=captionFrame)) StopVoice(current==captionFrame);
            bool ready = Player != null && Player.Ready && !switching;
            monitor.Enabled = !actionOpen && !switching && !desktop;
            more.Enabled = !actionOpen && !switching;
            wallpaper.Enabled = !actionOpen && (ready || (desktop && !switching));
            wallpaper.Text = desktop ? "返回窗口" : "桌面模式";
            mode.Enabled = !busy && !switching;
            memoryButton.Enabled = Program.Local && !busy && !switching;
            interrupt.Visible = !Scene && !actionOpen && (busy || current.state == "speaking");
            interrupt.Enabled = !switching && !interrupting;
            ArrangeComposer();
            Pause.Text = manual ? "继续" : "暂停";
            Pause.Enabled = ready && !actionRunning;
            if (paused && prompt != null && prompt.Visible) prompt.Conceal();
            voiceButton.Enabled=ready && !paused && !busy && !actionOpen && !Scene;
            if (!voiceButton.Enabled && speech!=null && speech.Busy) speech.Cancel();
            Send.Enabled = !actionOpen && !busy && !switching && (!paused || chatWhileCovered) && !String.IsNullOrWhiteSpace(Input.Text);
            if (actionOpen) applyAction.Enabled = !actionRunning && ready && !paused;
            if (!ready) { SyncInteraction(); status.Text = switching ? "正在加载" : "画面未连接"; return; }
            string title = manual ? "已暂停" : covered ? "遮挡暂停" : hidden ? "已最小化" :
                current.state == "idle" ? "待机" : current.state == "listening" ? "输入中" :
                current.state == "thinking" ? "思考中" : "回复中";
            status.Text = "●   " + title + (paused ? "" : "     " + current.Fps + " FPS 目标") +
                (Player.Placeholder ? "     占位页" : "");
            backdrop.Text = paused ? title : "";
            try
            {
                bool keepFrame=Program.Native && desktop && covered && !manual;
                bool hideLayer=paused && !keepFrame;
                bool changingLayer=desktop && hideLayer!=Player.LayerHidden;
                if(changingLayer)SuspendTheme();
                if(Program.Native && rejectedOrbitLayer!=null)return;
                if (changingLayer && !hideLayer && !Shell.ShowLayer(surfaceId,true)) failed=true;
                if (paused) SuspendOrbit(true);
                if(Program.Native && !paused)Player.Outfit(classicOutfit);
                Player.Update(current,paused,keepFrame);
                if (changingLayer && hideLayer && !Shell.ShowLayer(surfaceId,false)) failed=true;
                if (!paused) SuspendOrbit(false);
                if (Program.Native && desktop) TraceBackground();
            }
            catch (InvalidOperationException) { failed = true; }
            catch (COMException) { failed = true; }
            SyncInteraction();
        }

        async Task Submit()
        {
            var question = Input.Text.Trim();
            if (question.Length == 0 || busy || closed || !Send.Enabled) return;
            StopVoice(true);
            if (speech!=null) speech.Cancel();
            if (Program.Local && TryLocalQuery(question)) return;
            var request = SystemRequest.Parse(Input.Text);
            if (request != null)
            {
                Input.Clear();
                OpenAction(request);
                return;
            }
            busy = true;
            int id = ++generation;
            var pending = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            turn = pending;
            Input.Clear();
            current = new State("thinking");
            Caption.Text = service ? "正在等待本机服务…" : "正在思考…";
            RefreshState();
            bool fallback = Program.Local && !service;
            bool storageFault = false;
            State reply;
            try
            {
                if (service)
                {
                    if (Program.Local && !LocalAlive) throw new IOException();
                    WarmLocalVoice();
                    string playbackLocale=RequestedSpeechLocale(question);
                    reply = await conversation.SendAsync(question, pending.Token, playbackLocale,SpeechTrialFollowup(question));
                    if (closed || generation != id) return;
                    if(Program.Native) {
                        serviceFault=null;
                        chatBook.Disposition(conversation.LastHistory,conversation.LastFallback);
                        if(conversation.LastRoute=="cloud" && conversation.ProposalTurnId==null &&
                            conversation.GestureHint!="none")
                            reply=CompanionGesture.Resolve(reply,conversation.LastEmotion);
                        if(BasicActor && State.IsGesture(reply.action) && CompanionGesture.Legacy(reply.action)!=reply.action)
                            reply=new State(reply.state,CompanionGesture.Legacy(reply.action),reply.text,reply.Japanese);
                    }
                    if (Program.Local && !closed && LocalAlive && backend.Memory)
                    {
                        try { storageFault = !(await backend.Command("status")).ok; }
                        catch (Exception) { storageFault = true; }
                    }
                    if(closed||generation!=id)return;
                    if(Program.Native && conversation.CloudApproved)RefreshCloudStatus();
                    if (!storageFault && CanVoice(id)) {
                        var playback=BeginVoice(reply,id,pending.Token,playbackLocale);
                        SyncInteraction();
                        if(await playback){SyncInteraction();return;}
                    }
                    if (closed || generation!=id) return;
                    FinishNative(reply.text,storageFault?"记忆不可用":SpeechReplySource(question),reply.Japanese,
                        conversation.ProposalTurnId==null ? conversation.GestureHint??reply.action : null);
                }
                else
                {
                    await Task.Delay(420, pending.Token);
                    reply = Program.Native ? new State("speaking","none",ConnectionReason) : State.Simulate(question);
                }
            }
            catch (Exception ex)
            {
                if (closed || generation != id) return;
                fallback = true;
                if(Program.Native) serviceFault=!LocalAlive?"stopped":conversation.LastFault??
                    (ex is TaskCanceledException?"timeout":"unavailable");
                reply = Program.Native ? new State("speaking","none",ConnectionReason) : State.Simulate(question);
            }
            finally
            {
                if (turn == pending) turn = null;
                pending.Dispose();
            }
            if (closed || generation != id) return;
            current = reply;
            if (Program.Local && !LocalAlive) LostService();
            Caption.Text = (fallback ? "本机服务未返回有效回复，以下为离线演示。\r\n" : "") + current.text;
            if (Scene && fallback && !Program.Native) current = new State(current.state, current.action, Caption.Text);
            if (Program.Native && fallback) {Caption.Text=reply.text;FinishNative(reply.text,"发送失败");}
            if (storageFault)
            {
                memoryButton.Text = "记忆 · 停 ▾";
                Caption.Text = "记忆库不可用，请重新连接本机服务。\r\n" + current.text;
            }
            idleAt = clock.ElapsedMilliseconds + Math.Min(15000, Math.Max(
                Math.Max(current.action=="hands_on_hips"?4150:3200,CompanionGesture.Duration(current.action)+200),
                200 * current.text.Length));
            busy = false;
            RefreshState();
        }

        // Invalidate once on the transition, never on every refresh while paused.
        async void CancelForModeChange()
        {
            if (readingLocal && !busy && current.state=="thinking")
            {
                current=new State("idle");
                Caption.Clear();
                idleAt=0;
            }
            if (busy || audioSource != null || (!actionOpen && current.state=="speaking") || conversation.ProposalTurnId != null)
                await InterruptTurn(false);
        }

        async Task InterruptTurn(bool notify = true)
        {
            if (closed || interrupting || (!busy && current.state != "speaking" && conversation.ProposalTurnId==null)) return;
            FinishNative("已取消本次等待。","已取消");
            int id = ++generation;
            var pending = turn;
            string proposal = conversation.ProposalTurnId;
            bool waiting = busy && conversation.TurnId == null;
            bool contact = (waiting || proposal != null) && service && (!Program.Local || LocalAlive);
            interrupting = waiting && contact;
            var retiringVoice = preparingVoice;
            StopVoice(false);
            // The retired turn owns disposal. An immediate command may now wait
            // on releasing without being mistaken for a competing voice request.
            if (retiringVoice != null && preparingVoice == retiringVoice && retiringVoice.IsCancellationRequested) {
                preparingVoice = null;
                localWaitStarted = -1;
            }
            interruptedOnServer = false;
            idleAt = 0;
            current = new State("idle");
            Caption.Text = notify ? "已打断。" : "";
            RefreshState();
            try
            {
                if (contact)
                {
                    bool acknowledged = await conversation.Interrupt(proposal);
                    if (!closed && generation == id) interruptedOnServer = acknowledged;
                }
            }
            catch (Exception) { }
            if (closed || generation != id) return;
            if (pending != null && turn == pending) pending.Cancel();
            busy = interrupting = false;
            RefreshState();
        }

        void Shutdown()
        {
            if (closed) return;
            closed = true;
            AmbientPlayback(null);

            var oldLayer = surfaceId;
            StopVoice(false);
            mouthTick.Dispose();
            poll.Dispose();
            cancel.Cancel();
            if (Program.Native) ReleaseNativeLayer();
            DisposeScene();
            if (speech!=null) speech.Dispose();
            DisposeActions();
            conversation.Dispose();
            StopService();
            cancel.Dispose();
            if (Player != null) Player.Dispose();
            if (surface != null) surface.Dispose();
            if (Program.Native) NativeReport.Write("shutdown managerVisible=" + Visible +
                " layerGone=" + (oldLayer == IntPtr.Zero || NativeWitness.Gone(oldLayer)) + " serviceDisposed=" + (backend == null));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Shutdown();
            base.Dispose(disposing);
        }
    }
}
