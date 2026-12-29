using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Amadeus")]
[assembly: AssemblyProduct("Amadeus")]
[assembly: AssemblyDescription("Amadeus 桌面助手")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace Amadeus.Entry
{
    internal sealed class Problem : Exception
    {
        internal readonly int Code;
        internal Problem(int code, string text) : base(text) { Code = code; }
        internal static Problem Busy()
        {
            return new Problem(3, "Amadeus 已在运行、启动或检查中。\n\n请使用任务栏右侧的 Amadeus 托盘菜单。如需更新，请先从托盘正常退出，再双击图标。");
        }
        internal static Problem Explain(Exception ex)
        {
            if (ex is Problem) return (Problem)ex;
            if (ex is BadImageFormatException || ex is EndOfStreamException)
                return new Problem(5, "桌面组件损坏或版本不兼容，请重新完整解压同一版本。");
            if (ex is UnauthorizedAccessException || ex is IOException)
                return new Problem(1, "无法读写应用文件。请关闭占用这些文件的窗口，或将完整应用解压到可读写的本地短路径。");
            return new Problem(1, "启动未完成。请确认应用文件完整，按住 Shift 再双击图标可查看启动检查。");
        }
    }

    internal static class Locks
    {
        internal const string Launcher = @"Local\Amadeus.Launcher", Preview = @"Local\Amadeus.Desktop.Preview",
            Check = @"Local\Amadeus.Desktop.Check";
        internal static Mutex Take(string name)
        {
            bool first;
            try {
                var gate = new Mutex(false, name, out first);
                if (first) return gate;
                gate.Dispose();
            } catch (UnauthorizedAccessException) { }
            throw Problem.Busy();
        }
        internal static bool Exists(string name)
        {
            try { using (Mutex.OpenExisting(name)) return true; }
            catch (WaitHandleCannotBeOpenedException) { return false; }
            catch (UnauthorizedAccessException) { return true; }
        }
        internal static bool OlderHost()
        {
            // Legacy releases may not have the Preview gate. Read process names
            // only. No process/window is ever closed or focused by this check.
            var listed = Process.GetProcessesByName("Amadeus.Desktop");
            foreach (var p in listed) p.Dispose();
            return listed.Length != 0;
        }
        internal static bool Busy() { return Exists(Preview) || Exists(Check) || OlderHost(); }
    }

    internal sealed partial class Project
    {
        ProcessStartInfo Child(string file, string arguments)
        {
            return new ProcessStartInfo(file, arguments) {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true, ErrorDialog = false
            };
        }

        // NativeDesktop.StartNative truncates the log, records the current build,
        // then writes "revealed" only after Player.Ready, Shell.Reveal and input
        // initialization. Never combine different launches or different layers.
        string ReadyLayer(int pid, string hostHash, string actionsHash, string scripts, string bundle,
                          DateTime earliest)
        {
            try {
                if (!Exists(Report) || File.GetLastWriteTimeUtc(At(Report)) < earliest) return null;
                using (var data = File.Open(At(Report), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(data)) {
                    long length = data.Length;
                    if (length == 0 || length > 65536) return null;
                    char[] buffer = new char[(int)length + 1];
                    string text = new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
                    if (data.Length != length || !text.EndsWith("\n", StringComparison.Ordinal)) return null;
                    int step = 0;
                    string layer = null;
                    DateTime last = earliest;
                    foreach (var raw in text.Split('\n')) {
                        if (raw.Length == 0) continue;
                        int split = raw.IndexOf(' ');
                        DateTimeOffset stamp;
                        if (split < 0 || !DateTimeOffset.TryParseExact(raw.Substring(0,split), "o",
                            CultureInfo.InvariantCulture, DateTimeStyles.None, out stamp) ||
                            stamp.UtcDateTime < last || stamp.UtcDateTime > DateTime.UtcNow.AddSeconds(1)) return null;
                        last = stamp.UtcDateTime;
                        string line = raw.Substring(split+1).TrimEnd('\r');
                        if (step == 0) {
                            if (!Regex.IsMatch(line, @"^mode=native verify=False displays=[0-9]+ process=" +
                                pid + @" manager=-?[0-9]+$")) return null;
                            step = 1;
                        } else if (line.StartsWith("mode=", StringComparison.Ordinal)) return null;
                        else if (line.StartsWith("host=", StringComparison.Ordinal)) {
                            if (step != 1 || !Regex.IsMatch(line, @"^host=desktop-local build=\S+ sha256=" +
                                hostHash + @" chat=NativeChat voice=muted$")) return null;
                            step = 2;
                        } else if (line.StartsWith("actions-file ", StringComparison.Ordinal)) {
                            if (step != 2 || line != "actions-file sha256=" + actionsHash +
                                " ui=desktop-glass orbit=v2") return null;
                            step = 3;
                        } else if (line.StartsWith("tray=", StringComparison.Ordinal)) {
                            if (step != 3 || !line.StartsWith("tray=created ", StringComparison.Ordinal)) return null;
                            step = 4;
                        } else if (Regex.IsMatch(line, @"^(detached|FAIL|recover|shutdown|SKIP)( |$)")) {
                            layer = null;
                            if (step >= 4) step = 4;
                        } else if (line.StartsWith("attached ", StringComparison.Ordinal)) {
                            if (step < 4 || !line.EndsWith(" alpha=0", StringComparison.Ordinal)) return null;
                            layer = null;
                            step = 5;
                        } else if (line.StartsWith("injected ", StringComparison.Ordinal)) {
                            if (step != 5 || line != scripts) return null;
                            step = 6;
                        } else if (line.StartsWith("served avatar/kurisu2d/bundle.js ", StringComparison.Ordinal)) {
                            if (step != 6 || line != bundle) return null;
                            step = 7;
                        } else if (line.StartsWith("revealed ", StringComparison.Ordinal)) {
                            if (step != 7 || !Regex.IsMatch(line,
                                @"^revealed alpha=255 covered=(True|False) service=(True|False) animated2D=True preview=False layer=-?[1-9][0-9]* servicePid=-?[0-9]+ foregroundUnchanged=(True|False)$"))
                                return null;
                            layer = raw;
                            step = 8;
                        }
                    }
                    return layer;
                }
            }
            catch (IOException) { return null; } // Host may be rewriting its report.
        }

        void StartDesktop()
        {
            bool live = false;
            try {
                if (Locks.Busy()) throw Problem.Busy();
                if (Exists(Pending)) throw new Problem(6, "发现新的待更新版本。请重新双击 Amadeus。");
                var path = At(Bin + "\\" + Host);
                const string Scene = @"avatar\kurisu2d\bundle.js", Bridge = @"desktop\bridge.js",
                             Layout = @"desktop\NativeLayout.js";
                using (File.OpenRead(path))
                using (File.OpenRead(At(Bin + "\\" + Actions)))
                using (File.OpenRead(At(Bridge)))
                using (File.OpenRead(At(Layout)))
                using (var art = File.OpenRead(At(Scene))) {
                    string hash = VerifyBin(Bin, false);
                    if (installed && Identity(Bin) != newId) throw BackupNotice();
                    string actionsHash = Digest(At(Bin + "\\" + Actions));
                    string scripts = "injected bridge=" + TextDigest(File.ReadAllText(At(Bridge))) +
                        " layout=" + TextDigest(File.ReadAllText(At(Layout)));
                    string bundle = "served avatar/kurisu2d/bundle.js bytes=" + art.Length + " sha256=" + Digest(At(Scene));
                    DateTime minimum = DateTime.UtcNow;
                    using (var host = Process.Start(Child(path, "--local --desktop"))) {
                        live = true;
                        var elapsed = Stopwatch.StartNew();
                        string seen = null;
                        long since = 0;
                        while (elapsed.ElapsedMilliseconds < 30000 + 15000) {
                            if (host.WaitForExit(100)) {
                                live = false;
                                if (host.ExitCode == 3) throw Problem.Busy();
                                throw new Problem(7, "桌面程序在确认显示前退出。请检查文件是否完整后重试。");
                            }
                            string layer = Locks.Exists(Locks.Preview) ?
                                ReadyLayer(host.Id, hash, actionsHash, scripts, bundle, minimum) : null;
                            if (layer == null || layer != seen) {
                                seen = layer; since = elapsed.ElapsedMilliseconds;
                            } else if (elapsed.ElapsedMilliseconds - since >= 550) {
                                if (installed) {
                                    canCommit = () => !host.HasExited && Locks.Exists(Locks.Preview) &&
                                        ReadyLayer(host.Id, hash, actionsHash, scripts, bundle, minimum) == seen &&
                                        !host.HasExited;
                                    Commit();
                                    return;
                                }
                                if (!host.HasExited) return;
                            }
                        }
                        throw new Problem(8, "桌面程序仍在运行，但无法确认桌面已显示。请从托盘选择壁纸屏幕或重试。" +
                            (saved ? "\n\n旧版保留在 " + previous + "。若需重试，请先从托盘正常退出。" : ""));
                    }
                }
            }
            catch {
                if (live) {
                    KeepBackup = true;
                    // Never replace a live host. Restore only the retry signal,
                    // retaining the complete previous directory for inspection.
                    try { RetryMarker(); }
                    catch { throw BackupNotice(); }
                }
                else RollBackAfterExit();
                throw;
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 1) return 2;
            string mode = args.Length == 0 ? "" : args[0];
            bool check = mode == "--check", compile = mode == "--check-build";
            if (!check && !compile && mode != "--settings" && mode != "--diagnostics" && args.Length != 0) return 2;
            Project app = null;
            try {
                if (!check && !compile) {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                }
                if (check || compile) {
                    app = new Project();
                    app.Inspect();
                    if (compile) {
                        app.CompileCheck = true;
                        app.CheckInputs();
                        app.Build((n, s) => { });
                    }
                    return check && app.UpdateNeeded ? 10 : app.Warning.Length != 0 ? 11 : 0;
                }
                bool show = mode != "" || (Control.ModifierKeys & Keys.Shift) != 0;
                if (show) {
                    app = new Project();
                    app.Inspect();
                    if (!Dialogs.Inspect(app, Locks.Busy() || Locks.Exists(Locks.Launcher))) return 0;
                }
                using (Locks.Take(Locks.Launcher)) {
                    if (Locks.Busy()) throw Problem.Busy();
                    app = new Project();
                    if (app.Recover()) throw new Problem(6, "已恢复上次升级前的文件，更新请求已保留。请再次双击图标重试。");
                    app.Inspect();
                    if (app.Warning.Length != 0 && !Dialogs.ContinueOffline(app.Warning)) return 11;
                    if (app.UpdateNeeded) Dialogs.Progress(app.Update);
                    app.StartDesktop();
                }
                return 0;
            }
            catch (Exception ex) {
                Problem issue = Problem.Explain(ex);
                if (compile) Console.Error.WriteLine(issue.Message);
                if (!check && !compile) Dialogs.Notice(issue);
                return issue.Code;
            }
            finally { if (app != null) app.Cleanup(); }
        }
    }
}
