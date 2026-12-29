using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ShellTaskbar
    {
        const string PrimaryBar = "Shell_TrayWnd", SecondaryBar = "Shell_SecondaryTrayWnd";
        const int SW_HIDE = 0, SW_SHOWNA = 8, WM_HOTKEY = 0x0312;
        const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3;

        [StructLayout(LayoutKind.Sequential)]
        struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct MonitorInfo { public int Size; public Rect Screen, Work; public uint Flags; }
        [StructLayout(LayoutKind.Sequential)]
        struct AppBarData
        {
            public int Size;
            public IntPtr Window;
            public uint Callback, Edge;
            public Rect Bounds;
            public IntPtr Param;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr process, int flags, StringBuilder text, ref int count);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint rights, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long start, out long end, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder name, int length);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect bounds);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr display, ref MonitorInfo info);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int action);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr prior, int x, int y, int w, int height, uint flags);
        [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint action, ref AppBarData data);

        static string ImageName(IntPtr process)
        {
            int length = 1024;
            var name = new StringBuilder(length);
            return QueryFullProcessImageNameW(process, 0, name, ref length) ? name.ToString() : "";
        }

        static uint Pid(IntPtr window)
        {
            uint id;
            return window != IntPtr.Zero && GetWindowThreadProcessId(window, out id) != 0 ? id : 0;
        }

        static string ClassOf(IntPtr window)
        {
            var text = new StringBuilder(64);
            return GetClassNameW(window, text, text.Capacity) == 0 ? "" : text.ToString();
        }

        // Query identity only. A replacement shell or another application's
        // window with the same class name must never be shown or hidden.
        static long ExplorerBirth(uint pid)
        {
            IntPtr process = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (process == IntPtr.Zero) return 0;
            try {
                string image = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                long birth, exit, kernel, user;
                return String.Equals(ImageName(process), image, StringComparison.OrdinalIgnoreCase) &&
                    GetProcessTimes(process, out birth, out exit, out kernel, out user) ? birth : 0;
            } finally { CloseHandle(process); }
        }

        static bool IsTray(IntPtr h, uint pid)
        {
            if (h == IntPtr.Zero || pid == 0 || Pid(h) != pid || GetAncestor(h, 2) != h) return false;
            string name = ClassOf(h);
            return name == PrimaryBar || name == SecondaryBar;
        }

        static void RestoreClaim(MemoryMappedViewAccessor view, int row)
        {
            if (view.ReadInt32(row + Claim) != 1) return;
            uint pid = view.ReadUInt32(row + TrayId);
            long birth = view.ReadInt64(row + TrayBirth);
            IntPtr window = new IntPtr(view.ReadInt64(row + TrayWindow));
            if (birth <= 0 || !IsTray(window, pid)) { view.Write(row + Claim, 0); return; }
            long current = ExplorerBirth(pid);
            if (current == 0) return; // identity inconclusive; keep the receipt for a second attempt
            if (birth != current) { view.Write(row + Claim, 0); return; }
            // Order a show behind any in-flight async hide, even if the latter
            // has not yet cleared WS_VISIBLE. No activation or Z-order change.
            if (!IsTray(window, pid)) return;
            ShowWindowAsync(window, SW_SHOWNA);
            for (int n = 0; n < 10; n++) {
                Thread.Sleep(15);
                if (!IsTray(window, pid) || IsWindowVisible(window)) { view.Write(row + Claim, 0); return; }
                if (n == 4) SetWindowPos(window, IntPtr.Zero, 0, 0, 0, 0, 0x4057); // async show, no move/size/activate/Z-order
            }
        }

        static void RestoreClaims(MemoryMappedViewAccessor view)
        {
            int count = Math.Min(MaxScreens, view.ReadInt32(Count));
            for (int i = 0; i < count; i++) RestoreClaim(view, Row(i));
        }

        sealed class ReturnKey : NativeWindow, IDisposable
        {
            internal bool Pressed, Registered;
            internal int Error;
            internal ReturnKey()
            {
                CreateHandle(new CreateParams { Parent = new IntPtr(-3), Caption = "Amadeus.Taskbar.Return" });
                Registered = RegisterHotKey(Handle, 1, 0x4007, 0x7a); // NOREPEAT + Ctrl + Alt + Shift + F11
                if(!Registered)Error=Marshal.GetLastWin32Error();
            }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == 1) { Pressed = true; return; }
                base.WndProc(ref m);
            }
            public void Dispose()
            {
                if (Handle == IntPtr.Zero) return;
                if (Registered) UnregisterHotKey(Handle, 1);
                DestroyHandle();
            }
        }

        // A non-visible, non-activating AppBar changes the monitor work area
        // independently of the smaller, visible Dock. Explorer may continue to
        // reserve its original strip while hidden. Request only the missing part.
        // This never writes the user's auto-hide preference or SPI_SETWORKAREA.
        sealed class Reservation : NativeWindow, IDisposable
        {
            const int Callback = 0x8000 + 416;
            bool registered;
            internal bool Dirty;
            internal Reservation()
            {
                CreateHandle(new CreateParams {
                    Caption = "Amadeus.Taskbar.Area", Style = unchecked((int)0x80000000),
                    ExStyle = 0x080000a0 // NOACTIVATE | TOOLWINDOW | TRANSPARENT
                });
            }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == Callback) {
                    if (m.WParam.ToInt32() == 1) Dirty = true; // ABN_POSCHANGED
                    return;
                }
                base.WndProc(ref m);
            }
            internal bool Set(Rect screen, int desiredTop)
            {
                if (Handle == IntPtr.Zero) return false;
                var data = new AppBarData { Size = Marshal.SizeOf(typeof(AppBarData)), Window = Handle,
                    Callback = Callback, Edge = 3, Bounds = screen }; // ABE_BOTTOM
                if (!registered) {
                    registered = SHAppBarMessage(ABM_NEW, ref data) != UIntPtr.Zero;
                    if (!registered) return false;
                }
                Dirty = false;
                data.Bounds = screen;
                if (SHAppBarMessage(ABM_QUERYPOS, ref data) == UIntPtr.Zero) return false;
                Rect area = data.Bounds;
                if (area.Bottom <= desiredTop) { Unregister(); return true; }
                if (area.Bottom > screen.Bottom || area.Left < screen.Left || area.Right > screen.Right ||
                    area.Right <= area.Left || area.Top > desiredTop) return false;
                data.Bounds.Top = desiredTop;
                if (SHAppBarMessage(ABM_SETPOS, ref data) == UIntPtr.Zero) return false;
                Rect accepted = data.Bounds;
                return accepted.Left >= screen.Left && accepted.Right <= screen.Right && accepted.Right > accepted.Left &&
                    accepted.Top >= desiredTop - 2 && accepted.Bottom <= screen.Bottom && accepted.Bottom > accepted.Top &&
                    SetWindowPos(Handle, IntPtr.Zero, accepted.Left, accepted.Top, accepted.Right - accepted.Left,
                        accepted.Bottom - accepted.Top, 0x14); // NOZORDER | NOACTIVATE
            }
            void Unregister()
            {
                if (!registered) return;
                registered = false;
                var data = new AppBarData { Size = Marshal.SizeOf(typeof(AppBarData)), Window = Handle };
                SHAppBarMessage(ABM_REMOVE, ref data);
            }
            public void Dispose()
            {
                try { Unregister(); }
                finally { if (Handle != IntPtr.Zero) DestroyHandle(); }
            }
        }

        sealed class DockSlot : IDisposable
        {
            internal readonly IntPtr Window;
            internal readonly int RowIndex, Pixels;
            internal IntPtr Monitor, Tray;
            internal MonitorInfo Info;
            internal bool Issued;
            internal int RequestedAt, Attempts, FirstAttempt, AreaChanges, AreaSince;
            Reservation area;
            int registeredTop;
            internal DockSlot(MemoryMappedViewAccessor view, int row)
            {
                RowIndex = row;
                channel=view;
                Window = new IntPtr(view.ReadInt64(row + DockWindow));
                Pixels = view.ReadInt32(row + Height);
            }
            readonly MemoryMappedViewAccessor channel;
            bool HiddenByApp {get{return channel.ReadInt32(RowIndex+Parked)==1;}}
            internal bool Check(uint owner)
            {
                Rect r;
                if (Window == IntPtr.Zero || Pid(Window) != owner || GetAncestor(Window, 2) != Window ||
                    ((!IsWindowVisible(Window) || IsIconic(Window)) && !HiddenByApp && (!IsWindowVisible(Window) || IsIconic(Window))) || !GetWindowRect(Window, out r)) return false;
                IntPtr monitor = MonitorFromWindow(Window, 0);
                if (monitor == IntPtr.Zero || (Monitor != IntPtr.Zero && monitor != Monitor)) return false;
                Monitor = monitor;
                Info.Size = Marshal.SizeOf(typeof(MonitorInfo));
                if (!GetMonitorInfoW(monitor, ref Info)) return false;
                Rect screen = Info.Screen;
                // The visible Dock can be narrower than its reserved strip, and
                // may fall behind a full-screen game while retaining WS_VISIBLE.
                return Pixels > 0 && Pixels <= (screen.Bottom - screen.Top) / 3 &&
                    Math.Min(r.Right, screen.Right) - Math.Max(r.Left, screen.Left) >= 32 &&
                    Math.Min(r.Bottom, screen.Bottom) - Math.Max(r.Top, screen.Bottom - Pixels) >= 8;
            }
            internal bool Reserve()
            {
                if(HiddenByApp) {
                    AreaChanges=0;
                    if(area!=null)Dispose();
                    return true;
                }
                int top = Info.Screen.Bottom - Pixels;
                if (Info.Work.Bottom <= top && (area == null || (registeredTop == top && !area.Dirty))) return true;
                if (AreaChanges == 0 || Age(AreaSince) >= 5000) { AreaSince = Environment.TickCount; AreaChanges = 0; }
                if (++AreaChanges > 8) return false; // avoid an AppBar resize loop
                if (area == null) area = new Reservation();
                registeredTop = top;
                return area.Set(Info.Screen, top);
            }
            internal void Reset()
            {
                Dispose();
                Tray = IntPtr.Zero;
                Issued = false;
                AreaChanges = 0;
            }
            public void Dispose() { if (area != null) { area.Dispose(); area = null; } }
        }

        sealed class NativeLease : IDisposable
        {
            readonly MemoryMappedViewAccessor view;
            readonly ReturnKey key;
            readonly DockSlot[] slots;
            readonly uint owner;
            IntPtr root;
            uint shell;
            long birth;
            bool waiting;
            int since;

            internal NativeLease(MemoryMappedViewAccessor data)
            {
                view = data;
                owner = view.ReadUInt32(ParentId);
                slots = new DockSlot[view.ReadInt32(Count)];
                for (int i = 0; i < slots.Length; ++i) slots[i] = new DockSlot(view, Row(i));
                key = new ReturnKey();
            }

            // Only the selected displays have slots. There is no blanket
            // enumeration or hiding of taskbars on unrelated displays.
            IntPtr OnDisplay(DockSlot slot)
            {
                bool primary = (slot.Info.Flags & 1) != 0;
                IntPtr h = IntPtr.Zero;
                for (int i = 0; i < 64; ++i) {
                    h = FindWindowExW(IntPtr.Zero, h, primary ? PrimaryBar : SecondaryBar, null);
                    if (h == IntPtr.Zero) return h;
                    if (IsTray(h, shell) && (primary || MonitorFromWindow(h, 2) == slot.Monitor)) return h;
                }
                return IntPtr.Zero;
            }

            int AwaitExplorer()
            {
                if (!waiting) { waiting = true; since = Environment.TickCount; }
                return Age(since) <= 3000 ? -1 : ShellGone;
            }

            internal int Update()
            {
                if (key.Pressed) return Escape;
                if (!key.Registered || key.Handle == IntPtr.Zero) { view.Write(Detail,key.Error);return ShortcutBusy; }
                var monitors = new HashSet<IntPtr>();
                foreach (DockSlot slot in slots)
                    if (!slot.Check(owner) || !monitors.Add(slot.Monitor)) return DockGone;
                IntPtr current = GetShellWindow();
                uint pid = Pid(current);
                if (pid == 0 || ClassOf(current) != "Progman") return AwaitExplorer();
                if (current != root || pid != shell) {
                    RestoreClaims(view);
                    foreach (DockSlot slot in slots) slot.Reset();
                    long start = ExplorerBirth(pid);
                    if (start == 0) return ShellGone;
                    root = current;
                    shell = pid;
                    birth = start;
                }
                bool found = false, pending = false;
                foreach (DockSlot slot in slots) {
                    IntPtr h = OnDisplay(slot);
                    int row = slot.RowIndex;
                    if (h != slot.Tray) {
                        RestoreClaim(view, row);
                        if (view.ReadInt32(row + Claim) != 0) return Conflict;
                        slot.Tray = h;
                        slot.Issued = false;
                    }
                    if (h == IntPtr.Zero) {
                        // Secondary taskbars may be disabled in Windows.
                        if ((slot.Info.Flags & 1) != 0) return AwaitExplorer();
                        continue;
                    }
                    if (IsWindowVisible(h)) {
                        if (slot.Issued) {
                            if (Age(slot.RequestedAt) > 1100) return Conflict;
                            pending = true;
                            found = true;
                            continue;
                        }
                        // Respect user changes and back off instead of continuously
                        // fighting Explorer or a second desktop utility.
                        if (slot.Attempts == 0 || Age(slot.FirstAttempt) >= 10000) {
                            slot.Attempts = 0; slot.FirstAttempt = Environment.TickCount;
                        }
                        if (++slot.Attempts > 3) return Conflict;
                        if (view.ReadInt32(Stop) != 0 || !slot.Check(owner) || Pid(GetShellWindow()) != shell ||
                            !IsTray(h, shell) || ExplorerBirth(shell) != birth || !IsWindowVisible(h)) return DockGone;
                        view.Write(row + TrayWindow, h.ToInt64());
                        view.Write(row + TrayId, shell);
                        view.Write(row + TrayBirth, birth);
                        Thread.MemoryBarrier();
                        view.Write(row + Claim, 1);
                        if (view.ReadInt32(Stop) != 0 || !ShowWindowAsync(h, SW_HIDE)) return Conflict;
                        slot.RequestedAt = Environment.TickCount;
                        slot.Issued = true;
                        pending = true;
                    } else slot.Issued = false;
                    // A bar hidden by someone else is never claimed or restored.
                    if (view.ReadInt32(row + Claim) != 0) found = true;
                }
                if (!found) return AwaitExplorer();
                waiting = false;
                if (pending) return -1;
                foreach (DockSlot slot in slots) if (!slot.Reserve()) return AreaFailed;
                return Normal;
            }

            public void Dispose()
            {
                // Show the Windows controls first. A slow Explorer response to
                // ABM_REMOVE must never postpone the emergency recovery request.
                try { RestoreClaims(view); }
                finally {
                    key.Dispose();
                    foreach (DockSlot slot in slots) slot.Dispose();
                }
            }
        }
    }
}
