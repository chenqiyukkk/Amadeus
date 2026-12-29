using System;
using System.Drawing;
using System.Linq;
using Amadeus.OrbitNext;
using Amadeus.OrbitV2;
using Amadeus.OrbitV3;
using R = Amadeus.OrbitNext.DisplayReader;
using M = Amadeus.OrbitMulti;

namespace Amadeus.OrbitV2
{
    // The original binder and proof table are private. This test assembly
    // feeds them managed rectangles directly, without connecting a provider.
    internal sealed partial class ShellCatalog
    {
        internal static partial class Placement
        {
            internal static Item[] Synthetic(Rectangle client, params Rectangle[] boxes)
            {
                var anchors = new Anchor[boxes.Length];
                var extents = new Extent[boxes.Length];
                for (int i = 0; i < boxes.Length; ++i) {
                    anchors[i] = new Anchor {
                        Id = (i + 1).ToString("x32"), Stamp = "fixture-" + i, LabelKey = "same",
                        Position = new Point(boxes[i].X + 3, boxes[i].Y + 2)
                    };
                    extents[boxes.Length - i - 1] = new Extent { Bounds = boxes[i], LabelKey = "same" };
                }
                return Publish(new Snapshot { Client = client, Anchors = anchors, Items = Bind(client, anchors, extents) });
            }

            internal static bool Proven(Item[] selected, int[] expected)
            {
                int[] indices;
                try { Selection(selected, out indices); return indices.SequenceEqual(expected); }
                catch (InvalidOperationException) { return false; }
            }
        }
    }
}

namespace Amadeus.OrbitNext
{
    // Runs only the managed snapshot decoders, binder, prior monitor plan
    // and current geometry. Never call Read, ReadSelected, Open or Connect.
    internal static class TopologyChecks
    {
        static int cases, samples;
        static void Need(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Topology: " + reason);
        }

        // Permit a second adapter to reuse numeric endpoint IDs. The LUID
        // must still identify the correct mode and output independently.
        static R.Snapshot Fixture(int side, int percent, bool externalPrimary)
        {
            var data = new R.Snapshot { Paths = new R.Path[2], Modes = new R.Mode[4] };
            var origins = new[] { new Point(-2560, -160), new Point(3200, 80),
                new Point(220, -1440), new Point(-160, 2000) };
            for (int i = 0; i < 2; i++) {
                bool primary = i == 0;
                Rectangle box = primary ? new Rectangle(0, 0, 3200, 2000) :
                    new Rectangle(origins[side], new Size(2560, 1440));
                uint adapter = (uint)(i + 11);
                uint tech = primary == externalPrimary ? 10u : 11u;
                var source = new R.Endpoint { Low = adapter, Id = 0 };
                var target = new R.Endpoint { Low = adapter, Id = 9 };
                data.Paths[i] = new R.Path {
                    Flags = 1,
                    From = new R.Source { Key = source, Index = (uint)(i * 2), Status = 1 },
                    To = new R.Output { Key = target, Index = (uint)(i * 2 + 1), Status = 1, Available = 1,
                        Technology = tech, Rotation = 1, Scaling = 1, RateN = 60, RateD = 1, Scan = 1 }
                };
                data.Modes[i * 2] = new R.Mode {
                    Type = 1, Low = adapter, Id = 0, Width = (uint)box.Width, Height = (uint)box.Height,
                    Format = 4, X = box.X, Y = box.Y
                };
                data.Modes[i * 2 + 1] = new R.Mode {
                    Type = 2, Low = adapter, Id = 9, ActiveW = (uint)box.Width, ActiveH = (uint)box.Height,
                    TotalW = (uint)box.Width + 80, TotalH = (uint)box.Height + 32, SyncN = 60, SyncD = 1
                };
                data.Sources[i] = "fixture-" + i;
                data.Targets[i] = new R.TargetPacket {
                    Header = new R.Header { Type = 2, Size = 420, Key = target }, Flags = 5, Manufacturer = 33,
                    Product = 70, Device = "output-" + i, Technology = tech
                };
                data.Screens[i] = new R.ScreenInfo {
                    Name = data.Sources[i], Bounds = box, Handle = (IntPtr)(100 + i),
                    Work = Rectangle.FromLTRB(box.Left + (primary ? 0 : 54), box.Top + (primary ? 60 : 0),
                        box.Right, box.Bottom - 32), Scale = primary ? 200 : percent, Flags = primary ? 1u : 0u
                };
            }
            return data;
        }

