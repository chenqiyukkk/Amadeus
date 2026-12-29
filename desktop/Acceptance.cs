using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        static async Task Until(Func<bool> condition, int ms = 5000)
        {
            var clock = Stopwatch.StartNew();
            while (!condition())
            {
                if (clock.ElapsedMilliseconds > ms) throw new TimeoutException("Timed out waiting for UI state.");
                await Task.Delay(30);
            }
        }

        async Task Ask(string input, string expected, string action = null)
        {
            var count = conversation.Responses;
            Input.Text = input;
            Send.PerformClick();
            await Until(() => !busy);
            if (conversation.Responses != count + 1 || !LocalAlive || Caption.Text != current.text ||
                String.IsNullOrWhiteSpace(current.text) || !expected.Split('|').Any(part => current.text.Contains(part)) ||
                (action != null && current.action != action))
                throw new InvalidOperationException("Unexpected synthetic reply for " + input + " / " + Caption.Text);
            await Task.Delay(90);
            var trace = await Player.Core.ExecuteScriptAsync("[document.body.dataset.state,document.body.dataset.action,checkEvents.at(-1).text===document.querySelector('#caption').textContent || document.querySelector('#caption').hidden]");
            if (!trace.Contains("\"speaking\"") || (action != null && !trace.Contains("\"" + action + "\"")))
                throw new InvalidOperationException("Page did not receive requested state " + trace);
            Check.Write("PASS HTTP + caption + page | " + input + " -> " + current.text + " " + trace);
        }

        async Task ScreenShot(string name)
        {
            using (var bitmap = await Check.Capture(this))
                bitmap.Save(Path.Combine(Program.Output, name + ".png"), ImageFormat.Png);
        }

        async Task Acceptance()
        {
            if (!Program.Verify || !Program.Local) throw new InvalidOperationException();
            Check.Require(LocalAlive && service && !Player.Placeholder, "Owned mock loopback and real avatar");
            Check.Write("Host " + Process.GetCurrentProcess().Id + " / backend " + ServiceId + " / 127.0.0.1:" + backend.Port);
            Check.Write("WebView2 " + Browser.BrowserVersionString + " viewport " +
                await Player.Core.ExecuteScriptAsync("[innerWidth,innerHeight,devicePixelRatio]"));
            SelectScreen(Smallest());
            Check.Require(!Screen.AllScreens.Any(s => Bounds.IntersectsWith(s.Bounds)) && !ShowInTaskbar &&
                selected.DeviceName == Smallest().DeviceName, "Select smallest screen, offscreen isolation; monitors=" + Screen.AllScreens.Length);
            await Player.Core.ExecuteScriptAsync(@"window.checkFrames = 0; window.checkEvents = [];
                addEventListener('amadeus:state', e => checkEvents.push(e.detail));
                (function count(){ checkFrames++; requestAnimationFrame(count); })();");
            await Task.Delay(550);
            Check.Require(await Player.Core.ExecuteScriptAsync("document.body.dataset.ready === 'true'") == "true",
                "First avatar frame ready");
            if (Program.Seed) await FirstRun();
            else await AfterRestart();
            Check.Write("PASS all");
            Check.Passed = true;
        }

        async Task FirstRun()
        {
            Check.Require(!optedIn && !backend.Memory && !File.Exists(database), "Fresh launch has no memory database");
            if (Program.Record)
            {
                var frames = Directory.CreateDirectory(Path.Combine(Program.Data, "frames")).FullName;
                await Recording.Run(this, frames, Check.Write);
                Check.Require(conversation.Responses == 3, "All three recorded replies came over loopback");
                await Until(() => current.state == "idle");
            }
            var idle = await Check.Measure(this, "idle");
            await Ask("请挥手", "你好|嗨", "wave");
            // Begin warm-up at the reply. Waiting for PNG encoding first
            // puts the end of the measurement outside the 3.2 s reply.
            var speaking = Check.Measure(this, "speaking", 1800);
            await Task.Delay(360);
            await ScreenShot("wave");
            var active = await speaking;
            Check.Require(idle > 0 && idle < 18 && active > idle && active < 34 && Player.Rate == 30,
                "Interaction rate rises before returning to idle");
            await Until(() => current.state == "idle");
            Check.Require(await Player.Core.ExecuteScriptAsync("document.body.dataset.state==='idle' && document.body.dataset.action==='none'") == "true",
                "Automatic idle after caption");
            await Ask("请举手", "举手|假设", "raise_hand");
            await Task.Delay(590);
            await ScreenShot("raise-hand");
            await Ask("请点头", "接着说|推理", "nod");
            await Task.Delay(275);
            await ScreenShot("nod");
            interrupt.PerformClick();
            Check.Require(current.state == "idle" && Caption.Text == "已打断。", "Dismiss speaking state");
            Pause.PerformClick();
            await Task.Delay(300);
            Check.Require(Player.Paused && !Player.View.Visible && Player.Rate == 0, "Pause");
            await Check.Measure(this, "pause");
            Pause.PerformClick();
            await Task.Delay(300);
            Check.Require(!Player.Paused && Player.View.Visible && !Player.Core.IsSuspended, "Resume");
            Check.Require(!File.Exists(database), "No SQLite writes during opt-out");
            await Reconnect(true);
            Check.Require(optedIn && backend.Memory && File.Exists(database), "Explicit opt-in opens isolated SQLite");
            Input.Text = "我喜欢蓝色积木";
            Send.PerformClick();
            await Task.Delay(110);
            interrupt.PerformClick();
            await Until(() => !busy && !interrupting);
            await Task.Delay(480);
            Check.Require(interruptedOnServer && current.state == "idle" && Caption.Text == "已打断。" &&
                (await backend.Command("list")).items.Length == 0, "Cancel via /v1/cancel, no late caption or memory");
            await Ask("周一学习3h", "离线");
            await Ask("还记得我周一学了多久吗？", "3 小时", "nod");
            await Ask("更正周一学习3h为4h", "离线");
            await Ask("还记得我周一学了多久吗？", "4 小时", "nod");
            await Ask("每天晚上八点提醒我学日语", "离线");
            await Ask("明天别提醒我学习日语", "离线");
            var items = (await backend.Command("list")).items;
            Check.Require(items.Any(i => i.label.Contains("已更正") && i.text.Contains("3 小时")) &&
                          items.Any(i => i.label.Contains("更正后") && i.text.Contains("4 小时")),
                "SQLite revisions and evidence survived request boundary");
        }

        async Task AfterRestart()
        {
            Check.Require(optedIn && backend.Memory && File.Exists(database), "New host and backend reopened opt-in profile");
            await Ask("还记得我周一学了多久吗？", "4 小时", "nod");
            await ScreenShot("recall");
            await Ask("还记得明天的日语提醒吗？", "别提醒", "nod");
            await Ask("还记得后天的日语提醒吗？", "八点", "nod");
            var rows = (await backend.Command("list")).items;
            using (var dialog = new MemoryWindow(backend, scale))
            {
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(SystemInformation.VirtualScreen.Left - 4500, 0);
                dialog.ShowInTaskbar = false;
                await dialog.Reload();
                dialog.Show();
                dialog.SelectStudySample();
                await Task.Delay(250);
                Check.Require(!SystemInformation.VirtualScreen.IntersectsWith(dialog.Bounds) && dialog.Count == rows.Length &&
                    dialog.Count > 0, "Record browser lists actual local records");
                using (var bitmap = new Bitmap(dialog.Width, dialog.Height))
                {
                    dialog.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                    bitmap.Save(Path.Combine(Program.Output, "memory.png"), ImageFormat.Png);
                }
            }
            var study = rows.First(i => i.kind == "memory" && i.text.Contains("4 小时"));
            Check.Require((await backend.Command("delete", study)).ok &&
                !(await backend.Command("list")).items.Any(i => i.kind == "memory" && i.text.Contains("小时")),
                "Delete study with revision chain");
            await Ask("还记得我周一学了多久吗？", "没找到|没查到");
            Check.Require((await backend.Command("clear")).ok && (await backend.Command("list")).items.Length == 0,
                "Clear isolated test profile");
            await VerifyMemoryReview();
            File.SetAttributes(flag, FileAttributes.ReadOnly);
            try
            {
                await Reconnect(false);
                Check.Require(!LocalAlive && !service && Caption.Text.Contains("本次已停"),
                    "Read-only preference fails closed before it can record more messages");
                await Reconnect(null);
                Check.Require(LocalAlive && !backend.Memory, "Reconnecting cannot undo opt-out in this session");
            }
            finally { File.SetAttributes(flag, FileAttributes.Normal); }
            await Reconnect(false);
            Check.Require(!optedIn && LocalAlive && !backend.Memory, "Disable recording and recall");
            await Ask("我喜欢蓝色积木", "离线");
            using (var viewer = new LocalService(0, database))
            {
                Check.Require(await viewer.Ready() == null && (await viewer.Command("list")).items.Length == 0,
                    "Opted-out chat absent after reopening database");
            }
            using (var owner = new LocalService(0, null))
            {
                Check.Require(await owner.Ready() == null, "Test-owned competing listener");
                await StartLocal(owner.Port);
                Check.Require(LocalAlive && backend.Port != owner.Port && owner.Running && Caption.Text.Contains("已占用"),
                    "Busy port diagnosed, original listener unaffected");
                using (var other = owner.Connect())
                    Check.Require((await other.SendAsync("你好", cancel.Token)).action == "wave", "Competing service still answers");
                await Ask("请点头", "接着说|推理", "nod");
            }
            var old = backend;
            Check.Require((await old.Command("stop")).ok, "Stop only owned backend");
            await Until(() => !old.Running);
            var previousResponses = conversation.Responses;
            Input.Text = "请挥手";
            Send.PerformClick();
            await Until(() => !busy);
            Check.Require(!service && conversation.Responses == previousResponses &&
                Caption.Text.Contains("离线演示") && current.action == "wave", "Service loss labelled fallback");
            await ScreenShot("fallback");
            await Reconnect(null);
            await Ask("请举手", "举手|假设", "raise_hand");
        }
    }
}
