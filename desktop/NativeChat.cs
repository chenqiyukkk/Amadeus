using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Amadeus.ClearUI;

namespace Amadeus
{
    // A bounded view of the selected chat. Only the service stores completed
    // pairs. Drafts, controls, cancellations and streaming positions stay here.
    internal sealed partial class ChatBook
    {
        internal sealed class Turn {
            internal string Question, Answer, Japanese, Source;
            // Never serialized. Restored history cannot trigger a performance.
            internal string Gesture;
            internal string[] Routine;
            internal string TrialLocale;
            internal int Spoken = -1;
            internal string VisibleAnswer {
                get{return Spoken<0 || Answer==null || Spoken>=Answer.Length ? Answer : Answer.Substring(0,Spoken);}
            }
            internal string VisibleJapanese {get{return Spoken<0?Japanese:null;}}
            internal bool Advance(int start,int end,int ms,int duration) {
                if(Answer==null || end<=start || duration<1)return false;
                int next=Math.Min(end,start+1+(int)((long)Math.Max(0,ms)*(end-start)/duration));
                if(next<=Spoken || next>Answer.Length)return false;
                if(next<Answer.Length && Char.IsLowSurrogate(Answer[next]))next++;
                Spoken=next;return true;
            }
            internal string Time = DateTime.Now.ToString("HH:mm");
        }
        internal readonly List<Turn> Items = new List<Turn>();
        internal bool Pending { get { return Items.Count>0 && Items[Items.Count-1].Answer==null; } }
        internal void Ask(string question, string source) {
            if (Pending) return;
            HistoryNote="";
            if (Items.Count>=200) Items.RemoveAt(0);
            Items.Add(new Turn {Question=question,Source=source});
        }
        internal void Finish(string answer,string source,string japanese=null) {
            if (!Pending) return;
            var item=Items[Items.Count-1];
            item.Answer=answer; item.Source=source; item.Japanese=japanese;
        }
    }

    // Clear material adapter from design-system-v2/host/NativeChat.cs.
    internal sealed partial class NativeChat : Form
    {
        internal readonly QuickPrompt.DraftBox Draft = new QuickPrompt.DraftBox();
        internal readonly Button SendButton, Source, Back, Forward, Clear, Retry, Shelf, Voice;
        internal readonly Label Status;
        internal readonly ClearTranscript Body;
        readonly ClearChat view;
        readonly ChatBook book;
        readonly ManualSpeech capture;
        readonly Action dismiss;
        string mode = "", cause = "", audio = "", voiceNote = "", voiceIssue = "", localWait = "";
        internal Action SkipVoice;
        bool info, hiding, locked, stopping, placing;
        readonly Timer leaveTimer=new Timer{Interval=110};
        int deactivatedAt;
        internal bool EditingOrComposing {get{return Visible && !hiding && (Draft.Focused || Draft.UsingIme);}}
        internal bool InputGrace {get{return Visible && !hiding && Draft.InputGrace;}}
        // A manual summons gives the existing transparent editor focus. It never
        // changes owner, z-order band, wallpaper source or taskbar membership.
        internal bool ExplicitSession {get;set;}
        bool confirmingSettings;
        internal bool ConfirmInstalledApps() {
            if(Program.Verify || Program.NativeTest || !Visible || IsDisposed || confirmingSettings)return false;
            confirmingSettings=true;
            try {
                return MessageBox.Show(this,
                    "要打开 Windows 的「已安装的应用」吗？\n\n我只会打开列表。请在设置中自行选择应用并确认是否卸载。",
                    "Amadeus · 应用管理",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2)==DialogResult.Yes;
            } finally {confirmingSettings=false;}
        }
        void CheckDeparture(object sender,EventArgs args) {
            if(confirmingSettings)return;
            if(hiding || !Visible || !ExplicitSession || IsDisposed || Disposing ||
                ContainsFocus || Form.ActiveForm==this) {
                leaveTimer.Stop();return;
            }
            var menu=Voice.ContextMenuStrip;
            if(menu!=null && !menu.IsDisposed && menu.Visible)return;
            if(InputGrace && unchecked((uint)(Environment.TickCount-deactivatedAt))<650)return;
            leaveTimer.Stop();
            Park();
        }
        int index = -1, revision;
        float ratio;
        Rectangle card;
        GlassStyle style;

        internal bool Expanded { get; private set; }
        internal int DraftVersion { get; private set; }
        internal bool ShowingInfo { get { return info; } }
        internal int Index { get { return index; } }
        // Most of this HWND is open to the desktop. Probe the three permanent
        // controls, not the empty space between a short reply and the toolbar.
        internal Point[] Targets {
            get { return new[]{CenterOf(Draft),CenterOf(Voice),CenterOf(SendButton)}; }
        }
        static Point CenterOf(Control control) {
            return control.PointToScreen(new Point(control.Width/2,control.Height/2));
        }

        internal NativeChat(ChatBook book, Action<string> submit, Action stop,
                            Action retry, Action shelf, Action dismiss)
        {
            this.book = book;
            this.dismiss = dismiss;
            Text = "Amadeus";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = TopMost = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            ClientSize = new Size(438, 304);
            Draft.MaxLength = 1000;
            Draft.AccessibleName = "键入消息，回车发送";
            view = new ClearChat(Draft) { Dock = DockStyle.Fill };
            view.RegionChanged += (s,e) => {
                if (!Disposing && !IsDisposed && !ShowingHistory && view.Region!=null) Region=view.Region.Clone();
            };
            Controls.Add(view);
            SendButton = view.SendButton;
            Source = view.Source;
            Back = view.Back;
            Forward = view.Forward;
            Clear = view.Clear;
            Retry = view.Retry;
            Shelf = view.Shelf;
            Voice = view.Voice;
            Status = view.Status;
            Body = view.Body;
            Back.AccessibleName = "上一条";
            Forward.AccessibleName = "下一条";
            view.Fold.AccessibleName = "收起对话";
            Back.Text = "‹";
            Forward.Text = "›";
            view.Fold.Text = "−";
            Clear.Text = "会话";
            Retry.Text = "重连本机";
            Shelf.Text = "设置";
            view.Fold.Click += (s, e) => Conceal();
            Shelf.Click += (s, e) => shelf();
            Source.Click += (s, e) => { info = !info; Render(); };
            Back.Click += (s, e) => { if (index > 0) { --index; Render(); } };
            Forward.Click += (s, e) => { if (index + 1 < book.Items.Count) { ++index; Render(); } };
            Clear.Click += (s, e) => OpenHistory();
            Retry.Click += (s, e) => retry();
            Draft.TextChanged += (s, e) => { ++DraftVersion; SyncButtons(); };
            // The host owns the real native button, its language menu and its
            // authorization lifecycle. No second recording click handler.
            capture = new ManualSpeech(this, Draft, Voice, text => { voiceNote = text; SyncButtons(); });
            SendButton.Click += (s, e) => {
                if (Draft.UsingIme || ShowingHistory) return;
                if (CanSkipVoice) { SkipVoice(); return; }
                if (book.Pending || stopping) { stop(); return; }
                if (locked || String.IsNullOrWhiteSpace(Draft.Text)) return;
                if (Regex.IsMatch(Draft.Text, @"(?i)\bsk-[a-z0-9_-]{12,}")) {
                    Draft.Discard();
                    voiceNote = "疑似密钥，未发送。请到设置 → AI 模型。";
                    SyncButtons();
                    return;
                }
                capture.Cancel();
                voiceNote = "";
                string text = Draft.Text.Trim();
                Draft.Discard();
                info = false;
                submit(text);
                if (Visible && !Program.NativeTest) Draft.Focus();
            };
            AcceptButton = SendButton;
            leaveTimer.Tick+=CheckDeparture;
            Activated+=(s,e)=>{leaveTimer.Stop();if(!Program.NativeTest)ExplicitSession=true;};
            Deactivate += (s,e) => {
                if(hiding || IsDisposed || Disposing)return;
                capture.Cancel();
                if(!ExplicitSession){dismiss();return;}
                // IME, tooltips and the native voice menu can briefly interrupt
                // activation. Give focus a chance to return before hiding.
                deactivatedAt=Environment.TickCount;
                leaveTimer.Start();
            };
            FormClosing += (s, e) => {
                if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Conceal(); }
            };
        }

        protected override bool ShowWithoutActivation { get { return !ExplicitSession || Program.NativeTest; } }
        protected override CreateParams CreateParams {
            get {
                var p = base.CreateParams;
                p.ExStyle = (p.ExStyle & ~0x40000) | 0x80;
                if (Program.NativeTest) p.ExStyle |= 0x08000000;
                return p;
            }
        }

