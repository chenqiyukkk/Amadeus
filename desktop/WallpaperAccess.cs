using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amadeus
{
    // The owner creates this only when entering the desktop or detached
    // preview, and disposes it on the same UI thread when leaving that mode.
    internal sealed class WallpaperAccess : IDisposable
    {
        readonly bool testOnly;
        Action summon;
        Action<string> portraitChanged;
        internal string Portrait { get; private set; }
        Shortcut shortcut;
        NotifyIcon tray;
        ContextMenuStrip menu;
        Icon icon;
        bool disposed;

        internal bool HotKeyAvailable { get { return !disposed && shortcut != null && shortcut.Registered; } }

        internal WallpaperAccess(Action summon, Action interrupt, Action pause, Func<bool> paused,
            Action restore, Action exit, bool testOnly, Action<string> portraitChanged = null,
            Func<bool> showOrbit = null, Action toggleOrbit = null, Action chooseOrbit = null,
            Func<ToolStripMenuItem> voiceMenu = null, Action<ContextMenuStrip> nativeMenu = null)
        {
            if (summon == null) throw new ArgumentNullException("summon");
            this.summon = summon;
            this.portraitChanged = portraitChanged;
            Portrait = "front";
            this.testOnly = testOnly;
            if (testOnly) return; // No native handles, artwork, registration or event subscriptions.

            try
            {
                shortcut = new Shortcut();
                shortcut.TryRegister(Summon);

                menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
                var input = new ToolStripMenuItem("输入消息", null, (s, e) => Summon());
                if (HotKeyAvailable) input.ShortcutKeyDisplayString = "Alt+Shift+A";
                menu.Items.Add(input);
                if(Program.Native && !Program.NativeTest) {
                    string help=NativeInvite.Elevated
                        ?"当前为管理员权限，Windows 无法接收普通资源管理器的拖放。请先退出 Amadeus，再从资源管理器普通双击启动。"
                        :"请保持人物上半身可见，退出环绕模式并收起聊天。将一个本地文件或应用快捷方式拖到人物胸前，看到提示后松开。只有选定操作后才会执行。";
                    menu.Items.Add(NativeInvite.Elevated?"拖放不可用 · 管理员模式":"如何拖放文件？",null,
                        (s,e)=>{if(!disposed)MessageBox.Show(help,"Amadeus · 拖放文件",MessageBoxButtons.OK,MessageBoxIcon.Information);});
                }
                menu.Items.Add("打断", null, (s, e) => { if (!disposed) interrupt(); });
                var toggle = menu.Items.Add("暂停", null, (s, e) => { if (!disposed) pause(); });
                var pose = new ToolStripMenuItem("二维立绘");
                var front = new ToolStripMenuItem("正面 · 半身", null, (s,e) => SelectPortrait("front"));
                var folded = new ToolStripMenuItem("抱臂 · 半身", null, (s,e) => SelectPortrait("folded"));
                var full = new ToolStripMenuItem("全身 · 居中", null, (s,e) => SelectPortrait("full"));
                pose.DropDownItems.AddRange(new ToolStripItem[]{front, folded, full});
                menu.Items.Add(pose);
                if (voiceMenu!=null) menu.Items.Add(voiceMenu());
                if (showOrbit!=null) {
                    var ring=new ToolStripMenuItem("环绕图标",null,(s,e)=>{if(!disposed) toggleOrbit();});
                    menu.Items.Add(ring);
                    menu.Items.Add("选择环绕图标…",null,(s,e)=>{if(!disposed) chooseOrbit();});
                    menu.Opening += (s,e)=>{if(!disposed) ring.Checked=showOrbit();};
                }
                menu.Opening += (s, e) => {
                    if (disposed) { e.Cancel = true; return; }
                    toggle.Text = paused() ? "恢复" : "暂停";
                    front.Checked = Portrait=="front";
                    folded.Checked = Portrait=="folded";
                    full.Checked = Portrait=="full";
                };
                menu.Items.Add(new ToolStripSeparator());
                if (nativeMenu != null) nativeMenu(menu);
                else menu.Items.Add("返回调试窗口", null, (s, e) => { if (!disposed) restore(); });
                menu.Items.Add("退出 Amadeus", null, (s, e) => { if (!disposed) exit(); });

                menu.RenderMode=ToolStripRenderMode.System;
                icon = DrawIcon();
                tray = new NotifyIcon {
                    Icon = icon, ContextMenuStrip = menu,
                    Text = HotKeyAvailable ? "Amadeus · 点击输入消息  Alt+Shift+A" : "Amadeus · 点击输入消息（快捷键不可用）"
                };
                tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Summon(); };
                tray.Visible = true;
                if(Program.Native && !Program.NativeTest && NativeInvite.Elevated)
                    Notice("管理员模式无法接收文件拖放，请退出后从资源管理器普通双击启动。");
                Application.ThreadExit += OnThreadExit;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal IntPtr MenuHandle {get{return menu==null||menu.IsDisposed||!menu.IsHandleCreated?IntPtr.Zero:menu.Handle;}}
        readonly System.Collections.Generic.Dictionary<string,int> notices=new System.Collections.Generic.Dictionary<string,int>();
        void Summon()
        {
            if (!disposed) summon();
        }

        internal void Notice(string message)
        {
            if(disposed || tray==null || String.IsNullOrEmpty(message))return;
            int now=Environment.TickCount, last;
            if(notices.TryGetValue(message,out last) && unchecked((uint)(now-last))<60000)return;
            if(notices.Count>=64)notices.Clear();
            notices[message]=now;
            tray.ShowBalloonTip(6500, "Amadeus · 桌面壁纸", message, ToolTipIcon.Info);
        }

        internal void InvokeForTest()
        {
            if (testOnly) Summon();
        }



        internal void SelectPortrait(string name)
        {
            if (disposed || (name!="front" && name!="folded" && name!="full")) return;
            Portrait=name;
            if (portraitChanged!=null) portraitChanged(name);
        }

        void OnThreadExit(object sender, EventArgs e) { Dispose(); }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            summon = null;
            portraitChanged = null;
            if (testOnly) return;
            Application.ThreadExit -= OnThreadExit;

            if (shortcut != null) shortcut.Dispose();
            if (tray != null)
            {
                tray.Visible = false;
                tray.ContextMenuStrip = null;
                tray.Dispose();
            }
            if (menu != null) menu.Dispose();
            if (icon != null) icon.Dispose();
        }

        static Icon DrawIcon()
        {
            using (var bitmap = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bitmap))
            using (var navy = new SolidBrush(Color.FromArgb(23, 28, 43)))
            using (var gold = new Pen(Color.FromArgb(255, 202, 131), 3.6f))
            using (var mint = new SolidBrush(Color.FromArgb(131, 222, 216)))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillEllipse(navy, 0, 0, 31, 31);
                gold.LineJoin = LineJoin.Round;
                gold.StartCap = gold.EndCap = LineCap.Round;
                g.DrawLines(gold, new[] { new Point(7, 24), new Point(15, 7), new Point(23, 24) });
                g.DrawLine(gold, 10, 18, 20, 18);
                g.FillEllipse(mint, 22, 3, 8, 8);
                IntPtr handle = bitmap.GetHicon();
                try { return (Icon)Icon.FromHandle(handle).Clone(); }
                finally { DestroyIcon(handle); }
            }
        }

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

        sealed class Shortcut : NativeWindow, IDisposable
        {
            const int Id = 0x414D, HotKeyMessage = 0x0312;
            const uint Modifiers = 0x0001 | 0x0004 | 0x4000; // Alt + Shift, no auto-repeat
            Action invoke;
            internal bool Registered { get; private set; }

            internal void TryRegister(Action action, Keys key=Keys.A)
            {
                // A private message-only window keeps the registration
                // independent of any WebView or Form handle recreation.
                CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
                if (RegisterHotKey(Handle, Id, Modifiers, (uint)key))
                {
                    invoke = action;
                    Registered = true;
                }
                else DestroyHandle(); // No retries, alternate binding or global hooks.
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == HotKeyMessage && m.WParam == new IntPtr(Id))
                {
                    if (Registered) invoke();
                    return;
                }
                base.WndProc(ref m);
            }

            public void Dispose()
            {
                if (Registered)
                {
                    Registered = false;
                    invoke = null;
                    if (Handle != IntPtr.Zero) UnregisterHotKey(Handle, Id);
                }
                if (Handle != IntPtr.Zero) DestroyHandle();
            }

            [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
            [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
        }
    }
}
