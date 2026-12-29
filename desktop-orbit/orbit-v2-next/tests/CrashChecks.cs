using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus.OrbitNext
{
    // Call Child(args) first in the isolated [STAThread] test executable.
    // Keep the worker branch and these tests out of the desktop executable.
    internal static class CrashChecks
    {
        internal static void Run() { CrashDrill.RunCases(); }
        internal static bool Child(string[] args) { return CrashDrill.Worker(args); }
    }

    internal sealed partial class CrashDrill
    {
        const string WorkerFlag = "--orbit-next-offscreen-worker";
        const string Prefix = "Amadeus.OrbitNext.Drill.";
        const int SelfExit = 71;
        const int Cycles = 3;
        static int snapshots,probes,cycles,abrupt,replacements,denied;

        // A blocked ReadLine on a cross-process parent/child UI thread could
        // deadlock native window creation. Only these isolated STA threads pump.
        static void Until(Func<bool> done)
        {
            var clock = Stopwatch.StartNew();
            while (!done())
            {
                Require(clock.ElapsedMilliseconds < 8000, "peer timeout");
                Application.DoEvents();
                Thread.Sleep(3);
            }
        }

        static string Read(TextReader channel)
        {
            var line = Task.Run(() => channel.ReadLine());
            Until(() => line.IsCompleted);
            Require(line.Result != null && line.Result.Length <= 80, "private protocol");
            return line.Result;
        }

        // No hostname, PID, window, command or target on the command line.
        // Authenticate the process which created this worker, not a supplied PID.
        static uint ParentPid()
        {
            Basic info;
            uint bytes, server = 0;
            int size = Marshal.SizeOf(typeof(Basic));
            Require(IntPtr.Size == 8 && NtQueryInformationProcess(GetCurrentProcess(), 0, out info,
                size, out bytes) == 0 && bytes == size &&
                GetNamedPipeServerProcessId(GetStdHandle(-11), out server) && server != 0 &&
                server != GetCurrentProcessId() && info.Parent.ToInt64() == server, "private parent pipe");
            IntPtr process = OpenProcess(0x1000, false, server); // QUERY_LIMITED_INFORMATION
            Require(process != IntPtr.Zero, "harness process");
            try
            {
                var path = new StringBuilder(32768);
                int length = path.Capacity;
                Require(QueryFullProcessImageNameW(process, 0, path, ref length) &&
                    String.Equals(path.ToString(), Assembly.GetEntryAssembly().Location,
                        StringComparison.OrdinalIgnoreCase), "same test executable");
            }
            finally { CloseHandle(process); }
            return server;
        }

        // An exact flag is necessary but insufficient. A worker can run only the
        // fixed transcript below, for a host carrying its PID and a fresh nonce.
        internal static bool Worker(string[] args)
        {
            if (args == null || args.Length != 1 || args[0] != WorkerFlag) return false;
            try
            {
                uint parent = ParentPid();
                using (var input = new StreamReader(Console.OpenStandardInput(), Encoding.ASCII))
                using (var output = new StreamWriter(Console.OpenStandardOutput(), Encoding.ASCII) { AutoFlush = true })
                {
                    string[] ticket = Read(input).Split('/');
                    Guid nonce = Guid.Empty;
                    long window = 0;
                    Require(ticket.Length == 3 && Guid.TryParseExact(ticket[0], "N", out nonce) &&
                        Int64.TryParse(ticket[1], NumberStyles.None, CultureInfo.InvariantCulture, out window) &&
                        window > 0 && ticket[2].Length == 1 && "0123".Contains(ticket[2]), "nonce ticket");
                    int mode = ticket[2][0] - '0';
                    string key = Prefix + nonce.ToString("N");
                    if (!Owned((IntPtr)window, parent) || GetPropW((IntPtr)window, key) != (IntPtr)GetCurrentProcessId())
                    {
                        output.WriteLine("declined");
                        return true;
                    }
                    using (var model = new CrashDrill((IntPtr)window, parent, key, mode % 2, mode >= 2))
                    {
                        Action<string> observe = state => {
                            output.WriteLine(state);
                            Require(Read(input) == "next", "fixture acknowledgement");
                        };
                        model.Mount();
                        observe("passive");
                        for (int i = 0; i < Cycles; ++i)
                        {
                            model.Raise();
                            observe("raised");
                            model.Lower();
                            observe("passive");
                        }
                        model.Raise();
                        observe("armed");
                        // No exception, termination API, crash dump or external kill.
                        // Environment.Exit skips the using/finally with the HWND live.
                        if (model.Intact() && model.Mine() && GetWindow(model.host, First) == model.surface)
                            Environment.Exit(SelfExit);
                    }
                    output.WriteLine("stale-retired");
                }
            }
            catch (Exception) { Environment.ExitCode = 72; }
            return true;
        }

        internal static void RunCases()
        {
            Require(Thread.CurrentThread.GetApartmentState() == ApartmentState.STA, "STA");
            snapshots=probes=cycles=abrupt=replacements=denied=0;
            RunCase(0, true, false, true);
            foreach (bool shared in new[] { false, true })
            {
                RunCase(0, shared, false);
                RunCase(1, shared, false);
                RunCase(0, shared, true);
            }
            Require(snapshots==64 && probes==6400 && cycles==18 && abrupt==4 && replacements==2 && denied==1,
                "full drill coverage");
            Console.WriteLine("PASS  {0} normal cycles, {1} abrupt self-exits, {2} replaced views, {3} invalid ticket",
                cycles,abrupt,replacements,denied);
            Console.WriteLine("PASS  {0} local window snapshots, {1} local hit checks",snapshots,probes);
        }

        static IntPtr Sibling(IntPtr host, Rectangle area, IntPtr after)
        {
            IntPtr h = Create(host, area, Child | Visible, 0);
            Require(SetWindowPos(h, after, 0, 0, 0, 0, Stay), "synthetic sibling");
            return h;
        }

        static void RunCase(int side, bool shared, bool replace, bool staleTicket = false)
        {
            string nonce = Guid.NewGuid().ToString("N"), key = Prefix + nonce;
            IntPtr host = Create(IntPtr.Zero, Offscreen(), Popup, NoActivateTool);
            try
            {
                Require(Located(host, Offscreen()), "before showing fixture");
                int views = shared ? 1 : 2;
                var siblings = new IntPtr[2 * views];
                // Either per-display views or a continuous virtual-screen icon
                // view above one continuous background. Only the worker is clipped.
                for (int i = 0; i < siblings.Length; ++i)
                    siblings[i] = Sibling(host, Region(i, views), new IntPtr(1));
                Require(SetWindowPos(host, new IntPtr(1), 0, 0, 0, 0, Stay | Show), "show offscreen");
                Verify(host, siblings, IntPtr.Zero, 0, side, false);
                var settings = new ProcessStartInfo(Assembly.GetEntryAssembly().Location, WorkerFlag) {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true
                };
                using (var peer = Process.Start(settings))
                {
                    Require(peer != null, "worker startup");
                    try
                    {
                        Require(SetPropW(host, key, (IntPtr)peer.Id), "per-worker nonce");
                        peer.StandardInput.AutoFlush = true;
                        if (staleTicket) nonce = Guid.NewGuid().ToString("N");
                        peer.StandardInput.WriteLine(nonce + "/" + host.ToInt64().ToString(CultureInfo.InvariantCulture)
                            + "/" + (side + (shared ? 2 : 0)).ToString(CultureInfo.InvariantCulture));
                        if (staleTicket)
                        {
                            Require(Read(peer.StandardOutput) == "declined", "mismatched nonce rejected");
                            denied++;
                            Until(() => peer.HasExited);
                            Verify(host, siblings, IntPtr.Zero, 0, side, false);
                            return;
                        }
                        Require(Read(peer.StandardOutput) == "passive", "authenticated worker ready");
                        IntPtr own = GetWindow(siblings[views - 1], Next);
                        uint pid = (uint)peer.Id;
                        Verify(host, siblings, own, pid, side, false);
                        for (int i = 0; i < Cycles; ++i)
                        {
                            peer.StandardInput.WriteLine("next");
                            Require(Read(peer.StandardOutput) == "raised", "worker raise");
                            Verify(host, siblings, own, pid, side, true);
                            peer.StandardInput.WriteLine("next");
                            Require(Read(peer.StandardOutput) == "passive", "worker lower");
                            Verify(host, siblings, own, pid, side, false);
                            cycles++;
                        }
                        peer.StandardInput.WriteLine("next");
                        Require(Read(peer.StandardOutput) == "armed", "worker armed");
                        Verify(host, siblings, own, pid, side, true);
                        if (replace)
                        {
                            // Stage the replacement behind its original so even
                            // a shared view never leaves a gap on the other side.
                            IntPtr next = Sibling(host, Region(0, views), siblings[0]);
                            Require(Owned(siblings[0], GetCurrentProcessId()) && DestroyWindow(siblings[0]),
                                "simulate lost view");
                            siblings[0] = next;
                            Verify(host, siblings, own, pid, side, true);
                        }
                        peer.StandardInput.WriteLine("next");
                        if (replace) Require(Read(peer.StandardOutput) == "stale-retired", "stale guard");
                        Until(() => peer.HasExited);
                        Require(peer.ExitCode == (replace ? 0 : SelfExit) && !Owned(own, pid), "worker gone");
                        Verify(host, siblings, IntPtr.Zero, 0, side, false);
                        if (replace) replacements++; else abrupt++;
                    }
                    finally
                    {
                        peer.StandardInput.Close();
                        Until(() => peer.HasExited);
                    }
                }
            }
            finally
            {
                if (Owned(host, GetCurrentProcessId()))
                {
                    RemovePropW(host, key);
                    DestroyWindow(host);
                }
            }
        }

        static void Verify(IntPtr host, IntPtr[] siblings, IntPtr own, uint pid, int side, bool raised)
        {
            Require(Located(host, Offscreen()) && Owned(host, GetCurrentProcessId()) &&
                IsWindowVisible(host), "host retained");
            IntPtr child = GetWindow(host, First);
            int views = siblings.Length / 2;
            for (int i = 0; i < siblings.Length; ++i)
            {
                if (own != IntPtr.Zero && i == (raised ? 0 : views))
                {
                    Require(child == own && Owned(own, pid) && GetParent(own) == host &&
                        Located(own, Absolute(Area(side))) && IsWindowVisible(own) &&
                        GetWindowLongW(own, Ex) == (raised ? Passive & ~Transparent : Passive), "worker slot");
                    child = GetWindow(child, Next);
                }
                Require(child == siblings[i] && Owned(child, GetCurrentProcessId()) &&
                    GetParent(child) == host && IsWindowVisible(child) && Located(child, Absolute(Region(i, views))) &&
                    GetWindowLongW(child, Ex) == 0, "unchanged siblings");
                child = GetWindow(child, Next);
            }
            Require(child == IntPtr.Zero, "no orphan child");
            for (int n = 0; n < 2; ++n)
            {
                var r = Area(n);
                IntPtr expected = raised && n == side ? own : siblings[n % views];
                for (int row = 0; row <= 4; ++row)
                    for (int col = 0; col <= 4; ++col)
                    {
                        var p = new Point(r.X + (r.Width - 1) * col / 4, (r.Height - 1) * row / 4);
                        Require(ChildWindowFromPointEx(host, p, 7) == expected &&
                            ChildWindowFromPointEx(host, p, 0) == expected, "local hit grid");
                        probes+=2;
                    }
            }
            snapshots++;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Basic { internal IntPtr Status, Peb, Mask, Priority, Pid, Parent; }
        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr process, int kind,
            out Basic info, int size, out uint returned);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int which);
        [DllImport("kernel32.dll")] static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint pid);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder path, ref int length);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern bool SetPropW(IntPtr h, string property, IntPtr value);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern IntPtr RemovePropW(IntPtr h, string property);
        [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr host, Point point, uint flags);
    }
}
