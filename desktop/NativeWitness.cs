using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Amadeus
{
    // Read-only evidence for --verify-native. Never send input or query window text.
    internal static class NativeWitness
    {
        const int Style = -16, ExStyle = -20;
        const uint Child = 0x40000000, Popup = 0x80000000;
        const uint Transparent = 0x20, ToolWindow = 0x80, AppWindow = 0x40000;
        const uint Layered = 0x80000, NoActivate = 0x08000000;
        const uint Required = NoActivate | Transparent | ToolWindow | Layered;
        const uint Root = 2, Previous = 3, FirstChild = 5;
        const uint SkipInvisible = 1, SkipDisabled = 2, SkipTransparent = 4;
        const uint CacheDc = 2, ClipChildren = 8, ClipSiblings = 16;
        static IntPtr inspectedLayer, inspectedList;

        [StructLayout(LayoutKind.Sequential)]
        struct Edges
        {
            internal int Left, Top, Right, Bottom;
            internal Rectangle Bounds { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MonitorInfo
        {
            internal int Size;
            internal Edges Screen, Work;
            internal uint Flags;
        }

        static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Native witness: " + reason);
        }

        internal static bool Gone(IntPtr layer)
        {
            return !IsWindow(layer);
        }

        static uint Owner(IntPtr h)
        {
            uint pid;
            return h != IntPtr.Zero && GetWindowThreadProcessId(h, out pid) != 0 ? pid : 0;
        }

        static IntPtr Find(IntPtr parent, string name)
        {
            return parent == IntPtr.Zero ? IntPtr.Zero : FindWindowExW(parent, IntPtr.Zero, name, null);
        }

        static IntPtr IconHost(IntPtr root, uint shell, bool raised)
        {
            if (root == IntPtr.Zero || shell == 0) return IntPtr.Zero;
            if (raised || Find(root, "SHELLDLL_DefView") != IntPtr.Zero) return root;
            IntPtr candidate = IntPtr.Zero;
            for (int i = 0; i < 128; ++i)
            {
                candidate = FindWindowExW(IntPtr.Zero, candidate, "WorkerW", null);
                if (candidate == IntPtr.Zero) break;
                if (Owner(candidate) == shell && Find(candidate, "SHELLDLL_DefView") != IntPtr.Zero)
                    return candidate;
            }
            return IntPtr.Zero;
        }

        // ChildWindowFromPointEx walks one level only. Convert the same physical
        // point to each parent's client area, including negative monitor origins.
        static bool Hits(IntPtr parent, IntPtr expected, Point point)
        {
            return ScreenToClient(parent, ref point) &&
                ChildWindowFromPointEx(parent, point, SkipInvisible | SkipDisabled | SkipTransparent) == expected;
        }

        static int IconHits(Rectangle target, IntPtr host, IntPtr view, IntPtr list)
        {
            if (host == IntPtr.Zero || view == IntPtr.Zero || list == IntPtr.Zero ||
                !IsWindowVisible(list) || !IsWindowEnabled(host) ||
                !IsWindowEnabled(view) || !IsWindowEnabled(list)) return 0;
            int count = 0;
            for (int y = 1; y <= 3; ++y)
                for (int x = 1; x <= 3; ++x)
                {
                    var point = new Point(target.Left + target.Width * x / 4, target.Top + target.Height * y / 4);
                    if (Hits(host, view, point) && Hits(view, list, point)) ++count;
                }
            return count;
        }

        static bool AtTarget(IntPtr window, Rectangle target)
        {
            Edges rect;
            return GetWindowRect(window, out rect) && rect.Bounds == target;
        }

        static void Describe(StringBuilder output, string role, IntPtr window, uint shell)
        {
            if (output.Length != 0) output.AppendLine();
            output.AppendFormat(CultureInfo.InvariantCulture, "{0}=0x{1:X} visible={2} sameShell={3}",
                role, window.ToInt64(), IsWindowVisible(window), shell != 0 && Owner(window) == shell);
        }

        internal static string Snapshot(IntPtr layer)
        {
            IntPtr root = GetShellWindow();
            uint shell = Owner(root);
            IntPtr host = IconHost(root, shell, false);
            IntPtr view = Find(host, "SHELLDLL_DefView");
            IntPtr list = Find(view, "SysListView32");
            IntPtr background = IntPtr.Zero;
            if (view != IntPtr.Zero)
            {
                if (host == root) background = FindWindowExW(root, view, "WorkerW", null);
                if (background == IntPtr.Zero)
                    background = FindWindowExW(IntPtr.Zero, host, "WorkerW", null);
            }
            IntPtr tray = FindWindowExW(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
            var result = new StringBuilder();
            Describe(result, "Progman", root, shell);
            Describe(result, "iconHost", host, shell);
            Describe(result, "DefView", view, shell);
            Describe(result, "SysListView32", list, shell);
            Describe(result, "WorkerW", background, shell);
            Describe(result, "Shell_TrayWnd", tray, shell);
            if (layer != IntPtr.Zero)
            {
                Describe(result, "layer", layer, shell);
                Describe(result, "parent", GetParent(layer), shell);
                Describe(result, "child", GetWindow(layer, FirstChild), shell);
            }
            return result.ToString();
        }

        // A clipped list-view DC cannot establish final DWM composition. Never
        // fall back to a screen DC, an application DC or a screenshot.
        internal static string Exposed(Rectangle target, string png)
        {
            IntPtr layer = inspectedLayer, list = inspectedList, root = GetShellWindow();
            uint shell = Owner(root);
            if (!Program.NativeTest || layer == IntPtr.Zero || list == IntPtr.Zero || shell == 0 ||
                Owner(layer) != GetCurrentProcessId() || !IsWindowVisible(layer) || !AtTarget(layer, target) ||
                Owner(list) != shell || !IsWindowVisible(list) ||
                Find(Find(IconHost(root, shell, false), "SHELLDLL_DefView"), "SysListView32") != list)
                return "skip: no verified active native layer and desktop icon view";
            string path = Path.Combine(Program.Output, "native-attached.png");
            if (!String.Equals(png, path, StringComparison.OrdinalIgnoreCase))
                return "skip: expected local native capture";
            try
            {
                if (((File.GetAttributes(path) | File.GetAttributes(Program.Output)) & FileAttributes.ReparsePoint) != 0)
                    return "skip: indirect native capture path";
                using (var stream = File.OpenRead(path))
                using (var image = new Bitmap(stream))
                {
                    if (image.RawFormat.Guid != ImageFormat.Png.Guid || image.Size != target.Size)
                        return "skip: native capture format or size mismatch";
                    IntPtr dc = GetDCEx(list, IntPtr.Zero, CacheDc | ClipChildren | ClipSiblings);
                    if (dc == IntPtr.Zero) return "skip: no clipped desktop list DC";
                    try { return CompareGrid(target, image, root, shell, layer, list, dc); }
                    finally { ReleaseDC(list, dc); }
                }
            }
            catch (IOException) { return "skip: native capture unavailable"; }
            catch (UnauthorizedAccessException) { return "skip: native capture inaccessible"; }
            catch (ArgumentException) { return "skip: invalid native capture"; }
            catch (ExternalException) { return "skip: native capture decoding unavailable"; }
        }

        static string CompareGrid(Rectangle target, Bitmap image, IntPtr root, uint shell,
            IntPtr layer, IntPtr list, IntPtr dc)
        {
            int exposed = 0, compared = 0, near = 0;
            for (int row = 1; row <= 5; ++row)
                for (int col = 1; col <= 9; ++col)
                {
                    int x = target.Width * col / 10, y = target.Height * row / 6;
                    var screen = new Point(target.Left + x, target.Top + y);
                    if (WindowFromPoint(screen) != list) continue;
                    ++exposed;
                    Point local = screen;
                    if (!ScreenToClient(list, ref local) || !PtVisible(dc, local.X, local.Y)) continue;
                    if (GetShellWindow() != root || Owner(list) != shell ||
                        Owner(layer) != GetCurrentProcessId() || !IsWindowVisible(layer))
                        return "skip: desktop hierarchy changed";
                    if (WindowFromPoint(screen) != list) continue;
                    uint sample = GetPixel(dc, local.X, local.Y);
                    if (sample == 0xffffffff || WindowFromPoint(screen) != list) continue;
                    Color expected = image.GetPixel(x, y);
                    ++compared;
                    if (Math.Abs((int)(sample & 255) - expected.R) <= 16 &&
                        Math.Abs((int)((sample >> 8) & 255) - expected.G) <= 16 &&
                        Math.Abs((int)((sample >> 16) & 255) - expected.B) <= 16) ++near;
                }
            if (exposed == 0) return "skip: no exposed desktop grid points (0/45)";
            string counts = String.Format(CultureInfo.InvariantCulture,
                "exposed={0}/45 compared={1} near={2} source=ExplorerListDC composite=unverified", exposed, compared, near);
            return compared == 0 ? "skip: no readable clipped points " + counts : counts;
        }

        internal static string Inspect(IntPtr manager, IntPtr layer, IntPtr webview, Rectangle target,
            bool raised, bool paused)
        {
            inspectedLayer = inspectedList = IntPtr.Zero;
            uint self = GetCurrentProcessId();
            int ordinary = 0, tools = 0;
            bool enumerated = EnumWindows(delegate(IntPtr h, IntPtr unused) {
                if (Owner(h) == self && IsWindowVisible(h))
                {
                    uint ex = GetWindowLongW(h, ExStyle);
                    if ((ex & (AppWindow | ToolWindow)) == ToolWindow) ++tools;
                    else ++ordinary;
                }
                return true;
            }, IntPtr.Zero);

            IntPtr root = GetShellWindow();
            uint shell = Owner(root);
            var name = new StringBuilder(64);
            bool progman = shell != 0 && GetClassNameW(root, name, name.Capacity) > 0 && name.ToString() == "Progman";
            IntPtr host = IconHost(root, shell, raised);
            IntPtr view = Find(host, "SHELLDLL_DefView");
            IntPtr list = Find(view, "SysListView32");
            bool icons = progman && Owner(host) == shell && Owner(view) == shell && Owner(list) == shell &&
                GetParent(view) == host && GetParent(list) == view;
            int hits = icons ? IconHits(target, host, view, list) : 0;
            bool managerVisible = IsWindowVisible(manager);
            var log = new StringBuilder();
            log.AppendFormat(CultureInfo.InvariantCulture,
                "target={0},{1},{2}x{3} raised={4} paused={5} layerPresent={6}",
                target.X, target.Y, target.Width, target.Height, raised, paused, layer != IntPtr.Zero).AppendLine();
            log.AppendFormat(CultureInfo.InvariantCulture,
                "managerVisible={0} enumerated={1} visibleOrdinary={2} visibleTools={3}",
                managerVisible, enumerated, ordinary, tools).AppendLine();
            log.AppendFormat(CultureInfo.InvariantCulture,
                "progman={0} shellIconChain={1} defViewListHits={2}/9", progman, icons, hits);
            // A before/after observation must also be possible during shell recovery.
            if (layer == IntPtr.Zero) return log.ToString();

            Require(Owner(manager) == self && !managerVisible, "manager missing or visible");
            Require(enumerated && ordinary == 0, "visible ordinary window or enumeration failed");
            Require(icons && shell != self, "Explorer icon hierarchy missing");
            Require(Owner(layer) == self && GetAncestor(layer, Root) != layer, "layer is foreign or top-level");
            uint style = GetWindowLongW(layer, Style), extended = GetWindowLongW(layer, ExStyle);
            Require((style & (Child | Popup)) == Child, "layer is not a child");
            Require((extended & (Required | AppWindow)) == Required, "layer extended styles");
            Require(IsWindowVisible(layer) == !paused, "layer visibility");

            // FindWindowEx searches lower siblings in Z order. A raised layer must
            // immediately follow DefView and precede the same background WorkerW.
            IntPtr background = raised ? FindWindowExW(root, view, "WorkerW", null)
                : FindWindowExW(IntPtr.Zero, host, "WorkerW", null);
            Require(Owner(background) == shell && Find(background, "SHELLDLL_DefView") == IntPtr.Zero,
                "background WorkerW missing or owns icons");
            IntPtr parent = raised ? root : background;
            Require(GetParent(layer) == parent && GetAncestor(layer, Root) == parent, "wrong layer parent");
            if (raised)
                Require(host == root && GetWindow(layer, Previous) == view &&
                    FindWindowExW(root, layer, "WorkerW", null) == background, "raised sibling order");
            else
                Require(GetAncestor(host, Root) == host && GetAncestor(background, Root) == background,
                    "classic icon host or WorkerW is not top-level");

            var monitor = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            Require(GetMonitorInfoW(MonitorFromWindow(layer, 0), ref monitor) &&
                monitor.Screen.Bounds == target && AtTarget(layer, target), "layer monitor or bounds");
            Require(Owner(webview) == self && GetParent(webview) == layer &&
                GetAncestor(webview, Root) == parent && (GetWindowLongW(webview, Style) & (Child | Popup)) == Child,
                "WebView parent chain");
            Require(IsWindowVisible(webview) == !paused && AtTarget(webview, target), "WebView visibility or bounds");
            Require(hits == 9, "DefView to SysListView32 hits " + hits + "/9");
            Require(GetShellWindow() == root && Owner(layer) == self, "window changed during inspection");

            log.AppendLine().AppendFormat(CultureInfo.InvariantCulture,
                "style=0x{0:X8} exStyle=0x{1:X8} child=True noActivate=True transparent=True toolWindow=True appWindow=False",
                style, extended).AppendLine();
            log.AppendLine(raised ? "order=Progman[DefView>layer>WorkerW]" : "order=iconHost>WorkerW[layer]");
            log.AppendFormat(CultureInfo.InvariantCulture,
                "layerVisible={0} webviewVisible={0} webviewChild=True monitorMatch=True boundsMatch=True", !paused);
            if (Program.NativeTest && !paused)
            {
                inspectedLayer = layer;
                inspectedList = list;
            }
            return log.ToString();
        }

        delegate bool EnumProc(IntPtr window, IntPtr data);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint relation);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Edges bounds);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref Point point);
        [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr h, Point point, uint flags);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern IntPtr GetDCEx(IntPtr h, IntPtr region, uint flags);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool PtVisible(IntPtr dc, int x, int y);
        [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc, int x, int y);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll", ExactSpelling = true)] static extern bool GetMonitorInfoW(IntPtr h, ref MonitorInfo info);
        [DllImport("user32.dll", ExactSpelling = true)] static extern uint GetWindowLongW(IntPtr h, int index);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int GetClassNameW(IntPtr h, StringBuilder name, int capacity);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string name, string title);
    }
}
