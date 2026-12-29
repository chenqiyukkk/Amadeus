using System;
using System.Drawing;
using R = Amadeus.OrbitNext.DisplayReader;

namespace Amadeus.OrbitNext
{
    // Nothing calls Read(), EnumDisplayMonitors or any other hardware query.
    internal static class DisplayChecks
    {
        static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Display snapshot: " + reason);
        }

        static R.Mode Mode(uint type, R.Endpoint endpoint)
        {
            return new R.Mode { Type = type, Id = endpoint.Id, Low = endpoint.Low, High = endpoint.High };
        }

        static R.Snapshot Fixture()
        {
            var d = new R.Snapshot { Paths = new R.Path[2], Modes = new R.Mode[5] };
            // Shared adapter, two sources, different targets. Path 1 uses the
            // packed virtual indices and an explicit full desktop-image clip.
            for (int i = 0; i < 2; i++) {
                var from = new R.Endpoint { Low = 100, High = 4, Id = (uint)i };
                var to = new R.Endpoint { Low = 100, High = 4, Id = (uint)(18 + i) };
                var tech = i == 0 ? 11u : 5u;
                d.Paths[i] = new R.Path {
                    Flags = i == 0 ? 1u : 9u,
                    From = new R.Source { Key = from, Index = i == 0 ? 0u : 0x0002ffffu, Status = 1 },
                    To = new R.Output {
                        Key = to, Index = i == 0 ? 1u : 0x00030004u, Status = 1, Available = 1,
                        Technology = tech, RateN = 60, RateD = 1, Rotation = 1, Scaling = 1, Scan = 1
                    }
                };
                d.Sources[i] = "SOURCE-" + i;
                d.Targets[i] = new R.TargetPacket {
                    Header = new R.Header { Key = to, Type = 2, Size = 420 }, Flags = 5,
                    Technology = tech, Manufacturer = 33, Product = 501, Device = "SYNTHETIC-" + i
                };
                var area = i == 0 ? new Rectangle(0, 0, 3200, 2000) : new Rectangle(-1920, -160, 1920, 1080);
                d.Screens[i] = new R.ScreenInfo {
                    Name = d.Sources[i], Bounds = area, Work = new Rectangle(area.X, area.Y, area.Width, area.Height - 60),
                    Scale = i == 0 ? 200 : 125, Flags = i == 0 ? 1u : 0u, Handle = new IntPtr(4 + i)
                };
                var source = Mode(1, from);
                source.X = area.X; source.Y = area.Y; source.Format = 4;
                source.Width = (uint)area.Width; source.Height = (uint)area.Height;
                d.Modes[i * 2] = source;
                var signal = Mode(2, to);
                signal.ActiveW = source.Width; signal.ActiveH = source.Height;
                signal.TotalW = source.Width + 80; signal.TotalH = source.Height + 16;
                signal.SyncN = 60; signal.SyncD = 1;
                d.Modes[i * 2 + 1] = signal;
                if (i == 1) {
                    var image = Mode(3, to);
                    image.Width = source.Width; image.Height = source.Height;
                    image.Region = image.Clip = new R.Edges { Right = area.Width, Bottom = area.Height };
                    d.Modes[4] = image;
                }
            }
            return d;
        }

        static void MoveExternal(R.Snapshot d, int x, int y)
        {
            d.Modes[2].X = x; d.Modes[2].Y = y;
            d.Screens[1].Bounds.Location = new Point(x, y);
            d.Screens[1].Work.Location = new Point(x, y);
        }
        static void Reject(Action<R.Snapshot> edit, string reason)
        {
            var d = Fixture();
            edit(d);
            Require(R.DecodePair(d, d) == null, reason);
        }
        static void Changed(Action<R.Snapshot> edit, string reason)
        {
            var d = Fixture();
            edit(d);
            Require(R.DecodePair(d, d) != null && R.DecodePair(Fixture(), d) == null, reason);
        }

