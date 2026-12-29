using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        readonly Button applyAction = new Button(), backAction = new Button();
        readonly TextBox actionDetails = new TextBox();
        readonly Label actionTitle = new Label(), actionNote = new Label();
        readonly Label actionSection = new Label(), actionScope = new Label();
        readonly PictureBox linkIcon = new PictureBox();
        readonly Organization organization = new Organization();
        readonly List<string> history = new List<string>();
        Organization.Plan plan;
        ShellItem link;
        StreamWriter journal;
        RequestKind activeKind;
        bool actionOpen, actionRunning, showUndo, preview;
        long expires;
        const string Recovery = "需要恢复时，打开 Windows 回收站，右键原快捷方式，选择「还原」。";
        const string Samples = "仅本次新建样本，退出时自动清理";
        const string Line = "\r\n";

        void BuildActions()
        {
            actionSection.TextAlign = ContentAlignment.MiddleLeft;
            actionSection.ForeColor = paper;
            actionScope.TextAlign = ContentAlignment.MiddleRight;
            actionScope.ForeColor = Color.FromArgb(131, 222, 216);
            StyleButton(applyAction, "", true);
            StyleButton(backAction, "返回");
            applyAction.TabStop = false;
            applyAction.Click += async (s, e) => await ConfirmAction();
            backAction.Click += (s, e) => CloseAction();
            actionTitle.ForeColor = gold;
            actionTitle.TextAlign = ContentAlignment.MiddleLeft;
            actionNote.TextAlign = ContentAlignment.MiddleLeft;
            actionNote.ForeColor = secondary;
            actionNote.AutoEllipsis = true;
            actionTitle.AutoEllipsis = true;
            actionDetails.Multiline = actionDetails.ReadOnly = true;
            actionDetails.BorderStyle = BorderStyle.None;
            actionDetails.BackColor = ink;
            actionDetails.ForeColor = paper;
            actionDetails.ScrollBars = ScrollBars.Vertical;
            actionDetails.AccessibleName = "操作预览与结果";
            linkIcon.SizeMode = PictureBoxSizeMode.Zoom;
            Controls.AddRange(new Control[] { actionTitle, actionNote, actionDetails, linkIcon, actionSection, actionScope });
            foreach (Control c in ActionControls()) c.Visible = false;
        }

        Control[] ActionControls()
        {
            return new Control[] { actionTitle, actionDetails, actionNote, applyAction, backAction, linkIcon, actionSection, actionScope };
        }

        void ArrangeActions()
        {
            if (!actionOpen || WindowState == FormWindowState.Minimized) return;
            int m = Px(14), w = ClientSize.Width - 2*m, y = ClientSize.Height - Px(160);
            actionSection.SetBounds(m, Px(10), w-Px(193), Px(34));
            actionScope.SetBounds(m+w-Px(192), Px(10), Px(116), Px(34));
            Pause.SetBounds(m+w-Px(62), Px(11), Px(62), Px(32));
            int icon = linkIcon.Image == null ? 0 : Px(37);
            linkIcon.SetBounds(m, y, Px(30), Px(30));
            actionTitle.SetBounds(m + icon, y, w - icon, Px(29));
            actionDetails.SetBounds(m, y + Px(31), w, Math.Min(Px(68), actionDetails.Font.Height * 3 + 1));
            backAction.SetBounds(m + w - Px(76), y + Px(106), Px(76), Px(40));
            applyAction.SetBounds(backAction.Left - Px(118), y + Px(106), Px(110), Px(40));
            int edge = applyAction.Visible ? applyAction.Left : backAction.Left;
            actionNote.SetBounds(m, y + Px(104), Math.Max(0, edge - 2*m), Px(44));
        }

        static string ActionName(RequestKind kind)
        {
            switch (kind)
            {
                case RequestKind.Practice: return "分类演示";
                case RequestKind.Conflict: return "冲突演练";
                case RequestKind.Restore: return "撤销整理";
                case RequestKind.InspectFolder: return "文件夹计划";
                case RequestKind.Shortcuts: return "快捷方式";
                case RequestKind.RecycleShortcut: return "回收快捷方式";
                case RequestKind.AppSettings: return "应用管理";
                case RequestKind.History: return "操作记录";
                case RequestKind.Refuse: return "请求拦截";
                default: return "指令示例";
            }
        }

        void ActionHeader()
        {
            actionSection.Text = "桌面助手     /     " + ActionName(activeKind);
            actionScope.Text = activeKind == RequestKind.Practice || activeKind == RequestKind.Conflict ||
                activeKind == RequestKind.Restore ? "●   合成样本" :
                activeKind == RequestKind.InspectFolder || activeKind == RequestKind.Shortcuts ? "●   只读" :
                activeKind == RequestKind.RecycleShortcut && !Program.Verify ? "●   个人桌面" : "●   仅本机";
            Pause.Visible = !actionRunning;
            backAction.Visible = !actionRunning;
            applyAction.Visible = !actionRunning && applyAction.Text.Length > 0;
            ArrangeActions();
        }

        void Card(string title, string details, string note, string confirm = "", bool undo = false)
        {
            actionTitle.Text = title;
            actionDetails.Text = details;
            actionDetails.Select(0, 0);
            actionNote.Text = note;
            applyAction.Text = confirm;
            applyAction.Visible = confirm.Length > 0;
            showUndo = undo;
            preview = applyAction.Visible && !showUndo;
            expires = clock.ElapsedMilliseconds + 120000;
            backAction.Text = preview ? "取消" : "返回";
            linkIcon.Visible = linkIcon.Image != null;
            ActionHeader();
            if (!actionRunning) ActiveControl = backAction; // Enter cancels, never confirms a preview
            RefreshState();
        }

        bool Audit(string stage,RequestKind? kind=null)
        {
            // Do not persist the command, name, path, coordinates, icon, file ID or dialogue.
            string row = DateTimeOffset.Now.ToString("HH:mm:ss") + "   " + ActionName(kind??activeKind) + "   " + stage;
            if (history.Count >= 100) history.RemoveAt(0);
            history.Add(row);
            try
            {
                if (journal == null)
                {
                    string name = "actions-" + Guid.NewGuid().ToString("N") + ".log";
                    string path = Path.Combine(Program.ActionCheck ? Program.Output : Program.Home, name);
                    journal = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                        FileShare.Read, 1024, FileOptions.WriteThrough), Encoding.UTF8);
                }
                journal.WriteLine(DateTimeOffset.Now.ToString("yyyy-MM-dd") + " " + row);
                journal.Flush();
                return true;
            }
            catch (Exception) { history[history.Count-1] += "  ·  日志写入失败"; return false; }
        }

        void ClearLink()
        {
            if (link != null) link.Dispose();
            link = null;
            var image = linkIcon.Image;
            linkIcon.Image = null;
            if (image != null) image.Dispose();
        }

        void DisposeActions()
        {
            ClearLink();
            organization.Dispose();
            if (journal != null) try { journal.Dispose(); } catch (IOException) { }
        }

        void Pickup(string phase)
        {
            try { if (Player != null) Player.Pickup(phase, activeKind == RequestKind.RecycleShortcut); }
            catch (InvalidOperationException) { failed = true; }
            catch (System.Runtime.InteropServices.COMException) { failed = true; }
        }

        void CloseAction()
        {
            if (closed || actionRunning || !actionOpen) return;
            if (preview) Audit("取消");
            Pickup("clear");
            ClearLink();
            actionDetails.Clear();
            actionOpen = false;
            foreach (Control c in ActionControls()) c.Visible = false;
            monitor.Visible = more.Visible = wallpaper.Visible = Pause.Visible = true;
            Arrange();
            foreach (Control c in new Control[] { composer, Send, mode, memoryButton, status, Caption }) c.Visible = true;
            AcceptButton = Send;
            Caption.Text = preview ? "已取消，没有执行计划。" : "已返回对话。";
            if (organization.CanUndo) Caption.Text += " 输入「撤销整理」可还原本次演示。";
            preview = false;
            current = new State(Input.TextLength == 0 ? "idle" : "listening");
            cue.Visible = Input.TextLength == 0;
            RefreshState();
            if (!Program.Verify && ContainsFocus) ActiveControl = Input;
        }

        void OpenAction(SystemRequest request)
        {
            if (closed || busy || switching || actionOpen || request == null) return;
            if (!Program.Local || surface != null)
            {
                Caption.Text = "请从项目根目录启动 Amadeus，并在普通窗口使用桌面助手。";
                return;
            }
            activeKind = request.Kind;
            actionOpen = true;
            idleAt = 0;
            current = new State("idle");
            AcceptButton = null;
            monitor.Visible = more.Visible = wallpaper.Visible = false;
            foreach (Control c in new Control[] { composer, cue, Send, mode, memoryButton, status, Caption, interrupt }) c.Visible = false;
            foreach (Control c in ActionControls()) c.Visible = true;
            try
            {
                switch (activeKind)
                {
                    case RequestKind.Help:
                        Card("在输入框发送以下指令，先看预览",
                            "「演示拾取」「演示冲突」「撤销整理」「操作记录」" + Line +
                            @"「整理 D:\待分类」只看第一层。「查看桌面快捷方式」" + Line +
                            "「删除桌面图标 名称」只回收链接。「卸载 名称」只开设置。",
                            "本机处理  ·  不交给对话服务");
                        break;
                    case RequestKind.Practice:
                    case RequestKind.Conflict:
                        if (organization.CanUndo)
                        {
                            Card("尚有可撤销的演示", "先预览还原这组样本，再开始下一轮。", Samples, "预览撤销", true);
                            return;
                        }
                        plan = organization.CreateSandbox(activeKind == RequestKind.Conflict);
                        ShowPlan(plan, false);
                        break;
                    case RequestKind.Restore:
                        if (!organization.CanUndo) Card("暂无可撤销的演示", "只能还原本次窗口中最近一组已移动的样本。", "真实快捷方式请到 Windows 回收站还原");
                        else ShowPlan(plan, true);
                        break;
                    case RequestKind.InspectFolder:
                        ShowPlan(Organization.Preview(request.Value), false);
                        break;
                    case RequestKind.RecycleShortcut:
                    case RequestKind.Shortcuts:
                        if (Program.Verify) { Card("验收隔离", "不会访问真实桌面。", "已阻止"); break; }
                        string warning;
                        var items = ShellItems.Enumerate(request.Value, out warning);
                        PresentLinks(items, warning, request.Value);
                        break;
                    case RequestKind.AppSettings:
                        Card("应用管理    /    只打开 Windows 设置", "请在「已安装的应用」中自行选择" +
                            (request.Value == "" ? "目标软件" : "「" + request.Value + "」") +
                            "。此操作不会启动卸载程序，也不会删除任何图标。", "不会将名称传给系统", "打开设置");
                        break;
                    case RequestKind.History:
                        Card("操作记录    /    本次窗口最近 100 条", history.Count == 0 ? "还没有记录。" :
                            String.Join(Line, history.AsEnumerable().Reverse()), "日志仅记录时间、操作类型与结果");
                        break;
                    default:
                        Card("超出允许范围", request.Value, "输入「桌面助手」查看可用操作");
                        break;
                }
                if (activeKind != RequestKind.Help && activeKind != RequestKind.History)
                    Audit(activeKind == RequestKind.Refuse ? "拒绝" : "预览");
            }
            catch (Exception ex)
            {
                Audit("预览失败");
                Card("无法安全预览", ex is InvalidOperationException ? ex.Message : "无法核实对象或目录权限。", "没有执行计划");
            }
        }

        void ShowPlan(Organization.Plan p, bool undo)
        {
            bool sample = p.Sandbox, conflict = activeKind == RequestKind.Conflict;
            string rows = String.Join(Line, p.Items.Select(i =>
                undo ? i.Target + "    →    " + i.Name :
                i.Name + (i.Target.Length > 0 ? "    →    " + i.Target : "") +
                (sample ? "" : "    ·    " + i.Status)));
            if (sample)
            {
                Pickup(undo ? "stored" : "preview");
                Card(undo ? "撤销预览    /    还原 3 个演示文件" :
                    conflict ? "冲突预览    /    第二项目标已存在，将测试回滚" : "整理预览    /    移动 3 个演示文件",
                    rows + Line + "演示目录  " + p.Directory, "仅合成样本  ·  向下滚动看目录", undo ? "确认撤销" : conflict ? "测试回滚" : "确认移动");
            }
            else
            {
                Card("只读计划    /    " + p.Scanned + " 项    ·    可分类 " + p.Movable + "    ·    冲突 " + p.Conflicts,
                    p.Directory + Line + (rows.Length == 0 ? "此目录第一层为空。" : rows),
                    p.Truncated ? "已达 150 项上限，结果可能不完整。不会移动文件。" : "仅第一层  ·  不读取内容，不移动文件");
            }
        }

        static string Describe(ShellItem item)
        {
            return item.Name + "    ·    " + (item.Position.HasValue ?
                "屏幕位置 (" + item.Position.Value.X + ", " + item.Position.Value.Y + ")" : "位置未知");
        }

        void PresentLinks(List<ShellItem> items, string warning, string expected)
        {
            try
            {
                if (items.Count > 0 && items[0].Icon != null) linkIcon.Image = items[0].Icon.ToBitmap();
                if (activeKind == RequestKind.Shortcuts)
                {
                    Card("个人桌面    /    快捷方式 " + items.Count + " 项",
                        String.Join(Line, items.Select(Describe)) + Line + warning, "通用图标  ·  只读，不解析链接目标");
                    return;
                }
                if (items.Count != 1 || !String.Equals(items[0].Name, expected, StringComparison.OrdinalIgnoreCase))
                {
                    Card("未找到唯一匹配项", "请核对个人桌面中的 .lnk 全名。" + Line + warning, "不处理公共桌面或其他文件");
                    return;
                }
                link = items[0];
                Pickup("preview");
                Card("回收预览    /    仅快捷方式，保留应用", Describe(link) + Line + link.FullPath +
                    Line + Recovery + Line + warning, "仅个人桌面  ·  需要再次确认", "移入回收站");
            }
            finally { foreach (var item in items) if (item != link) item.Dispose(); }
        }
    }
}
