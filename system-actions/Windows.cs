using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace Amadeus.Actions
{
    // Only this instance can resolve a list selection. Neither HWND nor PID is
    // accepted from a request. Keep the list on the trusted side of the UI.
    internal sealed class WindowActions
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Box
        {
            internal int Left, Top, Right, Bottom;
            internal int Width { get { return Right - Left; } }
            internal int Height { get { return Bottom - Top; } }
            internal bool Valid
            {
                get
                {
                    return Left >= -1000000 && Top >= -1000000 && Right <= 1000000 && Bottom <= 1000000 &&
                        Right > Left && Bottom > Top;
                }
            }
            internal Box Half(bool left)
            {
                var b = this;
                int middle = Left + Width / 2;
                if (left) b.Right = middle;
                else b.Left = middle;
                return b;
            }
        }

        internal sealed class Frame
        {
            internal IntPtr Handle, Monitor;
            internal uint ProcessId, ThreadId, Dpi;
            internal long Created;
            internal string App, ClassName, State;
            internal Box Rect, Work;
            internal bool Active, Sizable, Minimizable, Maximizable;
            internal bool SameWindow(Frame other)
            {
                return other != null && Handle == other.Handle && ProcessId == other.ProcessId &&
                    ThreadId == other.ThreadId && Created == other.Created && App == other.App &&
                    ClassName == other.ClassName;
            }
            internal bool SameDisplay(Frame other)
            {
                return SameWindow(other) && Monitor == other.Monitor && Dpi == other.Dpi && Work.Equals(other.Work);
            }
            internal bool Unchanged(Frame other)
            {
                // The confirmation dialog itself can change the foreground.
                return SameDisplay(other) && State == other.State && Rect.Equals(other.Rect) &&
                    Sizable == other.Sizable && Minimizable == other.Minimizable && Maximizable == other.Maximizable;
            }
        }

        internal interface IDesktop
        {
            IEnumerable<IntPtr> Enumerate();
            Frame Inspect(IntPtr handle);
            bool Send(IntPtr handle, string action, Box goal);
        }

        internal sealed class Inventory
        {
            public List<object> windows { get; private set; }
            public bool limited { get; internal set; }
            internal Inventory() { windows = new List<object>(); }
        }

        sealed class Selection
        {
            internal int Index;
            internal Frame Snapshot;
        }

        sealed class Layout
        {
            internal Frame Before, After;
        }

        const int Limit = 64;
        readonly IDesktop desktop;
        readonly Dictionary<string, Selection> choices = new Dictionary<string, Selection>(StringComparer.Ordinal);
        readonly Dictionary<IntPtr, Layout> history = new Dictionary<IntPtr, Layout>();
        readonly Stopwatch age = new Stopwatch();

        internal WindowActions() : this(new NativeDesktop()) { }
        internal WindowActions(IDesktop backend) { desktop = backend; }

        Reply List()
        {
            choices.Clear();
            age.Reset();
            var items = new Inventory();
            var next = new Dictionary<string, Selection>();
            var seen = new HashSet<IntPtr>();
            var kept = new Dictionary<IntPtr, Layout>();
            foreach (IntPtr handle in desktop.Enumerate())
            {
                if (!seen.Add(handle)) continue;
                var f = desktop.Inspect(handle);
                if (f == null) continue;
                if (next.Count == Limit) { items.limited = true; break; }
                string id = Guid.NewGuid().ToString("N");
                int index = next.Count + 1;
                next.Add(id, new Selection { Index = index, Snapshot = f });
                Layout last;
                bool undo = history.TryGetValue(handle, out last) && last.After.Unchanged(f);
                if (undo) kept.Add(handle, last);
                items.windows.Add(new {
                    id, index, app = f.App, state = f.State,
                    x = f.Rect.Left, y = f.Rect.Top, width = f.Rect.Width, height = f.Rect.Height, canUndo = undo
                });
            }
            // Once a window disappears or becomes ineligible, an old position
            // must never be offered against a later reuse of the same handle.
            history.Clear();
            foreach (var entry in kept) history.Add(entry.Key, entry.Value);
            foreach (var item in next) choices.Add(item.Key, item.Value);
            age.Restart();
            return Reply.Read(choices.Count == 0 ? "没有找到符合条件的普通窗口。" :
                "请按应用、序号和位置选择一个窗口。无法区分时，请先手动调整位置再刷新。" +
                (items.limited ? "仅列出前 64 个。" : ""), items);
        }

        bool Current(string id, Selection s)
        {
            Selection prior;
            return age.IsRunning && age.Elapsed < TimeSpan.FromMinutes(2) &&
                choices.TryGetValue(id, out prior) && prior == s;
        }

        internal Reply Plan(Request r)
        {
            string op = r.Action;
            if (op == "window.list") return List();
            string id = r.Text("id");
            Selection chosen;
            if (id == null || !choices.TryGetValue(id, out chosen) || !Current(id, chosen))
                return Reply.Clarify("请刷新窗口清单，重新点选一个窗口。");
            var f = desktop.Inspect(chosen.Snapshot.Handle);
            if (!chosen.Snapshot.Unchanged(f))
            {
                choices.Remove(id);
                history.Remove(chosen.Snapshot.Handle);
                return Reply.Fail("窗口或显示布局已变，未操作。请刷新清单。");
            }

            Box goal = f.Rect;
            string label;
            switch (op)
            {
                case "window.close":
                    return Reply.Preview("第 " + chosen.Index + " 项 " + f.App +
                        " 可能有未保存内容。请在该程序中核对、保存并自行关闭。没有发送关闭请求。");
                case "window.focus":
                    if (f.State == "minimized") return Reply.Clarify("请先预览恢复该窗口。");
                    if (f.Active) return Reply.Noop("该窗口已经在前台。");
                    label = "切换到前台";
                    break;
                case "window.minimize":
                    if (f.State == "minimized") return Reply.Noop("窗口已最小化。");
                    if (!f.Minimizable) return Reply.Refuse("该窗口没有最小化按钮。");
                    label = "最小化";
                    break;
                case "window.maximize":
                    if (f.State == "maximized") return Reply.Noop("窗口已最大化。");
                    if (!f.Maximizable) return Reply.Refuse("该窗口没有最大化按钮。");
                    label = "最大化";
                    break;
                case "window.restore":
                    if (f.State == "normal") return Reply.Noop("窗口已经是普通大小。");
                    label = "恢复窗口";
                    break;
                case "window.left": case "window.right": case "window.undo":
                    if (f.State != "normal") return Reply.Clarify("请先恢复普通大小，再排列窗口。");
                    if (!f.Sizable) return Reply.Refuse("该窗口不能调整大小。");
                    if (op == "window.undo")
                    {
                        Layout last;
                        if (!history.TryGetValue(f.Handle, out last) || !last.After.Unchanged(f))
                            return Reply.Noop("没有可安全还原的窗口位置。");
                        goal = last.Before.Rect;
                        label = "还原上次排列前的位置";
                    }
                    else
                    {
                        goal = f.Work.Half(op == "window.left");
                        label = op == "window.left" ? "排列到工作区左半边" : "排列到工作区右半边";
                    }
                    if (!goal.Valid) return Reply.Refuse("无法核实目标区域。");
                    if (goal.Equals(f.Rect)) return Reply.Noop("窗口已在目标位置。");
                    break;
                default: return Reply.Refuse("不支持此窗口动作。");
            }
            string target = "第 " + chosen.Index + " 项 " + f.App;
            string warning = goal.Equals(f.Rect) ? "，可能改变当前输入焦点。" : "，只改变这一个窗口的位置和大小。";
            return Reply.Ask(target + " 将" + label + warning,
                () => Commit(id, chosen, f, op, goal, target, label),
                new { id, index = chosen.Index, app = f.App, state = f.State, x = f.Rect.Left, y = f.Rect.Top,
                    width = f.Rect.Width, height = f.Rect.Height,
                    destination = goal.Equals(f.Rect) ? null : new {
                        x = goal.Left, y = goal.Top, width = goal.Width, height = goal.Height
                    } });
        }

        static bool Reached(string op, Frame before, Frame after, Box goal)
        {
            if (!before.SameWindow(after)) return false;
            switch (op)
            {
                case "window.focus": return after.Active && after.State != "minimized";
                case "window.minimize": return after.State == "minimized";
                case "window.maximize": return after.State == "maximized";
                case "window.restore": return after.State == "normal";
                default: return before.SameDisplay(after) && after.State == "normal" && after.Rect.Equals(goal);
            }
        }

        Reply Commit(string id, Selection chosen, Frame f, string op, Box goal, string target, string label)
        {
            if (!Current(id, chosen)) return Reply.Fail("清单已失效，请重新点选窗口。");
            var now = desktop.Inspect(f.Handle);
            if (!f.Unchanged(now))
            {
                choices.Remove(id);
                history.Remove(f.Handle);
                return Reply.Fail("目标或布局在确认前已变，未执行。");
            }
            if (op == "window.focus" && now.Active) return Reply.Noop("该窗口已在前台。");
            // A successful asynchronous post is not proof of a completed change.
            // Do not retry or automatically undo a change whose result is unclear.
            if (!desktop.Send(f.Handle, op, goal))
                return Reply.Fail("Windows 未接受窗口请求。请手动检查，未尝试强制切换。");
            choices.Remove(id);
            if (op != "window.focus") history.Remove(f.Handle);
            for (int i = 0; i <= 6; ++i)
            {
                if (i > 0) Thread.Sleep(15);
                var after = desktop.Inspect(f.Handle);
                if (!f.SameWindow(after)) break;
                if (!Reached(op, f, after, goal)) continue;
                if (op == "window.left" || op == "window.right")
                {
                    history[f.Handle] = new Layout { Before = f, After = after };
                }
                choices.Add(id, new Selection { Index = chosen.Index, Snapshot = after });
                return op == "window.undo" ? Reply.Undone(target + " 已还原位置。") :
                    Reply.Done(target + " 已" + label + "。");
            }
            return Reply.Pending("已请求窗口操作，暂未核实结果。请刷新清单检查，勿重复提交。");
        }

        // Query-only process and token handles. Never request a title, UI tree,
        // command line, screenshot, key state or clipboard.
        sealed class NativeDesktop : IDesktop
        {
            [StructLayout(LayoutKind.Sequential)]
            struct MonitorInfo { internal int Size; internal Box Bounds, Work; internal uint Flags; }
            delegate bool Visitor(IntPtr hwnd, IntPtr param);
            [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visit, IntPtr param);
            [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
            [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);
            [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
            [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
            [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, int cmd);
            [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
            [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
            [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
            [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
            [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
            static extern int GetClassNameW(IntPtr hwnd, StringBuilder name, int size);
            [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
            static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int index);
            [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Box rect);
            [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
            [DllImport("user32.dll", ExactSpelling = true)] static extern bool GetMonitorInfoW(IntPtr mon, ref MonitorInfo info);
            [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
            [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
            [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
            [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
            [DllImport("kernel32.dll")] static extern void SetLastError(uint value);
            [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
            [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
            [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
            static extern bool QueryFullProcessImageNameW(IntPtr process, int flags, StringBuilder path, ref int size);
            [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr process, out long created,
                out long exit, out long kernel, out long user);
            [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
            [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr token, int kind, IntPtr buffer,
                int length, out int used);
            [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
            [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd, int show);
            [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y,
                int width, int height, uint flags);

            static string OrdinaryUser(IntPtr process)
            {
                IntPtr token;
                if (!OpenProcessToken(process, 8, out token)) return null; // TOKEN_QUERY
                try
                {
                    IntPtr p = Marshal.AllocHGlobal(256);
                    try
                    {
                        int used;
                        foreach (int kind in new[] { 20, 26 }) // Elevation, UIAccess
                            if (!GetTokenInformation(token, kind, p, 4, out used) || used != 4 || Marshal.ReadInt32(p) != 0)
                                return null;
                        if (!GetTokenInformation(token, 25, p, 256, out used) || used < IntPtr.Size ||
                            new SecurityIdentifier(Marshal.ReadIntPtr(p)).Value != "S-1-16-8192") return null;
                        if (!GetTokenInformation(token, 1, p, 256, out used) || used < IntPtr.Size) return null;
                        return new SecurityIdentifier(Marshal.ReadIntPtr(p)).Value;
                    }
                    finally { Marshal.FreeHGlobal(p); }
                }
                finally { CloseHandle(token); }
            }

            public IEnumerable<IntPtr> Enumerate()
            {
                if (OrdinaryUser(GetCurrentProcess()) == null) throw new InvalidOperationException("需要普通权限。");
                var handles = new List<IntPtr>();
                if (!EnumWindows((h, _) => { handles.Add(h); return true; }, IntPtr.Zero))
                    throw new InvalidOperationException("无法查询窗口。");
                return handles;
            }

            static string AppName(IntPtr process)
            {
                int length = 1024;
                var s = new StringBuilder(length);
                if (!QueryFullProcessImageNameW(process, 0, s, ref length) || length <= 0) return null;
                string path = s.ToString();
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (String.IsNullOrEmpty(windows) || path.StartsWith(windows + "\\", StringComparison.OrdinalIgnoreCase))
                    return null;
                string name = Path.GetFileName(path);
                if (name.Length > 80 || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
                foreach (char c in name)
                    if (!Char.IsLetterOrDigit(c) && " .()-_".IndexOf(c) < 0) return null;
                return name;
            }

            public Frame Inspect(IntPtr h)
            {
                if (h == IntPtr.Zero || h == GetDesktopWindow() || h == GetShellWindow() ||
                    !IsWindowVisible(h) || !IsWindowEnabled(h) || GetWindow(h, 4) != IntPtr.Zero) return null;
                int cloaked;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) != 0 || cloaked != 0) return null;
                long style = GetWindowLongPtrW(h, -16).ToInt64();
                SetLastError(0);
                long ex = GetWindowLongPtrW(h, -20).ToInt64();
                // Require captioned, non-child, non-popup windows. Exclude tool,
                // transparent, no-activate and always-on-top windows.
                if ((ex == 0 && Marshal.GetLastWin32Error() != 0) || (style & 0xC0C00000L) != 0x00C00000 ||
                    (ex & 0x080000A8) != 0) return null;
                var f = new Frame { Handle = h };
                f.ThreadId = GetWindowThreadProcessId(h, out f.ProcessId);
                if (f.ThreadId == 0 || f.ProcessId == 0 || f.ProcessId == GetCurrentProcessId()) return null;
                var className = new StringBuilder(256);
                if (GetClassNameW(h, className, 256) <= 0 || className.Length == 255) return null;
                f.ClassName = className.ToString();
                if (f.ClassName == "#32770") return null;
                IntPtr process = OpenProcess(0x1000, false, f.ProcessId); // PROCESS_QUERY_LIMITED_INFORMATION
                if (process == IntPtr.Zero) return null;
                try
                {
                    string own = OrdinaryUser(GetCurrentProcess());
                    if (own == null || own != OrdinaryUser(process)) return null;
                    f.App = AppName(process);
                    long exit, kernel, user;
                    if (f.App == null || !GetProcessTimes(process, out f.Created, out exit, out kernel, out user)) return null;
                }
                finally { CloseHandle(process); }
                f.Monitor = MonitorFromWindow(h, 0);
                f.Dpi = GetDpiForWindow(h);
                var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                if (f.Monitor == IntPtr.Zero || f.Dpi == 0 || !GetMonitorInfoW(f.Monitor, ref info) ||
                    !info.Work.Valid || !GetWindowRect(h, out f.Rect) || !f.Rect.Valid) return null;
                f.Work = info.Work;
                f.Active = GetForegroundWindow() == h;
                f.State = IsIconic(h) ? "minimized" : IsZoomed(h) ? "maximized" : "normal";
                f.Sizable = (style & 0x40000) != 0;
                f.Minimizable = (style & 0x20000) != 0;
                f.Maximizable = (style & 0x10000) != 0;
                uint pid;
                return GetWindowThreadProcessId(h, out pid) == f.ThreadId && pid == f.ProcessId ? f : null;
            }

            public bool Send(IntPtr h, string action, Box goal)
            {
                switch (action)
                {
                    case "window.focus": return SetForegroundWindow(h);
                    case "window.minimize": return ShowWindowAsync(h, 6);
                    case "window.maximize": return ShowWindowAsync(h, 3);
                    case "window.restore": return ShowWindowAsync(h, 9);
                    case "window.left": case "window.right": case "window.undo":
                        // ASYNCWINDOWPOS | NOOWNERZORDER | NOACTIVATE | NOZORDER
                        return SetWindowPos(h, IntPtr.Zero, goal.Left, goal.Top, goal.Width, goal.Height, 0x4214);
                    default: return false;
                }
            }
        }
    }
}
