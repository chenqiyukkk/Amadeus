using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Amadeus.OrbitNext
{
    // Test model, deliberately independent of Explorer. Only the test executable
    // supplies a launcher. There is no public constructor or arbitrary HWND API.
    internal sealed partial class CrashDrill : IDisposable
    {
        const int Ex = -20, Style = -16, Width = 520, Height = 160, Split = 240;
        const uint Child = 0x40000000, Popup = 0x80000000, Visible = 0x10000000;
        const uint NoActivateTool = 0x08000080, Transparent = 0x20;
        const uint Passive = NoActivateTool | 0x80000 | Transparent | 4; // layered, no parent notifications
        const uint Stay = 1 | 2 | 0x10 | 0x200; // NOSIZE, NOMOVE, NOACTIVATE, NOOWNERZORDER
        const uint Show = 0x40, Changed = 0x20;
        const uint First = 5, Next = 2;
        readonly IntPtr host;
        readonly IntPtr[] original;
        readonly uint parentPid;
        readonly string key;
        readonly int side, views;
        IntPtr surface;

        // Never substitute the real screen, real icon layer or real desktop for
        // a missing fixture. The host must already be verified by the test peer.
        CrashDrill(IntPtr host, uint parentPid, string key, int side, bool shared)
        {
            this.host = host;
            this.parentPid = parentPid;
            this.key = key;
            this.side = side;
            views = shared ? 1 : 2;
            Require((side == 0 || side == 1) && parentPid != GetCurrentProcessId() &&
                TrustedHost(), "fixture identity");
            original = new IntPtr[2 * views];
            IntPtr child = GetWindow(host, First);
            for (int i = 0; i < original.Length; ++i)
            {
                original[i] = child;
                child = GetWindow(child, Next);
            }
            Require(child == IntPtr.Zero && Intact(), "fixture children");
        }

        static Rectangle Area(int side)
        {
            return side == 0 ? new Rectangle(0, 0, Split, Height) :
                new Rectangle(Split, 0, Width - Split, Height);
        }

        static Rectangle Offscreen()
        {
            var screen = SystemInformation.VirtualScreen;
            return new Rectangle(checked(screen.Left - Width - 768), screen.Top - 512, Width, Height);
        }

        static Rectangle Region(int index, int views)
        {
            return views == 1 ? new Rectangle(0, 0, Width, Height) : Area(index % views);
        }

        static Rectangle Absolute(Rectangle result)
        {
            result.Offset(Offscreen().Location);
            return result;
        }

        static bool Owned(IntPtr h, uint pid)
        {
            uint owner;
            return h != IntPtr.Zero && GetWindowThreadProcessId(h, out owner) != 0 && owner == pid;
        }

        static bool Located(IntPtr h, Rectangle box)
        {
            Edges r;
            return GetWindowRect(h, out r) && Rectangle.FromLTRB(r.L, r.T, r.R, r.B) == box &&
                !SystemInformation.VirtualScreen.IntersectsWith(box);
        }

        bool TrustedHost()
        {
            var name = new StringBuilder(32);
            return Owned(host, parentPid) && GetPropW(host, key) == (IntPtr)GetCurrentProcessId() &&
                GetParent(host) == IntPtr.Zero && IsWindowVisible(host) &&
                (GetWindowLongW(host, Style) & (Popup | Child)) == Popup &&
                (GetWindowLongW(host, Ex) & NoActivateTool) == NoActivateTool &&
                GetClassNameW(host, name, name.Capacity) > 0 && name.ToString() == "Static" &&
                Located(host, Offscreen());
        }

        bool Intact()
        {
            if (!TrustedHost()) return false;
            for (int i = 0; i < original.Length; ++i)
            {
                IntPtr h = original[i];
                if (!Owned(h, parentPid) || GetParent(h) != host || !IsWindowVisible(h) ||
                    !Located(h, Absolute(Region(i, views)))) return false;
            }
            return true;
        }

        bool Mine()
        {
            uint owner;
            return surface != IntPtr.Zero && GetWindowThreadProcessId(surface, out owner) == GetCurrentThreadId() &&
                owner == GetCurrentProcessId() && GetParent(surface) == host;
        }

        static IntPtr Create(IntPtr parent, Rectangle box, uint style, uint ex)
        {
            IntPtr hwnd = CreateWindowExW(ex, "Static", "", style, box.Left, box.Top, box.Width, box.Height,
                parent, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            Require(Owned(hwnd, GetCurrentProcessId()), "create private window");
            return hwnd;
        }

        void Mount()
        {
            Require(surface == IntPtr.Zero && Intact(), "mount gate");
            surface = Create(host, Area(side), Child, Passive);
            Require(Mine() && Intact() && Located(surface, Absolute(Area(side))) &&
                SetLayeredWindowAttributes(surface, 0, 255, 2) &&
                SetWindowPos(surface, original[views - 1], 0, 0, 0, 0, Stay | Show), "passive child");
        }

        void Raise()
        {
            Require(Intact() && Mine() && Located(surface, Absolute(Area(side))) &&
                GetWindow(original[views - 1], Next) == surface && GetWindow(surface, Next) == original[views] &&
                SetWindowLongW(surface, Ex, Passive & ~Transparent) == Passive && Mine() &&
                SetWindowPos(surface, IntPtr.Zero, 0, 0, 0, 0, Stay | Changed), "raise own child");
        }

        void Lower()
        {
            Require(Intact() && Mine() && GetWindow(host, First) == surface &&
                SetWindowPos(surface, original[views - 1], 0, 0, 0, 0, Stay) && Mine() &&
                SetWindowLongW(surface, Ex, Passive) == (Passive & ~Transparent) && Mine() &&
                SetWindowPos(surface, IntPtr.Zero, 0, 0, 0, 0, Stay | Changed | 4), "restore own child");
        }

        public void Dispose()
        {
            // Even if the simulated icon layer was replaced, never write to the
            // replacement, the old icon window, or the parent.
            if (Mine()) Require(DestroyWindow(surface), "retire own child");
            surface = IntPtr.Zero;
        }

        static void Require(bool test, string step)
        {
            if (!test) throw new InvalidOperationException("Orbit isolated drill: " + step);
        }

        [StructLayout(LayoutKind.Sequential)] struct Edges { internal int L, T, R, B; }
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint relation);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Edges bounds);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern IntPtr GetPropW(IntPtr hwnd, string property);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int GetClassNameW(IntPtr hwnd, StringBuilder name, int capacity);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateWindowExW(uint ex, string className, string title, uint style, int x, int y, int w,
            int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr data);
        [DllImport("user32.dll", ExactSpelling = true)] static extern uint GetWindowLongW(IntPtr h, int index);
        [DllImport("user32.dll", ExactSpelling = true)] static extern uint SetWindowLongW(IntPtr h, int index, uint style);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    }
}