        static Sample Frame(Display[] pair, int index, int dpi)
        {
            Display d = pair[index];
            var stamp = new ShellStamp(1, 100, (IntPtr)11, (IntPtr)12, (IntPtr)13, (IntPtr)14, (IntPtr)15);
            var work = d.Work;
            var inner = Rectangle.FromLTRB(work.Left, work.Top + 32 * d.Dpi / 96,
                work.Right, work.Bottom - 104 * d.Dpi / 96);
            int x = inner.Left + inner.Width / 2;
            var actor = new Rectangle(x - 200, inner.Top + inner.Height / 8, 400, inner.Height * 7 / 10);
            var chat = new Rectangle(inner.Right - 458 * d.Dpi / 96, inner.Top + (inner.Height - 412 * d.Dpi / 96) / 2,
                438 * d.Dpi / 96, 412 * d.Dpi / 96);
            return new Sample(pair, stamp, d.Bounds, dpi, inner, actor, chat, 100, false, true);
        }

        static Rectangle Inside(Rectangle b)
        {
            return new Rectangle(b.Left + b.Width / 2, b.Top + b.Height / 2, 90, 104);
        }

        // Bridge only these in-memory fixtures to the new plan. Preserve the
        // full original Item references instead of manufacturing new proof.
        static DriftLayout CurrentPlan(Sample frame, int index, Item[] rows, Item[] crossed, Item[] outside,
            Item[] moved, int[] indices)
        {
            var displays = frame.Screens.Select(s => new M.Display(s.Id, s.Bounds, s.Work, s.Dpi, s.BuiltIn)).ToArray();
            var d = displays[index];
            var stamp = new M.ShellStamp(1, 100, (IntPtr)11, (IntPtr)12, (IntPtr)13, (IntPtr)14, (IntPtr)15);
            var here = new M.PathPair.Path(d.Id, "route-a", "panel-a");
            var there = new M.PathPair.Path(displays[1-index].Id, "route-b", "panel-b");
            var front = new M.Foreground(22, 3, true);
            Func<M.PathPair, M.Foreground, M.Sample> snapshot = (routes, active) =>
                new M.Sample(displays, stamp, d.Bounds, d.Dpi, frame.Interior, frame.Actor, frame.Chat,
                    100, false, true, routes, active);
            var routesNow = new M.PathPair(7, here, there);
            var sample = snapshot(routesNow, front);
            Func<Item[], M.Item[]> adapt = list => list.Select(r => new M.Item(r.Id, r.Bounds)).ToArray();
            var items = adapt(rows);
            var plan = M.MonitorPlan.Build(d, !d.BuiltIn, sample, items, 68);
            Need(plan != null && plan.Count == 2 && plan.Matches(snapshot(new M.PathPair(7, there, here), front), false),
                "v3 route order");
            var selected = plan.Selected.Select(r => rows[Array.IndexOf(items, r)]).ToArray();
            Need(ShellCatalog.Placement.Proven(selected, indices), "v3 original reference mapping");
            Need(d.BuiltIn || M.MonitorPlan.Build(d, false, sample, items, 68) == null, "v3 external consent");
            Need(M.MonitorPlan.Build(d, true, sample, adapt(crossed), 68) == null &&
                M.MonitorPlan.Build(d, true, sample, adapt(outside), 68) == null && !plan.SameItems(adapt(moved)),
                "v3 across seam, virtual gap or unselected drift");
            var clone = new M.PathPair(7, here, new M.PathPair.Path(displays[1-index].Id, "route-a", "panel-b"));
            Need(M.MonitorPlan.Build(d, true, snapshot(clone, front), items, 68) == null &&
                !plan.Matches(snapshot(new M.PathPair(8, here, there), front), false) &&
                !plan.Matches(snapshot(routesNow, new M.Foreground(22, 4, true)), false),
                "v3 mirrored route or A-B-A transition");
            var slots = plan.Layout.Sample(0, 11);
            var tile = slots[0];
            Func<Point, string, bool> hit = (pt, id) => plan.Owns(slots,
                new M.Hit(tile.Index, id, tile.Bounds, pt, 72, 17, true, front));
            string expectedId = selected[tile.Index].Id;
            Need(hit(tile.Bounds.Location, expectedId) &&
                !hit(new Point(tile.Bounds.Right, tile.Bounds.Top), expectedId) &&
                !hit(displays[1-index].Bounds.Location, expectedId) &&
                !hit(tile.Bounds.Location, rows.First(r => !d.Bounds.Contains(r.Bounds)).Id), "v3 hit ownership");
            return plan.Layout;
        }

