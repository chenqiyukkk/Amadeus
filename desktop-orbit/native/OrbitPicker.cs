using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Amadeus.Orbit
{
    // Optional native UI. Called from the user's menu only, never from JS.
    public static class OrbitPicker
    {
        sealed class Choice
        {
            internal OrbitItem Item;
            public override string ToString()
            { return Item.kind == "system" ? "系统    " + Item.name : "个人桌面    " + Item.name + ".lnk"; }
        }
        public static string[] Pick(IWin32Window owner, OrbitHost host)
        {
            using (var form = new Form())
            using (var font = new Font("Microsoft YaHei UI", 10f))
            {
                form.Text = "Amadeus · 选择环绕图标";
                form.Font = font;
                form.StartPosition = FormStartPosition.CenterParent;
                form.ClientSize = new Size(560, 470);
                form.MinimumSize = new Size(480, 400);
                form.ShowInTaskbar = false;
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(14) };
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                for (int i=0; i<5; i++)
                    table.RowStyles.Add(i == 2 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
                var text = new Label { AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0,0,0,8),
                    Text = "只显示勾选并通过核验的图标。每次打开还需单独确认。" };
                var load = new Button { Text = "允许列出我的桌面快捷方式名称", AutoSize = true, Padding = new Padding(6,3,6,3) };
                var list = new CheckedListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true,
                    CheckOnClick = true, AccessibleName = "授权图标，最多 64 项" };
                var status = new Label { AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0,6,0,6) };
                var ok = new Button { Text = "显示已选项", AutoSize = true, Enabled = false, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel };
                var row = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
                row.Controls.AddRange(new Control[] {cancel, ok});
                table.Controls.Add(text,0,0); table.Controls.Add(load,0,1); table.Controls.Add(list,0,2);
                table.Controls.Add(status,0,3); table.Controls.Add(row,0,4);
                form.Controls.Add(table); form.CancelButton = cancel;
                Func<string[]> selected = () => list.CheckedItems.Cast<Choice>().Select(x => x.Item.id).ToArray();
                Action<bool> populate = personal => {
                    var saved = selected();
                    var choices = host.Choose(personal);
                    list.Items.Clear();
                    foreach (var item in choices) list.Items.Add(new Choice { Item = item },saved.Contains(item.id));
                    ok.Enabled = list.CheckedItems.Count > 0;
                    status.Text = String.IsNullOrEmpty(host.Warning) ? (personal ?
                        "只会进一步核验勾选的链接。带参数、无法验证或不在白名单中的项目将跳过。" :
                        "当前只列出系统项目，尚未读取个人桌面。") : host.Warning;
                };
                list.ItemCheck += (s,e) => {
                    int count = list.CheckedItems.Count + (e.NewValue == CheckState.Checked ? 1 : -1);
                    if (count > 64) { e.NewValue=e.CurrentValue; status.Text="每次最多选择 64 项。"; }
                    else ok.Enabled = count > 0;
                };
                load.Click += (s,e) => { populate(true); load.Enabled = false; };
                populate(false);
                return form.ShowDialog(owner) == DialogResult.OK ? selected() : new string[0];
            }
        }

        public static bool Ask(IWin32Window owner, OrbitPlan plan)
        {
            return plan != null && plan.Status == "confirm" &&
                MessageBox.Show(owner, plan.Message, "Amadeus · 核对目标", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }
    }
}
