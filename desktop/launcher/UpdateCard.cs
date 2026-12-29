using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Amadeus.Launcher
{
    // Only shown on a slow interactive cold start. It never takes focus, and closing
    // the card dismisses just the notice. The caller always waits for the build result.
    internal sealed class UpdateCard : Form
    {
        readonly Timer poll = new Timer { Interval = 120 };
        readonly Icon mark;

        internal static void Wait(Process child)
        {
            if (child.HasExited) return;
            Application.EnableVisualStyles();
            using (var card = new UpdateCard(child)) Application.Run(card);
        }

        UpdateCard(Process child)
        {
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            Text = "Amadeus";
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(247, 250, 255);
            ClientSize = new Size(316, 84);
            mark = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Controls.Add(new ProgressBar { Dock = DockStyle.Bottom, Height = 3, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 24 });
            poll.Tick += delegate { if (child.HasExited) Close(); };
            poll.Start();
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000080; return cp; }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(area.Left + Math.Max(0, (area.Width - Width) / 2),
                area.Top + Math.Max(0, (area.Height - Height) / 2));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            float scale = ClientSize.Width / 316f;
            if (mark != null) g.DrawIcon(mark, Rectangle.Round(new RectangleF(17 * scale, 17 * scale, 46 * scale, 46 * scale)));
            using (var title = new Font("Segoe UI", 17 * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var body = new Font("Microsoft YaHei UI", 13 * scale, FontStyle.Regular, GraphicsUnit.Pixel)) {
                TextRenderer.DrawText(g, "Amadeus", title, new Point((int)(75 * scale), (int)(15 * scale)), Color.FromArgb(20, 48, 81));
                TextRenderer.DrawText(g, "正在准备桌面组件，请稍候…", body, new Point((int)(75 * scale), (int)(43 * scale)), Color.FromArgb(64, 90, 120));
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { poll.Dispose(); if (mark != null) mark.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