        internal static void Run()
        {
            Require(R.ValidAbi(), "x64 ABI");
            Require(R.ConsoleInfo(2, 2, 0, 0, 0) && !R.ConsoleInfo(1, 2, 0, 0, 0) &&
                !R.ConsoleInfo(2, 2, 1, 0, 0) && !R.ConsoleInfo(2, 2, 0, 1, 0) &&
                !R.ConsoleInfo(2, 2, 0, 0, 2) && !R.ConsoleInfo(2, 3, 0, 0, 0) &&
                !R.ConsoleInfo(2, 1, 0, 0, 0), "local per-monitor console only");
            var a = Fixture();
            var b = Fixture();
            Array.Reverse(b.Screens);
            Display[] pair = R.DecodePair(a, b);
            Require(pair != null && pair.Length == 2 && pair[0].BuiltIn && !pair[1].BuiltIn &&
                pair[0].Dpi == 192 && pair[1].Dpi == 120 && pair[1].Bounds.X == -1920 &&
                pair[1].Work.Y == -160 && pair[1].Work.Height == 1020, "mixed DPI");
            foreach (var display in pair)
                Require(System.Text.RegularExpressions.Regex.IsMatch(display.Id, "^[0-9a-f]{32}$"), "opaque ID");
            Array.Reverse(b.Paths); Array.Reverse(b.Sources); Array.Reverse(b.Targets);
            Require(R.DecodePair(a, b)[1].Id == pair[1].Id, "order independent");
            Require(R.DecodePair(null, b) == null, "lost first read");
            b = Fixture();
            b.Paths[1].To.Index = 0x0003ffff;
            Array.Resize(ref b.Modes, 4);
            Require(R.DecodePair(b, b) != null, "virtual, no image");
            b = Fixture();
            b.Paths[1].To.Rotation = 2;
            b.Modes[3].ActiveW = 1080; b.Modes[3].ActiveH = 1920; b.Modes[3].TotalH = 1950;
            Require(R.DecodePair(b, b) != null, "portrait signal");
            b = Fixture();
            MoveExternal(b, -240, -1080);
            Require(R.DecodePair(b, b) != null, "vertical extension");

            Reject(d => d.Paths[1].From.Key = d.Paths[0].From.Key, "cloned source");
            Reject(d => d.Paths[1].To.Key = d.Paths[0].To.Key, "duplicate target");
            Reject(d => d.Sources[1] = d.Sources[0].ToLowerInvariant(), "duplicate GDI source");
            Reject(d => d.Targets[1].Device = d.Targets[0].Device.ToLowerInvariant(), "ambiguous interface");
            Reject(d => d.Screens[1].Handle = d.Screens[0].Handle, "duplicate monitor");
            Reject(d => d.Screens[1].Name = "unknown", "unmapped source");
            Reject(d => d.Screens[1].Flags = 1, "two primary");
            Reject(d => d.Screens[1].Scale = 131, "unverified custom scaling");
            Reject(d => d.Screens[1].Work.X--, "bad work area");
            Reject(d => d.Screens[1].Bounds.X--, "stale GDI origin");
            Reject(d => MoveExternal(d, -1919, -160), "one-pixel overlap");
            Reject(d => MoveExternal(d, -1921, -160), "gap");
            Reject(d => MoveExternal(d, -1920, -1080), "corner only");
            Reject(d => MoveExternal(d, Int32.MaxValue, 0), "overflow");
            Reject(d => d.Paths[0].Flags = 0, "inactive");
            Reject(d => d.Paths[1].To.Available = 0, "unplugging");
            Reject(d => d.Paths[1].From.Status = 0, "unused");
            Reject(d => d.Paths[0].To.Status = 5, "forced");
            Reject(d => d.Paths[0].To.Status = 33, "HMD");
            Reject(d => d.Targets[0].Flags = 7, "forced EDID");
            Reject(d => d.Targets[1].Technology = 11, "changed technology");
            foreach (uint technology in new[] { 15u, 16u, 17u, 0xffffffffu })
                Reject(d => d.Paths[1].To.Technology = d.Targets[1].Technology = technology, "unsupported output");
            Reject(d => d.Paths[1].From.Index = 0xffff0000, "clone group only");
            Reject(d => d.Paths[1].To.Index = 0xffff0004, "absent target mode");
            Reject(d => d.Paths[0].From.Index = 2, "reused source mode");
            Reject(d => d.Modes[3].Id++, "stale target mode");
            Reject(d => d.Modes[2].Low++, "wrong adapter");
            Reject(d => d.Modes[3].SyncD = 0, "missing signal");
            Reject(d => d.Modes[3].ActiveW--, "identity signal mismatch");
            Reject(d => d.Modes[4].Clip.Right--, "cropped virtual image");
            Reject(d => d.Modes[4].Region.Left = -1, "virtual region outside source");
            Reject(d => d.Paths[1].To.Index = 0x0003ffff, "stale unreferenced mode");
            Changed(d => d.Targets[1].Device = "REPLACEMENT", "same-size replacement");
            Changed(d => d.Targets[1].Product++, "changed EDID");
            Changed(d => d.Screens[0].Handle = new IntPtr(82), "monitor re-enumerated");
            Changed(d => d.Screens[1].Work.Height--, "taskbar changed");
            Changed(d => d.Screens[1].Scale = 150, "DPI changed");
            Changed(d => MoveExternal(d, 3200, 0), "rearrangement");
            Changed(d => d.Paths[1].To.Rotation = 3, "orientation");
        }
    }
}
