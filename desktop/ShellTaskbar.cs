using System;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Amadeus
{
    // One instance per interactive desktop. The caller owns the visible Dock(s).
    // The separate guard owns all taskbar and AppBar changes. There is no persistent
    // Windows state to clean up and no service, login hook or Explorer modification.
    internal sealed partial class ShellTaskbar : IDisposable
    {
        const string GuardArg = "--amadeus-taskbar-guard";
        const string ChannelPrefix = @"Local\Amadeus.Desktop.Taskbar.";
        const int MaxScreens = 16, MaxSilence = 7000, LaunchBudget = 4500;
        const int Waiting = 0, Armed = 1, ActiveState = 2, Returning = 3, Done = 4;
        const int Normal = 0, OwnerExit = 1, TimedOut = 2, Escape = 3, DockGone = 4,
            ShellGone = 5, AreaFailed = 6, Conflict = 7, ShortcutBusy = 8, Failed = 9;
        static readonly string[] Reasons = { "released", "owner-exit", "heartbeat-expired",
            "emergency", "dock-unavailable", "explorer-unavailable", "appbar-unavailable",
            "taskbar-conflict", "recovery-shortcut-busy", "guard-error" };

        // Fixed-size, ephemeral, per-session mailbox. Neither side accepts paths,
        // commands or a window class from the other. The owner publishes its own
        // Dock HWNDs once; the guard records each Explorer HWND BEFORE hiding it.
        const int Bytes = 2048, ParentId = 0, ChildId = 4, Birth = 8, Count = 16,
            Simulate = 20, Beat = 24, Stop = 28, State = 32, Result = 36,
            Confirm = 40, Alive = 44, Probe = 48, Detail = 52, Rows = 64, Stride = 64;
        const int DockWindow = 0, Height = 8, Claim = 12, TrayWindow = 16, TrayId = 24,
            TrayBirth = 32, Parked = 40;
        static int Row(int i) { return Rows + i * Stride; }
        static int Age(int tick) { return unchecked(Environment.TickCount - tick); }

        MemoryMappedFile file;
        MemoryMappedViewAccessor map;
        Process worker;
        bool disposed, testing, starting;
        internal bool Active { get; private set; }
        internal string Reason { get; private set; }

        internal bool TryTakeOver(IntPtr[] dockHandles, int[] bottomPixels)
        {
            if (disposed || starting) return false;
            if (Active) return Pulse();
            if (dockHandles == null || bottomPixels == null || dockHandles.Length == 0 ||
                dockHandles.Length > MaxScreens || dockHandles.Length != bottomPixels.Length)
                return Refuse("invalid-dock-list");
            for (int i = 0; i < dockHandles.Length; i++)
                if (dockHandles[i] == IntPtr.Zero || bottomPixels[i] < 1)
                    return Refuse("invalid-dock");
            return Begin(dockHandles, bottomPixels, false);
        }

        bool Begin(IntPtr[] handles, int[] pixels, bool simulate)
        {
            starting = true;
            testing = simulate;
            Reason = "guard-starting";
            try {
                string id = Guid.NewGuid().ToString("N");
                file = MemoryMappedFile.CreateNew(ChannelPrefix + id, Bytes);
                map = file.CreateViewAccessor(0, Bytes);
                using (var owner = Process.GetCurrentProcess()) {
                    map.Write(ParentId, owner.Id);
                    map.Write(Birth, owner.StartTime.ToFileTimeUtc());
                }
                map.Write(Count, handles.Length);
                map.Write(Simulate, testing ? 1 : 0);
                for (int i = 0; i < handles.Length; i++) {
                    map.Write(Row(i) + DockWindow, handles[i].ToInt64());
                    map.Write(Row(i) + Height, pixels[i]);
                }
                map.Write(Beat, Environment.TickCount);
                worker = StartWorker(GuardArg, id);
                map.Write(ChildId, worker.Id);
                int begin = Environment.TickCount;
                while (Age(begin) < LaunchBudget && !worker.HasExited && map.ReadInt32(Stop) == 0) {
                    int state = map.ReadInt32(State);
                    if (state == ActiveState) { Active = true; Reason = "active"; return true; }
                    if (state >= Returning) break;
                    if (state == Armed) map.Write(Confirm, 1);
                    WaitForGuard(worker);
                }
                return Refuse(Status("guard-not-ready"));
            } catch (Exception ex) { return Refuse("guard-start-" + ex.GetType().Name); }
            finally {
                starting = false;
                if (!Active) CloseGuard();
            }
        }

        static Process StartWorker(string arg, string id)
        {
            return Process.Start(new ProcessStartInfo(Application.ExecutablePath, arg + " " + id) {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
            });
        }

        // Explorer can synchronously broadcast a work-area change while registering
        // an AppBar. Dispatch sent messages only; never pump user input in a wait.
        [StructLayout(LayoutKind.Sequential)]
        struct Msg { public IntPtr window; public uint msg; public IntPtr w, l; public uint time; public int x, y; public uint reserved; }
        [DllImport("user32.dll")] static extern bool PeekMessageW(out Msg m, IntPtr h, uint lo, uint hi, uint flags);
        static void WaitForGuard(Process process)
        {
            Msg msg;
            PeekMessageW(out msg, IntPtr.Zero, 0, 0, 0x00400000); // PM_NOREMOVE | PM_QS_SENDMESSAGE
            process.WaitForExit(12);
        }

        bool Refuse(string why) { Reason = why; return false; }
        string Status(string unavailable)
        {
            int value = map.ReadInt32(Result);
            if(value==ShortcutBusy && map.ReadInt32(Detail)!=0)
                return "recovery-shortcut win32="+map.ReadInt32(Detail);
            return value > 0 && value < Reasons.Length ? Reasons[value] : unavailable;
        }

        // Call on the actual UI thread. A blocked UI must not be kept alive by
        // an unrelated background timer.
        internal bool Pulse()
        {
            if (!Active || starting) return false;
            string why = "guard-lost";
            try {
                if (map.ReadInt32(State) == ActiveState && !worker.HasExited &&
                    Age(map.ReadInt32(Alive)) < MaxSilence && Age(map.ReadInt32(Beat)) < MaxSilence) {
                    map.Write(Beat, Environment.TickCount);
                    return true;
                }
                why = Status("guard-lost");
            } catch (Exception) { }
            CloseGuard();
            return Refuse(why);
        }

        internal void SetDesktopOnly(int index,bool parked) {
            if(!Active || map==null || index<0 || index>=map.ReadInt32(Count))return;
            map.Write(Row(index)+Parked,parked?1:0);
        }

        internal void Release()
        {
            if (starting) { if (map != null) map.Write(Stop, 1); return; }
            if (map == null && worker == null) return;
            CloseGuard();
            Reason = "released";
        }

        void CloseGuard()
        {
            Active = false;
            try {
                if (map != null) map.Write(Stop, 1);
                if (worker != null) {
                    int t = Environment.TickCount;
                    while (!worker.HasExited && Age(t) < 1600) WaitForGuard(worker);
                }
            } catch (Exception) { }
            finally {
                // Covers a killed or stalled guard. Only receipts that still
                // match Explorer's PID, creation time and window class are valid.
                if (!testing && map != null) try { RestoreClaims(map); } catch (Exception) { }
                if (worker != null) { worker.Dispose(); worker = null; }
                if (map != null) { map.Dispose(); map = null; }
                if (file != null) { file.Dispose(); file = null; }
            }
        }

        public void Dispose() { disposed = true; Release(); }

        // Must run before the normal single-instance mutex, WebView and startup
        // logic. Malformed guard invocations exit without starting a second UI.
        internal static bool TryRunGuard(string[] args, out int exitCode)
        {
            exitCode = 0;
            if (args == null || args.Length == 0 || args[0] != GuardArg) return false;
            Guid id;
            exitCode = 4;
            if (args.Length != 2 || !Guid.TryParseExact(args[1], "N", out id)) return true;
            try {
                using (var shared = MemoryMappedFile.OpenExisting(ChannelPrefix + id.ToString("N"),
                    MemoryMappedFileRights.ReadWrite))
                using (var view = shared.CreateViewAccessor(0, Bytes))
                using (var self = Process.GetCurrentProcess()) {
                    int start = Environment.TickCount;
                    while (view.ReadInt32(ChildId) == 0 && Age(start) < 1000) Thread.Sleep(10);
                    if (view.ReadInt32(ChildId) != self.Id || view.ReadInt32(ParentId) == self.Id ||
                        view.ReadInt32(State) != Waiting || view.ReadInt32(Count) < 1 ||
                        view.ReadInt32(Count) > MaxScreens || view.ReadInt32(Stop) != 0) return true;
                    using (var owner = Process.GetProcessById(view.ReadInt32(ParentId))) {
                        if (owner.SessionId != self.SessionId || owner.StartTime.ToFileTimeUtc() != view.ReadInt64(Birth) ||
                            !String.Equals(ImageName(owner.Handle), ImageName(self.Handle), StringComparison.OrdinalIgnoreCase) ||
                            String.IsNullOrEmpty(ImageName(self.Handle))) return true;
                        view.Write(State, Armed);
                        while (view.ReadInt32(Confirm) != 1) {
                            if (Age(start) >= LaunchBudget || view.ReadInt32(Stop) != 0 || owner.WaitForExit(10)) return true;
                        }
                        exitCode = RunGuard(view, owner);
                    }
                }
            } catch (Exception) { exitCode = 5; }
            return true;
        }

        static int RunGuard(MemoryMappedViewAccessor view, Process owner)
        {
            bool simulate = view.ReadInt32(Simulate) != 0;
            int result = Failed;
            NativeLease lease = null;
            try {
                if (!simulate) lease = new NativeLease(view);
                for (;;) {
                    if (view.ReadInt32(Stop) != 0) { result = Normal; break; }
                    if (owner.HasExited) { result = OwnerExit; break; }
                    if (Age(view.ReadInt32(Beat)) >= MaxSilence) { result = TimedOut; break; }
                    if (lease != null) {
                        Application.DoEvents();
                        int status = lease.Update();
                        if (status > 0) { result = status; break; }
                        if (status < 0) { owner.WaitForExit(55); continue; }
                    } else view.Write(Probe, 1);
                    view.Write(Alive, Environment.TickCount);
                    view.Write(State, ActiveState);
                    if (owner.WaitForExit(160)) { result = OwnerExit; break; }
                }
            } catch (Exception) { result = Failed; }
            finally {
                view.Write(Result, result);
                view.Write(State, Returning);
                try {
                    if (lease != null) lease.Dispose();
                    if (simulate) view.Write(Probe, 2);
                } finally { view.Write(State, Done); }
            }
            return result == Failed ? 5 : 0;
        }
    }
}
