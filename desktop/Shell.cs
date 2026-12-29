using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Amadeus
{
    // Explorer owns every window except the disposable surface. This class never
    // hides, reparents or changes the Z-order/style of an Explorer window.
    internal static class Shell
    {
        private const int Style = -16, ExStyle = -20;
        private const uint Child = 0x40000000, Popup = 0x80000000;
        private const uint Layered = 0x80000, NoRedirection = 0x200000;
        private const uint Transparent = 0x20, NoActivate = 0x08000000, AppWindow = 0x40000;
        private const uint SurfaceFlags = Layered | Transparent | NoActivate | 0x80; // WS_EX_TOOLWINDOW
        private const uint FrameChanged = 0x20, NoActivation = 0x10, NoOwnerReorder = 0x200;
        private const int ShowNoActivate = 8;
        private const uint Alpha = 2, PreviousSibling = 3;

        [StructLayout(LayoutKind.Sequential)]
        private struct Edges
        {
            public int Left, Top, Right, Bottom;
            public Rectangle Bounds { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
        }

        private struct Slot
        {
            public IntPtr Parent, Backdrop, InsertAfter;
        }

        private static uint OwnerPid(IntPtr h)
        {
            uint id;
            return GetWindowThreadProcessId(h, out id) == 0 ? 0 : id;
        }

        private static string ClassName(IntPtr h)
        {
            StringBuilder name = new StringBuilder(128);
            return GetClassNameW(h, name, name.Capacity) == 0 ? "" : name.ToString();
        }

        internal static bool Covers(Rectangle bounds, Rectangle window)
        {
            return bounds.Width > 0 && bounds.Height > 0 && window.Width > 0 && window.Height > 0
                && window.X <= bounds.X && window.Y <= bounds.Y
                && (long)window.X + window.Width >= (long)bounds.X + bounds.Width
                && (long)window.Y + window.Height >= (long)bounds.Y + bounds.Height;
        }

        private static bool ContainsScreen(IntPtr h, Rectangle screen)
        {
            Edges r;
            return GetWindowRect(h, out r) && Covers(screen, r.Bounds);
        }

        private static bool Locate(IntPtr root, Rectangle screen, out Slot slot)
        {
            slot = new Slot();
            uint pid = OwnerPid(root);
            if (pid == 0 || ClassName(root) != "Progman") return false;

            IntPtr iconHost = root;
            IntPtr view = FindWindowExW(root, IntPtr.Zero, "SHELLDLL_DefView", null);
            if ((GetWindowLongW(root, ExStyle) & NoRedirection) != 0)
            {
                // Raised desktop: both the icon view and the wallpaper are
                // children of Progman. Only insert between those two layers.
                if (view == IntPtr.Zero || (GetWindowLongW(view, ExStyle) & Layered) == 0)
                    return false;
                slot.Parent = root;
                slot.InsertAfter = view;
                slot.Backdrop = FindWindowExW(root, view, "WorkerW", null);
            }
            else
            {
                // Classic desktop: locate the shell's icon host, then its
                // lower, top-level sibling. Bound the search during shell churn.
                IntPtr scan = IntPtr.Zero;
                for (int n = 0; view == IntPtr.Zero && n < 128; n++)
                {
                    scan = FindWindowExW(IntPtr.Zero, scan, "WorkerW", null);
                    if (scan == IntPtr.Zero) return false;
                    if (OwnerPid(scan) != pid) continue;
                    iconHost = scan;
                    view = FindWindowExW(scan, IntPtr.Zero, "SHELLDLL_DefView", null);
                }
                if (view == IntPtr.Zero) return false;
                slot.Backdrop = FindWindowExW(IntPtr.Zero, iconHost, "WorkerW", null);
                slot.Parent = slot.Backdrop;
                slot.InsertAfter = IntPtr.Zero; // HWND_TOP inside the background only
            }

            return slot.Backdrop != IntPtr.Zero && OwnerPid(slot.Backdrop) == pid
                && OwnerPid(view) == pid && ContainsScreen(slot.Backdrop, screen)
                && ContainsScreen(slot.Parent, screen)
                && FindWindowExW(slot.Backdrop, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero;
        }

        internal static bool MayAttach(out string error)
        {
            error = "无法核实其他壁纸程序状态，未接管桌面。";
            try
            {
                foreach (var name in new[] { "wallpaper32", "wallpaper64", "webwallpaper32", "webwallpaper64", "wallpaperengine", "Lively", "Lively.UI.WinUI" })
                {
                    var matches = System.Diagnostics.Process.GetProcessesByName(name);
                    foreach (var p in matches) p.Dispose();
                    if (matches.Length > 0)
                    {
                        error = "检测到其他动态壁纸程序。已保留现有壁纸，可使用「壁纸预览」。";
                        return false;
                    }
                }
                error = null;
                return true;
            }
            catch (Exception) { return false; }
        }

        // Names alone are not a reliable occupancy check. Inspect the existing
        // Explorer hierarchy as well, including hidden third-party children.
        static bool Available(IntPtr root, Slot slot, IntPtr ours)
        {
            uint shell = OwnerPid(root);
            if (shell == 0 || root != GetShellWindow() || !IsWindowVisible(slot.Backdrop) ||
                !IsWindowVisible(slot.Parent)) return false;
            if (slot.InsertAfter != IntPtr.Zero &&
                (GetWindow(slot.InsertAfter, 2) != (ours == IntPtr.Zero ? slot.Backdrop : ours) ||
                 (ours != IntPtr.Zero && GetWindow(ours, 2) != slot.Backdrop))) return false;
            foreach (var parent in new[] {root, slot.Backdrop}) {
                IntPtr child = GetWindow(parent, 5);
                for (int i = 0; child != IntPtr.Zero; ++i, child = GetWindow(child, 2))
                    if (i >= 128 || (child != ours && OwnerPid(child) != shell)) return false;
            }
            return true;
        }

        internal static bool Ready(Rectangle bounds, out bool raised, out string error)
        {
            IntPtr worker;
            bool conflict;
            return Ready(bounds,out raised,out error,out worker,out conflict);
        }

        internal static bool Ready(Rectangle bounds, out bool raised, out string error,
            out IntPtr worker, out bool conflict)
        {
            raised = false;
            worker = IntPtr.Zero;
            conflict = !MayAttach(out error);
            if (conflict) return false;
            IntPtr root = GetShellWindow();
            Slot slot;
            error = "Explorer 未提供可用的桌面背景层。原壁纸未改动。";
            if (Program.Verify || Screen.FromRectangle(bounds).Bounds != bounds ||
                !Locate(root, bounds, out slot)) return false;
            raised = slot.InsertAfter != IntPtr.Zero;
            error = "Explorer 背景层已被占用、隐藏或层序异常。已保留现有壁纸。";
            if (!Available(root, slot, IntPtr.Zero)) return false;
            worker = slot.Backdrop;
            error = null;
            return true;
        }

        internal static bool TestSafe()
        {
            IntPtr fg = GetForegroundWindow(), root = GetShellWindow();
            return Program.NativeTest && Screen.AllScreens.Length == 1 && !SystemInformation.TerminalServerSession &&
                fg != IntPtr.Zero && root != IntPtr.Zero && fg != root && ClassName(fg) != "WorkerW" &&
                ClassName(fg) != "Shell_TrayWnd" && ClassName(fg) != "Progman";
        }

        // Call only after explicit opt-in. The caller owns and disposes the
        // surface on failure, detach or exit. The control window stays top-level.
        internal static bool Attach(Form surface, Rectangle screenBounds, out string error)
        {
            error = "需要在界面线程提供尚未显示的独立渲染窗口。";
            if (Program.Verify || surface == null || surface.IsDisposed || surface.IsHandleCreated ||
                surface.InvokeRequired || surface.Visible || !surface.TopLevel ||
                surface.FormBorderStyle != FormBorderStyle.None || surface.ShowInTaskbar)
                return false;

            bool raised;
            if (!Ready(screenBounds, out raised, out error)) return false;
            IntPtr root = GetShellWindow();
            error = "所选屏幕或 Explorer 桌面不可用。";
            if (root == IntPtr.Zero || ClassName(root) != "Progman" ||
                Screen.FromRectangle(screenBounds).Bounds != screenBounds) return false;

            Slot slot;
            if (!Locate(root, screenBounds, out slot) || !Available(root,slot,IntPtr.Zero))
            {
                error = "未找到可直接使用的 Explorer 背景图层。";
                return false;
            }
            return Mount(surface, screenBounds, root, slot, h => Healthy(h, screenBounds), out error);
        }

        // Run the same Win32 operations under an application-owned test window.
        // Never send Explorer messages, use a real monitor or accept an external parent here.
        internal static bool TestMount(Surface parent, Surface surface, out string error)
        {
            error = "Test parent must be isolated";
            if (!Program.Verify || !parent.Visible || surface.IsHandleCreated ||
                OwnerPid(parent.Handle) != GetCurrentProcessId() ||
                SystemInformation.VirtualScreen.IntersectsWith(parent.Bounds)) return false;
            var slot = new Slot { Parent = parent.Handle };
            return Mount(surface, parent.Bounds, IntPtr.Zero, slot, h => {
                Edges actual;
                return GetParent(h) == slot.Parent && HasSurfaceStyles(h) &&
                       GetWindowRect(h, out actual) && actual.Bounds == parent.Bounds;
            }, out error);
        }

        static bool Mount(Form surface, Rectangle screenBounds, IntPtr root, Slot slot,
            Func<IntPtr, bool> valid, out string error)
        {
            error = "渲染窗口与桌面 DPI 模式不兼容。";
            IntPtr h;
            try
            {
                IntPtr target = GetWindowDpiAwarenessContext(slot.Parent);
                // Older Explorer windows may use Per-Monitor v1. Scope this
                // change to creation of our own HWND, never across an await.
                if (target == IntPtr.Zero || GetAwarenessFromDpiAwarenessContext(target) != 2) return false;
                IntPtr previous = SetThreadDpiAwarenessContext(target);
                if (previous == IntPtr.Zero) return false;
                try { h = surface.Handle; }
                finally { SetThreadDpiAwarenessContext(previous); }
                if (!AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(h), target)) return false;
            }
            catch (EntryPointNotFoundException) { return false; }

            // All writes below target our own initially invisible HWND. The
            // native style fields are 32 bits even when the handles are 64 bits.
            error = "无法创建不接收鼠标操作的桌面子窗口。";
            if ((!Program.Verify && root != GetShellWindow()) || OwnerPid(h) != GetCurrentProcessId()) return false;
            SetWindowLongW(h, Style, (GetWindowLongW(h, Style) & ~Popup) | Child);
            SetWindowLongW(h, ExStyle, (GetWindowLongW(h, ExStyle) & ~AppWindow) | SurfaceFlags);
            if (!HasSurfaceStyles(h) || !SetLayeredWindowAttributes(h, 0, Program.Native && !Program.Verify ? (byte)0 : (byte)255, Alpha)) return false;
            SetParent(h, slot.Parent);
            int parentError=Marshal.GetLastWin32Error();
            if (GetParent(h) != slot.Parent) {
                NativeReport.Write("attachment refused SetParent win32="+parentError);
                error="无法挂载桌面背景层（Windows "+parentError+"）。可从项目文件夹双击 Amadeus.exe 重试。";
                return false;
            }

            // A zero translation is valid. Verify the final screen rectangle
            // before showing, including monitors left of or above the primary.
            Point local = screenBounds.Location;
            MapWindowPoints(IntPtr.Zero, slot.Parent, ref local, 1);
            error = "渲染图层位置或层级发生变化。";
            if (!SetWindowPos(h, slot.InsertAfter, local.X, local.Y,
                screenBounds.Width, screenBounds.Height, NoActivation | FrameChanged | NoOwnerReorder)
                || !valid(h)) return false;
            ShowWindow(h, ShowNoActivate);
            if (!IsWindowVisible(h) || !valid(h)) return false;
            error = null;
            return true;
        }

        private static bool HasSurfaceStyles(IntPtr h)
        {
            return (GetWindowLongW(h, Style) & (Popup | Child)) == Child
                && (GetWindowLongW(h, ExStyle) & (SurfaceFlags | AppWindow)) == SurfaceFlags;
        }

        internal static bool Reveal(IntPtr h, Rectangle target)
        {
            return Healthy(h, target) && SetLayeredWindowAttributes(h, 0, 255, Alpha);
        }

        internal static IntPtr Foreground() {return GetForegroundWindow();}
        internal static bool OwnLayer(IntPtr h) {
            return h!=IntPtr.Zero && OwnerPid(h)==GetCurrentProcessId();
        }

        internal static bool ShowLayer(IntPtr h, bool show)
        {
            if (h == IntPtr.Zero || OwnerPid(h) != GetCurrentProcessId() || !HasSurfaceStyles(h))
                return false;
            ShowWindow(h, show ? ShowNoActivate : 0);
            return IsWindowVisible(h) == show;
        }

        internal static bool Healthy(IntPtr surfaceHandle, Rectangle screenBounds)
        {
            Slot slot;
            Edges actual;
            return surfaceHandle != IntPtr.Zero && OwnerPid(surfaceHandle) == GetCurrentProcessId()
                && HasSurfaceStyles(surfaceHandle)
                && Screen.FromRectangle(screenBounds).Bounds == screenBounds
                && Locate(GetShellWindow(), screenBounds, out slot)
                && Available(GetShellWindow(), slot, surfaceHandle)
                && GetParent(surfaceHandle) == slot.Parent
                && GetWindowRect(surfaceHandle, out actual) && actual.Bounds == screenBounds
                && (slot.InsertAfter == IntPtr.Zero ||
                    GetWindow(surfaceHandle, PreviousSibling) == slot.InsertAfter);
        }

        // Explorer may insert a fresh WorkerW above our existing child while it
        // crossfades the Windows background. A full WebView teardown is not
        // necessary when only those two siblings have changed order.
        internal static bool BackgroundInserted(IntPtr ours) {
            return ours!=IntPtr.Zero && ClassName(GetWindow(ours,PreviousSibling))=="WorkerW";
        }

        // A read-only check for a short wait, never permission to show, move
        // or reparent a window. RestoreOrder and Healthy remain authoritative.
        internal static bool CanWaitForBackground(IntPtr ours, Rectangle screen)
        {
            if (Program.Verify || !Program.Native || Program.NativeTest || !OwnLayer(ours) ||
                !HasSurfaceStyles(ours) || Screen.FromRectangle(screen).Bounds != screen) return false;
            Edges actual;
            IntPtr root = GetShellWindow();
            uint shell = OwnerPid(root);
            if (root == IntPtr.Zero || shell == 0 || shell == GetCurrentProcessId() ||
                ClassName(root) != "Progman" || (GetWindowLongW(root,ExStyle) & NoRedirection) == 0 ||
                GetParent(ours) != root || !GetWindowRect(ours,out actual) || actual.Bounds != screen)
                return false;
            IntPtr view = GetWindow(root,5);
            return ClassName(view) == "SHELLDLL_DefView" && OwnerPid(view) == shell &&
                BackgroundChain(view,ours,shell,false,128);
        }

        // Refuse any unknown host or child, including hidden ones. Inspection
        // while waiting is allowed for a longer chain than a Z-order repair.
        static bool BackgroundChain(IntPtr view,IntPtr ours,uint shell,bool fixture,int limit)
        {
            bool found = false;
            IntPtr h = GetWindow(view,2);
            for (; h!=IntPtr.Zero; h=GetWindow(h,2)) {
                if (h == ours && !found) { found = true; continue; }
                if (--limit < 0 || OwnerPid(h)!=shell || (!fixture && ClassName(h)!="WorkerW")) return false;
                IntPtr child = GetWindow(h,5);
                for (int n=0; child!=IntPtr.Zero; ++n,child=GetWindow(child,2))
                    if (n >= 128 || OwnerPid(child)!=shell) return false;
            }
            return found;
        }

        static bool RestoreOrder(IntPtr root,IntPtr view,IntPtr worker,IntPtr ours,Rectangle screen,
            uint shell,bool fixture) {
            Edges actual;
            uint self=GetCurrentProcessId();
            if(root==IntPtr.Zero || shell==0 || OwnerPid(root)!=shell ||
                OwnerPid(view)!=shell || OwnerPid(worker)!=shell || OwnerPid(ours)!=self ||
                GetParent(ours)!=root || GetParent(view)!=root || GetParent(worker)!=root ||
                !HasSurfaceStyles(ours) || !GetWindowRect(ours,out actual) || actual.Bounds!=screen ||
                !IsWindowVisible(worker) || !IsWindowVisible(view) || !ContainsScreen(worker,screen) ||
                GetWindow(root,5)!=view || GetWindow(view,2)!=worker)return false;
            if(fixture) {
                if(!Program.Experience || shell!=self || screen.IntersectsWith(SystemInformation.VirtualScreen))return false;
            } else if(Program.Verify || shell==self || root!=GetShellWindow() ||
                ClassName(view)!="SHELLDLL_DefView" || ClassName(worker)!="WorkerW")return false;
            // During consecutive swaps the retiring WorkerW can be on
            // either side of our window. Move only our verified child.
            IntPtr previous=GetWindow(ours,PreviousSibling);
            if (previous==IntPtr.Zero || !BackgroundChain(view,ours,shell,fixture,2)) return false;
            const uint keepSizeAndPosition=1|2;
            return OwnerPid(ours)==self && GetParent(ours)==root && GetWindow(view,2)==worker &&
                (previous==worker || GetWindow(worker,2)==previous) && GetWindow(previous,2)==ours &&
                SetWindowPos(ours,view,0,0,0,0,
                    NoActivation|NoOwnerReorder|keepSizeAndPosition) &&
                GetWindow(view,2)==ours && GetWindow(ours,2)==worker && GetParent(ours)==root &&
                GetWindowRect(ours,out actual) && actual.Bounds==screen && HasSurfaceStyles(ours);
        }
        internal static bool RestoreBackground(IntPtr ours,Rectangle screen) {
            Slot slot;
            IntPtr root=GetShellWindow();
            string reason;
            return !Program.Verify && Program.Native && !Program.NativeTest &&
                Screen.FromRectangle(screen).Bounds==screen && Locate(root,screen,out slot) &&
                slot.Parent==root && slot.InsertAfter!=IntPtr.Zero && MayAttach(out reason) &&
                RestoreOrder(root,slot.InsertAfter,slot.Backdrop,ours,screen,OwnerPid(root),false) &&
                Healthy(ours,screen);
        }
        internal static bool RehearseWorkerSwap(Surface parent,Surface live) {
            if(!Program.Experience || parent.Bounds.IntersectsWith(SystemInformation.VirtualScreen) ||
                OwnerPid(parent.Handle)!=GetCurrentProcessId() || GetParent(live.Handle)!=parent.Handle)return false;
            var hwnd=live.Handle;var root=parent.Handle;var screen=parent.Bounds;
            string error;
            using(var old=new Surface(screen))
            using(var worker=new Surface(screen))
            using(var view=new Surface(screen)) {
                if(!TestMount(parent,old,out error) || !SetWindowPos(old.Handle,hwnd,0,0,0,0,1|2|NoActivation) ||
                    !TestMount(parent,worker,out error) || !TestMount(parent,view,out error))return false;
                if(RestoreOrder(root,worker.Handle,view.Handle,hwnd,screen,GetCurrentProcessId(),true) ||
                    RestoreOrder(root,view.Handle,worker.Handle,hwnd,new Rectangle(0,0,10,10),GetCurrentProcessId(),true))
                    return false;
                if(!RestoreOrder(root,view.Handle,worker.Handle,hwnd,screen,GetCurrentProcessId(),true) ||
                    GetWindow(hwnd,2)!=worker.Handle || GetWindow(worker.Handle,2)!=old.Handle)return false;
                // Both workers have moved above the same live surface.
                return SetWindowPos(hwnd,old.Handle,0,0,0,0,1|2|NoActivation) &&
                    RestoreOrder(root,view.Handle,worker.Handle,hwnd,screen,GetCurrentProcessId(),true) &&
                    live.Handle==hwnd && live.Visible && GetWindow(hwnd,2)==worker.Handle &&
                    GetWindow(worker.Handle,2)==old.Handle;
            }
        }

        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out Edges bounds);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(IntPtr h, StringBuilder name, int capacity);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string className, string title);
        [DllImport("user32.dll")] private static extern IntPtr GetWindowDpiAwarenessContext(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] private static extern bool AreDpiAwarenessContextsEqual(IntPtr a, IntPtr b);
        [DllImport("user32.dll", ExactSpelling = true)] private static extern uint GetWindowLongW(IntPtr h, int index);
        [DllImport("user32.dll", ExactSpelling = true)] private static extern uint SetWindowLongW(IntPtr h, int index, uint value);
        [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll",SetLastError=true)] private static extern IntPtr SetParent(IntPtr h, IntPtr parent);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint relation);
        [DllImport("user32.dll")] private static extern int MapWindowPoints(IntPtr from, IntPtr to, ref Point point, uint count);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int command);
    }
}
