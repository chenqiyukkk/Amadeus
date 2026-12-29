using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Accessibility;
using Amadeus.OrbitNext;
using Amadeus.OrbitV2;

namespace Amadeus.OrbitNext
{
    // Call on an ordinary-permission, PerMonitorV2 background STA. The host must expire
    // in-flight work independently: a COM provider can block inside a single native call.
    // null means unavailable. An empty array means two checks found a genuinely empty list.
    internal static class ItemReader
    {
        internal static Item[] Read() { return Read(() => true); }
        internal static Item[] Read(Func<bool> authorized) { return ShellCatalog.Placement.Read(authorized); }

        // Keep the Item references from Read, never reconstitute them from IDs or JSON.
        // Only selected items receive art and labels. Caller owns the returned catalog.
        internal static ShellCatalog ReadSelected(Item[] selected, Func<bool> authorized)
        {
            return ShellCatalog.Placement.ReadSelected(selected, authorized);
        }
    }
}

namespace Amadeus.OrbitV2
{
    // Optional same-assembly adapter. The v2 source and its production entry points are unchanged.
    // Uses the very same identity function as ShellCatalog.Read; no icon loading in the position pass.
    internal sealed partial class ShellCatalog
    {
        internal static partial class Placement
        {
            const int Limit = 2048;
            const int BudgetMs = 2500;
            static readonly ConditionalWeakTable<Item, Snapshot> Proofs = new ConditionalWeakTable<Item, Snapshot>();

            struct Anchor
            {
                internal string Id, Stamp, LabelKey;
                internal Point Position;
            }

            struct Extent
            {
                internal string LabelKey;
                internal Rectangle Bounds;
            }

            sealed class Snapshot
            {
                internal long Published;
                internal IntPtr Shell, View, List;
                internal uint Process;
                internal Rectangle Client;
                internal Anchor[] Anchors;
                internal Item[] Items;
            }

            static void Require(bool ok)
            {
                if (!ok) throw new InvalidOperationException();
            }

            static bool Physical(Rectangle box)
            {
                return box.Width > 0 && box.Height > 0 &&
                    (long)box.Left + box.Width <= Int32.MaxValue &&
                    (long)box.Top + box.Height <= Int32.MaxValue;
            }

            // No dependency on MSAA order, display names as identity, or nearest-monitor guesses.
            // IFolderView supplies an upper-left anchor. MSAA can include horizontal label padding.
            // A point outside the upper portion of exactly one independently hit-tested box fails.
            static Item[] Bind(Rectangle client, Anchor[] anchors, Extent[] boxes)
            {
                Require(Physical(client) && anchors.Length == boxes.Length && anchors.Length <= Limit);
                for (int i = 0; i < boxes.Length; i++)
                {
                    Rectangle b = boxes[i].Bounds;
                    Require(Physical(b) && client.Contains(b) && !String.IsNullOrEmpty(boxes[i].LabelKey));
                    for (int j = 0; j < i; j++) Require(!boxes[j].Bounds.IntersectsWith(b));
                }
                var ids = new HashSet<string>(StringComparer.Ordinal);
                var used = new bool[boxes.Length];
                var items = new Item[anchors.Length];
                for (int i = 0; i < anchors.Length; i++)
                {
                    var a = anchors[i];
                    Require(!String.IsNullOrEmpty(a.Id) && !String.IsNullOrEmpty(a.Stamp) && ids.Add(a.Id));
                    int match = -1;
                    for (int j = 0; j < boxes.Length; j++)
                    {
                        var b = boxes[j].Bounds;
                        if (!b.Contains(a.Position)) continue;
                        Require(match < 0 && !used[j] && a.LabelKey == boxes[j].LabelKey &&
                            a.Position.Y - b.Top <= b.Height / 4);
                        match = j;
                    }
                    Require(match >= 0);
                    used[match] = true;
                    items[i] = new Item(a.Id, boxes[match].Bounds);
                }
                return items;
            }

            static bool Same(Snapshot a, Snapshot b)
            {
                if (a.Shell != b.Shell || a.View != b.View || a.List != b.List || a.Process != b.Process ||
                    a.Client != b.Client || a.Items.Length != b.Items.Length) return false;
                for (int i = 0; i < a.Items.Length; ++i)
                {
                    var x = a.Anchors[i]; var y = b.Anchors[i];
                    if (x.Id != y.Id || x.Stamp != y.Stamp || x.LabelKey != y.LabelKey ||
                        x.Position != y.Position || a.Items[i].Bounds != b.Items[i].Bounds) return false;
                }
                return true;
            }