        int P(int dip) { return (int)Math.Round(dip * ratio); }

        // Reuse 01's physical bounds exactly. In normal desktop mode the caller
        // validates the anchor against DesktopVisibility.Free before Reveal.
        Rectangle Placement(Rectangle work, Rectangle actor, Rectangle anchor)
        {
            if (anchor.Width >= P(370) && anchor.Width <= P(438) &&
                anchor.Height >= P(238) && anchor.Height <= P(412) && work.Contains(anchor))
                return anchor;
            if (!anchor.IsEmpty) throw new InvalidOperationException("聊天区域已变化");
            int w = Math.Min(P(438), work.Width - P(20));
            int bottom = work.Bottom-(int)Math.Ceiling(work.Height*.144);
            int h = Math.Min(P(304), bottom-work.Top-P(20));
            if (h < P(238)) {
                bottom=work.Bottom-P(10);
                h=Math.Min(P(304),bottom-work.Top-P(10));
            }
            if (w < P(370) || h < P(238)) throw new InvalidOperationException("工作区过小");
            int x = Math.Max(work.Left + P(10), work.Right - w - P(20));
            int y = Math.Max(work.Top + P(10), bottom - h);
            if (new Rectangle(x,y,w,h).IntersectsWith(actor) && actor.Left - P(14) - w >= work.Left + P(10))
                x = actor.Left - P(14) - w;
            return new Rectangle(x,y,w,h);
        }

        void RefreshScene(bool force)
        {
            if (placing || ratio <= 0 || view == null || view.IsDisposed || Disposing || IsDisposed) return;
            if (DesktopChrome.Minimized(this) || view.ClientSize!=Bounds.Size ||
                Width<P(370) || Height<P(238))return;
            GlassStyle next = SystemInformation.HighContrast ? GlassStyle.Contrast : GlassStyle.Clear;
            if (!force && revision == DesktopGlass.Revision && style == next && card == Bounds) return;
            placing = true;
            try {
                // Snapshot is a borrowed pair (screen rectangle, bitmap). Read
                // both on the owning UI thread. SetScene makes a local crop.
                var scene = DesktopGlass.ClearScene;
                bool available = scene.Value != null && scene.Key.Contains(Bounds);
                // Keep the local field sharp at the cut-outs. Never copy the
                // moving actor or add another blur around a line of text.
                view.SetScene(available ? scene.Value : null, available ? scene.Key : Bounds,
                              Bounds, ratio, DesktopGlass.Revision, next, preblurred: true);
                card = Bounds;
                style = next;
                revision = DesktopGlass.Revision;
            } finally { placing = false; }
        }

        // ApplyLayout calls nativeChat.Invalidate() after DesktopGlass.Sample.
        // Child controls cannot refresh a cached backdrop from that call alone.
        protected override void OnInvalidated(InvalidateEventArgs e)
        {
            if (Visible && Expanded && WindowState == FormWindowState.Normal) RefreshScene(false);
            base.OnInvalidated(e);
        }

        protected override void OnSystemColorsChanged(EventArgs e)
        {
            base.OnSystemColorsChanged(e);
            if (Visible && Expanded) RefreshScene(false);
        }

        internal void Reveal(Rectangle work, Rectangle actor, float scale, bool explain = false,
                             Rectangle anchor = default(Rectangle), bool explicitInput = true)
        {
            if (!(scale >= .5f && scale <= 4f)) throw new InvalidOperationException("无效缩放");
            ratio = scale;
            var box = Placement(work, actor, anchor);
            if (Program.NativeTest && SystemInformation.VirtualScreen.IntersectsWith(box))
                throw new InvalidOperationException("Test card must be offscreen");
            bool opening = !Expanded;
            placing = true;
            try {
                if(!DesktopChrome.RestoreTool(this,box)){Park();return;}
                Bounds = box;
                view.Bounds = ClientRectangle;
                if(Bounds!=box || view.ClientSize!=box.Size){Park();return;}
            } finally { placing = false; }
            RefreshScene(true);
            if (opening) index = book.Items.Count - 1;
            if (explicitInput || opening || explain) info = explain;
            Render();
            Expanded = true;
            leaveTimer.Stop();
            bool focus=explicitInput && !Program.NativeTest && !explain;
            if(ShowingHistory) {
                SizeHistory();
                focus=false;
            }
            if(focus && !Draft.UsingIme)view.ActiveControl=Draft;
            if (!Visible) Show();
            if (focus && !Draft.Focused) {
                BringToFront();
                Activate();
                Draft.Focus();
            }
            // A restored HWND can already pass WindowFromPoint while its entire
            // client is still white. Complete the card and its native children
            // on this reveal only, without pumping input or starting a timer.
            Refresh();
        }

        internal void Park()
        {
            leaveTimer.Stop();
            if (!Visible || hiding) return;
            hiding = true;
            try { capture.Cancel(); Hide(); CloseHistory(false); dismiss(); }
            finally { hiding = false; }
        }

        internal void Conceal()
        {
            if (hiding) return;
            Expanded = false;
            Park();
            Draft.Discard();
            voiceNote = "";
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if(!Draft.UsingIme) {
                if(key==(Keys.Control|Keys.H)) {
                    if(ShowingHistory)CloseHistory(true);else OpenHistory();
                    return true;
                }
                if(key==(Keys.Control|Keys.N)) {
                    if(!ShowingHistory || !library.Confirming)RequestHistory("new",null);
                    return true;
                }
                if(ShowingHistory) {
                    if(key==Keys.Escape) {if(!library.CancelPrompt())CloseHistory(true);return true;}
                    if(key==Keys.PageDown || key==Keys.PageUp){library.Page(key==Keys.PageDown?1:-1);return true;}
                    return base.ProcessCmdKey(ref msg,key);
                }
            }
            if (!info && !Draft.UsingIme && (key == (Keys.Alt | Keys.Left) || key == (Keys.Alt | Keys.Right))) {
                var direction = key == (Keys.Alt | Keys.Left) ? Back : Forward;
                if (direction.Enabled) direction.PerformClick();
                return true;
            }
            if (!QuickPrompt.CancelsDraft(key, Draft.UsingIme))
                return base.ProcessCmdKey(ref msg, key);
            if (info) { info = false; Render(); }
            else Conceal();
            return true;
        }

        internal void TestDismiss(bool escape)
        {
            if (!Program.NativeTest || SystemInformation.VirtualScreen.IntersectsWith(Bounds))
                throw new InvalidOperationException();
            if (escape) { Message msg = new Message(); ProcessCmdKey(ref msg, Keys.Escape); }
            else OnDeactivate(EventArgs.Empty);
        }

        internal void Latest() { index = book.Items.Count - 1; info = false; Render(); }
        internal void ShowSpoken(ChatBook.Turn item) {
            if(info || index<0 || index>=book.Items.Count || book.Items[index]!=item)return;
            int scroll=view.Body.ScrollOffset;
            bool follow=view.Body.MaxScroll-scroll<=3;
            Render();
            view.Body.ScrollTo(follow && item.Spoken>=0?view.Body.MaxScroll:scroll);
        }

        internal void State(string source, string detail, string sound, bool busy, bool playing, string failure,
                            string waitLabel="")
        {
            if (source == mode && detail == cause && sound == audio && busy == locked &&
                playing == stopping && failure == voiceIssue && localWait==waitLabel) return;
            localWait=waitLabel;
            mode = source; cause = detail; audio = sound;
            locked = busy; stopping = playing; voiceIssue = failure;
            Render();
        }

        void Render()
        {
            Source.Text = info ? "返回对话" : String.IsNullOrEmpty(mode) ? "本机规则" : mode;
            Retry.Enabled = !locked && !book.Pending;
            Back.Enabled = index > 0;
            Forward.Enabled = index + 1 < book.Items.Count;
            Clear.Enabled = !locked && !book.Pending && !stopping;
            Clear.Text = book.Temporary?"临时":"会话";
            if(ShowingHistory)library.Enabled=Clear.Enabled;
            Body.IncludePrevious(book.Items,info?-1:index);
            if (info) {
                view.Present(null, mode + "\r\n" + cause + "\r\n\r\n" + audio + "。在设置 → 人物与语音中更换。\r\n按 Ctrl+H 切换会话，Ctrl+N 新建。用 Alt+← 或 Alt+→ 逐条回看。\r\n发“动作列表”看全部动作，发“日语动作列表”看日语口令。",
                             null, "连接与声音", false, true);
            } else if (index < 0 || index >= book.Items.Count) {
                view.Present(null, (book.Temporary?"这是临时会话。想聊点什么？":"你好，今天想聊些什么？")+"\r\n试试发“动作列表”或“先点头，再挥手”。",
                             null, book.StorageLabel, false, false);
            } else {
                var t = book.Items[index];
                string meta = (index + 1) + " / " + book.Items.Count + "     " + t.Time + "   ·   " + t.Source;
                view.Present(t.Question, t.VisibleAnswer, t.VisibleJapanese, meta, t.Answer == null, false);
            }
            SyncButtons();
        }

