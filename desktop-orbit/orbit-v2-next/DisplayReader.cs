using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Amadeus.OrbitNext
{
    // Inventory only. A Display.Id is scoped to this process and snapshot,
    // never a grant to attach to that monitor. No topology or DPI setters.
    internal sealed class DisplayReader
    {
        const uint ActivePaths = 2 | 16; // QDC_ONLY_ACTIVE_PATHS | QDC_VIRTUAL_MODE_AWARE
        const uint Virtual = 8;
        static readonly byte[] salt = Guid.NewGuid().ToByteArray();
        DisplayReader() { }

        internal static Display[] Read()
        {
            try {
                if (!ValidAbi() || !ConsoleDesktop()) return null;
                var first = Capture();
                if (first == null) return null;
                var stable = DecodePair(first, Capture());
                return stable != null && ConsoleDesktop() ? stable : null;
            }
            catch (Exception) { return null; } // no device strings in exceptions or logs
        }

        static bool ConsoleDesktop()
        {
            IntPtr data;
            uint bytes;
            // WTSClientProtocolType of the current local session, 0 = physical console.
            if (!WTSQuerySessionInformationW(IntPtr.Zero, uint.MaxValue, 16, out data, out bytes)) return false;
            try {
                return data != IntPtr.Zero && bytes >= 2 && ConsoleInfo(
                    GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext()),
                    GetSystemMetrics(80), GetSystemMetrics(0x1000), GetSystemMetrics(0x2001), Marshal.ReadInt16(data));
            }
            finally { if (data != IntPtr.Zero) WTSFreeMemory(data); }
        }

        internal static bool ConsoleInfo(int awareness, int count, int remote, int shadow, int protocol)
        {
            return awareness == 2 && count == 2 && remote == 0 && shadow == 0 && protocol == 0;
        }

        static Snapshot Capture()
        {
            uint pc, mc;
            if (GetDisplayConfigBufferSizes(ActivePaths, out pc, out mc) != 0 ||
                pc < 2 || pc > 256 || mc < 4 || mc > 4096) return null;
            var paths = new Path[pc];
            var modes = new Mode[mc];
            if (QueryDisplayConfig(ActivePaths, ref pc, paths, ref mc, modes, IntPtr.Zero) != 0 ||
                pc != 2 || mc < 4 || mc > 6 || mc > modes.Length) return null;
            Array.Resize(ref paths, 2);
            Array.Resize(ref modes, (int)mc);
            var snapshot = new Snapshot { Paths = paths, Modes = modes };
            for (int i = 0; i < 2; i++) {
                var source = new SourcePacket { Header = new Header { Type = 1, Size = 84, Key = paths[i].From.Key } };
                var target = new TargetPacket { Header = new Header { Type = 2, Size = 420, Key = paths[i].To.Key } };
                if (DisplayConfigGetDeviceInfo(ref source) != 0 || DisplayConfigGetDeviceInfo(ref target) != 0 ||
                    source.Header.Type != 1 || source.Header.Size != 84 || !source.Header.Key.Same(paths[i].From.Key))
                    return null;
                snapshot.Sources[i] = source.Name;
                snapshot.Targets[i] = target;
            }
            int count = 0;
            bool complete = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr monitor, IntPtr dc,
                IntPtr rect, IntPtr data) {
                var info = new MonitorInfo { Size = 104 };
                int scale;
                if (count >= 2 || monitor == IntPtr.Zero || !GetMonitorInfoW(monitor, ref info) ||
                    GetScaleFactorForMonitor(monitor, out scale) != 0) { count = -1; return false; }
                snapshot.Screens[count++] = new ScreenInfo {
                    Handle = monitor, Name = info.Name, Bounds = info.Bounds.Box, Work = info.Work.Box,
                    Flags = info.Flags, Scale = scale
                };
                return true;
            }, IntPtr.Zero);
            return complete && count == 2 ? snapshot : null;
        }

        // Decoder shared with the synthetic checks. Native enumeration order
        // can differ from path order, and both may change between the reads.
        internal static Display[] DecodePair(Snapshot a, Snapshot b)
        {
            Display[] first = Decode(a), second = Decode(b);
            if (first == null || second == null) return null;
            for (int i = 0; i < 2; i++)
                if (first[i].Id != second[i].Id || first[i].Bounds != second[i].Bounds ||
                    first[i].Work != second[i].Work || first[i].Dpi != second[i].Dpi ||
                    first[i].BuiltIn != second[i].BuiltIn) return null;
            return second;
        }

        static Display[] Decode(Snapshot d)
        {
            if (d == null || d.Paths == null || d.Paths.Length != 2 || d.Modes == null ||
                d.Modes.Length < 4 || d.Modes.Length > 6 ||
                d.Paths[0].From.Key.Same(d.Paths[1].From.Key) || d.Paths[0].To.Key.Same(d.Paths[1].To.Key) ||
                Same(d.Sources[0], d.Sources[1]) || Same(d.Targets[0].Device, d.Targets[1].Device) ||
                d.Screens[0].Handle == d.Screens[1].Handle || Same(d.Screens[0].Name, d.Screens[1].Name)) return null;

            var used = new bool[d.Modes.Length];
            var displays = new Display[2];
            for (int i = 0; i < 2; i++) {
                Path p = d.Paths[i];
                TargetPacket target = d.Targets[i];
                // Only active paths, optional virtual modes and dynamic refresh.
                // Reject forced outputs, headsets and unknown flag combinations.
                if ((p.Flags & 1) == 0 || (p.Flags & ~0x19u) != 0 || p.From.Status != 1 ||
                    (p.To.Status & ~2u) != 1 || p.To.Available != 1 || !p.From.Key.Valid || !p.To.Key.Valid ||
                    target.Header.Type != 2 || target.Header.Size != 420 || !target.Header.Key.Same(p.To.Key) ||
                    target.Technology != p.To.Technology ||
                    (target.Flags & ~1u) != 4 || target.Manufacturer == 0 ||
                    !Name(d.Sources[i], 32) || !Name(target.Device, 128)) return null;
                uint tech = target.Technology;
                bool builtIn = tech == 11 || tech == 13 || tech == 0x80000000u;
                if (!builtIn && tech != 0 && tech != 4 && tech != 5 && tech != 10 && tech != 12 && tech != 18)
                    return null;

                Mode source, signal, image;
                if (!Modes(p, d.Modes, used, out source, out signal, out image)) return null;
                ScreenInfo s = d.Screens[Same(d.Sources[i], d.Screens[0].Name) ? 0 : 1];
                if (!Same(d.Sources[i], s.Name) || s.Handle == IntPtr.Zero || s.Flags > 1 ||
                    s.Bounds != new Rectangle(source.X, source.Y, (int)source.Width, (int)source.Height) ||
                    !Valid(s.Bounds) || !Valid(s.Work) || !s.Bounds.Contains(s.Work) ||
                    (s.Flags == 1) != (s.Bounds.Location == Point.Empty) ||
                    s.Scale < 100 || s.Scale > 500 || s.Scale % 25 != 0) return null;
                // Scale is the per-monitor DEVICE_SCALE_FACTOR, never the primary DPI.
                // The host must also match the final HWND's GetDpiForWindow before use.
                int slot = s.Flags == 1 ? 0 : 1;
                if (displays[slot] != null) return null;
                displays[slot] = new Display(Id(p, source, signal, image, target, s),
                    s.Bounds, s.Work, 96 * s.Scale / 100, builtIn);
            }
            if (Array.IndexOf(used, false) >= 0 || displays[0].Id == displays[1].Id ||
                !Neighbours(displays[0].Bounds, displays[1].Bounds)) return null;
            return displays;
        }

        static bool Same(string a, string b) { return String.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        static bool Name(string s, int n) { return !String.IsNullOrWhiteSpace(s) && s.Length < n && s.IndexOf('\0') < 0; }
        static bool Valid(Rectangle r)
        {
            return r.Width > 0 && r.Height > 0 && r.Width <= 16384 && r.Height <= 16384 &&
                r.Left >= -32768 && r.Top >= -32768 && (long)r.X + r.Width <= 32768 && (long)r.Y + r.Height <= 32768;
        }
        static bool Neighbours(Rectangle a, Rectangle b)
        {
            // Two independent extended GDI surfaces share an edge, never an area.
            return ((a.Right == b.Left || b.Right == a.Left) && a.Top < b.Bottom && b.Top < a.Bottom) ||
                   ((a.Bottom == b.Top || b.Bottom == a.Top) && a.Left < b.Right && b.Left < a.Right);
        }

        static bool Modes(Path p, Mode[] modes, bool[] used, out Mode source, out Mode signal, out Mode image)
        {
            source = signal = image = new Mode();
            bool packed = (p.Flags & Virtual) != 0;
            // The low word of a virtual source is a clone-group hint only when
            // the source mode is absent. Such a path is never accepted here.
            uint a = packed ? p.From.Index >> 16 : p.From.Index;
            uint b = packed ? p.To.Index >> 16 : p.To.Index;
            uint c = packed ? p.To.Index & 0xffff : 0xffff;
            if (a >= modes.Length || b >= modes.Length || a == b || used[a] || used[b]) return false;
            source = modes[a];
            signal = modes[b];
            used[a] = used[b] = true;
            if (!source.Matches(1, p.From.Key) || !signal.Matches(2, p.To.Key) ||
                source.Width == 0 || source.Height == 0 || source.Width > 16384 || source.Height > 16384 ||
                source.Format < 1 || source.Format > 5 || signal.ActiveW == 0 || signal.ActiveH == 0 ||
                signal.ActiveW > signal.TotalW || signal.ActiveH > signal.TotalH ||
                signal.TotalW > 65535 || signal.TotalH > 65535 ||
                signal.SyncN == 0 || signal.SyncD == 0 || p.To.RateN == 0 || p.To.RateD == 0 ||
                p.To.Rotation < 1 || p.To.Rotation > 4 ||
                p.To.Scaling < 1 || p.To.Scaling > 4 || p.To.Scan > 3) return false;
            bool rotated = p.To.Rotation == 2 || p.To.Rotation == 4;
            if (p.To.Scaling == 1 && (source.Width != (rotated ? signal.ActiveH : signal.ActiveW) ||
                source.Height != (rotated ? signal.ActiveW : signal.ActiveH))) return false;
            if (c == 0xffff) return true;
            if (c >= modes.Length || used[c]) return false;
            image = modes[c];
            used[c] = true;
            return (image.Matches(3, p.From.Key) || image.Matches(3, p.To.Key)) &&
                image.Width > 0 && image.Height > 0 && image.Width <= 16384 && image.Height <= 16384 &&
                image.Region.ValidInside(image.Width, image.Height) &&
                image.Clip.Box == new Rectangle(0, 0, (int)source.Width, (int)source.Height);
        }

        static string Id(Path p, Mode source, Mode signal, Mode image, TargetPacket target, ScreenInfo s)
        {
            using (var bytes = new MemoryStream())
            using (var w = new BinaryWriter(bytes))
            using (var h = new HMACSHA256(salt)) {
                p.From.Key.Write(w); p.To.Key.Write(w);
                w.Write(s.Name.ToUpperInvariant()); w.Write(target.Device.ToUpperInvariant());
                w.Write(target.Technology); w.Write(target.Connector); w.Write(target.Manufacturer); w.Write(target.Product);
                w.Write(p.Flags); w.Write(p.To.Rotation); w.Write(p.To.Scaling); w.Write(p.To.Scan);
                w.Write(p.To.RateN); w.Write(p.To.RateD); w.Write(source.Format);
                w.Write(signal.ActiveW); w.Write(signal.ActiveH); w.Write(signal.TotalW); w.Write(signal.TotalH);
                w.Write(signal.PixelRate); w.Write(signal.HSyncN); w.Write(signal.HSyncD);
                w.Write(signal.SyncN); w.Write(signal.SyncD); w.Write(signal.Scan);
                w.Write(image.Type); w.Write(image.Low); w.Write(image.High); w.Write(image.Id);
                w.Write(image.Width); w.Write(image.Height); Write(w, image.Region.Box);
                w.Write(s.Handle.ToInt64()); w.Write(s.Scale); Write(w, s.Bounds); Write(w, s.Work);
                w.Flush();
                return BitConverter.ToString(h.ComputeHash(bytes.GetBuffer(), 0, (int)bytes.Length), 0, 16)
                    .Replace("-", "").ToLowerInvariant();
            }
        }
        static void Write(BinaryWriter w, Rectangle r)
        {
            w.Write(r.X); w.Write(r.Y); w.Write(r.Width); w.Write(r.Height);
        }

        internal sealed class Snapshot
        {
            internal Path[] Paths;
            internal Mode[] Modes;
            internal readonly string[] Sources = new string[2];
            internal readonly TargetPacket[] Targets = new TargetPacket[2];
            internal readonly ScreenInfo[] Screens = new ScreenInfo[2];
        }
        internal struct ScreenInfo
        {
            internal IntPtr Handle;
            internal string Name;
            internal Rectangle Bounds, Work;
            internal int Scale;
            internal uint Flags;
        }

        // LUID is two DWORDs aligned to four bytes. Preserve the complete mode
        // union and exact native array strides, including unused signal fields.
        [StructLayout(LayoutKind.Sequential)]
        internal struct Endpoint
        {
            internal uint Low, High, Id;
            internal bool Valid { get { return (Low | High) != 0 && Id != uint.MaxValue; } }
            internal bool Same(Endpoint b) { return Low == b.Low && High == b.High && Id == b.Id; }
            internal void Write(BinaryWriter w) { w.Write(Low); w.Write(High); w.Write(Id); }
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Source { internal Endpoint Key; internal uint Index, Status; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Output
        {
            internal Endpoint Key;
            internal uint Index, Technology, Rotation, Scaling, RateN, RateD, Scan, Available, Status;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Path { internal Source From; internal Output To; internal uint Flags; }
        [StructLayout(LayoutKind.Explicit, Size = 64)]
        internal struct Mode
        {
            [FieldOffset(0)] internal uint Type;
            [FieldOffset(4)] internal uint Id;
            [FieldOffset(8)] internal uint Low;
            [FieldOffset(12)] internal uint High;
            [FieldOffset(16)] internal uint Width;
            [FieldOffset(20)] internal uint Height;
            [FieldOffset(24)] internal uint Format;
            [FieldOffset(28)] internal int X;
            [FieldOffset(32)] internal int Y;
            [FieldOffset(16)] internal ulong PixelRate;
            [FieldOffset(24)] internal uint HSyncN;
            [FieldOffset(28)] internal uint HSyncD;
            [FieldOffset(32)] internal uint SyncN;
            [FieldOffset(36)] internal uint SyncD;
            [FieldOffset(40)] internal uint ActiveW;
            [FieldOffset(44)] internal uint ActiveH;
            [FieldOffset(48)] internal uint TotalW;
            [FieldOffset(52)] internal uint TotalH;
            [FieldOffset(60)] internal uint Scan;
            [FieldOffset(24)] internal Edges Region;
            [FieldOffset(40)] internal Edges Clip;
            internal bool Matches(uint kind, Endpoint e)
            {
                return Type == kind && Id == e.Id && Low == e.Low && High == e.High;
            }
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Header { internal uint Type, Size; internal Endpoint Key; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SourcePacket
        {
            internal Header Header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string Name;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct TargetPacket
        {
            internal Header Header;
            internal uint Flags, Technology;
            internal ushort Manufacturer, Product;
            internal uint Connector;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] internal string Unused;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Device;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Edges
        {
            internal int Left, Top, Right, Bottom;
            internal Rectangle Box { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
            internal bool ValidInside(uint width, uint height)
            {
                return Left >= 0 && Top >= 0 && Right > Left && Bottom > Top && Right <= width && Bottom <= height;
            }
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MonitorInfo
        {
            internal uint Size;
            internal Edges Bounds, Work;
            internal uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string Name;
        }

        internal static bool ValidAbi()
        {
            return IntPtr.Size == 8 && Marshal.SizeOf(typeof(Source)) == 20 && Marshal.SizeOf(typeof(Output)) == 48 &&
                Marshal.SizeOf(typeof(Path)) == 72 && Marshal.SizeOf(typeof(Mode)) == 64 &&
                Marshal.SizeOf(typeof(SourcePacket)) == 84 && Marshal.SizeOf(typeof(TargetPacket)) == 420 &&
                Marshal.SizeOf(typeof(MonitorInfo)) == 104;
        }

        delegate bool EachMonitor(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint pc, out uint mc);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint pc, [Out] Path[] paths,
            ref uint mc, [Out] Mode[] modes, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SourcePacket packet);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref TargetPacket packet);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EachMonitor callback, IntPtr data);
        [DllImport("user32.dll", ExactSpelling = true)] static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
        [DllImport("shcore.dll")] static extern int GetScaleFactorForMonitor(IntPtr monitor, out int percent);
        [DllImport("user32.dll")] static extern IntPtr GetThreadDpiAwarenessContext();
        [DllImport("user32.dll")] static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int metric);
        [DllImport("wtsapi32.dll", ExactSpelling = true)] static extern bool WTSQuerySessionInformationW(
            IntPtr server, uint session, int query, out IntPtr data, out uint bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr data);
    }
}
