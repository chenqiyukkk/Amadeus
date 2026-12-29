using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Amadeus")]
[assembly: AssemblyProduct("Amadeus")]
[assembly: AssemblyDescription("Amadeus 桌面助手启动器")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace Amadeus.Launcher
{
    internal enum Mode { Invalid, Product, Native, Experience, SelfTest }
    internal enum Step { Busy, Update, Run, Experience }

    internal sealed class Launcher
    {
        const string LauncherLock = @"Local\Amadeus.Launcher";
        const string PreviewLock = @"Local\Amadeus.Desktop.Preview";
        const string CheckLock = @"Local\Amadeus.Desktop.Check";
        const string HostName = "Amadeus.Desktop";
        const string BuildFile = @"desktop\build.ps1";
        const string Bin = @"desktop\bin";
        const string Cache = @"desktop\.cache";
        const string Pending = Cache + @"\native-rebuild";
        const string HostFile = Bin + @"\" + HostName + ".exe";
        static readonly string[] Required = {
            HostFile, Bin + @"\Amadeus.Actions.dll", Bin + @"\Microsoft.Web.WebView2.Core.dll",
            Bin + @"\Microsoft.Web.WebView2.WinForms.dll", Bin + @"\WebView2Loader.dll"
        };
        readonly string root;
        internal Launcher(string home) { root = Path.GetFullPath(home); }
        internal string At(string path) { return Path.Combine(root, path); }

        internal static string ProjectHome(string directory)
        {
            var here = new DirectoryInfo(directory);
            if (here.Name.Equals("launcher", StringComparison.OrdinalIgnoreCase) &&
                here.Parent != null && here.Parent.Name.Equals("desktop", StringComparison.OrdinalIgnoreCase) &&
                here.Parent.Parent != null) return here.Parent.Parent.FullName;
            return here.FullName;
        }

        [STAThread]
        static int Main(string[] args)
        {
            var mode = Parse(args);
            if (mode == Mode.Invalid) return 2;
            try {
                var app = new Launcher(ProjectHome(AppDomain.CurrentDomain.BaseDirectory));
                if (mode == Mode.SelfTest) return Checks.Run(app);
                bool first;
                // This gate covers the cold-build gap before the actual host acquires its mutex.
                // Merely holding a handle keeps the name alive. Never own a host's mutex.
                using (var gate = new Mutex(false, LauncherLock, out first)) {
                    if (!first) return Busy(mode);
                    return app.Dispatch(mode);
                }
            }
            catch (UnauthorizedAccessException) {
                return Notice(mode, 1, "无法访问启动文件。请将完整项目放在可读写的本地文件夹后重试。");
            }
            catch (Exception) {
                return Notice(mode, 1, "启动未完成。请确认项目文件完整，并查看项目中的 README.md。");
            }
        }

        internal static Mode Parse(string[] args)
        {
            if (args.Length == 0) return Mode.Product;
            if (args.Length != 1) return Mode.Invalid;
            switch (args[0]) {
                case "--verify-native": return Mode.Native;
                case "--verify-experience": return Mode.Experience;
                case "--self-test": return Mode.SelfTest;
                default: return Mode.Invalid;
            }
        }

        internal static bool InUse(string name)
        {
            try { using (Mutex.OpenExisting(name)) return true; }
            catch (WaitHandleCannotBeOpenedException) { return false; }
            catch (UnauthorizedAccessException) { return true; }
        }

        internal static bool BusyHost(Func<string,bool> inUse, Func<string,bool> running)
        {
            return inUse(PreviewLock) || inUse(CheckLock) || running(HostName);
        }

        static bool Running(string name)
        {
            // Older releases may predate the named gates. No enumeration of window titles or paths.
            var found = Process.GetProcessesByName(name);
            foreach (var process in found) process.Dispose();
            return found.Length != 0;
        }

        internal static Step Plan(Mode mode, bool busy, bool update)
        {
            if (mode == Mode.Experience) return Step.Experience;
            if (mode != Mode.Product && mode != Mode.Native) throw new ArgumentException();
            return busy ? Step.Busy : update ? Step.Update : Step.Run;
        }

        // Missing artifacts can be rebuilt. An inaccessible or redirected target must not
        // silently pass as a cache miss, especially when pointing at a script or executable.
        internal bool Exists(string path, bool directory)
        {
            try {
                var attributes = File.GetAttributes(At(path));
                if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                    ((attributes & FileAttributes.Directory) != 0) != directory)
                    throw new IOException();
                return true;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        internal static bool NeedsBuild(Func<string,bool,bool> exists)
        {
            bool cache = exists(Cache, true);
            if (cache && exists(Pending, false)) return true;
            if (!exists(Bin, true)) return true;
            foreach (var path in Required)
                if (!exists(path, false)) return true;
            return false;
        }

        ProcessStartInfo Child(string fileName, string arguments)
        {
            return new ProcessStartInfo(fileName, arguments) {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden, ErrorDialog = false
            };
        }

        internal ProcessStartInfo Build(bool experience)
        {
            // The working directory and executable are separate CreateProcess parameters.
            // No user-supplied string (including the installation path) enters the command line.
            return Child(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                @"-NoLogo -NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File .\desktop\build.ps1 " +
                (experience ? "-CheckExperience" : "-OnLaunch"));
        }

        internal ProcessStartInfo Host(Mode mode)
        {
            if (mode != Mode.Native && mode != Mode.Product) throw new ArgumentException();
            return Child(At(HostFile), mode == Mode.Native
                ? "--local --desktop --verify-native" : "--local --desktop --product");
        }

        int Dispatch(Mode mode)
        {
            bool isolated = mode == Mode.Experience;
            if (isolated && InUse(CheckLock)) return Busy(mode);
            bool busy = !isolated && BusyHost(InUse, Running);
            if (!busy && !Exists("desktop", true)) return Notice(mode, 1, "未找到 desktop 文件夹。请从完整项目目录启动 Amadeus。");
            var step = Plan(mode, busy, !isolated && !busy && NeedsBuild(Exists));
            if (step == Step.Busy) return Busy(mode);
            if (step == Step.Experience || step == Step.Update) {
                if (!Exists(BuildFile, false)) return Notice(mode, 1, "缺少 desktop\\build.ps1，请恢复完整项目后重试。");
                using (var builder = Process.Start(Build(isolated))) {
                    if (mode == Mode.Product && !builder.WaitForExit(1400)) {
                        // A display or icon failure must not detach us from an in-flight update.
                        try { UpdateCard.Wait(builder); }
                        catch (Exception) { /* The status card is optional. Always wait below. */ }
                    }
                    builder.WaitForExit();
                    if (isolated) return builder.ExitCode;
                    if (builder.ExitCode == 3) return Busy(mode);
                    if (builder.ExitCode != 0 || NeedsBuild(Exists))
                        return Notice(mode, 1, "桌面组件准备失败。请检查网络、项目目录写入权限和 .NET Framework 4.8 后重试。");
                }
            }
            if (BusyHost(InUse, Running)) return Busy(mode);
            using (var host = Process.Start(Host(mode))) {
                if (mode == Mode.Native) {
                    host.WaitForExit();
                    return host.ExitCode;
                }
                // Keep the launcher gate until the host takes over or is discoverable by name.
                // A long-running GUI belongs to the host, not this bootstrap process.
                for (int i = 0; i < 40; i++) {
                    if (host.WaitForExit(50)) {
                        if (host.ExitCode == 0 || host.ExitCode == 3) return host.ExitCode;
                        return Notice(mode, 1, "桌面助手未能完成启动。请检查项目文件与 WebView2 运行时后重试。");
                    }
                    if (InUse(PreviewLock)) break;
                }
            }
            return 0;
        }

        static int Busy(Mode mode)
        {
            return Notice(mode, 3, "Amadeus 正在运行或准备启动。请使用系统托盘中的 Amadeus 菜单。\n\n如需更新，请从托盘退出后重新双击启动。");
        }

        static int Notice(Mode mode, int status, string message)
        {
            if (mode == Mode.Product) MessageBox.Show(message, "Amadeus",
                MessageBoxButtons.OK, status == 3 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            return status;
        }
    }
}
