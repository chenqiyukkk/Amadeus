using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        // Called only after the restart check has emptied its isolated profile.
        internal async Task VerifyMemoryReview()
        {
            Guid run;
            var data = new DirectoryInfo(Program.Data);
            var expected = Path.Combine(Program.Home, @".cache\acceptance");
            if (!Program.Verify || !Program.Local || !LocalAlive || !backend.Memory || busy ||
                !Guid.TryParseExact(data.Name, "N", out run) || data.Parent == null ||
                !String.Equals(data.Parent.FullName, expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("A dedicated acceptance profile is required.");
            var access = backend;
            var empty = await access.Command("list");
            if (!empty.ok || empty.items.Length != 0) throw new InvalidOperationException("Expected empty test profile.");
            const string seed = "偏好[合成饮品]：桂花乌龙茶";
            const string replacement = "柠檬红茶🍋";
            using (var test = access.Connect()) await test.SendAsync(seed, cancel.Token);
            var page = await access.Review("current", "合成饮品", 0);
            var item = page.items.Single();
            var detail = (await access.Command("inspect", item)).detail;
            Check.Require(detail.Editable && detail.sources.Single().text == seed && detail.scope == "local_only" &&
                detail.confidence == "declared" && MemoryWindow.Describe(item, detail).Contains(seed),
                "Memory review shows the source, provenance and local-only scope");
            var confirmation = await access.Command("confirm", item);
            detail = (await access.Command("inspect", item)).detail;
            Check.Require(confirmation.ok && detail.confidence == "confirmed" && detail.scope == "local_only",
                "Confirmation does not grant cloud permission");
            var revision = await access.Command("revise", item, replacement);
            var newer = new MemoryItem { kind = "memory", id = revision.id };
            detail = (await access.Command("inspect", newer)).detail;
            Check.Require(revision.ok && detail.text == replacement && detail.supersedes_id == item.id &&
                detail.scope == "local_only" && !(await access.Command("confirm", item)).ok,
                "UTF-8 correction and stale-version protection");
            var undo = await access.Command("undo_correction", newer);
            var restored = new MemoryItem { kind = "memory", id = undo.id };
            detail = (await access.Command("inspect", restored)).detail;
            Check.Require(undo.ok && detail.text == "桂花乌龙茶" && detail.supersedes_id == newer.id &&
                detail.scope == "local_only", "Undo creates a new local-only version");
            var withdrawn = await access.Command("withdraw", restored);
            detail = (await access.Command("inspect", restored)).detail;
            Check.Require(withdrawn.ok && detail.status == "withdrawn" && !detail.Editable &&
                (await access.Review("current", "", 0)).items.Length == 0 &&
                (await access.Review("history", "合成饮品", 0)).items.Length == 3,
                "Withdrawal excludes current recall and retains inspectable history");
            Check.Require((await access.Command("delete", restored)).ok, "Remove synthetic revision chain");
            var response = (await access.Command("list")).items.Single();
            Check.Require(response.kind == "event" && (await access.Command("delete", response)).ok &&
                (await access.Command("list")).items.Length == 0, "Review fixture removed from isolated profile");
        }
    }

    internal sealed class MemoryWindow : Form
    {
        static readonly string[] Views = { "all", "current", "history", "events" };
        readonly LocalService backend;
        readonly float scale;
        readonly Color panel = Color.FromArgb(37, 44, 59), gold = Color.FromArgb(255, 202, 131);
        readonly ComboBox filter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly TextBox search = new TextBox { MaxLength = 256, AccessibleName = "搜索本机记录" };
        readonly ListBox list = new ListBox { IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed };
        readonly TextBox details = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
        readonly Label notice = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        readonly Button prev, next, confirm, revise, undo, withdraw, remove, clear, close;
        int offset, version;
        string query = "";
        bool updating, changing, more;
        MemoryDetail detail;
        internal bool Changed { get; private set; }
        internal int Count { get { return list.Items.Count; } }
        MemoryItem Selected { get { return list.SelectedItem as MemoryItem; } }
        protected override bool ShowWithoutActivation { get { return Program.Verify; } }
        int Px(int value) { return (int)Math.Round(scale * value); }

        Button MakeButton(string title)
        {
            var button = new Button { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Text = title, FlatStyle = FlatStyle.Flat, Padding = new Padding(Px(6), Px(3), Px(6), Px(3)),
                BackColor = Color.FromArgb(52, 61, 81), ForeColor = ForeColor,
                Margin = new Padding(0, 0, Px(5), Px(4)), UseMnemonic = false };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }

        static FlowLayoutPanel Bar(params Control[] children)
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
            bar.Controls.AddRange(children);
            return bar;
        }

        internal MemoryWindow(LocalService service, float dpiScale)
        {
            backend = service;
            scale = dpiScale;
            Text = "Amadeus · 本机记忆检查";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(16, 20, 30);
            ForeColor = Color.FromArgb(240, 242, 247);
            MinimumSize = new Size(Px(510), Px(390));
            ClientSize = new Size(Px(774), Px(495));
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(Px(15)), ColumnCount = 1, RowCount = 5 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(36)));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { Text = "本机记录    /    确认只表示内容准确，不会授予云端权限。",
                AutoSize = true, ForeColor = gold, Margin = new Padding(0, 0, 0, Px(12)) });
            filter.Items.AddRange(new object[] { "全部记录", "记忆", "记忆与历史", "对话原文" });
            filter.SelectedIndex = 0;
            filter.Width = Px(119);
            search.Width = Px(185);
            search.BackColor = panel;
            search.ForeColor = ForeColor;
            var find = MakeButton("查找");
            var reset = MakeButton("重置");
            prev = MakeButton("上一页");
            next = MakeButton("下一页");
            layout.Controls.Add(Bar(filter, search, find, reset, prev, next));
            filter.SelectedIndexChanged += async (s, e) => { if (!updating) await Search(); };
            find.Click += async (s, e) => await Search();
            reset.Click += async (s, e) => {
                if (changing || updating) return;
                search.Clear();
                if (filter.SelectedIndex != 0) filter.SelectedIndex = 0;
                else await Search();
            };
            search.KeyDown += async (s, e) => {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                await Search();
            };
            prev.Click += async (s, e) => { offset = Math.Max(0, offset - 50); await RefreshPage(); };
            next.Click += async (s, e) => { offset += Count; await RefreshPage(); };

            var panes = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            panes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
            panes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
            panes.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            list.Dock = details.Dock = DockStyle.Fill;
            list.ForeColor = details.ForeColor = ForeColor;
            list.BackColor = details.BackColor = panel;
            list.BorderStyle = details.BorderStyle = BorderStyle.None;
            list.ItemHeight = Px(46);
            list.DrawItem += DrawRow;
            list.SelectedIndexChanged += async (s, e) => { if (!updating) await Inspect(); };
            details.AccessibleName = "内容、有效期和来源原话";
            panes.Controls.Add(list, 0, 0);
            panes.Controls.Add(details, 1, 0);
            layout.Controls.Add(panes);
            notice.ForeColor = Color.FromArgb(186, 200, 220);
            layout.Controls.Add(notice);
            confirm = MakeButton("确认内容");
            confirm.ForeColor = gold;
            revise = MakeButton("更正");
            undo = MakeButton("撤销更正");
            withdraw = MakeButton("撤回条目");
            remove = MakeButton("永久删除");
            clear = MakeButton("清空全部");
            remove.ForeColor = clear.ForeColor = Color.FromArgb(255, 180, 160);
            close = MakeButton("关闭");
            close.DialogResult = DialogResult.Cancel;
            CancelButton = close;
            foreach (var pair in new[] { Pair(confirm, "confirm"), Pair(revise, "revise"), Pair(undo, "undo_correction"),
                Pair(withdraw, "withdraw"), Pair(remove, "delete"), Pair(clear, "clear") })
                pair.Item1.Click += async (s, e) => await Change(pair.Item2);
            layout.Controls.Add(Bar(confirm, revise, undo, withdraw, remove, clear, close));
            Controls.Add(layout);
            FormClosing += (s, e) => { if (changing && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
            UpdateButtons();
        }

        static Tuple<Button, string> Pair(Button button, string op) { return Tuple.Create(button, op); }

        void DrawRow(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Count) return;
            var item = (MemoryItem)list.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var brush = new SolidBrush(selected ? Color.FromArgb(61, 73, 95) : panel))
                e.Graphics.FillRectangle(brush, e.Bounds);
            var box = Rectangle.Inflate(e.Bounds, -Px(8), -Px(2));
            box.Height /= 2;
            const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics, item.label, list.Font, box,
                selected ? gold : Color.FromArgb(177, 194, 215), flags);
            box.Offset(0, box.Height);
            TextRenderer.DrawText(e.Graphics, item.text.Replace('\r', ' ').Replace('\n', ' '), list.Font, box, ForeColor, flags);
        }

        void UpdateButtons()
        {
            bool free = !updating && !changing;
            filter.Enabled = list.Enabled = search.Enabled = free;
            close.Enabled = !changing;
            prev.Enabled = free && offset > 0;
            next.Enabled = free && more;
            var item = Selected;
            bool loaded = item != null && item.kind == "memory" && detail != null && item.id == detail.id;
            bool editable = free && loaded && detail.Editable;
            confirm.Enabled = editable && detail.confidence == "declared";
            revise.Enabled = withdraw.Enabled = editable;
            undo.Enabled = editable && detail.supersedes_id.HasValue;
            remove.Enabled = free && item != null && (loaded || item.kind == "event");
            clear.Enabled = free && Count > 0;
        }

        async Task Search()
        {
            if (changing || updating) return;
            query = search.Text.Trim();
            offset = 0;
            await RefreshPage();
        }

        async Task RefreshPage()
        {
            try { await Reload(); }
            catch (Exception) { if (!IsDisposed) notice.Text = "读取失败，请关闭窗口后重试。"; }
        }

        internal async Task Reload(long selectId = 0)
        {
            updating = true;
            ++version;
            detail = null;
            details.Clear();
            list.Items.Clear();
            more = false;
            UpdateButtons();
            try
            {
                string view = Views[filter.SelectedIndex];
                var page = await backend.Review(view, query, offset);
                if (!page.ok || page.items == null) throw new IOException();
                if (IsDisposed) return;
                list.Items.AddRange(page.items);
                more = page.more;
                if (Count == 0) details.Text = "这一页没有记录。可重置条件或返回上一页。";
                else list.SelectedIndex = Math.Max(0, Array.FindIndex(page.items,
                    row => row.kind == "memory" && row.id == selectId));
            }
            finally
            {
                updating = false;
                if (!IsDisposed) UpdateButtons();
            }
            if (!IsDisposed) await Inspect();
        }

        internal void SelectStudySample()
        {
            if (Program.Verify)
                list.SelectedItem = list.Items.Cast<MemoryItem>().First(i => i.kind == "memory" && i.text.Contains("4 小时"));
        }

        static string Time(string stamp)
        {
            DateTimeOffset value;
            return DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out value)
                ? value.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture) : "未知";
        }

        static string Status(string state)
        {
            switch (state)
            {
                case "active": return "生效中";
                case "scheduled": return "待生效";
                case "expired": return "已过期";
                case "overridden": return "暂被覆盖";
                case "superseded": return "已更正";
                case "withdrawn": return "已撤回";
                default: return "待核实";
            }
        }

        internal static string Describe(MemoryItem row, MemoryDetail d)
        {
            var text = new StringBuilder().AppendLine(row.label).AppendLine().AppendLine(d.text).AppendLine();
            text.Append(Status(d.status)).Append("  ·  ")
                .Append(d.origin == "model" ? "模型推测" : d.origin == "legacy" ? "旧版记录" : "本人陈述")
                .Append("  ·  ").AppendLine(d.confidence == "confirmed" ? "已确认" : "未确认");
            text.AppendLine(d.scope == "cloud_eligible" ? "此版本已有单独的云端授权。本窗口不上传。" : "仅本机");
            text.Append("有效期  ").Append(d.valid_from).AppendLine(String.IsNullOrEmpty(d.valid_until)
                ? " 起" : " 至 " + d.valid_until + "（不含当日）");
            text.Append("记录于  ").AppendLine(Time(d.recorded_at));
            if (d.supersedes_id.HasValue) text.Append("上一版  #").AppendLine(d.supersedes_id.ToString());
            text.AppendLine().Append("来源原话  ·  ").Append(d.evidence_count).AppendLine(" 条");
            foreach (var source in d.sources)
                text.AppendLine().Append(source.role == "user" ? "本人" : "助手").Append(" #").Append(source.id)
                    .Append("  ·  ").AppendLine(Time(source.occurred_at)).AppendLine(source.text)
                    .Append("关联于  ").AppendLine(Time(source.linked_at));
            return text.ToString();
        }

        async Task Inspect()
        {
            int request = ++version;
            var item = Selected;
            detail = null;
            UpdateButtons();
            notice.Text = Count == 0 ? "没有匹配的记录。" : "第 " + (offset + 1) + " – " + (offset + Count) + " 条";
            details.Text = item == null ? "没有选中的记录。" : item.label + "\r\n\r\n" + item.text;
            if (item == null || item.kind != "memory") return;
            try
            {
                var answer = await backend.Command("inspect", item);
                if (IsDisposed || request != version) return;
                var d = answer.detail;
                if (!answer.ok || d == null || d.id != item.id || d.sources == null)
                    throw new InvalidDataException();
                details.Text = Describe(item, d);
                detail = d;
                UpdateButtons();
            }
            catch (Exception)
            {
                if (!IsDisposed && request == version) notice.Text = "来源不可用，请刷新后重试。";
            }
        }

        string Edit(string text)
        {
            using (var editor = new Form { Text = "更正本机记忆", StartPosition = FormStartPosition.CenterParent,
                ShowInTaskbar = false, AutoScaleMode = AutoScaleMode.None, Font = Font, BackColor = BackColor,
                ForeColor = ForeColor, ClientSize = new Size(Px(430), Px(230)), FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false, MaximizeBox = false })
            {
                var input = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, MaxLength = 480,
                    Text = text, BackColor = panel, ForeColor = ForeColor, Dock = DockStyle.Fill };
                var ok = MakeButton("保存更正");
                var cancel = MakeButton("取消");
                ok.DialogResult = DialogResult.OK;
                cancel.DialogResult = DialogResult.Cancel;
                editor.CancelButton = cancel;
                var bar = Bar(ok, cancel);
                bar.Dock = DockStyle.Bottom;
                editor.Padding = new Padding(Px(12));
                editor.Controls.Add(input);
                editor.Controls.Add(bar);
                editor.Controls.Add(new Label { Dock = DockStyle.Top, Height = Px(46),
                    Text = "保留原有效期和历史。保存后将生成已确认、仅本机的新版本。\r\n最多 480 字，请勿填写私密内容。" });
                input.TextChanged += (s, e) => ok.Enabled = input.Text.Trim().Length > 0 && input.Text.Trim() != text;
                ok.Enabled = false;
                return editor.ShowDialog(this) == DialogResult.OK ? input.Text.Trim() : null;
            }
        }

        async Task Change(string op)
        {
            var item = Selected;
            if (changing || updating || (op != "clear" && item == null)) return;
            string prompt, replacement = null;
            switch (op)
            {
                case "confirm": prompt = "确认这条记录准确表达了你的意思？不会授予云端权限。"; break;
                case "undo_correction": prompt = "恢复上一版措辞？将另存为已确认、仅本机的新版本，保留历史。"; break;
                case "withdraw": prompt = "撤回此版本并停止召回？本机历史仍可查看，已有的该版本授权将被移除。"; break;
                case "delete":
                    prompt = item.kind == "memory" ?
                        "永久删除此记忆的全部版本及其来源原话？其他对话及助手回复可能保留相关文字。此操作无法撤销。" :
                        "永久删除这条对话？已关联记忆的来源必须从对应记忆删除。此操作无法撤销。";
                    break;
                case "clear": prompt = "永久清空全部记忆、对话原文和历史版本，包括当前未显示的记录？此操作无法撤销。"; break;
                case "revise":
                    replacement = Edit(detail.text);
                    if (replacement == null) return;
                    prompt = null;
                    break;
                default: return;
            }
            if (prompt != null && MessageBox.Show(this, prompt, Text, MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            changing = true;
            UpdateButtons();
            try
            {
                var result = await backend.Command(op, op == "clear" ? null : item, replacement);
                if (IsDisposed) return;
                if (result.ok)
                {
                    Changed = true;
                    if (op != "confirm")
                    {
                        updating = true;
                        filter.SelectedIndex = 0;
                        search.Clear();
                        query = "";
                        offset = 0;
                        updating = false;
                    }
                }
                await Reload(result.ok ? result.id : item == null ? 0 : item.id);
                if (!IsDisposed)
                    notice.Text = result.ok ? "已更新本机记录。" : result.error == "linked_event" ?
                        "这是已关联的来源原话。请选中对应记忆进行删除。" : result.error == "busy" ?
                        "对话仍在进行，操作未执行。请稍后重试。" : "未保存。请检查内容是否敏感、未改变或版本已失效。";
            }
            catch (Exception)
            {
                if (!IsDisposed) notice.Text = "操作结果未确认，请关闭后重新查看。";
            }
            finally { changing = false; if (!IsDisposed) UpdateButtons(); }
        }
    }
}
