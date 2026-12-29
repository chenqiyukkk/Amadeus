using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        void EnterRequest(string command)
        {
            if (actionOpen || !Program.ActionCheck) throw new InvalidOperationException();
            Input.Text = command;
            Send.PerformClick();
            if (!actionOpen || busy || Send.Enabled || AcceptButton != null)
                throw new InvalidOperationException("Missing native preview for synthetic request");
        }

        async Task VerifyActions()
        {
            if (!Program.ActionCheck || !Program.Verify || !Program.Local) throw new InvalidOperationException();
            Check.Require(!ShowInTaskbar && !Screen.AllScreens.Any(s => Bounds.IntersectsWith(s.Bounds)) &&
                Player.Ready && !Player.Placeholder && LocalAlive && !backend.Memory, "Isolated off-screen local host");
            Action<string> pass = message => Check.Write("PASS " + message);
            ShellChecks.Run(pass);
            RequestChecks.Run(pass);
            OrganizationChecks.Run(pass);
            await Task.Delay(450);
            EnterRequest("整理 D 盘");
            Check.Require(activeKind == RequestKind.Refuse && !applyAction.Visible && actionDetails.Text.Contains("子目录"),
                "No whole-drive scan or apply option");
            backAction.PerformClick();
            EnterRequest("查看桌面快捷方式");
            Check.Require(!applyAction.Visible && actionTitle.Text == "验收隔离", "Real desktop enumeration blocked in checks");
            backAction.PerformClick();
            EnterRequest("卸载 星图助手");
            Check.Require(applyAction.Text == "打开设置" && actionDetails.Text.Contains("不会启动卸载程序"), "Uninstall intent offers only settings");
            await ScreenShot("settings-preview");
            applyAction.PerformClick();
            Check.Require(actionDetails.Text.Contains("验收模式") && !applyAction.Visible, "Settings launch blocked in checks");
            backAction.PerformClick();
            EnterRequest("删除桌面图标 星图助手");
            Check.Require(activeKind == RequestKind.RecycleShortcut && link == null, "No real link touched");
            Func<ShellItem> fake = () => new ShellItem { Name = "星图助手.lnk", FullPath = @"Q:\合成桌面\星图助手.lnk",
                Icon = (Icon)SystemIcons.Application.Clone(), Position = new Point(110, 280), Token = "sample" };
            PresentLinks(new List<ShellItem> { fake(), fake() }, "", "星图助手.lnk");
            Check.Require(!applyAction.Visible && link == null, "Ambiguous shortcut cannot be confirmed");
            PresentLinks(new List<ShellItem> { fake() }, "", "星图助手.lnk");
            await Task.Delay(210);
            Check.Require(preview && actionDetails.Text.Contains("110, 280") && actionDetails.Text.Contains(Recovery) &&
                linkIcon.Image != null && applyAction.Text == "移入回收站", "Synthetic shortcut path, location, icon and restore instructions");
            await ScreenShot("shortcut-preview-synthetic");
            applyAction.PerformClick();
            Check.Require(actionDetails.Text.Contains("验收模式") && !applyAction.Visible, "OS recycle blocked even with a synthetic preview");
            backAction.PerformClick();
            EnterRequest("演示整理");
            string first = plan.Directory;
            Check.Require(plan.Sandbox && preview && !organization.CanUndo && !applyAction.TabStop &&
                plan.Items.All(i => actionDetails.Text.Contains(i.Target)), "Each target listed before confirmation; no default approve button");
            Pause.PerformClick();
            applyAction.PerformClick();
            Check.Require(Player.Paused && !applyAction.Enabled && !actionRunning && preview, "Pause blocks confirmation");
            Pause.PerformClick();
            backAction.PerformClick();
            await ConfirmAction();
            Check.Require(!actionOpen && !organization.CanUndo && organization.InspectSandbox().Movable == 3 &&
                history.Last().Contains("取消"), "Cancel and stale confirm leave sources unmoved");
            EnterRequest("整理 " + first);
            Check.Require(activeKind == RequestKind.InspectFolder && actionTitle.Text.Contains("可分类 3") &&
                actionDetails.Text.Contains("跳过子目录") && !applyAction.Visible, "D drive synthetic folder read-only plan, nested folders excluded");
            await ScreenShot("folder-preview");
            backAction.PerformClick();
            organization.FillForLimitCheck();
            EnterRequest("整理 " + first);
            Check.Require(!applyAction.Visible && actionTitle.Text.Contains("150 项") && actionNote.Text.Contains("上限"),
                "152 synthetic entries bounded at 150 with visible truncation warning");
            backAction.PerformClick();
            EnterRequest("演示整理");
            expires = clock.ElapsedMilliseconds - 1;
            applyAction.PerformClick();
            Check.Require(!preview && !organization.CanUndo && actionDetails.Text.Contains("失效"), "Expired plan rejected");
            backAction.PerformClick();
            EnterRequest("演示冲突");
            string conflict = plan.Directory;
            backAction.PerformClick();
            EnterRequest("整理 " + conflict);
            Check.Require(!applyAction.Visible && actionTitle.Text.Contains("冲突 1") && !organization.CanUndo,
                "Actual target collision visible in read-only scan");
            backAction.PerformClick();
            Check.Require(!Directory.Exists(first), "Previous owned synthetic directory cleaned");
            if (Program.Record) await RecordActions();
            else await TestMoves();
            Check.Require(!actionRunning && !organization.CanUndo && actionDetails.Text.Contains("回滚 1 项") &&
                organization.InspectSandbox().Movable == 2, "Conflict returns initial files, keeps existing target and reports one rollback");
            await ScreenShot("pickup-failure");
            backAction.PerformClick();
            EnterRequest("操作记录");
            Check.Require(actionDetails.Text.Contains("取消") && history.Any(e => e.Contains("撤销整理") && e.Contains("成功")) &&
                history.All(e => !e.Contains("星图") && !e.Contains("\\") && !e.Contains(".lnk")), "Session audit omits names and paths");
            backAction.PerformClick();
            Check.Require(conversation.Responses == 0 && !File.Exists(database), "No system intent sent to mock dialogue or memory");
            await Task.Delay(160);
            Check.Require(await Player.Core.ExecuteScriptAsync("document.body.dataset.pickup==='clear' && !window.__amadeusStageFault") == "true",
                "Pickup layer cleared without page errors");
            Check.Write("PASS all");
            Check.Passed = true;
        }

        async Task TestMoves()
        {
            EnterRequest("演示整理");
            applyAction.PerformClick();
            await Until(() => !actionRunning);
            Check.Require(organization.CanUndo && showUndo, "Move successful");
            applyAction.PerformClick();
            applyAction.PerformClick();
            await Until(() => !actionRunning);
            Check.Require(!organization.CanUndo, "Undo successful");
            backAction.PerformClick();
            EnterRequest("演示冲突");
            applyAction.PerformClick();
            await Until(() => !actionRunning);
        }

        async Task RecordActions()
        {
            Caption.Text = "在演示目录中试试拾取、撤销和同名冲突。";
            var frames = Directory.CreateDirectory(Path.Combine(Program.Data, "frames")).FullName;
            var seen = new HashSet<string>();
            int step = 0;
            await Recording.Capture(this, frames, Check.Write, ms => {
                if (step == 0) { Input.Text = "演示拾取"; step++; }
                else if (step == 1 && ms >= 340) { Send.PerformClick(); step++; }
                else if (step == 2 && ms >= 1140) { applyAction.PerformClick(); step++; }
                else if (step == 3 && ms >= 3700 && !actionRunning)
                {
                    Check.Require(organization.CanUndo && showUndo && organization.InspectSandbox().Scanned == 3,
                        "All three files moved via native confirmation");
                    applyAction.PerformClick();
                    step++;
                }
                else if (step == 4 && ms >= 4390)
                {
                    Check.Require(activeKind == RequestKind.Restore && preview && organization.CanUndo, "Undo has independent preview");
                    applyAction.PerformClick();
                    step++;
                }
                else if (step == 5 && ms >= 6220 && !actionRunning)
                {
                    Check.Require(!organization.CanUndo && organization.InspectSandbox().Movable == 3,
                        "Native undo restored all three originals");
                    backAction.PerformClick();
                    Input.Text = "演示冲突";
                    step++;
                }
                else if (step == 6 && ms >= 6630) { Send.PerformClick(); step++; }
                else if (step == 7 && ms >= 7340) { applyAction.PerformClick(); step++; }
            }, async before => {
                string state = await Player.Core.ExecuteScriptAsync(
                    "((d)=>[d.pickup,d.itemVisible,d.grasp,d.settled].join('/'))(document.body.dataset)");
                seen.Add(state.Trim('"'));
            });
            Check.Write("Recorded " + String.Join(" ", seen));
            Check.Require(step == 8 && seen.Contains("preview/true/false/true") && seen.Contains("reach/true/true/false") &&
                seen.Contains("store/false/false/true") && seen.Contains("restore/true/false/true") &&
                seen.Contains("return/true/false/true") && !seen.Any(v => v.StartsWith("return/false")),
                "Actual rendered pickup, success hide, reverse restore, failure returns visible icon");
        }
    }
}