            static Item[] Publish(Snapshot proof)
            {
                proof.Published = Stopwatch.GetTimestamp();
                foreach (var item in proof.Items) Proofs.Add(item, proof);
                return (Item[])proof.Items.Clone();
            }

            static bool Fresh(Snapshot proof)
            {
                long age = Stopwatch.GetTimestamp() - proof.Published;
                return proof.Published > 0 && age >= 0 && age < Stopwatch.Frequency * 8;
            }

            static Snapshot Selection(Item[] chosen, out int[] indices)
            {
                Require(chosen != null && chosen.Length > 0 && chosen.Length <= Limit);
                Snapshot proof = null;
                indices = new int[chosen.Length];
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < chosen.Length; ++i)
                {
                    Item item = chosen[i];
                    Snapshot source = null;
                    Require(item != null && seen.Add(item.Id) && Proofs.TryGetValue(item, out source));
                    if (proof == null) proof = source;
                    Require(source == proof);
                    int index = Array.FindIndex(proof.Items, candidate => Object.ReferenceEquals(candidate, item));
                    Require(index >= 0);
                    indices[i] = index;
                }
                Require(Fresh(proof));
                return proof;
            }

            internal static Item[] Read(Func<bool> authorized)
            {
                try
                {
                    Snapshot proof;
                    using (var session = new Session(authorized))
                    {
                        session.Connect();
                        proof = session.Capture();
                        Require(Same(proof, session.Capture()));
                        session.Check();
                    }
                    return authorized() ? Publish(proof) : null;
                }
                catch (Exception) { return null; } // never forward provider messages or parsing names
            }

            internal static ShellCatalog ReadSelected(Item[] selected, Func<bool> authorized)
            {
                ShellCatalog result = null;
                try
                {
                    int[] indices;
                    Snapshot proof = Selection(selected, out indices);
                    using (var session = new Session(authorized))
                    {
                        session.Connect();
                        Require(Same(proof, session.Capture()));
                        result = new ShellCatalog(proof.View);
                        foreach (int i in indices) session.Hydrate(result, i, proof.Anchors[i]);
                        Require(Same(proof, session.Capture()));
                        session.Check();
                    }
                    Require(authorized() && Fresh(proof));
                    return result;
                }
                catch (Exception)
                {
                    if (result != null) result.Dispose();
                    return null;
                }
            }

            sealed class Session : IDisposable
            {
                readonly Func<bool> authorized;
                readonly Stopwatch elapsed = Stopwatch.StartNew();
                object windows, desktop;
                IBrowser browser;
                IView view;
                IPositions folder;
                IntPtr shell, hwnd, list;
                uint pid;
                Rectangle client;

                internal Session(Func<bool> allowed) { authorized = allowed; }
                internal void Check()
                {
                    Require(authorized != null && authorized() && elapsed.ElapsedMilliseconds < BudgetMs);
                }

