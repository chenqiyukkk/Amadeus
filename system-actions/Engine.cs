using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;

namespace Amadeus
{
    // Adapter for the three host source files linked privately into this DLL.
    internal static class Program
    {
        internal static bool Verify { get { return true; } } // Host recycle path permanently disabled.
        internal static bool ActionCheck { get { return true; } }
        internal static string Root
        {
            get
            {
                var bin = new DirectoryInfo(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location));
                if (bin.Name == "bin" && bin.Parent != null)
                {
                    if (bin.Parent.Name == "system-actions") return bin.Parent.FullName;
                    if (bin.Parent.Name == "desktop" && bin.Parent.Parent != null)
                        return Path.Combine(bin.Parent.Parent.FullName, "system-actions");
                }
                throw new InvalidOperationException("需要从项目 system-actions/bin 或 desktop/bin 加载。");
            }
        }
    }
}

namespace Amadeus.Actions
{
    public sealed partial class Engine : IDisposable
    {
        readonly object gate = new object();
        readonly WindowActions windows;
        readonly DeviceActions devices;
        readonly Catalog catalog;
        readonly FileActions files = new FileActions();
        readonly Agenda agenda;
        readonly Func<long> elapsed;
        Reply current;
        long expires;
        bool paused, closed, busy, pollReported;

        public Engine() : this(null, null, null, null, null, false) { }
        internal Engine(WindowActions fake) : this(fake, null, null, null, null, true) { }
        internal Engine(DeviceActions fake) : this(null, fake, null, null, null, true) { }
        internal Engine(WindowActions win, DeviceActions audio, Catalog apps, Func<long> ticks,
                        Func<DateTime> utc, bool sample)
        {
            var watch = Stopwatch.StartNew();
            elapsed = ticks ?? (() => watch.ElapsedMilliseconds);
            windows = win ?? new WindowActions();
            devices = audio ?? new DeviceActions();
            catalog = apps ?? new Catalog();
            agenda = new Agenda(utc ?? (() => DateTime.UtcNow), elapsed, sample);
        }

        static bool NormalUser()
        {
            using (var user = WindowsIdentity.GetCurrent())
                return user != null && !user.IsSystem && !new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
        }

        Reply Plan(Request r)
        {
            switch (r.Action)
            {
                case "help": return Reply.Read("按动作名和参数选择，? 表示可选项。", Request.Specs.ToDictionary(p => p.Key, p => p.Value));
                case "app.uninstall":
                    return Reply.Preview("请在 Windows 设置的「已安装的应用」自行核对并卸载。没有打开设置或运行卸载程序。",
                        new { name = r.Text("name") });
                case "settings.preview":
                    return Reply.Preview("如有需要，请自行在 Windows 设置中核对并调整。", new { page = r.Text("page") });
                case "system.shutdown": case "system.restart":
                    return Reply.Preview((r.Action == "system.shutdown" ? "关机" : "重新启动") +
                        "可能丢失未保存内容。请先保存，再自行使用开始菜单的电源选项。此处仅预览。");
                case "mode.focus": case "mode.rest":
                    bool focus = r.Action == "mode.focus";
                    int minutes = r.Has("minutes") ? r.Number("minutes") : focus ? 25 : 5;
                    return Reply.Preview((focus ? "专注 " : "休息 ") + minutes +
                        " 分钟。可另选开始倒计时。不会调整窗口、媒体、亮度或通知。",
                        new { minutes, timerSeconds = 60 * minutes,
                            steps = focus ? new[] { "选择一个工作窗口", "按需单独排列", "开始倒计时" } :
                                            new[] { "保存当前进度", "开始倒计时", "离屏放松" } });
            }
            switch (r.Action.Split('.')[0])
            {
                case "window": return windows.Plan(r);
                case "media": case "audio": case "brightness": return devices.Plan(r);
                case "app": case "folder": case "icon": return catalog.Plan(r);
                case "file": return files.Plan(r);
                case "timer": case "reminder": case "note": return agenda.Plan(r);
                default: return Reply.Refuse("未识别的动作。");
            }
        }

        void Invalidate()
        {
            if (current != null) current.Commit = null;
            current = null;
            expires = 0;
        }
        bool Valid(Reply plan)
        {
            return !busy && !closed && !paused && plan != null && ReferenceEquals(plan, current) &&
                   plan.Commit != null && elapsed() < expires;
        }
        static Reply Bad()
        {
            return Reply.Refuse("无法识别动作，或参数不符合规则。没有执行。").Tag("unknown");
        }

