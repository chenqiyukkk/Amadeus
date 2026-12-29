using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Amadeus
{
    // A fresh, read-only sample per poll. Focus on another monitor has no
    // bearing on this display. No window titles or process names are needed.
    internal static class ScreenCoverage
    {
        internal struct Sample
        {
            internal readonly Rectangle Bounds;
            internal readonly bool Maximized, Above, Eligible;

            internal Sample(Rectangle bounds, bool maximized = false, bool above = true,
                bool cloaked = false, bool overlay = false)
            {
                Bounds = bounds;
                Maximized = maximized;
                Above = above;
                Eligible = !cloaked && !overlay;
            }
        }

        static bool Valid(Rectangle r)
        {
            return r.Width > 0 && r.Height > 0 &&
                (long)r.X + r.Width <= int.MaxValue && (long)r.Y + r.Height <= int.MaxValue;
        }

        internal static bool Evaluate(Rectangle screen, Rectangle work, Rectangle preview,
            params Sample[] windows)
        {
            if (!Valid(screen) || windows == null) return false;
            bool desktop = preview == Rectangle.Empty;
            if (!desktop)
            {
                if (!Valid(preview)) return false;
                preview = Rectangle.Intersect(screen, preview);
                if (!Valid(preview)) return false;
            }

            foreach (Sample item in windows)
            {
                if (!item.Eligible || !Valid(item.Bounds)) continue;
                if (!desktop && (!item.Above || !Shell.Covers(preview, item.Bounds))) continue;
                if (Shell.Covers(screen, item.Bounds)) return true;
                // Covers(required, candidate): work is inside the monitor, not vice versa.
                if (item.Maximized && Shell.Covers(work, screen) && Shell.Covers(work, item.Bounds))
                    return true;
            }
            return false;
        }

        const uint FrameBounds = 9, Cloaked = 14, Previous = 3;
        const uint Transparent = 0x20, NoActivate = 0x08000000, Layered = 0x80000, Alpha = 2;

        [StructLayout(LayoutKind.Sequential)]
        struct Edges
        {
            public int Left, Top, Right, Bottom;
            public Rectangle Bounds { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WindowInfo
        {
            public uint Size;
            public Edges Window, Client;
            public uint Style, ExStyle, Status, BorderX, BorderY;
            public ushort Atom, Version;
        }

        static bool Overlay(IntPtr h, uint style)
        {
            if ((style & (Transparent | NoActivate)) != 0) return true;
            if ((style & Layered) == 0) return false;
            // A colour key, per-pixel alpha or unknown opacity cannot prove coverage.
            uint key, flags;
            byte alpha;
            return !GetLayeredWindowAttributes(h, out key, out alpha, out flags) ||
                flags != Alpha || alpha != 255;
        }

        static bool ApplicationWindow(IntPtr h)
        {
            var name = new StringBuilder(256);
            if (GetClassNameW(h, name, name.Capacity) == 0) return false;
            switch (name.ToString())
            {
                case "Progman": case "WorkerW": case "SHELLDLL_DefView":
                case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd":
                    return false;
                default: return true;
            }
        }

        static bool Matches(IntPtr h, uint self, Rectangle screen, Rectangle work, Rectangle preview)
        {
            uint pid, cloak;
            Edges frame;
            if (!IsWindowVisible(h) || IsIconic(h) ||
                GetWindowThreadProcessId(h, out pid) == 0 || pid == 0 || pid == self) return false;
            // Use physical DWM bounds only. Invisible resize borders can turn
            // a near miss into a false positive with GetWindowRect.
            if (DwmGetWindowAttribute(h, FrameBounds, out frame, 16) != 0 ||
                !frame.Bounds.IntersectsWith(screen)) return false;
            var info = new WindowInfo { Size = (uint)Marshal.SizeOf(typeof(WindowInfo)) };
            if (!GetWindowInfo(h, ref info) || DwmGetWindowAttribute(h, Cloaked, out cloak, 4) != 0)
                return false;
            return Evaluate(screen, work, preview, new Sample(frame.Bounds, IsZoomed(h),
                cloaked: cloak != 0, overlay: Overlay(h, info.ExStyle))) && ApplicationWindow(h);
        }

        internal static bool Blocked(Screen target, IntPtr preview)
        {
            if (target == null) return false;
            try
            {
                Rectangle screen = target.Bounds, work = target.WorkingArea;
                uint self = GetCurrentProcessId();
                var windows = new HashSet<IntPtr>();
                if (!EnumWindows(delegate(IntPtr h, IntPtr unused)
                    { windows.Add(h); return true; }, IntPtr.Zero)) return false;

                if (preview == IntPtr.Zero)
                {
                    // Win+D may raise the icon host above a still-visible app.
                    // A window behind the verified desktop cannot cover it.
                    IntPtr icons=Program.Native ? DesktopVisibility.IconHost(screen) : IntPtr.Zero;
                    if(icons!=IntPtr.Zero && windows.Contains(icons)) {
                        IntPtr higher=GetWindow(icons,Previous);
                        while(windows.Remove(higher)) {
                            if(Matches(higher,self,screen,work,Rectangle.Empty))return true;
                            higher=GetWindow(higher,Previous);
                        }
                        if(higher==IntPtr.Zero)return false;
                    }
                    foreach (IntPtr h in windows)
                        if (Matches(h, self, screen, work, Rectangle.Empty)) return true;
                    return false;
                }

                uint owner;
                var info = new WindowInfo { Size = (uint)Marshal.SizeOf(typeof(WindowInfo)) };
                if (!windows.Remove(preview) || !IsWindowVisible(preview) || IsIconic(preview) ||
                    GetWindowThreadProcessId(preview, out owner) == 0 || owner != self ||
                    !GetWindowInfo(preview, ref info)) return false;
                Rectangle client = info.Client.Bounds;
                if (!Valid(client) || !client.IntersectsWith(screen)) return false;

                // EnumWindows is not a Z-order contract. Follow only siblings
                // above our Form, never below. Removing handles bounds this walk
                // even if windows disappear, repeat or reorder during sampling.
                IntPtr above = GetWindow(preview, Previous);
                while (windows.Remove(above))
                {
                    if (Matches(above, self, screen, work, client)) return true;
                    above = GetWindow(above, Previous);
                }
                return false;
            }
            catch (ExternalException) { return false; }
            catch (EntryPointNotFoundException) { return false; }
            catch (DllNotFoundException) { return false; }
        }

        internal static void SelfTest()
        {
            Rectangle desk = Rectangle.Empty;
            var left = new Rectangle(-1920, -180, 1920, 1080);
            var work = new Rectangle(-1920, -180, 1920, 1040);
            var right = new Rectangle(0, 0, 2560, 1440);
            var client = new Rectangle(-750, 50, 550, 400);
            var game = new Sample(right);
            var app = new Sample(work, maximized: true);
            Check.Require(Evaluate(left, work, desk, game, app) && Evaluate(left, work, desk, app, game)
                && Evaluate(right, right, desk, app, game) && !Evaluate(left, work, desk, game),
                "Per-display fullscreen and maximize survive focus changes and negative coordinates");
            Check.Require(Evaluate(left, work, desk, new Sample(Rectangle.Union(left, right)))
                && !Evaluate(left, work, desk, new Sample(work))
                && !Evaluate(left, work, desk, new Sample(new Rectangle(-1920, -180, 960, 1040), true))
                && !Evaluate(left, work, desk, new Sample(new Rectangle(-1920, -180, 1919, 1080))),
                "Spanning borderless window counts, snap and incomplete coverage do not");
            Check.Require(!Evaluate(left, work, client, new Sample(work, true, false), game)
                && Evaluate(left, work, client, app) && !Evaluate(left, work, right, app)
                && Evaluate(left, work, new Rectangle(-200, 10, 400, 200), app)
                && !Evaluate(left, work, new Rectangle(-200, 820, 100, 80), app),
                "Preview requires a higher window covering the entire on-screen client portion");
            Check.Require(!Evaluate(left, work, desk, new Sample(left, cloaked: true),
                new Sample(left, overlay: true)) && Overlay(IntPtr.Zero, NoActivate)
                && Overlay(IntPtr.Zero, Transparent) && !Overlay(IntPtr.Zero, 0),
                "Cloaked, non-activating and transparent windows do not block rendering");
            Check.Require(!Evaluate(left, right, desk, new Sample(right, true))
                && !Evaluate(desk, work, desk, app) && !Evaluate(left, work, desk)
                && !Evaluate(left, work, new Rectangle(-200, 10, 0, 100), app),
                "Invalid work areas, screens, clients and empty snapshots fail open");
        }

        delegate bool Visitor(IntPtr h, IntPtr context);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visitor, IntPtr context);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint relation);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowInfo(IntPtr h, ref WindowInfo info);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(
            IntPtr h, out uint key, out byte alpha, out uint flags);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int GetClassNameW(IntPtr h, StringBuilder name, int capacity);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(
            IntPtr h, uint attribute, out Edges frame, uint size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(
            IntPtr h, uint attribute, out uint cloak, uint size);
    }
}