                internal void Connect()
                {
                    Check();
                    Require(IntPtr.Size == 8 && NormalSta() &&
                        AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), new IntPtr(-4)));
                    shell = GetShellWindow();
                    Require(shell != IntPtr.Zero && GetWindowThreadProcessId(shell, out pid) != 0 && pid != 0);
                    windows = Activator.CreateInstance(Type.GetTypeFromCLSID(
                        new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"), true));
                    object location = 0, empty = null;
                    int unused;
                    Guid service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"), iid = typeof(IBrowser).GUID;
                    Require(((IWindows)windows).FindWindowSW(ref location, ref empty, 8, out unused, 1, out desktop) == 0 &&
                        ((IProvider)desktop).QueryService(ref service, ref iid, out browser) == 0 &&
                        browser.QueryActiveShellView(out view) == 0 && view.GetWindow(out hwnd) == 0 &&
                        hwnd != IntPtr.Zero);
                    folder = (IPositions)view;
                    list = FindWindowExW(hwnd, IntPtr.Zero, "SysListView32", null);
                    Require(list != IntPtr.Zero);
                    client = Client();
                    Validate();
                }

                static string ClassOf(IntPtr window)
                {
                    var text = new StringBuilder(64);
                    Require(GetClassNameW(window, text, text.Capacity) > 0);
                    return text.ToString();
                }

                bool SameOwner(IntPtr window)
                {
                    uint owner;
                    return window != IntPtr.Zero && GetWindowThreadProcessId(window, out owner) != 0 && owner == pid;
                }

                Rectangle Client()
                {
                    Edges area;
                    Point origin = Point.Empty, viewOrigin = Point.Empty;
                    Require(GetClientRect(list, out area) && area.Left == 0 && area.Top == 0 &&
                        ClientToScreen(list, ref origin) && ClientToScreen(hwnd, ref viewOrigin) && origin == viewOrigin);
                    var result = new Rectangle(origin.X, origin.Y, area.Right, area.Bottom);
                    Require(Physical(result));
                    return result;
                }

                void Validate()
                {
                    Check();
                    var host = GetAncestor(hwnd, 1); // GA_PARENT
                    uint mode;
                    Require(GetShellWindow() == shell && SameOwner(shell) && SameOwner(host) &&
                        SameOwner(hwnd) && SameOwner(list) && ClassOf(shell) == "Progman" &&
                        (host == shell || ClassOf(host) == "WorkerW") && ClassOf(hwnd) == "SHELLDLL_DefView" &&
                        GetAncestor(list, 1) == hwnd && FindWindowExW(hwnd, IntPtr.Zero, "SysListView32", null) == list &&
                        FindWindowExW(hwnd, list, "SysListView32", null) == IntPtr.Zero &&
                        IsWindowVisible(list) && IsWindowEnabled(list) && Client() == client &&
                        folder.GetCurrentViewMode(out mode) == 0 && (mode == 1 || mode == 2));
                }

                int Count()
                {
                    int n;
                    Require(folder.ItemCount(2 /* SVGIO_ALLVIEW */, out n) == 0 && n >= 0 && n <= Limit);
                    return n;
                }

                IntPtr Pidl(int index)
                {
                    Check();
                    IntPtr p;
                    Require(folder.Item(index, out p) == 0 && p != IntPtr.Zero);
                    return p;
                }

                Anchor Position(int index)
                {
                    IntPtr p = Pidl(index);
                    try
                    {
                        Point point;
                        Require(folder.GetItemPosition(p, out point) == 0 && ClientToScreen(list, ref point));
                        string id, stamp;
                        using (Identify(p, false, out id, out stamp))
                            return new Anchor { Id = id, Stamp = stamp, Position = point,
                                LabelKey = LabelKey(Name(p, 0 /* SIGDN_NORMALDISPLAY */)) };
                    }
                    finally { Marshal.FreeCoTaskMem(p); }
                }

                internal Snapshot Capture()
                {
                    Validate();
                    int n = Count();
                    var anchors = new Anchor[n];
                    for (int i = 0; i < n; i++) anchors[i] = Position(i);
                    var boxes = Measure(n);
                    Require(Count() == n);
                    Validate();
                    return new Snapshot { Shell = shell, View = hwnd, List = list, Process = pid, Client = client,
                        Anchors = anchors, Items = Bind(client, anchors, boxes) };
                }

                internal void Hydrate(ShellCatalog catalog, int index, Anchor expected)
                {
                    IntPtr p = Pidl(index);
                    try
                    {
                        string id, stamp;
                        using (Identify(p, false, out id, out stamp))
                        {
                            Point point;
                            Require(id == expected.Id && stamp == expected.Stamp &&
                                folder.GetItemPosition(p, out point) == 0 && ClientToScreen(list, ref point) &&
                                point == expected.Position && LabelKey(Name(p, 0)) == expected.LabelKey);
                            Check();
                            catalog.Add(p, index, 192);
                            Target target;
                            Require(catalog.targets.TryGetValue(id, out target) && target.Stamp == stamp);
                        }
                    }
                    finally { Marshal.FreeCoTaskMem(p); }
                }

                // Obtain exact child IDs/dispatch objects, not zero-based Shell enumeration indices.
                // Avoid AccessibleObjectFromPoint: foreground applications must not be consulted.
                Extent[] Measure(int expected)
                {
                    Check();
                    IAccessible root = null;
                    object[] children = null;
                    try
                    {
                        Guid iid = typeof(IAccessible).GUID;
                        Require(AccessibleObjectFromWindow(list, 0xfffffffc, ref iid, out root) == 0 &&
                            root != null && Equals(root.get_accRole(0), 0x21));
                        int count = root.accChildCount, received;
                        Require(count >= expected && count <= Limit + 16);
                        children = new object[count];
                        if (count != 0) Require(AccessibleChildren(root, 0, count, children, out received) == 0 &&
                            received == count);
                        var boxes = new List<Extent>(expected);
                        foreach (object child in children)
                        {
                            Check();
                            IAccessible node = child as IAccessible;
                            Require(node != null || (child is int && (int)child > 0));
                            IAccessible owner = node ?? root;
                            object id = node == null ? child : (object)0;
                            object state = owner.get_accState(id);
                            Require(state is int);
                            if (!Equals(owner.get_accRole(id), 0x22))
                            {
                                Require(((int)state & 0x8000) != 0); // hidden non-item control
                                continue;
                            }
                            Require(((int)state & (1 | 0x800 | 0x8000 | 0x10000)) == 0);
                            var box = Location(owner, id);
                            Require(client.Contains(box.Bounds));
                            Hit(root, child, box);
                            boxes.Add(box);
                        }
                        Require(root.accChildCount == count && boxes.Count == expected);
                        return boxes.ToArray();
                    }
                    finally
                    {
                        if (children != null) foreach (object child in children) Release(child);
                        Release(root);
                    }
                }

                static string LabelKey(string label)
                {
                    Require(!String.IsNullOrWhiteSpace(label));
                    return OpaqueId("placement/" + label);
                }

                static Extent Location(IAccessible owner, object id)
                {
                    int x, y, w, h;
                    owner.accLocation(out x, out y, out w, out h, id);
                    var box = new Rectangle(x, y, w, h);
                    Require(Physical(box));
                    return new Extent { Bounds = box, LabelKey = LabelKey(owner.get_accName(id)) };
                }

                static void Hit(IAccessible root, object child, Extent box)
                {
                    var b = box.Bounds;
                    object hit = root.accHitTest(b.Left + b.Width / 2, b.Top + b.Height / 3);
                    try
                    {
                        if (child is int && hit is int) { Require(Equals(child, hit)); return; }
                        var node = hit as IAccessible;
                        Require(node != null || (hit is int && (int)hit > 0));
                        IAccessible owner = node ?? root;
                        object id = node == null ? hit : (object)0;
                        Require(Equals(owner.get_accRole(id), 0x22));
                        var check = Location(owner, id);
                        Require(check.Bounds == b && check.LabelKey == box.LabelKey);
                    }
                    finally { Release(hit); }
                }

                public void Dispose()
                {
                    folder = null; // same RCW as view
                    Release(view); Release(browser); Release(desktop); Release(windows);
                }
            }

