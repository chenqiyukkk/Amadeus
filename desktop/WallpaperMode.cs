using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed class QuickPrompt : Form
    {
        // Observe only the edit control's own IME lifecycle. A candidate list
        // gets first use of Escape and Enter while a composition is in progress.
        internal sealed class DraftBox : TextBox
        {
            const int StartComposition = 0x010D, EndComposition = 0x010E, Composition = 0x010F;
            const int KillFocus = 0x0008, KeyMessage = 0x0100, Character = 0x0102;
            int lastInput, compositionSequence;
            bool receivedInput, finishing;
            internal bool Composing { get; private set; }
            // Candidate windows can be created and destroyed between UI ticks.
            // Retain timing only. No key value or draft text leaves this control.
            internal bool InputGrace {
                get { return Composing || receivedInput && unchecked((uint)(Environment.TickCount-lastInput)) < 500; }
            }
            internal bool UsingIme {get {return Composing || finishing;}}
            void EndIme() {
                Composing=false;
                if(!IsHandleCreated || IsDisposed || Disposing)return;
                // Consume the last candidate key only until the message pump
                // runs again, not for a fixed interval after every conversion.
                int token=++compositionSequence;
                finishing=true;
                BeginInvoke((Action)delegate {if(token==compositionSequence)finishing=false;});
            }

            protected override void WndProc(ref System.Windows.Forms.Message m)
            {
                if (m.Msg==KeyMessage || m.Msg==Character || m.Msg==StartComposition ||
                    m.Msg==Composition || m.Msg==EndComposition) {
                    receivedInput=true;lastInput=Environment.TickCount;
                }
                if (m.Msg==StartComposition) { ++compositionSequence;finishing=false;Composing=true; }
                else if(m.Msg==EndComposition && Composing)EndIme();
                else if(m.Msg==KillFocus) { ++compositionSequence;finishing=false;Composing=false; }
                base.WndProc(ref m);
            }

            protected override bool IsInputKey(Keys keyData)
            {
                if (UsingIme && (keyData == Keys.Escape || keyData == Keys.Enter)) return true;
                return base.IsInputKey(keyData);
            }

            internal void Discard()
            {
                ++compositionSequence;
                Composing=finishing=receivedInput=false;
                Clear();
                ClearUndo();
            }
        }

        internal readonly DraftBox Message = new DraftBox();
        internal readonly Button SubmitButton = new Button();
        internal readonly Button VoiceButton = new Button();
        internal readonly Label VoiceStatus = new Label();
        internal ManualSpeech speech;
        readonly Label hint = new Label();
        readonly Action dismiss;
        bool hiding;
        protected override bool ShowWithoutActivation { get { return Program.Verify || Program.NativeTest; } }
        protected override CreateParams CreateParams {
            get {
                var p = base.CreateParams;
                p.ExStyle = (p.ExStyle & ~0x40000) | 0x80;
                if (Program.NativeTest) p.ExStyle |= 0x08000000;
                return p;
            }
        }

        internal QuickPrompt(Action<string> submit, Action dismiss)
        {
            this.dismiss = dismiss;
            Text = "Amadeus";
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(246,249,253);
            ForeColor = Color.FromArgb(25,36,51);
            Font = new Font("Microsoft YaHei UI",10.5f);
            Message.MaxLength = 1000;
            Message.BorderStyle = BorderStyle.None;
            Message.BackColor = BackColor;
            Message.ForeColor = ForeColor;
            Message.AccessibleName = "输入消息，按回车发送，按 Esc 收起";
            hint.Text = "和我聊聊…";
            hint.TextAlign = ContentAlignment.MiddleLeft;
            hint.ForeColor = Color.FromArgb(75,93,116);
            hint.Click += (s,e) => { if (!Program.Verify && ActiveForm == this) ActiveControl = Message; };
            Message.TextChanged += (s,e) => {
                hint.Visible = Message.TextLength == 0;
                SubmitButton.Enabled = !String.IsNullOrWhiteSpace(Message.Text);
                SubmitButton.BackColor = SubmitButton.Enabled ? Color.FromArgb(21,106,203) : Color.FromArgb(224,231,240);
            };
            SubmitButton.Text = "发送";
            SubmitButton.Enabled = false;
            SubmitButton.BackColor = Color.FromArgb(224,231,240);
            SubmitButton.ForeColor = Color.White;
            SubmitButton.UseVisualStyleBackColor=false;
            SubmitButton.FlatStyle = FlatStyle.Flat;
            SubmitButton.FlatAppearance.BorderSize = 0;
            VoiceButton.Text = "录音 5 秒";
            VoiceButton.FlatStyle = FlatStyle.Flat;
            VoiceButton.FlatAppearance.BorderSize = 0;
            VoiceButton.BackColor = Color.FromArgb(223,236,251);
            VoiceButton.ForeColor = Color.FromArgb(14,84,161);
            VoiceButton.UseVisualStyleBackColor=false;
            VoiceStatus.ForeColor=hint.ForeColor;
            VoiceStatus.TextAlign=ContentAlignment.MiddleLeft;
            VoiceStatus.AutoEllipsis=true;
            Controls.AddRange(new Control[] { Message, hint, SubmitButton, VoiceButton, VoiceStatus });
            speech = new ManualSpeech(this,Message,VoiceButton,value=>VoiceStatus.Text=value);
            hint.BringToFront();
            AcceptButton = SubmitButton;
            SubmitButton.Click += (s,e) => {
                if (!Visible || hiding || Message.Composing || !SubmitButton.Enabled) return;
                string text = Message.Text;
                Conceal();
                submit(text);
            };
            Deactivate += (s,e) => Conceal();
            FormClosing += (s,e) => {
                if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Conceal(); }
            };
        }

        internal static bool CancelsDraft(Keys keyData, bool composing)
        {
            return keyData == Keys.Escape && !composing;
        }

        static void RoundControl(Control control, int radius)
        {
            int d=Math.Min(radius*2,Math.Min(control.Width,control.Height));
            if (d<2) return;
            using (var path=new GraphicsPath()) {
                path.AddArc(0,0,d,d,180,90);
                path.AddArc(control.Width-d,0,d,d,270,90);
                path.AddArc(control.Width-d,control.Height-d,d,d,0,90);
                path.AddArc(0,control.Height-d,d,d,90,90);
                path.CloseFigure();
                control.Region=new Region(path);
            }
        }

        protected override bool ProcessCmdKey(ref System.Windows.Forms.Message msg, Keys keyData)
        {
            if (!Visible || !CancelsDraft(keyData, Message.Composing))
                return base.ProcessCmdKey(ref msg, keyData);
            // Consume this command inside the popup. It must not also close
            // the owning wallpaper preview or dismiss the WebView's icon layer.
            Conceal();
            return true;
        }

        internal void Reveal(Rectangle area, float scale, Form owner)
        {
            int w = Math.Min((int)(560 * scale), area.Width - 24);
            int h = (int)(88 * scale);
            int m = (int)(11 * scale);
            int bw = (int)(72 * scale);
            Bounds = new Rectangle(area.Left+(area.Width-w)/2, area.Bottom-h-(int)(area.Height*.105), w,h);
            int row = (int)(38*scale), vw=(int)(96*scale);
            SubmitButton.SetBounds(w-bw-m,m,bw,row);
            VoiceButton.SetBounds(SubmitButton.Left-m-vw,m,vw,row);
            Message.SetBounds(m*2,m+(row-Message.PreferredHeight)/2,Math.Max(1,VoiceButton.Left-3*m),Message.PreferredHeight);
            VoiceStatus.SetBounds(m*2,row+m,w-3*m,h-m-row-m/2);
            VoiceStatus.Text = "本机录音只填入草稿     Enter 发送     Esc 收起";
            hint.Bounds = Message.Bounds;
            RoundControl(this,(int)(16*scale));
            RoundControl(VoiceButton,(int)(9*scale));
            RoundControl(SubmitButton,(int)(9*scale));
            if (!Visible)
            {
                // An explicit summon may use normal Show activation. If another
                // app was active, don't nominate our background preview as the
                // return target. Windows keeps its own activation history.
                if (!Program.Verify && !Program.NativeTest) ActiveControl = Message;
                if (owner != null && (Program.Verify || owner.ContainsFocus || ActiveForm == owner))
                    Show(owner);
                else
                {
                    Owner = null;
                    Show();
                }
            }
        }

        internal void Conceal()
        {
            if (!Visible || hiding) return;
            hiding = true;
            try
            {
                speech.Cancel();
                Hide();
                Message.Discard();
                VoiceStatus.Text = "";
                dismiss();
            }
            finally { hiding = false; }
        }

        internal bool SimulateEscape()
        {
            if (!(Program.NativeTest || (Program.Verify && Program.WallCheck)) || !Visible ||
                SystemInformation.VirtualScreen.IntersectsWith(Bounds))
                throw new InvalidOperationException();
            // Direct call to our command handler, never dispatched as OS input.
            var msg = System.Windows.Forms.Message.Create(Message.Handle, 0x0100, (IntPtr)(int)Keys.Escape, IntPtr.Zero);
            return ProcessCmdKey(ref msg, Keys.Escape);
        }

        internal void SimulateLostFocus()
        {
            if (Program.WallCheck || Program.NativeTest) OnDeactivate(EventArgs.Empty);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && speech!=null) { speech.Dispose(); speech=null; }
            base.Dispose(disposing);
        }
    }

    internal sealed partial class ControlWindow
    {
        bool previewWall;
        bool Scene { get { return previewWall || surface != null; } }
        WallpaperAccess access;
        QuickPrompt prompt;
        long checkOwnerAt;

        void PreparePreview()
        {
            previous = ClientSize;
            previewWall = true;
            // A native WebView fills the entire client area in preview mode.
            // Only the debug form paints child controls over a buffered form.
            DoubleBuffered=Program.Baseline;
            Text = "Amadeus  ·  壁纸预览";
            AcceptButton = null;
            foreach (Control c in Controls) if (c != display) c.Visible = false;
            display.Visible = true;
            display.BringToFront();
            if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
            int width = Math.Min(Px(1056), (int)(selected.WorkingArea.Width*.72));
            width = Math.Min(width, (int)(selected.WorkingArea.Height*1.22));
            SizeToFit(new Size(width, (int)Math.Round(width*9.0/16)));
        }

        void EnableSceneAccess()
        {
            if ((!Scene && !Program.Native) || access != null || closed) return;
            access = new WallpaperAccess(Summon, async () => {
                if (Player != null) Player.Motion("reset");
                await InterruptTurn();
            }, ToggleScenePause,
                () => manual, () => ScheduleReturn("已返回调试窗口。"), Close, Program.Verify || Program.NativeTest,
                view => { if (Scene && Player != null) {Player.Portrait(view); SyncInteraction();} },
                previewWall ? (Func<bool>)(()=>ringShown) : null, ToggleOrbit, ChooseOrbitItems,
                VoiceMenu, Program.Native ? (Action<ContextMenuStrip>)NativeMenu : null);
            if (Player!=null && Player.Animated2D) access.SelectPortrait("full");
            if (previewWall && Program.Local) StartOrbit();
            if (previewWall)
                Text = "Amadeus  ·  壁纸预览    " + (access.HotKeyAvailable ? "Alt+Shift+A 或" : "") +
                       "点击人物输入    Esc 返回调试";
            else if(Visible)Hide();
        }

        void ToggleScenePause()
        {
            if (closed || switching || !Scene) return;
            if (prompt != null) prompt.Conceal();
            manual = !manual;
            RefreshState();
            if(!manual)WarmLocalVoice();
        }

        void DisposeScene()
        {
            StopOrbit();
            if (access != null) { access.Dispose(); access = null; }
            if (prompt != null) { prompt.Dispose(); prompt = null; }
        }

        void Summon()
        {
            if (Program.Native && !Scene && access != null) { access.Notice(nativeNote); return; }
            if(Program.Native){ShowNativeChat();return;}
            if (!Scene || switching || closed || busy || manual || !started || access == null || orbitReviewing || !Enabled ||
                Player == null || !Player.Ready || !Player.Wallpaper) return;
            CheckCoverage();
            if (covered || Player.Paused) RefreshState();
            if (covered) {
                if (Program.Native) access.Notice("此屏被全屏或最大化窗口遮挡。请先显示桌面，再呼出输入。");
                return;
            }
            if (previewWall && WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
                RefreshState();
            }
            if (Player.Paused) return;
            Player.DismissMenu();
            StopVoice(true);
            if (prompt == null)
                prompt = new QuickPrompt(async text => await SubmitPrompt(text), () => {
                    if (!closed && !busy && current.state == "listening")
                    {
                        current = new State("idle");
                        RefreshState();
                    }
                });
            if (prompt.Visible) { prompt.Conceal(); return; }
            current = new State("listening");
            idleAt = 0;
            RefreshState();
            Rectangle area = previewWall ? RectangleToScreen(ClientRectangle) : selected.WorkingArea;
            if (Program.NativeTest) area.X = SystemInformation.VirtualScreen.Left - area.Width - 400;
            if (previewWall && !Program.Verify)
            {
                var work=Screen.FromHandle(Handle).WorkingArea;
                area=Rectangle.Intersect(area,work);
                if (area.Width<500 || area.Height<200) area=work;
            }
            float dpi = Math.Max(1f, GetDpiForWindow(Player.View.Handle)/96f);
            prompt.Reveal(area, dpi, previewWall ? this : null);
        }

        async Task SubmitPrompt(string text)
        {
            if (closed || switching || !Scene || manual || (covered && !DirectSession) || busy) return;
            // This demonstration never creates a file plan or contacts chat.
            // Real instructions continue through the independent native approval flow below.
            string demoText = text.Trim();
            if(Program.Native && chatBook.Pending) {
                if(await HandleRoutine(demoText))return;
                if(HandleSpeechControl(demoText))return;
                if(GuideAction(demoText))return;
            }
            State gesture=Program.Native?CompanionGesture.Request(demoText):null;
            if(Program.Native && gesture==null && chatBook.Pending && chatBook.Items.Count>=2 && !SpeechTrialFollowup(demoText)) {
                // Only the immediately preceding visible turn can be repeated.
                // Keep the previous subtitle, command and model text out of the parser.
                var last=chatBook.Items[chatBook.Items.Count-2].Gesture;
                if(State.IsGesture(last) && CompanionGesture.Repeat(demoText))
                    gesture=new State("speaking",last,"好，仔细看哦。","いいわよ。今度はよく見てね。");
            }
            if(gesture!=null) {
                StopVoice(true);
                string replay=State.IsGesture(gesture.action)?gesture.action:null;
                if(gesture.action=="wear-classic" || gesture.action=="wear-lab" || gesture.action=="change-outfit") {
                    WearClassic(gesture.action=="change-outfit"?!classicOutfit:gesture.action=="wear-classic");
                    if(preferences!=null)PresentConfig(preferences);
                    string changed=classicOutfit?"换好啦。今天就穿这件外套吧。":"白大褂穿好了，开始实验吧。";
                    gesture=new State("speaking","wink",changed,JapaneseSource.GestureCaption(changed));
                }
                if(gesture.action=="stroll" || gesture.action=="stroll-left" || gesture.action=="stroll-right") {
                    await RequestedStroll(gesture);
                    return;
                }
                await PlayGesture(gesture,replay,false);
                return;
            }
            if (Program.Local && (demoText == "演示收纳" || demoText == "演示放回"))
            {
                bool accepted=false;
                var requestTurn=chatBook.Pending ? chatBook.Items[chatBook.Items.Count-1] : null;
                if (Player != null && Player.Animated2D) {
                    var target=Player;
                    StopVoice(true);
                    current=new State("idle");
                    idleAt=0;
                    RefreshState();
                    access.SelectPortrait("full");
                    Player.Motion("reset");
                    Player.Motion(demoText == "演示放回" ? "miss" : "collect");
                    if(Program.Native) {
                        for(int i=0; i<8 && !closed && target==Player && !target.Paused && chatBook.Pending; ++i) {
                            await Task.Delay(45);
                            if(closed||!chatBook.Pending||requestTurn==null||requestTurn.Answer!=null)return;
                            if(target!=Player||target.Paused)break;
                            var started=await target.Core.ExecuteScriptAsync("document.body.dataset.motion==='reach'");
                            if(closed||!chatBook.Pending||requestTurn.Answer!=null)return;
                            if(target!=Player||target.Paused)break;
                            if(started=="true"){accepted=true;break;}
                        }
                    }
                }
                if(requestTurn!=null && requestTurn.Answer==null) {
                    string response=accepted?"已开始原地动作，未操作真实文件。":"动作未就绪，未操作真实文件。";
                    FinishNative(response,accepted?"本机动作":"未执行",JapaneseSource.GestureCaption(response));
                    if(!ActionBusy && !covered && !manual && Player!=null && Player.Ready && !Player.Paused)
                        PlayCompanionCue(current,response,false);
                }
                return;
            }
            if (Program.Local && TryLocalQuery(demoText)) return;
            var request = SystemRequest.Parse(text);
            if (request != null)
            {
                if(Program.Native && Program.Local && chatBook.Pending && request.Kind==RequestKind.AppSettings) {
                    OfferInstalledApps();
                    return;
                }
                // Native approvals must stay in the full control window.
                if (previewWall && Program.Local)
                {
                    await ReturnToWindow("请在调试窗口预览操作。");
                    if (!closed) OpenAction(request);
                }
                else
                {
                    current = new State("speaking","none",Program.Native ? "请退出壁纸后从调试入口预览桌面操作。" : "请从托盘返回调试窗口，再预览桌面操作。");
                    FinishNative(current.text,"未执行");
                    idleAt = clock.ElapsedMilliseconds+4200;
                    RefreshState();
                }
                return;
            }
            Input.Text = text;
            if(DirectSession)RefreshState();
            await Submit();
        }

        async Task EnterPreview()
        {
            if (Scene || closed || switching || busy || actionOpen || Player == null || !Player.Ready) return;
            switching = true;
            try
            {
                CancelForModeChange();
                Input.Clear();
                current = new State("idle");
                idleAt = 0;
                manual = false;
                PreparePreview();
                demo = false;
                await LoadPlayer();
                if (closed) return;
                if (Player.Placeholder) throw new InvalidOperationException();
                EnableSceneAccess();
            }
            catch (Exception) { ScheduleReturn("壁纸载入失败，已恢复调试窗口。"); }
            finally { switching = false; RefreshState(); }
        }

        void RestoreControls()
        {
            DisposeScene();
            previewWall = false;
            DoubleBuffered = true;
            Text = "Amadeus";
            display.Visible = true;
            foreach (Control c in new Control[] { composer, Send, mode, status, Caption, monitor, wallpaper, Pause, more })
                c.Visible = true;
            memoryButton.Visible = Program.Local;
            cue.Visible = Input.TextLength == 0;
            AcceptButton = Send;
            if (!Visible && !closed) Show();
            if (previous.Width == 0) previous = new Size(Px(500),Px(590));
            if (WindowState == FormWindowState.Minimized) restoreSize = true;
            else SizeToFit(previous);
        }

        bool OtherWallpaperStarted()
        {
            if (surface == null || clock.ElapsedMilliseconds < checkOwnerAt) return false;
            checkOwnerAt = clock.ElapsedMilliseconds + 5000;
            string warning;
            return !Shell.MayAttach(out warning);
        }
    }
}