        bool CanSkipVoice {get{return book.Pending && stopping && locked && SkipVoice!=null && localWait.Length>0;}}
        void SyncButtons()
        {
            bool pending = book.Pending;
            Voice.Enabled = Shelf.Enabled = !locked && !pending;
            SendButton.Text = CanSkipVoice?"先看文字":pending ? "取消" : stopping ? "打断" : "发送";
            SendButton.AccessibleName = SendButton.Text;
            SendButton.Enabled = pending || stopping || (!locked && !String.IsNullOrWhiteSpace(Draft.Text));
            Status.Text = CanSkipVoice?localWait:pending && stopping ? "正在准备语音…" : pending ? "正在思考…" :
                locked && stopping ? "正在准备语音…" : locked ? "正在处理…" :
                !String.IsNullOrEmpty(voiceNote) ? voiceNote :
                !String.IsNullOrEmpty(voiceIssue) ? voiceIssue :
                !String.IsNullOrEmpty(book.HistoryNote)?book.HistoryNote:
                book.ActiveId!=null && !book.Stored?"历史暂不可用，本次对话不会保存":
                book.Temporary?"临时会话 · 不保存、不读写长期记忆":"";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) {
                leaveTimer.Dispose();
                if(capture!=null)capture.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

// Project source: design-system-v2/native/ClearChat.cs. Kept in the existing launcher unit.
namespace Amadeus.ClearUI
{
    // This is a regular WinForms child. Its owner supplies the actual IME-aware
    // edit control and all command handlers. No service, desktop or audio access.
    public sealed class ClearChat : UserControl
    {
        public readonly Button SendButton, Source, Back, Forward, Clear, Retry, Shelf, Voice, Fold;
        public readonly TextBox Draft;
        public readonly Label Status;
        public readonly ClearTranscript Body;
        public float ScaleFactor {get;private set;}
        public bool HighContrast {get{return surface!=null&&surface.Style==GlassStyle.Contrast;}}
        public int SceneBuilds {get;private set;}
        public int ProtectedRuns {get{return surface==null?0:surface.ProtectedRuns;}}
        public double LowestRatio {get{return surface==null?0:surface.LowestRatio;}}
        internal GlassSurface Surface {get{return surface;}}
        readonly ToolTip hints=new ToolTip{InitialDelay=510,ReshowDelay=125,ShowAlways=false};
        readonly Label placeholder;
        GlassSurface surface;
        Rectangle screen, input;
        Font small,editorFace;
        string meta="",counter="";
        int version;
        bool prepared,details,showTools;
        readonly Timer toolbarTimer=new Timer{Interval=30};
        int toolbarOpacity;
        Color editColor,editInk;
        const TextFormatFlags Line=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|
            TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|
            TextFormatFlags.PreserveGraphicsClipping|TextFormatFlags.PreserveGraphicsTranslateTransform;

        public ClearChat(TextBox draft) {
            if(draft==null)throw new ArgumentNullException("draft");
            ScaleFactor=1;AutoScaleMode=AutoScaleMode.None;
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
            BackColor=SystemColors.Window;
            TabStop=false;
            Size=new Size(438,412);
            AccessibleName="与红莉栖对话";
            Draft=draft;
            Draft.Multiline=false;
            Draft.BorderStyle=BorderStyle.None;
            Draft.MaxLength=1000;
            Draft.TabIndex=0;
            if(String.IsNullOrWhiteSpace(Draft.AccessibleName))Draft.AccessibleName="输入消息，回车发送";
            Controls.Add(Draft);
            SendButton=Add("发送",1);
            // ManualSpeech supplies the microphone consent tooltip.
            Voice=Add("录音",2,false);
            Body=new ClearTranscript(this){TabIndex=3};
            Controls.Add(Body);
            Source=Add("连接状态",4);
            Back=Add("上一条",5);
            Forward=Add("下一条",6);
            Clear=Add("会话记录与新对话   Ctrl + H",7);
            Retry=Add("重连本机",8);
            Shelf=Add("设置",9);
            Fold=Add("收起对话",10);
            Retry.Visible=false;
            Status=new Hint(this){AccessibleName="对话状态",TabStop=false};
            Controls.Add(Status);
            placeholder=new Label{Text="和红莉栖聊聊…",AutoSize=false,UseMnemonic=false,TabStop=false,
                TextAlign=ContentAlignment.MiddleLeft,Cursor=Cursors.IBeam};
            placeholder.Click+=(s,e)=>Draft.Focus();
            Controls.Add(placeholder);placeholder.BringToFront();
            Draft.TextChanged+=(s,e)=>UpdateHint();
            Draft.GotFocus+=(s,e)=>{UpdateHint();SendButton.Invalidate();};
            Draft.LostFocus+=(s,e)=>{UpdateHint();SendButton.Invalidate();};
            SendButton.TextChanged+=(s,e)=>{if(prepared)PlaceEditor();};
            Voice.TextChanged+=(s,e)=>{if(prepared)PlaceEditor();};
            Status.TextChanged+=(s,e)=>{
                hints.SetToolTip(Status,Status.Text.Length==0?meta:Status.Text);
                if(prepared)PlaceTranscript();
            };
            hints.SetToolTip(Back,"上一条   Alt + ←");
            hints.SetToolTip(Forward,"下一条   Alt + →");
            foreach(Control tool in new Control[]{Source,Back,Forward,Clear,Shelf,Fold,Retry,Status}) {
                tool.GotFocus+=WatchTools;
                tool.LostFocus+=WatchTools;
            }
            foreach(Control c in Controls)c.MouseEnter+=WatchTools;
            MouseMove+=WatchTools;
            toolbarTimer.Tick+=WatchTools;
            VisibleChanged+=(s,e)=>{
                if(!Visible) {
                    toolbarTimer.Stop();
                    showTools=false;toolbarOpacity=0;
                    Shape();
                } else WatchTools(this,EventArgs.Empty);
            };
            MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left && input.Contains(e.Location))Draft.Focus();};
            Draft.MouseWheel+=(s,e)=>{if(Body.MaxScroll>0)Body.ScrollTo(Body.ScrollOffset-P(54)*e.Delta/120);};
        }
        // Keep commands reachable while the pointer crosses actual desktop
        // pixels between the text and composer. The timer sleeps after exit.
        void WatchTools(object sender,EventArgs e) {
            if(!prepared || !Visible || Disposing || IsDisposed)return;
            var at=PointToClient(Cursor.Position);
            bool inside=ClientRectangle.Contains(at);
            bool focus=Source.Focused||Back.Focused||Forward.Focused||Clear.Focused||Shelf.Focused||Fold.Focused||Retry.Focused;
            UpdateTools(inside,focus);
        }
        void UpdateTools(bool inside,bool focus){
            int target=(inside || focus)?255:0;
            if(target!=toolbarOpacity){
                int step=focus || HighContrast || !SystemInformation.IsMenuAnimationEnabled?255:51;
                toolbarOpacity+=Math.Sign(target-toolbarOpacity)*Math.Min(step,Math.Abs(target-toolbarOpacity));
                bool open=toolbarOpacity>0;
                if(showTools!=open){showTools=open;Shape();}
                Invalidate(new Rectangle(0,Fold.Top,Width,Fold.Height),true);
            }
            int interval=toolbarOpacity==target?100:30;
            if(toolbarTimer.Interval!=interval)toolbarTimer.Interval=interval;
            toolbarTimer.Enabled=inside || toolbarOpacity!=target;
        }
        bool ToolbarOpen {get{return showTools||HighContrast||details;}}
        void FadeTool(Graphics g,Control tool) {
            if(!prepared || HighContrast || details || surface.Card.Size!=ClientSize ||
                tool==SendButton || tool==Voice || (tool==Source && !LocalSource))return;
            surface.FadeToField(g,tool.Bounds,toolbarOpacity);
        }
        bool Recording {get{return Voice.Text.StartsWith("取消",StringComparison.Ordinal);}}
        void UpdateHint(){
            if(IsDisposed||Disposing||!prepared)return;
            placeholder.Visible=Draft.TextLength==0&&!Draft.Focused;
            Invalidate(Rectangle.Inflate(input,P(2),P(2)));
        }
        Button Add(string name,int tab,bool tooltip=true) {
            var b=new ActionFace(this){Text=name,AccessibleName=name,TabIndex=tab};
            Controls.Add(b);
            if(tooltip)hints.SetToolTip(b,name);
            b.TextChanged+=(s,e)=>{
                if(b==SendButton||b==Voice||b==Source||b==Retry||b==Shelf) {
                    b.AccessibleName=b.Text;
                    if(tooltip)hints.SetToolTip(b,b.Text);
                }
            };
            return b;
        }
        int P(double dip){return (int)Math.Round(dip*ScaleFactor);}
        public void SetScene(Bitmap texture,Rectangle monitor,Rectangle card,float scale,int revision,GlassStyle style) {
            SetScene(texture,monitor,card,scale,revision,style,false);
        }
        public void SetScene(Bitmap texture,Rectangle monitor,Rectangle card,float scale,int revision,GlassStyle style,bool preblurred) {
            if(card.Size!=ClientSize || !(scale>=.5f&&scale<=4) || card.Width<Math.Round(370*scale) ||
                card.Height<Math.Round(238*scale))throw new ArgumentException("Size the native view before SetScene.");
            if(SystemInformation.HighContrast)style=GlassStyle.Contrast;
            if(prepared && version==revision && surface.Card==card && ScaleFactor==scale && monitor==screen &&
                surface.Style==style && surface.HasSource==(texture!=null)&&isPreblurred==preblurred)return;
            var next=new GlassSurface(texture,monitor,card,scale,style,preblurred,GlassSurface.Corner,true);
            SuspendLayout();
            try {
                bool fonts=small==null||scale!=ScaleFactor;
                ScaleFactor=scale;screen=monitor;version=revision;isPreblurred=preblurred;
                if(surface!=null)surface.Dispose();
                surface=next;SceneBuilds++;prepared=true;
                if(fonts){
                    var old=new[]{small,editorFace};
                    small=new Font("Microsoft YaHei UI",12*scale,FontStyle.Regular,GraphicsUnit.Pixel);
                    editorFace=new Font("Microsoft YaHei UI",14.5f*scale,FontStyle.Regular,GraphicsUnit.Pixel);
                    placeholder.Font=Draft.Font=editorFace;Status.Font=small;
                    foreach(var b in new[]{Back,Forward,Clear,Source,Shelf,Fold,Voice,SendButton,Retry})b.Font=small;
                    foreach(var f in old)if(f!=null)f.Dispose();
                }
                LayoutCard();
            }finally{ResumeLayout(false);}
            Invalidate(true);
        }
        bool isPreblurred;
        bool Compact {get{return Height<P(303);}}
        void LayoutCard(){
            int d=P(32), y=P(Compact?5:9),right=Width-P(12);
            Fold.SetBounds(right-d,y,d,d);
            Shelf.SetBounds(right-P(68),y,d,d);
            Clear.SetBounds(right-P(136),y,P(64),d);
            Forward.SetBounds(right-P(172),y,d,d);
            Back.SetBounds(right-P(207),y,d,d);
            Retry.SetBounds(Back.Left,y,Clear.Right-Back.Left,d);
            Source.SetBounds(P(12),y,Math.Min(P(115),Back.Left-P(62)),d);
            input=new Rectangle(P(12),Height-P(Compact?52:57),Width-2*P(12),P(Compact?42:44));
            PlaceTranscript();
            editColor=HighContrast?SystemColors.Window:surface.Average(input);
            if(!HighContrast){
                // This small, flat control fill matches the real native EDIT background.
                // No nested glass material and no see-through text or caret.
                bool light=GlassSurface.Luminance(editColor)>.185;
                editColor=GlassSurface.Mix(editColor,light?Color.White:Color.FromArgb(17,25,36),light?86:85);
            }
            editInk=HighContrast?SystemColors.WindowText:GlassSurface.Luminance(editColor)>.185?
                Color.FromArgb(16,27,35):Color.White;
            Draft.ForeColor=editInk;
            placeholder.BackColor=Draft.BackColor=editColor;
            var hint=GlassSurface.Mix(editInk,editColor,74);
            placeholder.ForeColor=GlassSurface.ContrastRatio(hint,editColor)>4.55?hint:editInk;
            PlaceEditor();
        }
        void PlaceTranscript() {
            // Empty status shares the header with the history counter. Voice
            // errors and pending messages get their own row only while needed.
            int top=P(Compact?5:9)+Fold.Height+P(2);
            if(Status.Text.Length>0)Status.SetBounds(P(23),input.Top-P(26),Width-P(46),P(23));
            int bottom=Status.Text.Length==0?input.Top-P(4):Status.Top-P(3);
            Body.SetBounds(P(10),top,Width-P(20),Math.Max(1,bottom-top));
            // Trim only the air above short turns. Keep sibling HWNDs disjoint
            // for both normal paints and WM_PRINT on a high-DPI desktop.
            int gap=Body.TopSpace;
            if(gap>0)Body.SetBounds(Body.Left,top+gap,Body.Width,Body.Height-gap);
            int toolbarY=Body.Top-Fold.Height-P(2);
            foreach(Control tool in new Control[]{Source,Back,Forward,Clear,Retry,Shelf,Fold})tool.Top=toolbarY;
            if(Status.Text.Length==0)
                Status.SetBounds(Source.Right,toolbarY,Math.Max(1,Back.Left-Source.Right),Fold.Height);
            Shape();
            Invalidate();
        }
        // Clip the actual tool HWND, not just its paint. Empty pixels expose
        // the live desktop and forward clicks normally. The small areas under
        // text reuse the host field for native ClearType and contrast checks.
        internal static void AddShape(GraphicsPath mask,Rectangle area,float radius) {
            if(area.Width<1||area.Height<1)return;
            using(var piece=GlassSurface.Rounded(area,radius))mask.AddPath(piece,false);
        }
        bool LocalSource {
            get {
                string value=Source.Text;
                return value=="离线规则"||value=="本机规则"||value=="本机"||value=="本机离线";
            }
        }
        internal void Shape(){
            if(!prepared || Disposing || IsDisposed || input.IsEmpty || surface.Card.Size!=ClientSize)return;
            using(var mask=new GraphicsPath(FillMode.Winding)){
                var edit=Rectangle.Inflate(input,1,1);
                AddShape(mask,edit,edit.Height*.5f);
                Body.AddTextShapes(mask);
                if(ToolbarOpen)
                    AddShape(mask,Rectangle.FromLTRB(Source.Left,Fold.Top,Fold.Right,Fold.Bottom),Fold.Height*.5f);
                else if(!LocalSource)
                    AddShape(mask,Source.Bounds,Source.Height*.5f);
                if(Status.Text.Length!=0) {
                    int textWidth=TextRenderer.MeasureText(Status.Text,small,Size.Empty,
                        TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding).Width;
                    var line=Status.Bounds;
                    line.Width=Math.Min(line.Width,textWidth);
                    AddShape(mask,Rectangle.Inflate(line,P(9),P(1)),line.Height*.5f);
                }
                Region=new Region(mask);
            }
        }
        void PlaceEditor() {
            int h=P(32), w=SendButton.Text=="发送"?h:SendButton.Text=="先看文字"?P(78):P(65);
            int mid=input.Top+input.Height/2;
            SendButton.SetBounds(input.Right-P(6)-w,mid-h/2,w,h);
            int mic=Recording?P(101):P(35);
            Voice.SetBounds(SendButton.Left-P(4)-mic,mid-h/2,mic,h);
            int textHeight=Draft.PreferredHeight;
            Draft.SetBounds(input.Left+P(15),mid-textHeight/2,Voice.Left-input.Left-P(19),textHeight);
            placeholder.Bounds=Draft.Bounds;
            UpdateHint();
        }
        public void Present(string question,string answer,string japanese,string metadata,bool pending,bool info){
            meta=metadata??"";
            int split=meta.IndexOf("  ",StringComparison.Ordinal);
            counter=split>0?meta.Substring(0,split):"";
            details=info;
            hints.SetToolTip(Source,info?"返回对话":Source.Text+" · 连接与声音");
            if(Status.Text.Length==0)hints.SetToolTip(Status,meta);
            Back.Visible=Forward.Visible=Clear.Visible=!details;Retry.Visible=details;
            Body.Present(question,answer,japanese,pending,info);
            if(prepared)PlaceTranscript();
            Invalidate(true);
        }
        internal void PaintSlice(Graphics g,Rectangle bounds) {
            if(surface==null||surface.Card.Size!=ClientSize){g.Clear(BackColor);return;}
            surface.Paint(g,bounds);
        }
        internal Color Ink(Rectangle area,bool secondary){
            return surface==null?SystemColors.WindowText:surface.ReadInk(null,Point.Empty,area,secondary);
        }
        internal Color ReadInk(Graphics g,Point origin,Rectangle box,bool secondary){
            return surface==null?SystemColors.WindowText:surface.ReadInk(g,origin,box,secondary);
        }
        internal void Write(Graphics g,Point origin,Rectangle box,string text,Font face,bool center,bool quiet){
            if(String.IsNullOrEmpty(text)||box.Width<1||box.Height<1)return;
            var size=TextRenderer.MeasureText(g,text,face,Size.Empty,Line & ~TextFormatFlags.EndEllipsis);
            int w=Math.Min(box.Width,size.Width),h=Math.Min(box.Height,size.Height);
            Rectangle run=new Rectangle(box.X+(center?(box.Width-w)/2:0),box.Y+(box.Height-h)/2,w,h);
            Color ink=ReadInk(g,origin,run,quiet);
            TextRenderer.DrawText(g,text,face,box,ink,Line|(center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
        }
        protected override void OnPaintBackground(PaintEventArgs e){PaintSlice(e.Graphics,ClientRectangle);}
        protected override void OnPaint(PaintEventArgs e){
            if(!prepared||surface.Card.Size!=ClientSize)return;
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            DrawEditor(g,Point.Empty);
            base.OnPaint(e);
        }
        // Reuse the exact capsule at the same physical pixel offset. The
        // rectangular send/cancel HWND overlaps both of its rounded corners.
        void DrawEditor(Graphics g,Point origin) {
            var b=input;
            if(!prepared || b.IsEmpty)return;
            b.Offset(-origin.X,-origin.Y);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var line=GlassSurface.Rounded(b,b.Height*.5f))
            using(var solid=new SolidBrush(editColor))
            using(var p=new Pen(HighContrast?SystemColors.WindowText:Draft.Focused?
                (editInk.GetBrightness()>.5?Color.FromArgb(139,209,230,255):Color.FromArgb(150,55,120,196)):
                Color.FromArgb(93,255,255,255),Math.Max(1,ScaleFactor*(Draft.Focused?1f:.7f)))){
                g.FillPath(solid,line);g.DrawPath(p,line);
            }
        }
        sealed class Hint : Label {
            readonly ClearChat owner;
            public Hint(ClearChat parent){owner=parent;AutoSize=false;UseMnemonic=false;SetStyle(ControlStyles.UserPaint,true);}
            protected override void OnPaintBackground(PaintEventArgs e){owner.PaintSlice(e.Graphics,Bounds);}
            protected override void OnPaint(PaintEventArgs e){
                if(Text.Length>0)owner.Write(e.Graphics,Location,ClientRectangle,Text,Font,false,true);
                else if(owner.ToolbarOpen) {
                    owner.Write(e.Graphics,Location,ClientRectangle,owner.counter,Font,true,true);
                    owner.FadeTool(e.Graphics,this);
                }
            }
        }
        internal sealed class ActionFace : Button {
            readonly ClearChat owner;
            bool over,down,entered;
            public ActionFace(ClearChat parent) {
                owner=parent;Cursor=DesktopChrome.Pointer;UseVisualStyleBackColor=false;UseMnemonic=false;
                FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
                SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
            }
            protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
            protected override void OnMouseLeave(EventArgs e){over=down=false;Invalidate();base.OnMouseLeave(e);}
            protected override void OnMouseDown(MouseEventArgs e){
                down=e.Button==MouseButtons.Left;Invalidate();base.OnMouseDown(e);
            }
            protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
            protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture)down=false;Invalidate();base.OnMouseCaptureChanged(e);}
            protected override void OnEnter(EventArgs e){entered=true;base.OnEnter(e);Invalidate();}
            protected override void OnLeave(EventArgs e){entered=down=false;base.OnLeave(e);Invalidate();}
            protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Space){down=true;Invalidate();}base.OnKeyDown(e);}
            protected override void OnKeyUp(KeyEventArgs e){if(e.KeyCode==Keys.Space){down=false;Invalidate();}base.OnKeyUp(e);}
            protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
            protected override void OnLostFocus(EventArgs e){entered=down=false;base.OnLostFocus(e);Invalidate();}
            protected override void OnPaint(PaintEventArgs e){
                // ButtonBase is opaque. WinForms can skip OnPaintBackground and
                // hand us a shared buffer last used by a different control.
                if(this==owner.Voice){
                    Color fill=owner.editColor;
                    e.Graphics.Clear(fill.A==255 ? fill : SystemColors.Window);
                }
                else if(owner.ClientRectangle.Contains(Bounds)){
                    owner.PaintSlice(e.Graphics,Bounds);
                    if(this==owner.SendButton)owner.DrawEditor(e.Graphics,Location);
                }
                else e.Graphics.Clear(SystemColors.Window);
                owner.DrawButton(this,e.Graphics,Enabled&&over,Enabled&&down,Enabled&&(entered||Focused));
                owner.FadeTool(e.Graphics,this);
            }
        }
        void DrawButton(Button b,Graphics g,bool hot,bool down,bool focus) {
            if(!prepared||b.Width<=2||b.Height<=2)return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var box=Rectangle.Inflate(b.ClientRectangle,-1,-1);
            bool send=b==SendButton, recording=b==Voice, source=b==Source;
            bool reading=send && b.Text=="先看文字";
            Color ink=send||recording?editInk:Ink(b.Bounds,false);
            bool reverse=ink.GetBrightness()>.5;
            if(!ToolbarOpen && !send && !recording && (!source || LocalSource))return;
            using(var path=GlassSurface.Rounded(box,box.Height*.5f)){
                if(send||hot||focus) {
                    Color fill=Color.FromArgb(down?54:hot?31:23,ink);
                    if(send){
                        fill=HighContrast?(b.Enabled?SystemColors.Highlight:SystemColors.Window):!b.Enabled?Color.FromArgb(40,ink):
                            b.Text=="发送"||reading?Color.FromArgb(0,103,215):
                            (reverse?Color.FromArgb(255,216,220):Color.FromArgb(150,37,59));
                        if(b.Enabled&&hot&&!HighContrast)fill=GlassSurface.Mix(fill,!reading&&b.Text!="发送"&&reverse?Color.White:Color.Black,down?78:34);
                        ink=HighContrast?SystemColors.HighlightText:!b.Enabled?ink:!reading&&b.Text!="发送"&&reverse?
                            Color.FromArgb(30,43,55):Color.White;
                    }
                    using(var brush=new SolidBrush(fill))g.FillPath(brush,path);
                }
                if(send&&HighContrast&&!b.Enabled){
                    using(var disabled=new Pen(SystemColors.GrayText,Math.Max(1,ScaleFactor)))g.DrawPath(disabled,path);
                }
                if(focus){
                    using(var line=new Pen(HighContrast?SystemColors.WindowText:reverse?Color.White:Color.FromArgb(0,83,156),
                        Math.Max(1,1.4f*ScaleFactor)))g.DrawPath(line,path);
                }
            }
            if(!b.Enabled)ink=HighContrast?SystemColors.GrayText:Color.FromArgb(117,ink);
            string name=send?(b.Text=="发送"?"send":"stop"):b==Shelf?"prefs":b==Fold?"fold":b==Back?"prev":
                b==Forward?"next":recording?"mic":source?"source":"";
            if(reading) {
                TextRenderer.DrawText(g,b.Text,b.Font,b.ClientRectangle,ink,TextFormatFlags.HorizontalCenter|
                    TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
            } else if(source){
                string text=b.Text.TrimEnd(' ','›');
                bool tight=b.Width<P(99);
                var line=new Rectangle(P(tight?16:22),0,b.Width-P(tight?29:39),b.Height);
                Write(g,b.Location,line,text,b.Font,false,false);
                int width=Math.Min(line.Width,TextRenderer.MeasureText(g,text,b.Font,Size.Empty,Line & ~TextFormatFlags.EndEllipsis).Width);
                var c=HighContrast?ink:text.Contains("异常")||text.Contains("中断")?
                    (reverse?Color.LightPink:Color.Firebrick):text.Contains("联网")||text.Contains("云端")?
                    (reverse?Color.FromArgb(120,239,191):Color.FromArgb(12,119,88)):Color.FromArgb(160,ink);
                using(var dot=new SolidBrush(c))g.FillEllipse(dot,P(tight?5:10),b.Height/2f-P(3),P(6),P(6));
                Glyph.Paint(g,"next",line.Left+width+P(7),b.Height/2f,ScaleFactor*.62f,ink);
            } else if((recording&&Recording)||name=="stop"){
                int width=Math.Min(TextRenderer.MeasureText(g,b.Text,b.Font,Size.Empty,TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding).Width,b.Width-P(23));
                int left=(b.Width-width-P(19))/2;
                Glyph.Paint(g,name,left+P(7),b.Height/2f,ScaleFactor*.91f,ink);
                TextRenderer.DrawText(g,b.Text,b.Font,new Rectangle(left+P(19),0,b.Width-left-P(19),b.Height),
                    b.Enabled||HighContrast?ink:GlassSurface.Mix(editInk,editColor,95),Line & ~TextFormatFlags.EndEllipsis);
            } else if(b==Retry)Write(g,b.Location,b.ClientRectangle,b.Text,b.Font,true,false);
            else if(b==Clear) {
                Glyph.Paint(g,"history",P(14),b.Height/2f,ScaleFactor*.86f,ink);
                Write(g,b.Location,new Rectangle(P(26),0,b.Width-P(29),b.Height),b.Text,b.Font,false,false);
            } else Glyph.Paint(g,name,b.Width/2f,b.Height/2f,ScaleFactor*(send?1f:down?.81f:hot?.98f:.90f),ink);
        }
        protected override void Dispose(bool disposing){
            if(disposing){
                prepared=false;toolbarTimer.Dispose();hints.Dispose();
                if(surface!=null)surface.Dispose();
                if(small!=null)small.Dispose();
                if(editorFace!=null)editorFace.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

// Project source: design-system-v2/native/ClearTranscript.cs. Kept in the existing launcher unit.
namespace Amadeus.ClearUI
{
    // Physical pixels throughout. All string offsets index the unwrapped original.
    public sealed class ClearTranscript : Control
    {
        const TextFormatFlags Format = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping |
            TextFormatFlags.PreserveGraphicsTranslateTransform;
        const string CannotStart = "，。！？、：；）】》」』〉〕〗”’﹏…％～・ー〜っゃゅょャュョッァィゥェォ,.!?;:)]}%";
        const string CannotEnd = "（【《「『〈〔〖“‘([{";

        sealed class Row
        {
            internal int Start, X, Y, W, H, Advance;
            internal bool Japanese;
            internal string Value;
            internal int End { get { return Start + Value.Length; } }
        }

        readonly ClearChat owner;
        readonly GlassSurface.ReadingField field = new GlassSurface.ReadingField();
        readonly List<Rectangle> visibleRows = new List<Rectangle>();
        readonly List<Row> rows = new List<Row>();
        Bitmap fadeTop,fadeBottom;
        Rectangle lastArea;
        GlassSurface lastSurface;
        string question, answer = "", japanese = "";
        readonly List<string[]> previous=new List<string[]>();
        readonly List<int> oldMarks=new List<int>();
        string prefix="";
        bool pastChanged, followCurrent;

        internal void IncludePrevious(List<Amadeus.ChatBook.Turn> items,int index) {
            // Bound the amount of glyph measuring on each speech tick. Older
            // turns are reachable by paging back, including the first turn.
            var past=new List<string[]>();
            int chars=0;
            for(int i=Math.Min(index,items.Count)-1;i>=0 && past.Count<6;i--) {
                var item=items[i];
                if(item.Answer==null)continue;
                chars+=item.Question.Length+item.Answer.Length+(item.Japanese??"").Length;
                if(chars>5200)break;
                past.Add(new[]{item.Question,item.VisibleAnswer,item.VisibleJapanese});
            }
            past.Reverse();
            var builder=new System.Text.StringBuilder();
            foreach(var item in past)
                foreach(var text in item)if(!String.IsNullOrEmpty(text))builder.Append(text).Append("\r\n");
            string value=builder.ToString();
            if(prefix==value)return;
            prefix=value;previous.Clear();previous.AddRange(past);pastChanged=true;
        }
        bool pending, info, dirty = true, dragging, selecting;
        float scale;
        Font body, translation;
        int offset, maximum, wheel, grab, anchor, caret, leading, rightEdge;
        int markTop, markLength, topSpace;

        internal ClearTranscript(ClearChat owner)
        {
            if (owner == null) throw new ArgumentNullException("owner");
            this.owner = owner;
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            TabStop = true;
            AccessibleName = "对话内容";
            AccessibleDescription = "上下键滚动，拖动选择文字，Ctrl+A 全选，Ctrl+C 复制。";
            AccessibleRole = AccessibleRole.Text;
        }

        public override string Text
        {
            get { return base.Text; }
            set { Present(null, value, null, false, true); }
        }

        internal void Present(string question, string answer, string japanese, bool pending, bool info)
        {
            answer = answer ?? "";
            japanese = japanese ?? "";
            if (!pastChanged && this.question == question && this.answer == answer && this.japanese == japanese &&
                this.pending == pending && this.info == info) return;
            var content = new List<string>();
            if (!String.IsNullOrEmpty(question)) content.Add(question);
            if (answer.Length > 0) content.Add(answer);
            if (japanese.Length > 0) content.Add(japanese);
            string value = prefix+String.Join("\r\n", content);
            this.question = question;
            this.answer = answer;
            this.japanese = japanese;
            this.pending = pending;
            this.info = info;
            if (value != base.Text || pastChanged)
            {
                followCurrent=pastChanged || previous.Count>0;
                offset = wheel = anchor = caret = 0;
                if (dragging || selecting) Capture = false;
                rows.Clear();
            }
            pastChanged=false;
            dirty = true;
            base.Text = value;
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }

        public int ScrollOffset { get { EnsureLayout(); return offset; } }
        public int MaxScroll { get { EnsureLayout(); return maximum; } }
        internal int TopSpace { get { EnsureLayout(); return topSpace; } }
        internal void AddTextShapes(GraphicsPath mask) {
            EnsureLayout();
            foreach(Row row in rows) {
                int top=row.Y-offset;
                if(top>=Height || top+row.H<=0)continue;
                var box=Rectangle.Inflate(new Rectangle(row.X,top,row.W,row.H),Px(12),Px(6));
                box.Intersect(ClientRectangle);
                box.Offset(Location);
                ClearChat.AddShape(mask,box,Px(10));
            }
            if(markLength>0 && markTop-offset<Height && markTop+markLength>offset) {
                var mark=new Rectangle(rightEdge-Px(5),markTop-offset-Px(3),Px(8),markLength+Px(6));
                mark.Intersect(ClientRectangle);
                mark.Offset(Location);
                ClearChat.AddShape(mask,mark,Px(4));
            }
            foreach(int old in oldMarks) {
                var mark=new Rectangle(rightEdge-Px(5),old-offset-Px(3),Px(8),Px(21));
                mark.Intersect(ClientRectangle);
                if(mark.IsEmpty)continue;
                mark.Offset(Location);
                ClearChat.AddShape(mask,mark,Px(4));
            }
            if(maximum>0) {
                var gutter=new Rectangle(Right-Px(13),Top+Px(3),Px(13),Height-Px(6));
                ClearChat.AddShape(mask,gutter,Px(6));
            }
        }
        public void ScrollTo(int physicalOffset)
        {
            EnsureLayout();
            int next = Math.Max(0, Math.Min(physicalOffset, maximum));
            if (offset == next) return;
            offset = next;
            owner.Shape();
            Invalidate();
        }

        int Px(float dip) { return Math.Max(1, (int)Math.Round(dip * scale)); }

        protected override void OnSizeChanged(EventArgs e)
        {
            dirty = true;
            base.OnSizeChanged(e);
        }

        void EnsureLayout()
        {
            if (owner == null || (!dirty && scale == owner.ScaleFactor)) return;
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp)) LayoutText(g);
        }

        void LayoutText(Graphics g)
        {
            if (!dirty && scale == owner.ScaleFactor) return;
            int first = -1;
            bool atEnd = offset > 0 && offset == maximum;
            if (offset > 0)
                foreach (Row r in rows)
                    if (r.Y + r.H > offset) { first = r.Start; break; }
            if (body == null || scale != owner.ScaleFactor)
            {
                scale = owner.ScaleFactor;
                if (body != null) body.Dispose();
                if (translation != null) translation.Dispose();
                body = new Font("Microsoft YaHei UI", 15f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
                translation = new Font("Meiryo", 13.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            }
            rows.Clear();
            int y = Px(15), start = 0;
            leading = Math.Max(Px(24), Measure(g, "字Aa", body).Height);
            rightEdge = Width - Px(16);
            markLength = 0;
            oldMarks.Clear();
            foreach(var pair in previous) {
                oldMarks.Add(y+(leading-Px(15))/2);
                for(int j=0;j<pair.Length;j++){
                    if(String.IsNullOrEmpty(pair[j]))continue;
                    if(j>0)y+=Px(j==1?14:8);
                    y=Section(g,pair[j],start,y,j==0,j==2);
                    start+=pair[j].Length+2;
                }
                y+=Px(28);
            }
            int currentTop=y-Px(10);
            if (!String.IsNullOrEmpty(question))
            {
                markTop = y + (leading - Px(15)) / 2;
                markLength = Px(15);
                y = Section(g, question, start, y, true, false);
                y += Px(18);
                start += question.Length + 2;
            }
            if (answer.Length > 0)
            {
                y = Section(g, answer, start, y, false, false);
                start += answer.Length + 2;
            }
            if (pending && !answer.EndsWith("…", StringComparison.Ordinal) &&
                !answer.EndsWith("...", StringComparison.Ordinal))
            {
                // A purely visual wait indicator doesn't enter selection or the clipboard.
                Row last = rows.Count == 0 ? null : rows[rows.Count - 1];
                bool inline = last != null && answer.Length != 0 &&
                    last.X + last.W + Px(30) <= rightEdge;
                rows.Add(new Row { Start = Math.Max(0, start - 2), W = Px(21),
                    X = inline ? last.X + last.W + Px(7) : Px(17),
                    Y = inline ? last.Y + (last.H - Px(4)) / 2 : y + (leading - Px(4)) / 2,
                    H = Px(4), Advance = leading, Value = "" });
                if (!inline) y += leading;
            }
            if (japanese.Length > 0)
                y = Section(g, japanese, start, y + Px(11), false, true);
            // A short turn reads directly above the composer. Wraps, hit
            // testing and selection all continue to use the same row origins.
            topSpace=info ? 0 : Math.Max(0,Height-y-Px(20));
            if(topSpace>0) {
                foreach(Row row in rows)row.Y+=topSpace;
                for(int i=0;i<oldMarks.Count;i++)oldMarks[i]+=topSpace;
                markTop+=topSpace;
                y+=topSpace;
            }
            maximum = Math.Max(0, y + Px(12) - Height);
            if (followCurrent) { offset=Math.Max(0,currentTop);followCurrent=false; }
            else if (atEnd) offset = maximum;
            else if (first >= 0)
                foreach (Row r in rows)
                    if (r.End >= first) { offset = r.Y; break; }
            offset = Math.Min(offset, maximum);
            dirty = false;
        }

        static Size Measure(Graphics g, string s, Font font)
        {
            return TextRenderer.MeasureText(g, s, font, Size.Empty, Format);
        }

        int Section(Graphics g, string s, int origin, int y, bool right, bool jp)
        {
            Font font = jp ? translation : body;
            int h = Measure(g, "字Aa", font).Height;
            int advance = jp ? Math.Max(Px(22), h) : leading;
            int endX = rightEdge - (right ? Px(10) : 0);
            int available = Math.Max(1, endX - Px(right ? 32 : 17) - 1);
            int pos = 0;
            while (pos < s.Length)
            {
                int end = pos;
                while (end < s.Length && s[end] != '\n' && s[end] != '\r') end++;
                if (pos == end) y += advance;
                else
                {
                    string part = s.Substring(pos, end - pos);
                    int[] boundaries = StringInfo.ParseCombiningCharacters(part);
                    int i = 0;
                    while (i < boundaries.Length)
                    {
                        int from = boundaries[i];
                        int stop = Wrap(g, part, boundaries, i, font, available);
                        int to = stop == boundaries.Length ? part.Length : boundaries[stop];
                        string line = part.Substring(from, to - from);
                        int w = Measure(g, line, font).Width;
                        rows.Add(new Row { Start = origin + pos + from, Value = line, W = w, H = h,
                            Advance = advance, X = right ? endX - w : Px(17),
                            Y = y + (advance - h) / 2, Japanese = jp });
                        y += advance;
                        i = stop;
                    }
                }
                if (end == s.Length) break;
                pos = end + ((s[end] == '\r' && end + 1 < s.Length && s[end + 1] == '\n') ? 2 : 1);
            }
            return y;
        }

        static bool Word(char c)
        {
            return c <= 127 && (Char.IsLetterOrDigit(c) || c == '_' || c == '-');
        }

        static int Wrap(Graphics g, string s, int[] b, int i, Font f, int width)
        {
            int start = b[i], lo = i + 1, hi = Math.Min(i + 16, b.Length);
            // Keep measured substrings bounded even for an entire paragraph without spaces.
            while (hi < b.Length && Measure(g, s.Substring(start, b[hi] - start), f).Width <= width)
            {
                lo = hi;
                hi = Math.Min(b.Length, i + (hi - i) * 2);
            }
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                int end = mid == b.Length ? s.Length : b[mid];
                if (Measure(g, s.Substring(start, end - start), f).Width <= width) lo = mid;
                else hi = mid - 1;
            }
            if (lo == b.Length) return lo;
            int cut = lo;
            while (cut > i + 1 && (CannotStart.IndexOf(s[b[cut]]) >= 0 ||
                CannotEnd.IndexOf(s[b[cut - 1]]) >= 0)) cut--;
            int word = cut;
            while (word > i && Word(s[b[word]]) && Word(s[b[word - 1]])) word--;
            if (word > i && cut - word <= (lo - i) / 3 &&
                CannotEnd.IndexOf(s[b[word - 1]]) < 0) cut = word;
            return cut;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            owner.PaintSlice(e.Graphics, Bounds);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            LayoutText(g);
            visibleRows.Clear();
            foreach (Row r in rows)
                if (r.Y + r.H > offset && r.Y - offset < Height)
                    visibleRows.Add(new Rectangle(r.X, r.Y - offset, r.W, r.H));
            var source = owner.Surface;
            if(source == null || source.Card.Size != owner.ClientSize || !owner.ClientRectangle.Contains(Bounds))
                return;
            if(lastSurface != source || lastArea != Bounds){
                ReleaseEdges();
                lastSurface = source;
                lastArea = Bounds;
            }
            field.Apply(g, source, Bounds, visibleRows);
            int begin = Math.Min(anchor, caret), end = Math.Max(anchor, caret);
            foreach (Row r in rows)
            {
                Rectangle box = new Rectangle(r.X, r.Y - offset, r.W, r.H);
                if (box.Bottom <= 0 || box.Top >= Height) continue;
                Color ink = field.Foreground(r.Japanese);
                if (r.Value.Length == 0)
                {
                    int d = Px(4);
                    var savedMode = g.SmoothingMode;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var brush = new SolidBrush(ink))
                        for (int j = 0; j < 3; j++)
                            g.FillEllipse(brush, box.X + j * Px(8), box.Y + (box.Height - d) / 2, d, d);
                    g.SmoothingMode = savedMode;
                    continue;
                }
                Font font = r.Japanese ? translation : body;
                TextRenderer.DrawText(g, r.Value, font, box.Location, ink, Format);
                if (begin < end && begin < r.End && end > r.Start)
                {
                    int x1 = TextX(g, r, begin), x2 = TextX(g, r, end);
                    Rectangle selected = Rectangle.FromLTRB(x1, box.Top, x2, box.Bottom);
                    var saved = g.Save();
                    g.SetClip(selected, CombineMode.Intersect);
                    g.FillRectangle(SystemBrushes.Highlight, selected);
                    TextRenderer.DrawText(g, r.Value, font, box.Location, SystemColors.HighlightText, Format);
                    g.Restore(saved);
                }
            }
            if (markLength > 0 && markTop - offset < Height && markTop + markLength > offset)
                DrawBar(g, new Rectangle(rightEdge - Px(2.5f), markTop - offset, Px(2.5f), markLength), 150);
            foreach(int old in oldMarks)
                if(old-offset<Height && old+Px(15)>offset)
                    DrawBar(g,new Rectangle(rightEdge-Px(2.5f),old-offset,Px(2.5f),Px(15)),120);
            if(maximum > 0 && !owner.HighContrast && Height > 10){
                if(offset > 0) {
                    if(fadeTop == null)fadeTop = source.ScrollEdge(Bounds,true);
                    g.DrawImageUnscaled(fadeTop,0,0);
                }
                if(offset < maximum) {
                    if(fadeBottom == null)fadeBottom = source.ScrollEdge(Bounds,false);
                    g.DrawImageUnscaled(fadeBottom,0,Height-fadeBottom.Height);
                }
            }
            if (maximum > 0) DrawBar(g, Thumb(), dragging ? 185 : 95);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -1, -1));
            base.OnPaint(e);
        }

        void DrawBar(Graphics g, Rectangle area, int alpha)
        {
            if (area.Height < 1 || area.Width < 1) return;
            Rectangle translated = area;
            translated.Offset(Location);
            Color ink = owner.Ink(translated, true);
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float x = area.X + area.Width * .5f, d = Math.Min(area.Width, area.Height) * .5f;
            using (var p = new Pen(Color.FromArgb(owner.HighContrast ? 255 : alpha, ink), d * 2))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                g.DrawLine(p, x, area.Y + d, x, area.Bottom - d);
            }
            g.SmoothingMode = old;
        }

        int Track { get { return Math.Max(1, Height - Px(16)); } }
        Rectangle Thumb()
        {
            int h = Math.Min(Track, Math.Max(Px(18), (int)(Track * (double)Height / (Height + maximum))));
            int y = Px(8) + (int)Math.Round((Track - h) * (double)offset / Math.Max(1, maximum));
            return new Rectangle(Width - Px(7), y, Px(3), h);
        }

        int TextX(Graphics g, Row r, int index)
        {
            if (index <= r.Start) return r.X;
            if (index >= r.End) return r.X + r.W;
            return r.X + Measure(g, r.Value.Substring(0, index - r.Start), r.Japanese ? translation : body).Width;
        }

        int Hit(Point point)
        {
            if (rows.Count == 0) return 0;
            int y = point.Y + offset;
            Row line = rows[0];
            foreach (Row row in rows)
            {
                line = row;
                if (row.Y + row.H + (row.Advance - row.H) / 2 >= y) break;
            }
            if (point.X <= line.X) return line.Start;
            if (point.X >= line.X + line.W) return line.End;
            using (var g = CreateGraphics())
            {
                int prev = line.Start, x = line.X;
                foreach (int boundary in StringInfo.ParseCombiningCharacters(line.Value))
                {
                    int at = line.Start + boundary;
                    int next = TextX(g, line, at);
                    if (point.X < (x + next) / 2) return prev;
                    x = next;
                    prev = at;
                }
                return point.X < (x + line.X + line.W) / 2 ? prev : line.End;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            EnsureLayout();
            if (maximum > 0 && e.X >= Width - Px(13))
            {
                Rectangle thumb = Thumb();
                if (e.Y < thumb.Top || e.Y >= thumb.Bottom)
                {
                    ScrollTo(offset + (e.Y < thumb.Top ? -1 : 1) * Math.Max(leading, Height - leading));
                    return;
                }
                dragging = true;
                grab = e.Y - thumb.Y;
            }
            else
            {
                selecting = true;
                caret = Hit(e.Location);
                if ((ModifierKeys & Keys.Shift) == 0) anchor = caret;
            }
            Capture = true;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            EnsureLayout();
            Cursor = dragging || (!selecting && maximum > 0 && e.X >= Width - Px(13))
                ? Cursors.Default : Cursors.IBeam;
            if (dragging)
                ScrollTo((int)Math.Round((e.Y - grab - Px(8)) * (double)maximum / Math.Max(1, Track - Thumb().Height)));
            else if (selecting)
            {
                if (e.Y < 0 || e.Y >= Height) ScrollTo(offset + (e.Y < 0 ? -leading : leading));
                int value = Hit(e.Location);
                if (caret != value) { caret = value; Invalidate(); }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && (dragging || selecting)) Capture = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) { dragging = selecting = false; Invalidate(); }
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            EnsureLayout();
            wheel += e.Delta;
            int lines = SystemInformation.MouseWheelScrollLines;
            int step = lines < 0 ? Math.Max(leading, Height - leading) : lines * leading;
            ScrollTo(offset - wheel / 120 * step);
            wheel %= 120;
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.PageUp: case Keys.PageDown:
                case Keys.Home: case Keys.End: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            EnsureLayout();
            int page = Math.Max(leading, Height - leading);
            switch (e.KeyData)
            {
                case Keys.Control | Keys.A: anchor = 0; caret = Text.Length; Invalidate(); break;
                case Keys.Control | Keys.C:
                    if (anchor != caret)
                    {
                        string selected = Text.Substring(Math.Min(anchor, caret), Math.Abs(caret - anchor));
                        try { Clipboard.SetText(selected, TextDataFormat.UnicodeText); }
                        catch (ExternalException) { /* Clipboard busy. Retain selection for retry. */ }
                    }
                    break;
                case Keys.Home: case Keys.Control | Keys.Home: ScrollTo(0); break;
                case Keys.End: case Keys.Control | Keys.End: ScrollTo(maximum); break;
                case Keys.PageUp: ScrollTo(offset - page); break;
                case Keys.PageDown: ScrollTo(offset + page); break;
                case Keys.Up: ScrollTo(offset - leading); break;
                case Keys.Down: ScrollTo(offset + leading); break;
                default: base.OnKeyDown(e); return;
            }
            e.SuppressKeyPress = true;
            base.OnKeyDown(e);
        }

        sealed class TranscriptAccess : ControlAccessibleObject
        {
            readonly ClearTranscript transcript;
            internal TranscriptAccess(ClearTranscript control) : base(control) { transcript = control; }
            public override string Value { get { return transcript.Text; } set { } }
            public override string Description
            {
                get { return transcript.pending ? "正在思考。" + base.Description : base.Description; }
            }
            public override AccessibleStates State { get { return base.State | AccessibleStates.ReadOnly; } }
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new TranscriptAccess(this);
        }

        void ReleaseEdges() {
            if(fadeTop != null)fadeTop.Dispose();
            if(fadeBottom != null)fadeBottom.Dispose();
            fadeTop = fadeBottom = null;
            lastSurface = null;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                field.Dispose();
                ReleaseEdges();
                if (body != null) body.Dispose();
                if (translation != null) translation.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

// Project source: design-system-v2/native/Glyph.cs. Kept in the existing launcher unit.
namespace Amadeus.ClearUI
{
    internal static class Glyph
    {
        internal static void Paint(Graphics g,string id,float x,float y,float k,Color ink) {
            var state=g.Save();
            g.TranslateTransform(x,y);g.ScaleTransform(k,k);
            using(var p=new Pen(ink,id=="send"?2f:1.65f))
            using(var fill=new SolidBrush(ink)) {
                p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                switch(id){
                    case "more":
                        for(int i=-1;i<=1;i++)g.FillEllipse(fill,i*5.8f-1.45f,-1.45f,2.9f,2.9f);
                        break;
                    case "prev":case "next":case "fold":
                        if(id=="prev")g.RotateTransform(180);
                        if(id=="fold")g.RotateTransform(90);
                        g.DrawLines(p,new[]{new Point(-2,-6),new Point(3,0),new Point(-2,6)});break;
                    case "prefs":
                        for(int i=-4;i<=4;i+=8) {
                            int a=i*3/4;
                            g.DrawLine(p,-8,i,a-2,i);g.DrawLine(p,a+2,i,8,i);
                            g.DrawEllipse(p,a-2.4f,i-2.4f,4.8f,4.8f);
                        }
                        break;
                    case "clear":
                        g.DrawLine(p,-7,-5,7,-5);
                        g.DrawLine(p,-2,-8,2,-8);
                        g.DrawLines(p,new[]{new Point(-5,-3),new Point(-4,7),new Point(4,7),new Point(5,-3)});
                        g.DrawLine(p,-1.6f,-1,-1.6f,4);g.DrawLine(p,1.6f,-1,1.6f,4);break;
                    case "history":
                        g.DrawArc(p,-7,-7,14,14,-160,300);
                        g.DrawLines(p,new[]{new Point(-8,-6),new Point(-7,-2),new Point(-3,-3)});
                        g.DrawLines(p,new[]{new Point(0,-4),new Point(0,0),new Point(3,2)});break;
                    case "mic":
                        using(var tube=GlassSurface.Rounded(new RectangleF(-3,-8,6,10),3))g.DrawPath(p,tube);
                        g.DrawArc(p,-6,-7,12,12,0,180);g.DrawLine(p,0,5,0,8);break;
                    case "send":
                        g.DrawLine(p,0,7,0,-7);
                        g.DrawLines(p,new[]{new Point(-6,-1),new Point(0,-7),new Point(6,-1)});break;
                    case "stop":
                        using(var stop=GlassSurface.Rounded(new RectangleF(-5,-5,10,10),2))g.FillPath(fill,stop);break;
                }
            }
            g.Restore(state);
        }
    }
}
