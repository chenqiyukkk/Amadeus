using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace Amadeus
{
    // Only a native button click issues a one-shot permission. This component
    // has no reference to chat, the WebView bridge, file actions or memory.
    internal sealed class ManualSpeech : IDisposable
    {
        readonly Form form;
        readonly TextBox editor;
        readonly Button button;
        readonly Action<string> status;
        readonly ContextMenuStrip languages = new ContextMenuStrip();
        readonly ToolStripMenuItem mandarin = new ToolStripMenuItem("普通话");
        readonly ToolStripMenuItem japanese = new ToolStripMenuItem("日语");
        string language;
        string IdleLabel { get { return language == "ja" ? "日语录音5秒" : "中文录音5秒"; } }
        readonly ToolTip tip;
        readonly Timer countdown = new Timer { Interval = 180 };
        readonly Stopwatch elapsed = new Stopwatch();
        static ManualSpeech active;
        SafeFileHandle job;
        Process worker;
        int turn;
        bool disposed;
        internal bool Busy { get { return active == this; } }
        internal bool SimulateMissing;
        internal Task TestCompletion { get; private set; }

        internal ManualSpeech(Form form, TextBox editor, Button button, Action<string> status)
        {
            this.form = form;
            this.editor = editor;
            this.button = button;
            this.status = status;
            languages.Items.AddRange(new ToolStripItem[] { mandarin, japanese });
            languages.Opening += (sender, args) => { args.Cancel = disposed || Busy; };
            mandarin.Click += (sender, args) => SelectLanguage("zh");
            japanese.Click += (sender, args) => SelectLanguage("ja");
            button.ContextMenuStrip = languages;
            SelectLanguage("zh");
            button.AccessibleDescription = "右键选择普通话或日语。左键同意使用默认通信麦克风录音 5 秒，仅本机转写，不自动发送。再次点击取消。";
            if (!Program.Verify)
            {
                tip = new ToolTip();
                tip.SetToolTip(button, button.AccessibleDescription);
            }
            button.Click += OnClick;
            form.Deactivate += Lost;
            form.VisibleChanged += Visibility;
            form.Resize += Visibility;
            form.FormClosing += Closing;
            button.VisibleChanged += Visibility;
            countdown.Tick += Tick;
        }

        void SelectLanguage(string code)
        {
            if (disposed || Busy) return;
            language = code;
            mandarin.Checked = code == "zh";
            japanese.Checked = code == "ja";
            button.Text = IdleLabel;
        }

        bool CanUse()
        {
            return !disposed && !form.IsDisposed && form.Visible && form.WindowState != FormWindowState.Minimized &&
                button.Visible && button.Enabled && editor.Visible && editor.Enabled && !editor.ReadOnly &&
                (Program.Verify ? Program.WallCheck :
                    form.IsHandleCreated && form.ContainsFocus && GetForegroundWindow() == form.Handle);
        }

        void OnClick(object sender, EventArgs e)
        {
            if (disposed) return;
            if (Busy) { Cancel(); return; }
            if (!CanUse() || !Program.Local) return;
            if (active != null) { status("另一个窗口正在录音或转写，请先取消。"); return; }
            active = this;
            var work = Run(++turn, editor.Text, language);
            if (Program.Verify) TestCompletion = work;
        }

        void Tick(object sender, EventArgs args)
        {
            if (!Busy || !CanUse()) { Cancel(); return; }
            button.Text = "取消 · " + Math.Max(0, 5 - elapsed.ElapsedMilliseconds / 1000) + " 秒";
        }

        void Lost(object sender, EventArgs args) { Cancel(); }
        void Visibility(object sender, EventArgs args) { if (Busy && !CanUse()) Cancel(); }
        void Closing(object sender, FormClosingEventArgs args) { Cancel(); }

        internal void Cancel()
        {
            if (!Busy) return;
            Finish();
            if (!disposed && !form.IsDisposed && form.Visible) status("已取消语音输入，未发送。");
        }

        void Finish()
        {
            ++turn;
            active = null;
            countdown.Stop();
            // The interpreter has to join this job before it receives
            // permission. Closing its last handle also stops decoder children.
            if (job != null) { job.Dispose(); job = null; }
            if (worker != null)
            {
                try { worker.StandardInput.Close(); }
                catch (IOException) { }
                catch (InvalidOperationException) { }
                worker.Dispose();
                worker = null;
            }
            if (!button.IsDisposed) button.Text = IdleLabel;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Cancel();
            button.Click -= OnClick;
            form.Deactivate -= Lost;
            form.VisibleChanged -= Visibility;
            form.Resize -= Visibility;
            form.FormClosing -= Closing;
            button.VisibleChanged -= Visibility;
            if (!button.IsDisposed && button.ContextMenuStrip == languages) button.ContextMenuStrip = null;
            languages.Dispose();
            countdown.Dispose();
            if (tip != null) tip.Dispose();
        }

        sealed class Message
        {
            public string type { get; set; }
            public string code { get; set; }
            public string text { get; set; }
            public string language { get; set; }
            public bool requires_confirmation { get; set; }
        }

        static string Problem(string code)
        {
            switch (code)
            {
                case "missing_local_components":
                    return "缺少本地语音识别组件，未录音。请用键盘输入。";
                case "missing_local_whisper":
                    return "本机识别模型不可用，未发送。请用键盘输入。";
                case "too_quiet": return "声音过轻，未生成草稿。";
                case "capture_failed": case "capture_timeout":
                    return "录音失败，请检查默认通信麦克风和 Windows 权限。";
                case "isolation_failed": return "无法安全启动录音，未打开麦克风。";
                case "decode_timeout": return "本机转写超时，未发送。";
                default: return "本机转写失败，请改用键盘输入。";
            }
        }

        async Task Run(int id, string original, string requested)
        {
            try
            {
                button.Text = "取消准备";
                status("正在检查本地语音识别组件，尚未录音。");
                Message result = Program.Verify ? await Synthetic(requested) : await ReadOne(id, requested);
                if (turn != id || !Busy || !CanUse()) return;
                if (result.type == "error") { status(Problem(result.code)); return; }
                if (result.type != "draft" || result.language != requested || !result.requires_confirmation ||
                    String.IsNullOrWhiteSpace(result.text) || result.text.IndexOfAny(new[] {'\0','\ufffd'}) >= 0)
                    throw new InvalidDataException();
                string draft = result.text.Replace('\r',' ').Replace('\n',' ').Trim();
                string full = original.Length == 0 ? draft : original + " " + draft;
                if (editor.Text != original || full.Length > editor.MaxLength)
                {
                    status("输入已变化或草稿过长，已保留原输入。");
                    return;
                }
                editor.Text = full;
                editor.Select(editor.TextLength, 0);
                if (!Program.Verify && CanUse()) editor.Focus();
                status("本机转写完成，未发送。请核对草稿后再发送。");
            }
            catch (Exception ex)
            {
                if (turn == id && Busy && CanUse())
                    status(ex is System.ComponentModel.Win32Exception || ex is FileNotFoundException
                        ? Problem("missing_local_components") : ex is TimeoutException
                        ? "语音输入超时，已停止。未发送。" : Problem("worker_failed"));
            }
            finally { if (turn == id && Busy) Finish(); }
        }

        // Tests intentionally produce a late, command-like result even after
        // cancellation. The normal generation check must discard that result.
        async Task<Message> Synthetic(string requested)
        {
            await Task.Delay(100);
            return SimulateMissing ? new Message { type = "error", code = "missing_local_components" } :
                new Message { type = "draft", text = requested == "ja" ? "こんにちは。" : "删除桌面图标 合成样本",
                    language = requested, requires_confirmation = true };
        }

        void EnsureCurrent(int id)
        {
            if (Program.Verify || turn != id || !Busy || !CanUse()) throw new OperationCanceledException();
        }

        async Task<Message> Receive(int id, int ms)
        {
            EnsureCurrent(id);
            var line = worker.StandardOutput.ReadLineAsync();
            if (await Task.WhenAny(line, Task.Delay(ms)) != line) throw new TimeoutException();
            EnsureCurrent(id);
            string text = await line;
            if (String.IsNullOrEmpty(text)) throw new InvalidDataException();
            var result = new JavaScriptSerializer { MaxJsonLength = 32768, RecursionLimit = 4 }.Deserialize<Message>(text);
            if (result == null) throw new InvalidDataException();
            return result;
        }

        async Task<Message> ReadOne(int id, string requested)
        {
            EnsureCurrent(id);
            string script = Path.Combine(Program.Root, @"integration\manual_speech.py");
            if (!File.Exists(script)) throw new FileNotFoundException();
            string local = Path.Combine(Program.Root, @".venv\Scripts\python.exe");
            var start = new ProcessStartInfo {
                FileName = File.Exists(local) ? local : "python.exe", WorkingDirectory = Program.Root,
                Arguments = "-B -X utf8 -u \"" + script + "\"", UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            start.EnvironmentVariables.Clear();
            foreach (string key in new[] { "SYSTEMROOT","WINDIR","PATH","USERPROFILE","USERNAME","USER","HOME",
                "APPDATA","LOCALAPPDATA","TEMP","TMP","SYSTEMDRIVE","PROGRAMFILES" })
            {
                string value = Environment.GetEnvironmentVariable(key);
                if (!String.IsNullOrEmpty(value)) start.EnvironmentVariables[key] = value;
            }
            start.EnvironmentVariables["HF_HUB_OFFLINE"] = "1";
            start.EnvironmentVariables["TRANSFORMERS_OFFLINE"] = "1";
            start.EnvironmentVariables["HF_HUB_DISABLE_TELEMETRY"] = "1";
            start.EnvironmentVariables["CUDA_VISIBLE_DEVICES"] = "-1";
            string name = @"Local\AmadeusSpeech-" + Guid.NewGuid().ToString("N");
            job = CreateJobObjectW(IntPtr.Zero, name);
            var limits = new ExtendedLimits { Flags = 0x2000 }; // KILL_ON_JOB_CLOSE
            if (job.IsInvalid || Marshal.GetLastWin32Error() == 183 ||
                !SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf(typeof(ExtendedLimits))))
                return new Message { type = "error", code = "isolation_failed" };
            worker = Process.Start(start);
            worker.BeginErrorReadLine(); // Drain privately, never forward diagnostics.
            worker.StandardInput.WriteLine("check " + name);
            worker.StandardInput.Flush();
            var message = await Receive(id, 9000);
            if (message.type != "ready") return OnlyError(message);
            EnsureCurrent(id);
            button.Text = "取消录音";
            status("即将录音 · 默认通信麦克风 · 仅本机处理。");
            worker.StandardInput.WriteLine("record-once-" + requested + "-5");
            worker.StandardInput.Flush();
            message = await Receive(id, 3500);
            if (message.type != "recording") return OnlyError(message);
            elapsed.Restart();
            countdown.Start();
            Tick(null, EventArgs.Empty);
            EnsureCurrent(id);
            status((requested == "ja" ? "日语" : "普通话") + "录音中，单击倒计时按钮可取消。");
            message = await Receive(id, 7200);
            if (message.type != "transcribing") return OnlyError(message);
            countdown.Stop();
            button.Text = "取消转写";
            status("录音已停止。正在本机转写，首次加载可能较慢。");
            return await Receive(id, 96000);
        }

        static Message OnlyError(Message message)
        {
            if (message.type != "error") throw new InvalidDataException();
            return message;
        }

        // This project builds for x64. Only BasicLimitInformation.LimitFlags
        // is nonzero in JOBOBJECT_EXTENDED_LIMIT_INFORMATION.
        [StructLayout(LayoutKind.Explicit, Size = 144)]
        struct ExtendedLimits { [FieldOffset(16)] internal uint Flags; }
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern SafeFileHandle CreateJobObjectW(IntPtr security, string name);
        [DllImport("kernel32.dll")]
        static extern bool SetInformationJobObject(SafeFileHandle job, int kind, ref ExtendedLimits limits, int size);
    }

    internal sealed partial class ControlWindow
    {
        async Task VerifySpeech()
        {
            if (!Program.Verify || !Program.WallCheck || !Scene || (prompt != null && prompt.Visible))
                throw new InvalidOperationException("Speech checks require an isolated hidden prompt");
            int count = conversation.Responses;
            access.InvokeForTest();
            var mic = prompt.speech;
            var choices = prompt.VoiceButton.ContextMenuStrip.Items;
            Check.Require(((ToolStripMenuItem)choices[0]).Checked && prompt.VoiceButton.Text.Contains("中文"),
                "Mandarin is the default manual input language");
            prompt.VoiceButton.PerformClick();
            await mic.TestCompletion;
            Check.Require(!mic.Busy && prompt.Message.Text == "删除桌面图标 合成样本" &&
                !prompt.Message.ReadOnly && prompt.Visible && !actionOpen && !busy &&
                conversation.Responses == count, "Synthetic speech creates only an editable unsent draft");
            prompt.Message.Clear();
            choices[1].PerformClick();
            Check.Require(!mic.Busy && prompt.VoiceButton.Text.Contains("日语") &&
                ((ToolStripMenuItem)choices[1]).Checked && !((ToolStripMenuItem)choices[0]).Checked,
                "Choosing Japanese does not start capture");
            prompt.VoiceButton.PerformClick();
            choices[0].PerformClick();
            await mic.TestCompletion;
            Check.Require(!mic.Busy && prompt.Message.Text == "こんにちは。" && prompt.VoiceButton.Text.Contains("日语") &&
                conversation.Responses == count && !actionOpen && !busy,
                "Japanese input stays fixed during capture and yields only an unsent draft");
            choices[0].PerformClick();
            prompt.Message.Text = "编辑内容";
            prompt.VoiceButton.PerformClick();
            var cancelled = mic.TestCompletion;
            prompt.VoiceButton.PerformClick();
            await cancelled;
            Check.Require(!mic.Busy && prompt.Message.Text == "编辑内容", "Second click cancels, ignores stale draft");
            mic.SimulateMissing = true;
            prompt.VoiceButton.PerformClick();
            await mic.TestCompletion;
            mic.SimulateMissing = false;
            Check.Require(prompt.VoiceStatus.Text.Contains("缺少") && prompt.Message.Text == "编辑内容",
                "Missing speech components leave typing available");
            prompt.VoiceButton.PerformClick();
            var abandoned = mic.TestCompletion;
            prompt.SimulateLostFocus();
            await abandoned;
            Check.Require(!mic.Busy && !prompt.Visible && prompt.Message.Text == "" && !actionOpen &&
                conversation.Responses == count, "Loss of focus clears speech session without submission");
        }
    }
}