            // Windows SDK ShObjIdl_core.h, IFolderView. POINT is two signed 32-bit
            // coordinates even on x64. PIDLs returned by Item are released with CoTaskMemFree.
            [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IPositions
            {
                [PreserveSig] int GetCurrentViewMode(out uint mode);
                void SetCurrentViewMode(); void GetFolder();
                [PreserveSig] int Item(int index, out IntPtr pidl);
                [PreserveSig] int ItemCount(uint flags, out int count);
                void Items(); void GetSelectionMarkedItem(); void GetFocusedItem();
                [PreserveSig] int GetItemPosition(IntPtr child, out Point point);
            }

            [StructLayout(LayoutKind.Sequential)]
            struct Edges { internal int Left, Top, Right, Bottom; }
            [DllImport("user32.dll")] static extern IntPtr GetThreadDpiAwarenessContext();
            [DllImport("user32.dll")] static extern bool AreDpiAwarenessContextsEqual(IntPtr a, IntPtr b);
            [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
            [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out Edges box);
            [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint relation);
            [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
            [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);
            [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
            static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string type, string name);
            [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint objectId,
                ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IAccessible root);
            [DllImport("oleacc.dll")] static extern int AccessibleChildren(IAccessible root, int start, int count,
                [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.Struct, SizeParamIndex = 2)]
                object[] children, out int received);
        }
    }
}
