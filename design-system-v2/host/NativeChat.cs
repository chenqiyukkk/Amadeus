using System;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Amadeus.ClearUI;

namespace Amadeus
{
    // Replace ONLY NativeChat. The original ChatBook, QuickPrompt.DraftBox,
    // ManualSpeech and ControlWindow remain in the desktop assembly.
    internal sealed class NativeChat : Form
    {
        internal readonly QuickPrompt.DraftBox Draft = new QuickPrompt.DraftBox();
        internal readonly Button SendButton, Source, Back, Forward, Clear, Retry, Shelf, Voice;
        internal readonly Label Status;
        internal readonly ClearTranscript Body;
        readonly ClearChat view;
        readonly ChatBook book;
        readonly ManualSpeech capture;
        readonly Action dismiss;
        string mode = "", cause = "", audio = "", voiceNote = "", voiceIssue = "";
        bool info, hiding, locked, stopping, placing;
        int index = -1, revision;
        float ratio;
        Rectangle card;
        GlassStyle style;

        internal bool Expanded { get; private set; }
        internal int DraftVersion { get; private set; }
        internal bool ShowingInfo { get { return info; } }
        internal int Index { get { return index; } }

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
            Clear.Text = "清空回看";
            Retry.Text = "重连本机";
            Shelf.Text = "设置";
            view.Fold.Click += (s, e) => Conceal();
            Shelf.Click += (s, e) => shelf();
            Source.Click += (s, e) => { info = !info; Render(); };
            Back.Click += (s, e) => { if (index > 0) { --index; Render(); } };
            Forward.Click += (s, e) => { if (index + 1 < book.Items.Count) { ++index; Render(); } };
            Clear.Click += (s, e) => {
                if (locked || book.Pending) return;
                book.Items.Clear();
                Latest();
            };
            Retry.Click += (s, e) => retry();
            Draft.TextChanged += (s, e) => { ++DraftVersion; SyncButtons(); };
            // The host owns the real native button, its language menu and its
            // authorization lifecycle. No second recording click handler.
            capture = new ManualSpeech(this, Draft, Voice, text => { voiceNote = text; SyncButtons(); });
            SendButton.Click += (s, e) => {
                if (Draft.Composing) return;
                if (book.Pending || stopping) { stop(); return; }
                if (locked || String.IsNullOrWhiteSpace(Draft.Text)) return;
                if (Regex.IsMatch(Draft.Text, @"(?i)\bsk-[a-z0-9_-]{12,}")) {
                    capture.Cancel();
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
            Deactivate += (s, e) => { capture.Cancel(); if (!hiding) dismiss(); };
            FormClosing += (s, e) => {
                if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Conceal(); }
            };
        }

        protected override bool ShowWithoutActivation { get { return true; } }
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
            int h = Math.Min(P(304), work.Height - P(20));
            if (w < P(370) || h < P(238)) throw new InvalidOperationException("工作区过小");
            int x = actor.Right + P(14);
            if (x + w > work.Right - P(12)) x = actor.Left - P(14) - w;
            x = Math.Max(work.Left + P(10), Math.Min(x, work.Right - w - P(10)));
            return new Rectangle(x, work.Top + (work.Height - h) / 2, w, h);
        }

        void RefreshScene(bool force)
        {
            if (placing || ratio <= 0 || view == null || view.IsDisposed || Disposing || IsDisposed) return;
            GlassStyle next = SystemInformation.HighContrast ? GlassStyle.Contrast : GlassStyle.Clear;
            if (!force && revision == DesktopGlass.Revision && style == next && card == Bounds) return;
            placing = true;
            try {
                // Snapshot is a borrowed pair (screen rectangle, bitmap). Read
                // both on the owning UI thread. SetScene makes a local crop.
                var scene = DesktopGlass.ClearScene;
                bool available = scene.Value != null && scene.Key.Contains(Bounds);
                // DesktopGlass.Sample has already blurred its own canvases.
                // For a future unblurred local texture pass preblurred: false.
                view.SetScene(available ? scene.Value : null, available ? scene.Key : Bounds,
                              Bounds, ratio, DesktopGlass.Revision, next, preblurred: true);
                Region = view.Region == null ? null : view.Region.Clone();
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
                if (WindowState == FormWindowState.Minimized) {
                    if (Visible) Hide();
                    WindowState = FormWindowState.Normal;
                }
                Bounds = box;
                view.Bounds = ClientRectangle;
            } finally { placing = false; }
            RefreshScene(true);
            if (opening) { index = book.Items.Count - 1; info = false; }
            if (explain) info = true;
            Render();
            Expanded = true;
            if (!Visible) Show();
            if (explicitInput && !Program.NativeTest && !explain) { Activate(); Draft.Focus(); }
        }

        internal void Park()
        {
            if (!Visible || hiding) return;
            hiding = true;
            try { capture.Cancel(); Hide(); dismiss(); }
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
            if (!QuickPrompt.CancelsDraft(key, Draft.Composing))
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

        internal void State(string source, string detail, string sound, bool busy, bool playing, string failure)
        {
            if (source == mode && detail == cause && sound == audio && busy == locked &&
                playing == stopping && failure == voiceIssue) return;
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
            Clear.Enabled = index >= 0 && !locked && !book.Pending;
            if (info) {
                view.Present(null, cause + "\r\n\r\n" + audio + "。在设置 → 人物与语音中更换。",
                             null, "连接与声音", false, true);
            } else if (index < 0 || index >= book.Items.Count) {
                view.Present(null, "你好，今天想聊些什么？\r\n\r\n试试「挥挥手」或「こんにちは」。切换应用后，对话会留在桌面。",
                             null, "本次对话", false, false);
            } else {
                var t = book.Items[index];
                string meta = (index + 1) + " / " + book.Items.Count + "     " + t.Time + "   ·   " + t.Source;
                view.Present(t.Question, t.Answer, t.Japanese, meta, t.Answer == null, false);
            }
            SyncButtons();
        }

        void SyncButtons()
        {
            bool pending = book.Pending;
            Voice.Enabled = Shelf.Enabled = !locked && !pending;
            SendButton.Text = pending ? "取消" : stopping ? "打断" : "发送";
            SendButton.AccessibleName = SendButton.Text;
            SendButton.Enabled = pending || stopping || (!locked && !String.IsNullOrWhiteSpace(Draft.Text));
            Status.Text = pending ? "正在思考…   可随时取消" :
                locked && stopping ? "正在准备语音…   可打断" : locked ? "正在处理…" :
                !String.IsNullOrEmpty(voiceNote) ? voiceNote :
                !String.IsNullOrEmpty(voiceIssue) ? voiceIssue :
                audio + "   ·   " + (info ? "点上方返回对话" : "回看仅保留本次最近 32 条");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && capture != null) capture.Dispose();
            base.Dispose(disposing);
        }
    }
}
