"""Compile-time safety overlay for the reviewed Orbit v2 snapshot only.

Hashes cover UTF-8 source text normalized to LF, without BOM. Re-review any
change to either upstream unit before accepting a new hash or dropping a fix.
"""
from hashlib import sha256

PINS = {
    "WallpaperLease.cs": "32a321fb54754761f486b2c3dd34997f6a87a43f084c0d15be551b73629e7741",
    "OrbitTheme.cs": "60ff383d1edba8a1067c1ea662c0f23673ea9affb7aeb91f72b80c856168660f",
}


def once(text, old, new):
    if text.count(old) != 1:
        raise ValueError("Orbit safety patch anchor changed: " + old[:56])
    return text.replace(old, new)


def apply(name, text):
    if name not in PINS:
        return text
    if sha256(text.encode("utf-8")).hexdigest() != PINS[name]:
        raise ValueError("Re-review integration/orbit-lease-fix.py before syncing " + name)
    if name == "OrbitTheme.cs":
        text = once(text, "hardware && ((tile==bar && part==4) || Authorized(tile))",
                    "hardware && Authorized(tile)")
        return once(text, "Enabled && !disposed && Healthy && permitted()",
                    "Enabled && !disposed && lease!=null && lease.ConfirmInput() && permitted()")

    text = once(text, "        bool released;", """        bool released, faulted;
        internal static Action<IntPtr> EmergencyDetach { get; set; }
        readonly Action<IntPtr> detach;
        DisplayPath granted;
        int outputAt;

        void Fault()
        {
            if (faulted) return;
            // Revoke before notifying. The host may synchronously call Dispose.
            faulted = true;
            detach(surface);
        }""")
    text = once(text, "            surface = wallpaper;",
                "            detach = EmergencyDetach;\n            surface = wallpaper;")
    text = once(text, "            if (wallpaper == IntPtr.Zero",
                "            DisplayPath output;\n            if (EmergencyDetach == null || wallpaper == IntPtr.Zero")
    text = once(text, "|| !SingleOutput()) return null;", "|| !ReadOutput(out output)) return null;")
    text = once(text, "            if (!lease.SameDisplay()",
                "            lease.granted = output;\n            if (lease.detach == null || !lease.SameDisplay()")
    text = once(text, "lease.SameDisplay() && lease.Exposed(true)",
                "lease.SameDisplay() && lease.Exposed(true) && lease.SameOutput()")
    text = once(text, "        internal bool Healthy { get { return !released && SameDisplay() && Valid(true); } }",
                """        internal bool Healthy { get { return Check(false); } }
        internal bool ConfirmInput() { return Check(true); }

        bool Check(bool force)
        {
            if (released || faulted) return false;
            bool due = force || unchecked((uint)(Environment.TickCount - outputAt)) >= 1000u;
            if (SameDisplay() && Valid(true) && (!due || SameOutput())) return !released && !faulted;
            Fault();
            return false;
        }

        bool SameOutput()
        {
            DisplayPath now;
            if (!ReadOutput(out now) || now.Technology != granted.Technology ||
                now.SourceLow != granted.SourceLow || now.SourceHigh != granted.SourceHigh ||
                now.SourceId != granted.SourceId || now.TargetLow != granted.TargetLow ||
                now.TargetHigh != granted.TargetHigh || now.TargetId != granted.TargetId) return false;
            outputAt = Environment.TickCount;
            return true;
        }""")
    for condition in ("Owner(list)==shell", "handle != IntPtr.Zero && OwnChild()"):
        text = once(text, "return !released && " + condition, "return !released && !faulted && " + condition)

    start = text.index("            released = true;")
    end = text.index("        bool SameDisplay()", start)
    text = text[:start] + RELEASE + text[end:]
    text = once(text, """        // SM_CMONITORS alone counts a mirrored pair as one. Check active
        // display paths at acquisition, never query the GPU on animation ticks.
        static bool SingleOutput()
        {""", """        // Check active paths on acquisition, at most once a second on
        // ordinary polls, and immediately before each trusted input decision.
        static bool ReadOutput(out DisplayPath output)
        {
            output = new DisplayPath();""")
    text = once(text, """            return QueryDisplayConfig(active, ref paths, outputs, ref modes, new DisplayMode[modes],
                IntPtr.Zero) == 0 && IsInternal(paths, outputs[0]);""",
                """            if (QueryDisplayConfig(active, ref paths, outputs, ref modes, new DisplayMode[modes],
                IntPtr.Zero) != 0 || !IsInternal(paths, outputs[0])) return false;
            output = outputs[0];
            return true;""")
    return once(text, "            [FieldOffset(36)] internal uint Technology;",
                """            [FieldOffset(0)] internal uint SourceLow;
            [FieldOffset(4)] internal uint SourceHigh;
            [FieldOffset(8)] internal uint SourceId;
            [FieldOffset(20)] internal uint TargetLow;
            [FieldOffset(24)] internal uint TargetHigh;
            [FieldOffset(28)] internal uint TargetId;
            [FieldOffset(36)] internal uint Technology;""")


RELEASE = """            released = true;
            bool restored = false;
            try
            {
                if (!OwnChild()) return;
                if (SameView()) SetWindowPos(surface, view, 0, 0, 0, 0, InPlace);
                // Verify the resulting order, not merely the API return value.
                // An inherited hidden state cannot prove the child itself is hidden.
                if (!Lowered() && !HideOwn()) return;
                if (!OwnChild()) return;
                uint style = GetWindowLongW(surface, ExStyle);
                if ((style | Transparent) != original || (!Lowered() && !Hidden())) return;
                if ((style & Transparent) == 0 &&
                    SetWindowLongW(surface, ExStyle, original) != style) return;
                if (!OwnChild() || !SetWindowPos(surface, IntPtr.Zero, 0, 0, 0, 0,
                    InPlace | SameOrder | FrameChanged)) return;
                restored = Lowered() && IsWindowVisible(surface) && GetWindowLongW(surface, ExStyle) == original;
            }
            finally
            {
                if (!restored)
                {
                    try
                    {
                        // A synchronous frame change can also invalidate the order.
                        // If necessary re-block this child before notifying its owner.
                        if (OwnChild() && !Lowered() && !Hidden() &&
                            GetWindowLongW(surface, ExStyle) == original)
                            SetWindowLongW(surface, ExStyle, original & ~Transparent);
                    }
                    finally { Fault(); }
                }
            }
        }

        bool SameView()
        {
            return GetShellWindow() == root && shell != 0 && Owner(root) == shell && Owner(view) == shell &&
                Owner(list) == shell && GetParent(view) == root && GetParent(list) == view &&
                Named(view, "SHELLDLL_DefView") && Named(list, "SysListView32") &&
                IsWindowVisible(view) && IsWindowVisible(list) && IsWindowEnabled(list);
        }

        bool Lowered()
        {
            return OwnChild() && SameView() && GetWindow(root, FirstChild) == view && GetWindow(view, Next) == surface;
        }

        bool Hidden()
        {
            const uint Visible = 0x10000000;
            return OwnChild() && !IsWindowVisible(surface) && (GetWindowLongW(surface, Style) & Visible) == 0;
        }

        bool HideOwn()
        {
            for (int attempt = 0; attempt < 2 && OwnChild(); ++attempt)
            {
                SetWindowPos(surface, IntPtr.Zero, 0, 0, 0, 0, InPlace | SameOrder | Hide);
                if (Hidden()) return true;
            }
            return false;
        }

"""