        static void Verify(int side, int percent, bool externalPrimary)
        {
            var a = Fixture(side, percent, externalPrimary);
            var b = Fixture(side, percent, externalPrimary);
            Array.Reverse(b.Screens);
            var pair = R.DecodePair(a, b);
            Need(pair != null && pair[0].BuiltIn != externalPrimary && pair[1].BuiltIn == externalPrimary &&
                pair[0].Dpi == 192 && pair[1].Dpi == percent * 96 / 100, "primary is not a consent flag");
            var p = pair[0].Bounds;
            var q = pair[1].Bounds;
            var client = Rectangle.Union(p, q);
            var notch = (from x in new[] { client.Left, client.Right - 16 }
                         from y in new[] { client.Top, client.Bottom - 16 }
                         let r = new Rectangle(x, y, 16, 16)
                         where !r.IntersectsWith(p) && !r.IntersectsWith(q) select r).First();
            int sx = Math.Max(p.Left, q.Left) + 250, sy = Math.Max(p.Top, q.Top) + 250;
            bool horizontal = side < 2;
            if (horizontal) sx = Math.Max(p.Left, q.Left);
            else sy = Math.Max(p.Top, q.Top);
            var before = new Rectangle(sx - (horizontal ? 80 : 0), sy - (horizontal ? 0 : 92), 80, 92);
            var after = new Rectangle(sx, sy, 104, 128);
            Rectangle across = before;
            if (horizontal) across.Width++; else across.Height++;
            var rows = ShellCatalog.Placement.Synthetic(client, before, after, Inside(q), Inside(p));
            var crossed = ShellCatalog.Placement.Synthetic(client, across, Inside(q), Inside(p));
            var outside = ShellCatalog.Placement.Synthetic(client, notch, Inside(q), Inside(p));
            for (int i = 0; i < 2; ++i) {
                var d = pair[i];
                var frame = Frame(pair, i, d.Dpi);
                var plan = MonitorPlan.Build(d, !d.BuiltIn, frame, rows, 68);
                Need(plan != null && plan.Count == 2 && plan.Target.Same(d), "seam partition");
                var selected = plan.Selected;
                int[] indices = { d.Bounds.Contains(before) ? 0 : 1, i == 0 ? 3 : 2 };
                Need(ShellCatalog.Placement.Proven(selected, indices) && selected.All(r => d.Bounds.Contains(r.Bounds)),
                    "original references and global indices");
                if (!d.BuiltIn)
                    Need(MonitorPlan.Build(d, false, frame, rows, 68) == null, "external opt-in");
                Need(MonitorPlan.Build(d, true, frame, crossed, 68) == null &&
                    MonitorPlan.Build(d, true, frame, outside, 68) == null, "one pixel crossing or virtual-screen notch");
                Need(MonitorPlan.Build(d, true, Frame(pair, i, d.Dpi + 24), rows, 68) == null, "stale window DPI");
                Need(MonitorPlan.Build(d, true, frame, rows.Where(r => !d.Bounds.Contains(r.Bounds)).ToArray(), 68) == null,
                    "no items on chosen monitor");
                Need(plan.SameItems(rows.Reverse().ToArray()), "provider order");
                var moved = (Item[])rows.Clone();
                int foreign = i == 0 ? 2 : 3;
                var shifted = moved[foreign].Bounds;
                shifted.Offset(1, 0);
                moved[foreign] = new Item(rows[foreign].Id, shifted);
                Need(!plan.SameItems(moved), "unselected monitor item drift");
                var stale = Fixture(side, percent, externalPrimary);
                stale.Targets[1-i].Device = "replacement";
                var changed = R.DecodePair(stale, stale);
                Need(changed != null && R.DecodePair(a, stale) == null &&
                    !plan.Matches(Frame(changed, i, d.Dpi), false), "other panel replaced");
                var layout = CurrentPlan(frame, i, rows, crossed, outside, moved, indices);
                Need(layout != null && layout.Size == 68 * d.Dpi / 96 &&
                    frame.Interior.Contains(layout.Pager), "target scale and controls");
                for (int tick = 0; tick <= 240; tick++) {
                    var slots = layout.Sample(0, tick / 2.0);
                    Need(slots.Length == 2 && slots[0].Index != slots[1].Index, "selected icons visible");
                    foreach (var s in slots)
                        Need(frame.Interior.Contains(s.Bounds) && !s.Bounds.IntersectsWith(pair[1-i].Bounds) &&
                            !frame.Chat.IntersectsWith(s.Bounds) && !frame.Actor.IntersectsWith(s.Bounds) &&
                            !layout.Pager.IntersectsWith(s.Bounds), "render extent escaped");
                    ++samples;
                }
                ++cases;
            }
        }

        static int Main()
        {
            try {
                DisplayChecks.Run();
                ItemChecks.Run();
                foreach (var percent in new[] { 100, 125, 150, 175 })
                    foreach (bool external in new[] { false, true })
                        for (int side = 0; side < 4; ++side) Verify(side, percent, external);
                Console.WriteLine("PASS managed display and item fixtures, {0} target selections, {1} v3 sampled frames", cases, samples);
                return 0;
            }
            catch (Exception e) {
                Console.Error.WriteLine("FAIL synthetic topology: " + e.Message);
                return 1;
            }
        }
    }
}
