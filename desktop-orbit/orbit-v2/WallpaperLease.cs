using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace Amadeus.OrbitV2
{
    // UI thread only. Host has already verified the internal panel, opt-in,
    // desktop exposure, composition and reveal of its opaque wallpaper.
    // The only writable HWND is that same disposable child of Progman.
    internal sealed partial class WallpaperLease : IDisposable
    {
        const int Style = -16, ExStyle = -20;
        const uint Child = 0x40000000, Popup = 0x80000000;
        const uint Layered = 0x80000, Transparent = 0x20, NoRedirection = 0x200000;
        const uint Passive = Layered | Transparent | 0x08000000 | 0x80; // NOACTIVATE + TOOLWINDOW
        const uint AppWindow = 0x40000, Next = 2, FirstChild = 5;
        const uint InPlace = 1 | 2 | 0x10 | 0x200; // NOSIZE, NOMOVE, NOACTIVATE, NOOWNERZORDER
        const uint SameOrder = 4, FrameChanged = 0x20, Hide = 0x80;

        readonly IntPtr surface, root, view, list, worker;
        readonly uint thread, shell, original;
        readonly Rectangle monitor;
        bool released;

        WallpaperLease(IntPtr wallpaper, Rectangle bounds, IntPtr parent,
            IntPtr icons, IntPtr items, IntPtr backdrop)
        {
            surface = wallpaper;
            root = parent;
            view = icons;
            list = items;
            worker = backdrop;
            monitor = bounds;
            thread = GetCurrentThreadId();
            shell = Owner(root);
            original = GetWindowLongW(surface, ExStyle);
        }

        internal static WallpaperLease TryAcquire(IntPtr wallpaper, Rectangle monitor)
        {
            if (wallpaper == IntPtr.Zero || monitor.Width <= 0 || monitor.Height <= 0 ||
                Owner(wallpaper) != GetCurrentProcessId() || !SingleOutput()) return null;

            IntPtr root = GetShellWindow();
            if (root == IntPtr.Zero || Owner(root) == GetCurrentProcessId() || !Named(root, "Progman") ||
                (GetWindowLongW(root, ExStyle) & NoRedirection) == 0) return null;
            // Only the raised layout known by the host. A classic WorkerW
            // would require reparenting and cannot use this technique.
            IntPtr view = GetWindow(root, FirstChild), worker = GetWindow(wallpaper, Next);
            if (!Named(view, "SHELLDLL_DefView") || !Named(worker, "WorkerW") ||
                (GetWindowLongW(view, ExStyle) & Layered) == 0) return null;
            IntPtr list = FindWindowExW(view, IntPtr.Zero, "SysListView32", null);
            var lease = new WallpaperLease(wallpaper, monitor, root, view, list, worker);
            if (!lease.SameDisplay() || !lease.Valid(false) || !lease.Exposed(false) || !lease.SelectionClear()) return null;
            return lease.Raise(() => lease.SameDisplay() && lease.Exposed(true));
        }

        // Called by the host even when its own chat or tiles cover sample points.
        internal bool Healthy { get { return !released && SameDisplay() && Valid(true); } }

        // The shell retains keyboard ownership. Leave its selection visible.
        // LVM_GETSELECTEDCOUNT takes no pointers or item data. A hung list
        // must never stall the UI thread or count as an empty selection.
        internal bool SelectionClear()
        {
            UIntPtr count;
            return !released && Owner(list)==shell && GetParent(list)==view &&
                Named(list,"SysListView32") &&
                SendMessageTimeoutW(list,0x1000+50,IntPtr.Zero,IntPtr.Zero,0x23,35,out count)!=IntPtr.Zero &&
                count==UIntPtr.Zero;
        }

        internal bool ContainsWindow(IntPtr handle)
        {
            // A WebView child can belong to a renderer process.
            return !released && handle != IntPtr.Zero && OwnChild() &&
                (handle == surface || IsChild(surface, handle));
        }

        bool OwnChild()
        {
            uint pid;
            return thread == GetCurrentThreadId() &&
                GetWindowThreadProcessId(surface, out pid) == thread && pid == GetCurrentProcessId() &&
                GetParent(surface) == root && (GetWindowLongW(surface, Style) & (Child | Popup)) == Child;
        }

        bool Valid(bool raised)
        {
            uint key, flags;
            byte alpha;
            Edges bounds;
            if (released || !OwnChild() || shell == 0 || Owner(root) != shell ||
                Owner(view) != shell || Owner(list) != shell || Owner(worker) != shell ||
                GetParent(list) != view || !IsWindowEnabled(list) || !IsWindowVisible(list) ||
                !IsWindowVisible(worker) || !IsWindowVisible(surface) || !IsWindowEnabled(surface) ||
                (original & (Passive | AppWindow)) != Passive ||
                GetWindowLongW(surface, ExStyle) != (raised ? original & ~Transparent : original) ||
                !GetLayeredWindowAttributes(surface, out key, out alpha, out flags) || flags != 2 || alpha != 255 ||
                !GetWindowRect(surface, out bounds) || bounds.Rect != monitor) return false;
            IntPtr first = raised ? surface : view, second = raised ? view : surface;
            return GetWindow(root, FirstChild) == first && GetWindow(first, Next) == second &&
                GetWindow(second, Next) == worker && ShellChildren(GetWindow(worker, Next)) &&
                ShellChildren(GetWindow(worker, FirstChild));
        }

        bool ShellChildren(IntPtr child)
        {
            for (int i = 0; child != IntPtr.Zero; ++i, child = GetWindow(child, Next))
                if (i >= 128 || Owner(child) != shell) return false;
            return true;
        }

        // Cross-check actual hit testing once on either side of the switch.
        // One positive hit is mandatory. Local chrome may cover other points.
        bool Exposed(bool raised)
        {
            bool found = false;
            for (int row = 1; row <= 3; row++)
                for (int col = 1; col <= 3; col++)
                {
                    var p = new Point(monitor.Left + monitor.Width * col / 4,
                                      monitor.Top + monitor.Height * row / 4);
                    IntPtr hit = WindowFromPoint(p);
                    if (raised ? ContainsWindow(hit) : hit == list) found = true;
                    else if (Owner(hit) != GetCurrentProcessId()) return false;
                }
            return found;
        }

        WallpaperLease Raise(Func<bool> confirm)
        {
            if (!Valid(false)) return null;
            bool keep = false;
            try
            {
                // Block pass-through before the list is visually covered.
                if (SetWindowLongW(surface, ExStyle, original & ~Transparent) != original ||
                    !OwnChild() || !SetWindowPos(surface, IntPtr.Zero, 0, 0, 0, 0, InPlace | FrameChanged) ||
                    !Valid(true) || !confirm() || !Valid(true)) return null;
                keep = true;
                return this;
            }
            finally { if (!keep) Dispose(); }
        }

        public void Dispose()
        {
            if (released) return;
            if (GetCurrentThreadId() != thread) throw new InvalidOperationException("Release Orbit on the wallpaper UI thread.");
            released = true;
            if (!OwnChild()) return;
            // Restore order *before* pass-through. If the old shell vanished,
            // retire only our own surface and let the host remount it.
            bool lowered = Owner(root) == shell && Owner(view) == shell && GetParent(view) == root &&
                SetWindowPos(surface, view, 0, 0, 0, 0, InPlace) && GetWindow(view, Next) == surface;
            if (!OwnChild()) return;
            if (!lowered) HideOwn();
            if (!OwnChild()) return;
            uint style = GetWindowLongW(surface, ExStyle);
            if ((style & Transparent) == 0) SetWindowLongW(surface, ExStyle, style | Transparent);
            if (OwnChild() && (!SetWindowPos(surface, IntPtr.Zero, 0, 0, 0, 0, InPlace | SameOrder | FrameChanged) ||
                GetWindowLongW(surface, ExStyle) != original || GetWindow(view, Next) != surface)) HideOwn();
        }

        void HideOwn()
        {
            if (OwnChild()) SetWindowPos(surface, IntPtr.Zero, 0, 0, 0, 0, InPlace | SameOrder | Hide);
        }

        bool SameDisplay()
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            return GetShellWindow() == root && GetSystemMetrics(80) == 1 && GetSystemMetrics(0x1000) == 0 &&
                (GetWindowLongW(root, ExStyle) & NoRedirection) != 0 &&
                (GetWindowLongW(view, ExStyle) & Layered) != 0 &&
                GetMonitorInfoW(MonitorFromWindow(surface, 0), ref info) && info.Area.Rect == monitor;
        }

        // SM_CMONITORS alone counts a mirrored pair as one. Check active
        // display paths at acquisition, never query the GPU on animation ticks.
        static bool SingleOutput()
        {
            const uint active = 2;
            uint paths, modes;
            if (GetDisplayConfigBufferSizes(active, out paths, out modes) != 0 ||
                paths == 0 || paths > 256 || modes == 0 || modes > 4096) return false;
            var outputs = new DisplayPath[paths];
            return QueryDisplayConfig(active, ref paths, outputs, ref modes, new DisplayMode[modes],
                IntPtr.Zero) == 0 && IsInternal(paths, outputs[0]);
        }

        static bool IsInternal(uint count, DisplayPath output)
        {
            // Same technologies as the host's PanelIdentity check. Never
            // infer a built-in display from its dimensions or primary flag.
            return count == 1 && (output.Flags & 1) != 0 && (output.Technology == 11 ||
                output.Technology == 13 || output.Technology == 0x80000000u);
        }

        static uint Owner(IntPtr h)
        {
            uint pid;
            return h != IntPtr.Zero && GetWindowThreadProcessId(h, out pid) != 0 ? pid : 0;
        }

        static bool Named(IntPtr h, string expected)
        {
            var name = new StringBuilder(64);
            return h != IntPtr.Zero && GetClassNameW(h, name, name.Capacity) > 0 && name.ToString() == expected;
        }

        // Windows SDK DISPLAYCONFIG_PATH_INFO / MODE_INFO array strides.
        [StructLayout(LayoutKind.Explicit, Size = 72)]
        struct DisplayPath
        {
            [FieldOffset(36)] internal uint Technology;
            [FieldOffset(68)] internal uint Flags;
        }
        [StructLayout(LayoutKind.Explicit, Size = 64)]
        struct DisplayMode { [FieldOffset(0)] internal uint Type; }
        [StructLayout(LayoutKind.Sequential)]
        struct Edges
        {
            internal int Left, Top, Right, Bottom;
            internal Rectangle Rect { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct MonitorInfo { internal int Size; internal Edges Area, Work; internal uint Flags; }

        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll", ExactSpelling = true)] static extern bool GetMonitorInfoW(IntPtr h, ref MonitorInfo info);
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths,
            [Out] DisplayPath[] a, ref uint modes, [Out] DisplayMode[] b, IntPtr topology);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll",ExactSpelling=true)]
        static extern IntPtr SendMessageTimeoutW(IntPtr list,uint message,IntPtr w,IntPtr l,uint flags,uint wait,out UIntPtr count);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent, IntPtr child);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint which);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Edges rect);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int GetClassNameW(IntPtr h, StringBuilder name, int length);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string name, string title);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);
        [DllImport("user32.dll", ExactSpelling = true)] static extern uint GetWindowLongW(IntPtr h, int index);
        [DllImport("user32.dll", ExactSpelling = true)] static extern uint SetWindowLongW(IntPtr h, int index, uint style);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    }
}
