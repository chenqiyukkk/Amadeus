// Isolated launch fixture only. Never loads the desktop, tray, web view or service.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

// Desktop build links these sources twice. The simulated executable never
// calls them. Prevent any test from enabling real writes through the adapter.
namespace Amadeus
{
    internal static class Program
    {
        internal static bool Verify { get { return true; } }
        internal static bool ActionCheck { get { return false; } }
        internal static string Root { get { throw new InvalidOperationException(); } }
    }
}

internal static class StubHost
{
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    private static string Stamp(string message, bool historical = false)
    {
        var now = DateTimeOffset.Now;
        return (historical ? now.AddHours(-1) : now).ToString("o") + " " + message + Environment.NewLine;
    }

    private static string Digest(string path)
    {
        using (var hash = SHA256.Create())
        using (var input = File.OpenRead(path))
            return BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "");
    }

    private static string ScriptDigest(string path)
    {
        // NativeReport.Digest(string) hashes the decoded script, without its BOM.
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(
                System.Text.Encoding.UTF8.GetBytes(File.ReadAllText(path)))).Replace("-", "");
    }

    private static void Report(string root, string path, int pid, string mode)
    {
        string exe = Assembly.GetExecutingAssembly().Location;
        string actions = CheckedPath(Path.GetDirectoryName(exe), "Amadeus.Actions.dll");
        string desktop = CheckedPath(root, "desktop");
        string art = CheckedPath(CheckedPath(CheckedPath(root, "avatar"), "kurisu2d"), "bundle.js");
        string injection = "injected bridge=" +
            (mode == "wrong-bridge" ? new string('0',64) : ScriptDigest(CheckedPath(desktop, "bridge.js")))
            + " layout=" + ScriptDigest(CheckedPath(desktop, "NativeLayout.js"));
        string bundle = "served avatar/kurisu2d/bundle.js bytes=" + new FileInfo(art).Length
            + " sha256=" + (mode == "wrong-art" ? new string('0',64) : Digest(art));
        string hostDigest = mode == "wrong-host" ? new string('0',64) : Digest(exe);
        string actionsDigest = mode == "wrong-actions" ? new string('0',64) : Digest(actions);
        string identity = "mode=native verify=False displays=1 process=" +
            (mode == "wrong-pid" ? pid + 1 : pid) + " manager=1";
        string host = "host=desktop-local build=" + File.GetLastWriteTimeUtc(exe).ToString("o") +
            " sha256=" + hostDigest + " chat=NativeChat voice=muted";
        string library = "actions-file sha256=" + actionsDigest + " ui=desktop-glass orbit=v2";
        const string tray = "tray=created hotkey=False managerVisible=False";
        const string attach = "attached raised=False managedVisible=True target={X=0,Y=0,Width=1920,Height=1080} alpha=0";
        const string reveal = "revealed alpha=255 covered=False service=True animated2D=True preview=False layer=101 servicePid=1234 foregroundUnchanged=True";
        const string detach = "detached test surface unavailable";
        string report = "";
        // Fresh mtime and matching PID/digests must not authenticate old records.
        if (mode == "history") {
            foreach (string line in new[] { identity, host, library, tray, attach, injection, bundle, reveal })
                report += Stamp(line, true);
        }
        report += Stamp(identity) + Stamp(host) + Stamp(library);
        if (mode != "no-tray") report += Stamp(tray);
        if (mode == "late") {
            File.WriteAllText(path, report);
            Thread.Sleep(750);
            File.AppendAllText(path, Stamp(attach) + Stamp(injection) + Stamp(bundle) + Stamp(reveal));
            return;
        }
        if (mode != "tray-only" && mode != "history") {
            if (mode != "no-attach") report += Stamp(attach);
            report += Stamp(injection) + Stamp(bundle);
            report += Stamp(mode == "detached" ? detach : reveal);
        }
        File.WriteAllText(path, report);
        // A successful first observation is provisional during the stability window.
        if (mode == "reveal-detached" || mode == "reveal-exit") {
            Thread.Sleep(200);
            if (mode == "reveal-detached") File.AppendAllText(path, Stamp(detach));
        }
    }

    private static string CheckedPath(string folder, string name)
    {
        string path = Path.Combine(folder, name);
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Redirected fixture path.");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        return path;
    }

    private static int Main(string[] args)
    {
        try
        {
            string root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", ".."));
            string fixture = CheckedPath(root, "fixture.txt");
            if (!File.Exists(fixture)) return 91;
            string mode = File.ReadAllText(fixture).Trim();
            int pid;
            using (var self = Process.GetCurrentProcess()) pid = self.Id;
            File.WriteAllLines(CheckedPath(root, "observed.txt"), new[] {
                string.Join(" ", args), Environment.CurrentDirectory,
                GetConsoleWindow() == IntPtr.Zero ? "quiet" : "console", pid.ToString()
            });
            switch (mode)
            {
                case "quick0": return 0;
                case "quick1": return 1;
                case "busy": return 3;
                case "ok": case "no-tray": case "wrong-pid": case "wrong-host": case "wrong-actions":
                case "tray-only": case "no-attach": case "detached": case "reveal-detached":
                case "reveal-exit": case "late": case "history": case "wrong-art": case "wrong-bridge": break;
                default: return 91;
            }

            bool first;
            using (var gate = new Mutex(true, @"Local\Amadeus.Desktop.Preview", out first))
            {
                if (!first) return 3;
                try
                {
                    string cache = CheckedPath(CheckedPath(root, "desktop"), ".cache");
                    Directory.CreateDirectory(cache);
                    Report(root, CheckedPath(cache, "native-desktop.txt"), pid, mode);
                    if (mode == "reveal-exit") return 0;

                    var timer = Stopwatch.StartNew();
                    while (timer.ElapsedMilliseconds < 20000 && !File.Exists(CheckedPath(root, "release.txt")))
                        Thread.Sleep(50);
                    File.WriteAllText(CheckedPath(root, "exited.txt"), pid.ToString());
                    return 0;
                }
                finally { gate.ReleaseMutex(); }
            }
        }
        catch (Exception) { return 92; }
    }
}
