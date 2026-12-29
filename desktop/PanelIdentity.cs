using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amadeus
{
    // Query the active desktop only. Screen order, primary status and display
    // size are not evidence that a particular output is a built-in panel.
    internal static class PanelIdentity
    {
        const uint QueryFlags = 0x2 | 0x10; // ONLY_ACTIVE_PATHS | VIRTUAL_MODE_AWARE
        const uint Active = 1, VirtualMode = 8, InUse = 1, ForcedOrHmd = 0x3c;
        const uint SourceName = 1, TargetName = 2;

        // LUID has two DWORD-sized parts with 4-byte alignment even on x64.
        [StructLayout(LayoutKind.Sequential)]
        struct Endpoint
        {
            public uint Low;
            public int High;
            public uint Id;

            public bool Same(Endpoint other)
            {
                return Low == other.Low && High == other.High && Id == other.Id;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Source
        {
            public Endpoint Key;
            public uint ModeIndex, Status;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Output
        {
            public Endpoint Key;
            public uint ModeIndex, Technology, Rotation, Scaling, Numerator, Denominator, Scanline;
            public int Available; // Win32 BOOL
            public uint Status;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DisplayPath
        {
            public Source Source;
            public Output Target;
            public uint Flags;
        }

        // DISPLAYCONFIG_MODE_INFO. Only the source alternative of the 48-byte
        // union is read. Keep the full array stride, including target modes.
        [StructLayout(LayoutKind.Explicit, Size = 64)]
        struct Mode
        {
            [FieldOffset(0)] public uint Type;
            [FieldOffset(4)] public uint Id;
            [FieldOffset(8)] public uint Low;
            [FieldOffset(12)] public int High;
            [FieldOffset(16)] public uint Width;
            [FieldOffset(20)] public uint Height;
            [FieldOffset(28)] public int X;
            [FieldOffset(32)] public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public uint Type, Size;
            public Endpoint Key;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SourcePacket
        {
            public Header Header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        }

        // Reserve the entire target packet without decoding its EDID or names.
        [StructLayout(LayoutKind.Explicit, Size = 420)]
        struct TargetPacket
        {
            [FieldOffset(0)] public Header Header;
            [FieldOffset(24)] public uint Technology;
        }

        static bool Embedded(uint technology)
        {
            // eDP, embedded UDI or explicit INTERNAL. Never use a high-bit
            // mask: OTHER (0xffffffff) would also match.
            return technology == 11 || technology == 13 || technology == 0x80000000u;
        }

        static bool Identify(Screen screen, out DisplayPath match)
        {
            match = new DisplayPath();
            uint pathCount, modeCount;
            if (GetDisplayConfigBufferSizes(QueryFlags, out pathCount, out modeCount) != 0 ||
                pathCount == 0 || pathCount > 256 || modeCount == 0 || modeCount > 4096)
                return false;
            var paths = new DisplayPath[pathCount];
            var modes = new Mode[modeCount];
            int result = QueryDisplayConfig(QueryFlags, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            // A hot-plug between sizing and enumeration invalidates this check.
            if (result != 0 || pathCount > paths.Length || modeCount > modes.Length) return false;

            bool found = false;
            for (int i = 0; i < pathCount; i++)
            {
                DisplayPath path = paths[i];
                if ((path.Flags & Active) == 0 || (path.Source.Status & InUse) == 0 ||
                    (path.Target.Status & InUse) == 0 || path.Target.Available == 0 ||
                    (path.Target.Status & ForcedOrHmd) != 0) return false;
                for (int j = 0; j < i; j++)
                    if (path.Source.Key.Same(paths[j].Source.Key) ||
                        path.Target.Key.Same(paths[j].Target.Key)) return false;

                // In virtual-mode paths the low word is reserved for clone
                // groups when the source mode index (high word) is absent.
                uint index = path.Source.ModeIndex;
                if ((path.Flags & VirtualMode) != 0) index >>= 16;
                if (index >= modeCount) return false;
                Mode mode = modes[index];
                Endpoint source = path.Source.Key;
                if (mode.Type != 1 || mode.Id != source.Id || mode.Low != source.Low ||
                    mode.High != source.High || mode.Width == 0 || mode.Height == 0 ||
                    mode.Width > int.MaxValue || mode.Height > int.MaxValue ||
                    (long)mode.X + mode.Width > int.MaxValue || (long)mode.Y + mode.Height > int.MaxValue)
                    return false;
                var area = new Rectangle(mode.X, mode.Y, (int)mode.Width, (int)mode.Height);
                var packet = new SourcePacket {
                    Header = new Header { Type = SourceName, Size = 84, Key = source }
                };
                if (DisplayConfigGetDeviceInfo(ref packet) != 0 || string.IsNullOrEmpty(packet.Name))
                    return false;
                if (!string.Equals(packet.Name, screen.DeviceName, StringComparison.OrdinalIgnoreCase))
                {
                    // Mirrored outputs can use distinct adapters and GDI names.
                    if (area.IntersectsWith(screen.Bounds)) return false;
                    continue;
                }
                if (found || area != screen.Bounds || !Embedded(path.Target.Technology)) return false;
                match = path;
                found = true;
            }
            if (!found) return false;
            var output = new TargetPacket {
                Header = new Header { Type = TargetName, Size = 420, Key = match.Target.Key }
            };
            return DisplayConfigGetDeviceInfo(ref output) == 0 && output.Technology == match.Target.Technology;
        }

        internal static bool IsInternal(Screen target)
        {
            if (target == null || string.IsNullOrEmpty(target.DeviceName)) return false;
            try
            {
                if (Marshal.SizeOf(typeof(Source)) != 20 || Marshal.SizeOf(typeof(Output)) != 48 ||
                    Marshal.SizeOf(typeof(DisplayPath)) != 72 || Marshal.SizeOf(typeof(Mode)) != 64 ||
                    Marshal.SizeOf(typeof(Header)) != 20 || Marshal.SizeOf(typeof(SourcePacket)) != 84 ||
                    Marshal.SizeOf(typeof(TargetPacket)) != 420) return false;
                // Do not cache an identity over display changes. Reject an
                // endpoint swap during the separate device-info calls.
                DisplayPath first, second;
                return Identify(target, out first) && Identify(target, out second)
                    && first.Source.Key.Same(second.Source.Key) && first.Target.Key.Same(second.Target.Key)
                    && first.Target.Technology == second.Target.Technology;
            }
            catch (ExternalException) { return false; }
            catch (EntryPointNotFoundException) { return false; }
            catch (DllNotFoundException) { return false; }
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        static extern int GetDisplayConfigBufferSizes(uint flags, out uint pathCount, out uint modeCount);
        [DllImport("user32.dll", ExactSpelling = true)]
        static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] DisplayPath[] paths,
            ref uint modeCount, [Out] Mode[] modes, IntPtr topology);
        [DllImport("user32.dll", ExactSpelling = true)]
        static extern int DisplayConfigGetDeviceInfo(ref SourcePacket packet);
        [DllImport("user32.dll", ExactSpelling = true)]
        static extern int DisplayConfigGetDeviceInfo(ref TargetPacket packet);
    }
}
