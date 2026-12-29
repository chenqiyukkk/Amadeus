using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus.Entry
{
    internal static class Dialogs
    {
        static readonly Color Ink = Color.FromArgb(28, 43, 69);
        static readonly Color Muted = Color.FromArgb(71, 92, 120);
        static readonly Color Blue = Color.FromArgb(27, 82, 196);
        static readonly Color Soft = Color.FromArgb(241, 246, 253);

        internal static void Notice(Problem issue)
        {
            MessageBox.Show(issue.Message, "Amadeus", MessageBoxButtons.OK,
                issue.Code == 3 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        internal static bool ContinueOffline(string warning)
        {
            return MessageBox.Show(warning + "\n\n本机对话和记忆可能不可用。仍要启动桌面吗？",
                "Amadeus · 本机对话", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        static Label Text(Form owner, string text, int x, int y, int w, int h, Color color,
            float size = 9.5f, FontStyle style = FontStyle.Regular)
        {
            var item = new Label {
                Text = text, ForeColor = color, UseMnemonic = false,
                Font = new Font("Microsoft YaHei UI", size, style),
                Bounds = new Rectangle(x,y,w,h), TextAlign = ContentAlignment.MiddleLeft
            };
            owner.Controls.Add(item);
            return item;
        }

        static Form Window(string title, int height)
        {
            var form = new Form {
                Text = "Amadeus", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false,
                StartPosition = FormStartPosition.CenterScreen, MinimizeBox = false, BackColor = Color.White,
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath),
                AutoScaleDimensions = new SizeF(96, 96), AutoScaleMode = AutoScaleMode.Dpi,
                ClientSize = new Size(456, height)
            };
            form.SuspendLayout();
            form.Controls.Add(new PictureBox { Image = form.Icon.ToBitmap(), Bounds = new Rectangle(24, 24, 32, 32) });
            Text(form, title, 68, 17, 365, 44, Ink, 13.5f, FontStyle.Bold);
            return form;
        }

        static Button ActionButton(Form form, string title, int x, DialogResult result, bool primary)
        {
            var b = new Button {
                Text = title, FlatStyle = FlatStyle.Flat, DialogResult = result,
                BackColor = primary ? Blue : Soft, ForeColor = primary ? Color.White : Ink,
                Bounds = new Rectangle(x, 297, 115, 36), Font = new Font("Microsoft YaHei UI", 9.5f)
            };
            b.FlatAppearance.BorderSize = 0;
            form.Controls.Add(b);
            return b;
        }

        internal static bool Inspect(Project project, bool busy)
        {
            using (var form = Window("启动检查与设置", 355)) {
                string[] keys = { "启动器", "桌面程序", "WebView2", "本机对话" };
                string[] values = {
                    "1.0.0   ·   Windows x64", project.UpdateNeeded ? "本地更新已就绪" : project.BuildId,
                    project.Runtime, project.Warning.Length == 0 ? "Python " + project.Python : "需要检查"
                };
                for (int i = 0; i < keys.Length; ++i) {
                    Text(form, keys[i], 23, 73+i*30, 106, 28, Muted);
                    Text(form, values[i], 132, 73+i*30, 310, 28, Ink);
                }
                Text(form, busy ? "已有实例正在运行或检查。请从托盘正常退出后再更新。" :
                    project.Warning.Length != 0 ? project.Warning : "启动后按 Win+D，点击桌面底栏的「设置」。",
                    24, 202, 412, 46, Blue);
                Text(form, "如需退出，请右键任务栏托盘图标，选择「退出 Amadeus」。",
                    24, 246, 412, 32, Muted, 9);
                form.CancelButton = ActionButton(form, "关闭", busy ? 318 : 193, DialogResult.Cancel, false);
                if (!busy) form.AcceptButton = ActionButton(form, project.UpdateNeeded ? "更新并启动" : "启动桌面",
                    318, DialogResult.OK, true);
                form.ResumeLayout(true);
                return form.ShowDialog() == DialogResult.OK;
            }
        }

        internal static void Progress(Action<Action<int,string>> work)
        {
            using (var form = Window("正在更新 Amadeus", 174)) {
                var status = Text(form, "检查本地文件", 22, 71, 410, 34, Muted);
                var bar = new ProgressBar { Bounds = new Rectangle(25, 118, 406, 10) };
                form.Controls.Add(bar);
                form.ControlBox = false;
                bool done = false;
                Exception error = null;
                form.FormClosing += (s,e) => { if (!done && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
                form.Shown += async delegate {
                    try {
                        await Task.Run(() => work((value, note) => form.Invoke((Action)delegate {
                            status.Text = note;
                            bar.Value = value;
                        })));
                        bar.Value = 100;
                    }
                    catch (Exception ex) { error = ex; }
                    finally { done = true; form.Close(); }
                };
                form.ResumeLayout(true);
                form.ShowDialog();
                if (error != null) throw error;
                if (!done) throw new Problem(6, "更新已中断，请重新打开 Amadeus。");
            }
        }
    }
}
