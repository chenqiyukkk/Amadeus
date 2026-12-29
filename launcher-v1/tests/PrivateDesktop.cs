// Add-Type -Path .\PrivateDesktop.cs  (Windows PowerShell 5.1, C# 5)
// This helper never switches desktops and only observes its own launcher PID.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

public static class PrivateDesktop
{
    const string Inspect = "\u542f\u52a8\u68c0\u67e5\u4e0e\u8bbe\u7f6e";
    const string Progress = "\u6b63\u5728\u66f4\u65b0 Amadeus";
    const uint Timeout = 0x102, WM_GETTEXT = 13, WM_CLOSE = 16;

    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct Startup
    {
        public int cb;
        public string reserved, desktop, title;
        public uint x, y, width, height, cols, rows, fill, flags;
        public ushort show, reservedSize;
        public IntPtr reservedData, stdin, stdout, stderr;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Child
    {
        public IntPtr process, thread;
        public uint pid, tid;
    }
    delegate bool Visit(IntPtr window, IntPtr data);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool CreateProcessW(string exe, StringBuilder command, IntPtr processSecurity,
        IntPtr threadSecurity, bool inherit, uint flags, IntPtr env, string cwd, ref Startup startup, out Child child);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError=true)] static extern uint WaitForSingleObject(IntPtr handle, uint ms);
    [DllImport("kernel32.dll", SetLastError=true)] static extern bool GetExitCodeProcess(IntPtr handle, out uint code);
    [DllImport("user32.dll")] static extern bool EnumDesktopWindows(IntPtr desktop, Visit visit, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr window, Visit visit, IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    static extern int GetClassNameW(IntPtr window, StringBuilder name, int length);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    static extern IntPtr SendMessageTimeoutW(IntPtr window, uint msg, UIntPtr size, [Out] StringBuilder text,
        uint flags, uint waitMs, out UIntPtr result);
    [DllImport("user32.dll")]
    static extern bool PostMessageW(IntPtr window, uint msg, IntPtr wParam, IntPtr lParam);

    static string CheckFixture(string exe)
    {
        if (String.IsNullOrEmpty(exe) || !Path.IsPathRooted(exe) ||
            !String.Equals(exe, Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase) ||
            !String.Equals(Path.GetFileName(exe), "Amadeus.exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Expected absolute launcher-v1 test fixture path.");
        string folder = Path.GetDirectoryName(exe);
        if (!Directory.GetParent(folder).FullName.EndsWith(@"\launcher-v1\tests",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Expected a direct fixture under launcher-v1 tests.");
        string marker = Path.Combine(folder, "fixture.txt");
        if (!File.Exists(exe) || !File.Exists(marker)) throw new IOException("Missing launcher fixture.");
        foreach (string file in new[] { exe, marker })
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Redirected test file.");
        for (var dir = new DirectoryInfo(folder); dir != null; dir = dir.Parent)
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Redirected test directory.");
        return exe;
    }

    sealed class Observer
    {
        public readonly Stopwatch Timer = Stopwatch.StartNew();
        public readonly StringBuilder UI = new StringBuilder();
        public uint Pid;
        readonly HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<IntPtr> closed = new HashSet<IntPtr>();

        bool Owned(IntPtr w)
        {
            uint pid;
            return Timer.ElapsedMilliseconds < 30000 && IsWindowVisible(w) &&
                GetWindowThreadProcessId(w, out pid) != 0 && pid == Pid;
        }

        string Read(IntPtr w)
        {
            var text = new StringBuilder(768);
            UIntPtr result;
            if (!Owned(w) || SendMessageTimeoutW(w, WM_GETTEXT, new UIntPtr((uint)text.Capacity), text,
                0x03, 75, out result) == IntPtr.Zero) return "";
            string s = text.ToString().Trim().Replace('\r', ' ').Replace('\n', ' ');
            if (s.Length > 0 && UI.Length < 2048 && seen.Add(s))
            {
                if (UI.Length > 0) UI.Append(" | ");
                UI.Append(s, 0, Math.Min(s.Length, Math.Max(0, 2048 - UI.Length)));
            }
            return s;
        }

        public bool Window(IntPtr w, IntPtr unused)
        {
            if (!Owned(w)) return true;
            var cls = new StringBuilder(128);
            GetClassNameW(w, cls, cls.Capacity);
            string title = Read(w);
            bool inspect = title == Inspect, progress = title == Progress;
            EnumChildWindows(w, delegate(IntPtr control, IntPtr ignored) {
                string label = Read(control);
                inspect |= label == Inspect;
                progress |= label == Progress;
                return Timer.ElapsedMilliseconds < 30000;
            }, IntPtr.Zero);
            // Both WinForms dialogs use the title "Amadeus". Identify the
            // inspection dialog by its exact heading, never the shared title.
            if (!progress && (cls.ToString() == "#32770" || inspect) && !closed.Contains(w) &&
                Owned(w) && PostMessageW(w, WM_CLOSE, IntPtr.Zero, IntPtr.Zero)) closed.Add(w);
            return Timer.ElapsedMilliseconds < 30000;
        }
    }

    public static string Run(string exe, string args, string cwd)
    {
        exe = CheckFixture(exe);
        if (!Directory.Exists(cwd) || !Path.IsPathRooted(cwd)) throw new ArgumentException("Invalid cwd.");
        string name = "AmadeusLauncherTest_" + Guid.NewGuid().ToString("N");
        IntPtr desktop = CreateDesktopW(name, IntPtr.Zero, IntPtr.Zero, 0, 0x00C3, IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var startup = new Startup { cb = Marshal.SizeOf(typeof(Startup)), desktop = name };
            var command = new StringBuilder("\"" + exe + "\"" + (String.IsNullOrEmpty(args) ? "" : " " + args));
            var observer = new Observer();
            Child child;
            if (!CreateProcessW(exe, command, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero,
                cwd, ref startup, out child)) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                observer.Pid = child.pid;
                while (observer.Timer.ElapsedMilliseconds < 30000)
                {
                    uint status = WaitForSingleObject(child.process, 35);
                    if (status == 0)
                    {
                        uint exit;
                        if (!GetExitCodeProcess(child.process, out exit)) throw new Win32Exception(Marshal.GetLastWin32Error());
                        return "exit=" + exit + ";ms=" + observer.Timer.ElapsedMilliseconds + ";ui=" + observer.UI;
                    }
                    if (status != Timeout) throw new Win32Exception(Marshal.GetLastWin32Error());
                    EnumDesktopWindows(desktop, observer.Window, IntPtr.Zero);
                }
                throw new TimeoutException("Private desktop timeout (30s), PID=" + child.pid + ";ui=" + observer.UI);
            }
            finally { CloseHandle(child.thread); CloseHandle(child.process); }
        }
        finally { CloseDesktop(desktop); }
    }
}
