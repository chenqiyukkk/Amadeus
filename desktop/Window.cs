using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed class Surface : Form
    {
        internal Surface(Rectangle bounds)
        {
            Text = "Amadeus · 显示层";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            BackColor = Color.FromArgb(16, 20, 30);
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get {
                var cp=base.CreateParams;
                if(Program.Native)cp.ExStyle=(cp.ExStyle & ~0x40000) | 0x08000080;
                return cp;
            }
        }
    }

    internal sealed partial class ControlWindow : Form
    {
        internal readonly Button Pause = new Button(), Send = new Button();
        readonly Button monitor = new Button(), wallpaper = new Button(), more = new Button(), mode = new Button();
        readonly Button memoryButton = new Button(), interrupt = new Button();
        internal readonly Button voiceButton = new Button();
        internal ManualSpeech speech;
        internal readonly TextBox Input = new TextBox();
        internal readonly TextBox Caption = new TextBox();
        readonly Label status = new Label(), backdrop = new Label(), cue = new Label();
        readonly Panel display = new Panel(), composer = new Panel();
        readonly Color ink = Color.FromArgb(16, 20, 30), paper = Color.FromArgb(240, 242, 247);
        readonly Color secondary = Color.FromArgb(171, 184, 203), gold = Color.FromArgb(255, 202, 131);
        readonly Color control = Color.FromArgb(37, 44, 59);
        Screen selected;
        bool service;
        Size previous;
        float scale = 1f;

        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);

        internal static Screen Smallest()
        {
            return Screen.AllScreens.OrderBy(s => (long)s.Bounds.Width * s.Bounds.Height).First();
        }

        internal static string Description(Screen screen)
        {
            return "屏幕 " + screen.DeviceName.Replace(@"\\.\DISPLAY", "") + "   " +
                   screen.Bounds.Width + " × " + screen.Bounds.Height;
        }

        void StyleButton(Button button, string text, bool primary = false)
        {
            button.Text = text;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.BackColor = primary ? gold : control;
            button.ForeColor = primary ? ink : paper;
            button.UseVisualStyleBackColor = false;
            button.Cursor = Cursors.Hand;
            button.UseMnemonic = false;
            Controls.Add(button);
        }

        internal ControlWindow()
        {
            Text = "Amadeus";
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = !Program.Verify && !Program.Native;
            BackColor = ink;
            ForeColor = paper;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            DoubleBuffered = true;
            selected = Program.Verify ? Smallest() : Login.RequestedScreen(Program.Args) ?? Smallest();
            Controls.Add(display);
            display.Controls.Add(backdrop);
            backdrop.Dock = DockStyle.Fill;
            backdrop.TextAlign = ContentAlignment.MiddleCenter;
            backdrop.ForeColor = secondary;
            backdrop.Text = "正在载入本机画面…";
            Controls.Add(status);
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.ForeColor = gold;

            Caption.Multiline = true;
            Caption.ReadOnly = true;
            Caption.TabStop = false;
            Caption.TextChanged += (s, e) => FitCaption();
            Caption.SizeChanged += (s, e) => FitCaption();
            Caption.BorderStyle = BorderStyle.None;
            Caption.BackColor = ink;
            Caption.ForeColor = paper;
            Caption.AccessibleName = "回复字幕";
            Caption.Text = "输入「你好」「举手」或「点头」，试试动作反馈。";
            Controls.Add(Caption);
            composer.BackColor = control;
            Controls.Add(composer);
            Input.TabIndex = 0;
            Input.AccessibleName = "输入消息，按回车发送";
            Input.BorderStyle = BorderStyle.None;
            Input.MaxLength = 1000;
            Input.BackColor = control;
            Input.ForeColor = paper;
            composer.Controls.Add(Input);
            StyleButton(Send, "发送", true);
            StyleButton(voiceButton, "录音 5 秒");
            voiceButton.Visible = Program.Local;
            if (Program.Local) speech = new ManualSpeech(this,Input,voiceButton,value=>Caption.Text=value);
            StyleButton(mode, "离线演示 ▾");
            StyleButton(memoryButton, "记忆 · 关 ▾");
            memoryButton.Visible = Program.Local;
            StyleButton(interrupt, "打断");
            interrupt.Visible = false;
            interrupt.Click += async (s, e) => await InterruptTurn();
            memoryButton.Click += (s, e) => MemoryMenu();
            StyleButton(monitor, Description(selected) + "  ▾");
            StyleButton(Pause, "暂停");
            StyleButton(wallpaper, "桌面模式");
            StyleButton(more, "选项 ▾");
            AcceptButton = Send;
            monitor.Click += (s, e) => ChooseScreen();
            more.Click += (s, e) => Options();
            mode.Click += (s, e) => { if (Program.Local) LocalMenu(); else SelectService(); };
            KeyPreview = true;
            KeyDown += async (s, e) => {
                if (previewWall && e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    if (!switching) await ReturnToWindow("已返回调试窗口。");
                    return;
                }
                if (e.KeyCode == Keys.Escape && actionOpen)
                {
                    e.SuppressKeyPress = true;
                    CloseAction();
                    return;
                }
                if (e.KeyCode == Keys.Escape && interrupt.Visible)
                {
                    e.SuppressKeyPress = true;
                    await InterruptTurn();
                }
            };
            Pause.Click += (s, e) => { manual = !manual; RefreshState(); };
            wallpaper.Click += async (s, e) => {
                if (surface != null) await ReturnToWindow("已返回普通窗口。");
                else
                {
                    Screen target = selected;
                    string identity = Login.Target(target);
                    if (!Program.Verify && Confirm("将在 " + Description(target) + " 的桌面图标下方显示画面。\n" +
                    "将收起控制窗口。在 Amadeus 托盘图标上右键可返回调试窗口或退出。\n若有其他壁纸程序运行将停止切换。\n\n现在启用桌面模式吗？"))
                        await AttachDesktop(target, identity);
                }
            };
            Send.Click += async (s, e) => await Submit();
            cue.Text = "输入消息，按回车发送";
            cue.ForeColor = secondary;
            cue.BackColor = control;
            cue.TextAlign = ContentAlignment.MiddleLeft;
            cue.Cursor = Cursors.IBeam;
            Controls.Add(cue);
            cue.BringToFront();
            cue.Click += (s, e) => Input.Focus();
            Input.GotFocus += (s, e) => cue.Visible = false;
            Input.LostFocus += (s, e) => cue.Visible = !Scene && !actionOpen && Input.TextLength == 0;
            Input.TextChanged += (s, e) => {
                cue.Visible = !Scene && !Input.Focused && Input.TextLength == 0;
                if (!busy)
                {
                    current = new State(String.IsNullOrWhiteSpace(Input.Text) ? "idle" : "listening");
                    RefreshState();
                }
            };

            BuildActions();
            Resize += (s, e) => {
                if (restoreSize && WindowState == FormWindowState.Normal)
                {
                    restoreSize = false;
                    SizeToFit(previous);
                }
                Arrange();
                if (started && !switching) RefreshState();
            };
            if (!Program.Native) Shown += async (s, e) => await StartAsync();
            FormClosing += (s, e) => Shutdown();
            // The native controller owns a message pump, not a visible form.
            // In particular, never update Form.MinimumSize after creating its
            // HWND. WinForms can apply a non-passive SetWindowPos while hidden.
            if(!Program.Native)MoveToScreen();
            if (Program.Preview) PreparePreview();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams {
            get {
                var cp=base.CreateParams;
                if(Program.Native) {
                    cp.ExStyle=(cp.ExStyle & ~0x40000) | 0x08000080;
                    cp.Style &= ~0x10000000;
                }
                return cp;
            }
        }

        void FitCaption()
        {
            if (Caption.Width < 10 || Caption.Height < 10) return;
            int needed = TextRenderer.MeasureText(Caption.Text, Caption.Font, new Size(Caption.Width, 0),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height;
            var scroll = needed > Caption.Height ? ScrollBars.Vertical : ScrollBars.None;
            if (Caption.ScrollBars != scroll) Caption.ScrollBars = scroll;
        }

        int Px(int value) { return (int)Math.Round(scale * value); }

        void MoveToScreen()
        {
            var work = selected.WorkingArea;
            if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
            Location = Program.Verify ? new Point(SystemInformation.VirtualScreen.Left - 4000, 0)
                : new Point(work.Left + 8, work.Top + 8);
            scale = Math.Max(1f, GetDpiForWindow(Handle) / 96f);
            SizeToFit(surface != null ? new Size(Px(500), Px(222)) : new Size(Px(500), Px(590)));
        }

        void SizeToFit(Size size)
        {
            var work = selected.WorkingArea;
            MinimumSize = new Size(Px(440), Px(surface == null ? 385 : 246));
            ClientSize = size;
            Size = new Size(Math.Min(Width, work.Width), Math.Min(Height, work.Height));
            if (!Program.Verify)
                Location = new Point(work.Left + Math.Max(0, (work.Width - Width) / 2),
                                     work.Top + Math.Max(0, (work.Height - Height) / 2));
            Arrange();
        }

        void Arrange()
        {
            if (WindowState == FormWindowState.Minimized || ClientSize.Width <= 0) return;
            if (previewWall) { display.Bounds = ClientRectangle; return; }
            int w = ClientSize.Width, h = ClientSize.Height, m = Px(14), gap = Px(7);
            int x = w - m, top = Px(11), row = Px(32);
            foreach (var b in new[] { more, wallpaper, Pause })
            {
                int bw = Px(b == wallpaper ? 88 : b == Pause ? 62 : 72);
                b.SetBounds(x - bw, top, bw, row);
                x -= bw + gap;
            }
            monitor.SetBounds(m, top, Math.Max(0, x - m), row);
            int bottom = h - Px(54);
            ArrangeComposer();
            int y = surface == null ? h - Px(160) : Px(55);
            display.SetBounds(0, Px(54), w, Math.Max(0, y - Px(60)));
            status.SetBounds(m, y, Math.Max(0, w - 2 * m - Px(Program.Local ? 220 : 120)), Px(30));
            mode.SetBounds(w - m - Px(114), y, Px(114), Px(30));
            memoryButton.SetBounds(mode.Left - Px(101), y, Px(94), Px(30));
            Caption.SetBounds(m, y + Px(37), Math.Max(0, w - 2 * m), Math.Max(0, bottom - y - Px(42)));
            ArrangeActions();
        }

        void ArrangeComposer()
        {
            if (WindowState == FormWindowState.Minimized) return;
            int m = Px(14), gap = Px(7), bottom = ClientSize.Height - Px(54);
            Send.SetBounds(ClientSize.Width - m - Px(80), bottom, Px(80), Px(40));
            interrupt.SetBounds(Send.Left - gap - Px(62), bottom, Px(62), Px(40));
            voiceButton.Visible = Program.Local && !Scene && !actionOpen && !interrupt.Visible;
            voiceButton.SetBounds(Send.Left-gap-Px(96),bottom,Px(96),Px(40));
            int right=interrupt.Visible ? interrupt.Left : voiceButton.Visible ? voiceButton.Left : Send.Left;
            composer.SetBounds(m, bottom, Math.Max(0,right-gap-m), Px(40));
            cue.Bounds = composer.Bounds;
            cue.Padding = new Padding(Px(9), 0, 0, 0);
            Input.SetBounds(Px(11), (composer.Height - Input.PreferredHeight) / 2,
                Math.Max(0, composer.Width - Px(22)), Input.PreferredHeight);
        }

        bool Confirm(string prompt)
        {
            return !Program.Verify && MessageBox.Show(this, prompt, "Amadeus",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        void MenuAt(Button b, Action<ContextMenuStrip> build)
        {
            var menu = new ContextMenuStrip();
            build(menu);
            menu.Closed += (sender, e) => BeginInvoke((Action)menu.Dispose);
            menu.Show(b, new Point(0, b.Height));
        }

        void ChooseScreen()
        {
            MenuAt(monitor, menu => {
                foreach (var screen in Screen.AllScreens)
                {
                    var target = screen;
                    var item = new ToolStripMenuItem(Description(target) + (screen.Primary ? "   主屏" : ""));
                    item.Checked = selected.DeviceName == screen.DeviceName;
                    item.Click += (s, e) => SelectScreen(target);
                    menu.Items.Add(item);
                }
            });
        }

        void SelectScreen(Screen target)
        {
            selected = target;
            monitor.Text = Description(selected) + "  ▾";
            MoveToScreen();
        }

        void SelectService()
        {
            MenuAt(mode, menu => {
                menu.Items.Add("离线演示", null, (s, e) => {
                    service = false;
                    mode.Text = "离线演示 ▾";
                    Caption.Text = "离线演示开启，消息仅在当前窗口处理。";
                });
                menu.Items.Add("本机服务  ·  127.0.0.1", null, (s, e) => {
                    if (!Confirm("消息将交给本机 18765 端口的对话服务。\n服务可能保存对话或使用已配置的云端 API。\n\n本次运行切换到本机服务吗？")) return;
                    service = true;
                    mode.Text = "本机服务 ▾";
                    Caption.Text = "发送时连接本机服务。连接失败会提示并使用离线演示。";
                });
            });
        }

        void Options()
        {
            MenuAt(more, menu => {
                if (Program.Local)
                    menu.Items.Add("壁纸预览", null, async (s, e) => await EnterPreview()).Enabled =
                        !busy && !Scene && Player != null && Player.Ready;
                if (Program.Local)
                {
                    foreach (string phrase in new[] { "桌面助手", "演示拾取", "演示冲突", "撤销整理", "操作记录" })
                    {
                        string command = phrase;
                        menu.Items.Add(command, null, (s, e) => OpenAction(SystemRequest.Parse(command))).Enabled =
                            !busy && surface == null && !manual && (command != "撤销整理" || organization.CanUndo);
                    }
                    menu.Items.Add(new ToolStripSeparator());
                }
                menu.Items.Add("重新载入画面", null, async (s, e) => await Reload());
                menu.Items.Add(new ToolStripSeparator());
                try
                {
                    var entry = Login.Read();
                    var normal = new ToolStripMenuItem("登录时打开普通窗口") { Checked = entry == Login.Command("--login") };
                    normal.Click += (s, e) => ChangeLogin("--login");
                    menu.Items.Add(normal);
                    var target = Login.Target(selected);
                    var desk = new ToolStripMenuItem("登录时启用桌面模式 · 当前所选屏") {
                        Checked = target != null && entry != null && Login.Owns(entry) && entry.EndsWith(target),
                        Enabled = surface != null && target != null
                    };
                    desk.Click += (s, e) => ChangeLogin(target);
                    menu.Items.Add(desk);
                    menu.Items.Add("关闭登录自启", null, (s, e) => ChangeLogin("")).Enabled = entry != null;
                }
                catch (Exception) { menu.Items.Add("无法读取登录设置").Enabled = false; }
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("退出 Amadeus", null, (s, e) => Close());
            });
        }

        void ChangeLogin(string option)
        {
            if (Program.Verify) return;
            try
            {
                string command = option == "" ? null : Login.Command(option);
                string label = option == "" ? "关闭登录自启" : option == "--login" ?
                    "登录后自动打开普通窗口" : "登录后在 " + Description(selected) + " 自动启用桌面模式";
                if (!Confirm("确定要" + label + "吗？\n只会修改当前用户的 Amadeus 启动项。")) return;
                if (option.StartsWith("--login-desktop=") && (surface == null || option != Login.Target(selected)))
                {
                    Caption.Text = "屏幕状态已变，未修改启动项。";
                    return;
                }
                Login.Change(command);
                Caption.Text = "已设置为「" + label + "」。可在选项中修改。";
            }
            catch (InvalidOperationException ex) { Caption.Text = ex.Message; }
            catch (Exception) { Caption.Text = "无法修改启动项，请检查当前用户权限。"; }
        }
    }
}
