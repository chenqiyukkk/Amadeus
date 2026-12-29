using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amadeus.OrbitV2
{
    internal static class LeaseChecks
    {
        internal static void Run() { WallpaperLease.CheckSynthetic(); }
    }

    // Compiled into the check executable only. All HWNDs in this fixture are
    // owned by its thread. Nothing is attached to, or read from, Explorer.
    internal sealed partial class WallpaperLease
    {
        internal static void CheckSynthetic()
        {
            Require(TryAcquire(IntPtr.Zero, Rectangle.Empty) == null, "empty handle");
            var panel = new DisplayPath { Flags = 1, Technology = 11 };
            Require(IsInternal(1, panel) && !IsInternal(2, panel), "mirrored screens");
            panel.Technology = 5;
            Require(!IsInternal(1, panel), "external screen");
            panel.Technology = 0xffffffffu;
            Require(!IsInternal(1, panel), "unknown output");
            Rectangle screen = SystemInformation.VirtualScreen;
            var box = new Rectangle(screen.Left - 1024, screen.Top - 256, 160, 96);
            IntPtr initial = GetActiveWindow();
            using (var init=new ListView()) init.CreateControl();
            IntPtr parent = Make(IntPtr.Zero, box, 0x08000080);
            try
            {
                Edges actual;
                Require(GetWindowRect(parent, out actual) && actual.Rect == box &&
                    !screen.IntersectsWith(actual.Rect), "offscreen only");
                var local = new Rectangle(Point.Empty, box.Size);
                IntPtr backdrop = Make(parent, local, 0);
                IntPtr own = Make(parent, local, Passive);
                IntPtr child = Make(own, local, 0);
                IntPtr icons = Make(parent, local, 0);
                IntPtr items = Make(icons, local, 0);
                // The WinForms ListView has a wrapper class name. Create a real
                // common-control list under our own isolated parent instead.
                IntPtr rows=CreateWindowExW(0,"SysListView32","",Child|0x1001,0,0,120,64,
                    icons,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
                Require(rows!=IntPtr.Zero && Owner(rows)==GetCurrentProcessId() &&
                    GetParent(rows)==icons,"own synthetic list");
                try
                {
                    var sample=new WallpaperLease(own,box,parent,icons,rows,backdrop);
                    UIntPtr result;
                    Require(SendMessageTimeoutW(rows,0x102f,(IntPtr)1,IntPtr.Zero,0x23,35,out result)!=IntPtr.Zero &&
                        sample.SelectionClear(),"synthetic list with no selection");
                    var state=new ItemState { Bits=2, Mask=2 };
                    Require(SetFixtureState(rows,0x102b,IntPtr.Zero,ref state)!=IntPtr.Zero &&
                        !sample.SelectionClear(),"leave existing selection visible");
                    state.Bits=0;
                    Require(SetFixtureState(rows,0x102b,IntPtr.Zero,ref state)!=IntPtr.Zero &&
                        sample.SelectionClear(),"selection cleared");
                }
                finally { DestroyWindow(rows); }
                Require(SetLayeredWindowAttributes(own, 0, 255, 2) &&
                    SetWindowPos(own, IntPtr.Zero, 0, 0, 0, 0, InPlace) &&
                    SetWindowPos(icons, IntPtr.Zero, 0, 0, 0, 0, InPlace) &&
                    SetWindowPos(parent, new IntPtr(1), 0, 0, 0, 0, InPlace | 0x40), "layout");
                Func<WallpaperLease> fresh = () => new WallpaperLease(own, box, parent, icons, items, backdrop);
                Func<bool> restored = () => fresh().Valid(false) && GetWindowLongW(own, ExStyle) == Passive &&
                    GetParent(own) == parent && GetWindow(icons, FirstChild) == items &&
                    GetWindowLongW(icons, ExStyle) == 0 && GetWindowLongW(items, ExStyle) == 0;
                Require(restored(), "initial state");
                for (int i = 0; i < 3; ++i)
                {
                    var test = fresh();
                    Require(test.Raise(() => true) == test && test.Valid(true) &&
                        GetWindowLongW(own, ExStyle) == (Passive & ~Transparent), "raised");
                    Require(test.ContainsWindow(own) && test.ContainsWindow(child) &&
                        !test.ContainsWindow(icons) && !test.ContainsWindow(items) &&
                        !test.ContainsWindow(IntPtr.Zero), "hit ownership");
                    Require(fresh().Raise(() => true) == null && test.Valid(true), "no double lease");
                    test.Dispose();
                    test.Dispose();
                    Require(restored() && !test.ContainsWindow(own) && !test.Healthy, "normal rollback");
                }

                bool attempted = false;
                Require(fresh().Raise(() => { attempted = true; return false; }) == null &&
                    attempted && restored(), "failed hit test rollback");
                var invalid = new WallpaperLease(own, local, parent, icons, items, backdrop);
                Require(invalid.Raise(() => true) == null && restored(), "wrong bounds rejected");
                Require(SetLayeredWindowAttributes(own, 0, 0, 2) && fresh().Raise(() => true) == null &&
                    SetLayeredWindowAttributes(own, 0, 255, 2) && restored(), "unrevealed rejected");
                var crash = fresh();
                Require(crash.Raise(() => true) == crash && DestroyWindow(own) &&
                    GetWindow(parent, FirstChild) == icons && GetWindow(icons, Next) == backdrop &&
                    IsWindowVisible(items), "destroying surface exposes unchanged icons");
                crash.Dispose();
                own = Make(parent, local, Passive);
                Require(SetLayeredWindowAttributes(own, 0, 255, 2) &&
                    SetWindowPos(own, icons, 0, 0, 0, 0, InPlace) && restored(), "fresh surface");
                var lost = fresh();
                Require(lost.Raise(() => true) == lost && DestroyWindow(icons) && !lost.Valid(true),
                    "simulated shell loss");
                lost.Dispose();
                Require(!IsWindowVisible(own) && IsWindowVisible(backdrop) &&
                    GetWindowLongW(own, ExStyle) == Passive, "retire own layer");
            }
            finally { DestroyWindow(parent); }
            Require(initial == GetActiveWindow(), "no activation");
        }

        static IntPtr Make(IntPtr parent, Rectangle box, uint ex)
        {
            uint style = parent == IntPtr.Zero ? Popup : Child | 0x10000000;
            IntPtr h = CreateWindowExW(ex, "STATIC", "", style, box.X, box.Y, box.Width,
                box.Height, parent, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            Require(h != IntPtr.Zero && Owner(h) == GetCurrentProcessId(), "create synthetic window");
            return h;
        }

        static void Require(bool ok, string check)
        {
            if (!ok) throw new InvalidOperationException("Orbit lease check failed: " + check);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern IntPtr CreateWindowExW(uint ex, string name, string title, uint style, int x, int y,
            int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr data);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
        [StructLayout(LayoutKind.Sequential,Size=128)]
        struct ItemState { internal int Fields,Index,SubItem,Bits,Mask; }
        [DllImport("user32.dll",EntryPoint="SendMessageW",ExactSpelling=true)]
        static extern IntPtr SetFixtureState(IntPtr syntheticList,uint message,IntPtr index,ref ItemState state);
    }
}
