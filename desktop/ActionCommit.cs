using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        // This dialog can only open the fixed Windows settings page. It
        // receives no target name, command, model result or path argument.
        void OfferInstalledApps() {
            StopVoice(true);
            var owner=nativeChat;
            var item=chatBook.Items[chatBook.Items.Count-1];
            long deadline=clock.ElapsedMilliseconds+120000;
            string message="可以帮你打开 Windows 的「已安装的应用」。卸载需要你在设置里确认。";
            bool opened=false;
            if(!Program.Verify && !Program.NativeTest && owner!=null && owner.Visible && !actionOpen &&
                !actionRunning && !historyBusy && conversation.ProposalTurnId==null) {
                if(!Audit("预览",RequestKind.AppSettings))message="操作记录暂时无法写入，未打开设置。";
                else {
                    bool allowed=owner.ConfirmInstalledApps();
                    if(closed || !chatBook.Pending || chatBook.Items[chatBook.Items.Count-1]!=item)return;
                    if(!allowed || clock.ElapsedMilliseconds>=deadline || switching || manual ||
                        nativeChat!=owner || owner.IsDisposed || !owner.Visible || !Scene || busy || historyBusy) {
                        Audit(allowed?"失效":"取消",RequestKind.AppSettings);
                        message=allowed?"刚才的确认已过期，未打开设置。":"好，已取消。没有卸载任何应用。";
                    } else if(!Audit("确认",RequestKind.AppSettings))message="操作记录暂时无法写入，未打开设置。";
                    else {
                        try {
                            OpenInstalledApps();
                            opened=true;
                            message="已请求打开「已安装的应用」。请核对要卸载的软件名，再决定是否卸载。";
                        } catch(Exception) {message="没能打开设置。你可以在 Windows 设置的「应用」里找到已安装的应用。";}
                        Audit(opened?"成功":"未完成",RequestKind.AppSettings);
                    }
                }
            }
            current=new State("speaking",opened?"explain":"nod",message);
            idleAt=clock.ElapsedMilliseconds+5800;
            FinishNative(message,"本机应用管理");
            RefreshState();
        }
        static void OpenInstalledApps() {
            if(Program.Verify || Program.NativeTest)throw new InvalidOperationException();
            using(Process.Start(new ProcessStartInfo(SystemRequest.SettingsUri){UseShellExecute=true})){}
        }

        // Debug-window native preview. No text, IPC, page
        // event or chat reply can enter here. Consume the preview before pumping messages.
        async Task ConfirmAction()
        {
            if (closed || !Program.Local || !actionOpen || actionRunning || !applyAction.Enabled) return;
            if (showUndo)
            {
                activeKind = RequestKind.Restore;
                if (organization.CanUndo) { ShowPlan(plan, true); Audit("预览"); }
                return;
            }
            if (!preview) return;
            preview = false;
            actionRunning = true;
            backAction.Enabled = false;
            applyAction.Enabled = false;
            string title = "未执行", details = "计划已失效，请重新预览。", note = "已停止";
            bool undoAvailable = false, ok = false, animated = false, recorded = false;
            bool shortcut = activeKind == RequestKind.RecycleShortcut;
            bool undo = activeKind == RequestKind.Restore;
            try
            {
                RefreshState();
                if (!CanCommit()) { Audit("失效"); return; }
                if (Program.Verify && (shortcut || activeKind == RequestKind.AppSettings))
                {
                    details = "验收模式禁止回收快捷方式或启动设置。";
                    Audit("验收隔离");
                    return;
                }
                if (shortcut && (link == null || !Confirm("只将下面这一个快捷方式移入 Windows 回收站吗？\n\n" +
                    link.FullPath + "\n\n确认后将核对快捷方式的文件头，不会打开目标或卸载应用。\n" +
                    Recovery + "\n如系统另行提示永久删除，请取消。")))
                {
                    details = "已取消，没有提交回收请求。";
                    if (!closed) Audit("取消");
                    return;
                }
                if (!CanCommit()) return;
                if (!Audit("确认"))
                {
                    details = "未能写入操作记录，已停止。";
                    return;
                }
                if (activeKind == RequestKind.AppSettings)
                {
                    OpenInstalledApps();
                    ok = true;
                    title = "已请求打开 Windows 设置";
                    details = "请在「已安装的应用」中自行决定是否卸载。";
                    note = "未运行卸载程序";
                    return;
                }
                if ((!shortcut && !undo && activeKind != RequestKind.Practice && activeKind != RequestKind.Conflict)
                    || (!shortcut && (plan == null || !plan.Sandbox))) return;
                current = new State("thinking");
                actionTitle.Text = undo ? "正在还原演示样本…" : "已确认    /    正在核对目标…";
                ActionHeader();
                RefreshState();
                animated = true;
                if (!undo)
                {
                    Pickup("reach");
                    await Task.Delay(780);
                    if (!CanCommit()) return;
                }
                if (shortcut)
                {
                    string error;
                    var authorized = link;
                    long deadline = expires;
                    ok = ShellItems.Recycle(authorized.FullPath, authorized.Token,
                        () => !closed && link == authorized && clock.ElapsedMilliseconds < deadline, out error);
                    title = ok ? "已移入 Windows 回收站" : "未确认回收成功";
                    details = (ok ? link.Name + "    ·    应用仍然保留。" : error) + Line + Recovery;
                    note = "恢复请使用 Windows 回收站";
                }
                else
                {
                    if (undo) organization.Undo(true);
                    else organization.Apply(true);
                    ok = true;
                    title = undo ? "已还原    /    3 个演示文件已回到原处" : "整理完成    /    已移动 3 个演示文件";
                    details = undo ? "星图笔记.txt、观测样本.csv、轨道草图.svg 已移回演示目录。" :
                        "星图笔记.txt 已归入文档，观测样本.csv 已归入表格，轨道草图.svg 已归入图片。";
                    note = Samples;
                    undoAvailable = !undo;
                }
            }
            catch (Exception ex)
            {
                title = shortcut ? "未确认回收成功" : "操作未完成";
                details = shortcut ? "请核对原位置和回收站。" + Line + Recovery :
                    ex is InvalidOperationException ? ex.Message : "操作被系统阻止，未尝试其他执行方式。";
                note = "没有重试";
            }
            finally
            {
                if (!closed)
                {
                    recorded = Audit(ok ? "成功" : details.Contains("部分回滚失败") ? "部分回滚失败" :
                        details.Contains("已回滚") ? "失败，已回滚" : "未完成");
                    if (animated) Pickup(undo ? ok ? "restore" : "stored" : ok ? "store" : "return");
                    Card(title, details, recorded ? note : "结果日志写入失败，请核实上方结果",
                        undoAvailable ? "预览撤销" : "", undoAvailable);
                    if (animated) FinishActionDelay();
                    else FinishAction();
                }
            }
        }

        bool CanCommit()
        {
            return !closed && !failed && !switching && !covered && !manual && surface == null &&
                WindowState != FormWindowState.Minimized && Player != null && Player.Ready && !Player.Paused &&
                clock.ElapsedMilliseconds < expires;
        }

        async void FinishActionDelay()
        {
            await Task.Delay(1490);
            if (!closed) FinishAction();
        }

        void FinishAction()
        {
            actionRunning = false;
            ActionHeader();
            backAction.Enabled = true;
            current = new State("idle");
            ActiveControl = backAction;
            RefreshState();
        }
    }
}