        // Only for a trusted, direct native user request. A new request replaces
        // any previous plan, including when parsing fails.
        public Reply Submit(string json)
        {
            lock (gate)
            {
                if (busy) return Reply.Refuse("上一步处理中，请稍后。").Tag("unknown");
                Invalidate();
                if (closed || paused) return Reply.Refuse("会话已暂停或关闭。").Tag("unknown");
                busy = true;
                string action = "unknown";
                try
                {
                    if (!NormalUser()) return Reply.Refuse("仅支持普通权限的用户会话。").Tag(action);
                    string missing;
                    var request = Request.Parse(json, out missing);
                    action = request.Action;
                    if (missing != null) return Reply.Clarify("请明确指定 " + missing + "。").Tag(action);
                    var reply = Plan(request).Tag(action);
                    if (reply.Status == "confirm")
                    {
                        current = reply;
                        expires = elapsed() + 120000;
                    }
                    return reply;
                }
                catch (FormatException) { return Bad(); }
                catch (Exception) { return Reply.Fail("读取或核验失败，请检查权限、设备或本机存储。").Tag(action); }
                finally { busy = false; }
            }
        }

        public Reply SubmitText(string nativeText)
        {
            lock (gate) return Submit(files.SampleCommand(nativeText) ?? NativeText.Encode(nativeText));
        }

        // A suggestion can never be promoted to a plan, even for reads. User
        // selection must come independently from the native UI. No device probe.
        public static Reply Suggest(string json)
        {
            try
            {
                string missing;
                var r = Request.Parse(json, out missing);
                return (missing == null ? Reply.Preview("仅为建议。请在本机自行选择操作和目标。") :
                    Reply.Clarify("缺少 " + missing + "。")).Tag(r.Action);
            }
            catch (Exception) { return Bad(); }
        }
        public static Reply RejectExternal() { return Reply.Refuse("外部内容不能触发本机动作。").Tag("unknown"); }

        public Motion Working(Reply plan)
        {
            lock (gate) return Valid(plan) ? Motion.Map(plan.Action, "working") : null;
        }
        public Reply Confirm(Reply plan)
        {
            lock (gate)
            {
                if (!Valid(plan))
                {
                    if (current != null && current == plan)
                    {
                        Invalidate();
                        return Reply.Refuse("预览已失效，请重新选择。").Tag(plan.Action);
                    }
                    return Reply.Refuse("预览无效、已过期或已处理。请重新选择。").Tag("unknown");
                }
                var commit = plan.Commit;
                Invalidate();
                busy = true;
                try
                {
                    if (!NormalUser()) return Reply.Refuse("当前权限不符合要求。").Tag(plan.Action);
                    return commit().Tag(plan.Action);
                }
                catch (Exception)
                {
                    return Reply.Fail("未能确认结果。请核对本机状态，未自动重试。").Tag(plan.Action);
                }
                finally { busy = false; }
            }
        }

        public Reply Cancel(Reply plan)
        {
            lock (gate)
            {
                if (current == null || plan != current) return Reply.Noop("没有匹配的待确认计划。").Tag("unknown");
                Invalidate();
                return Reply.Cancelled().Tag(plan.Action);
            }
        }
        public Reply Pause(bool value)
        {
            lock (gate)
            {
                paused = value;
                if (paused && current != null) return Cancel(current);
                return Reply.Noop(value ? "已暂停。" : "已解除暂停。").Tag("session");
            }
        }

        // Call from the native scheduler only. A due reply remains until acknowledged.
        // One failure signal per outage prevents a failing disk spamming the UI.
        public Reply Poll()
        {
            lock (gate)
            {
                if (paused || busy || closed) return null;
                try
                {
                    if (!NormalUser()) return null;
                    var due = agenda.Poll();
                    pollReported = false;
                    return due;
                }
                catch (Exception)
                {
                    if (pollReported) return null;
                    pollReported = true;
                    return Reply.Fail("本机提醒存储不可用或已占用。请核对后重新启动。").Tag("reminder.list");
                }
            }
        }
        public bool Acknowledge(Reply shown)
        {
            lock (gate)
            {
                if (paused || closed || busy) return false;
                try { return NormalUser() && agenda.Acknowledge(shown); }
                catch (Exception) { return false; }
            }
        }
        public void Dispose()
        {
            lock (gate)
            {
                if (closed) return;
                closed = true;
                Invalidate();
                try { files.Dispose(); }
                finally { agenda.Dispose(); }
            }
        }
    }
}
