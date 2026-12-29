using System;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Amadeus.OrbitNext;
using Amadeus.OrbitV2;

namespace Amadeus.OrbitNext
{
    internal static class ItemChecks
    {
        internal static void Run() { ShellCatalog.Placement.CheckFixtures(); }
    }
}

namespace Amadeus.OrbitV2
{
    internal sealed partial class ShellCatalog
    {
        internal static partial class Placement
        {
            // No provider calls, real PIDLs, HWND inspection, files, or OS desktop state.
            static void Expect(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException("Item check: " + message);
            }

            static void Reject(Action action, string message)
            {
                try { action(); }
                catch (InvalidOperationException) { return; }
                throw new InvalidOperationException("Item check accepted " + message);
            }

            static Snapshot Fixture()
            {
                var client = new Rectangle(-1920, -400, 5120, 2400);
                var anchors = new[] {
                    new Anchor { Id = new string('a',32), Stamp = "s1", LabelKey = "k1", Position = new Point(-1890,-374) },
                    new Anchor { Id = new string('b',32), Stamp = "s2", LabelKey = "k2", Position = new Point(120,340) },
                    new Anchor { Id = new string('c',32), Stamp = "s3", LabelKey = "k1", Position = new Point(640,700) }
                };
                var items = Bind(client, anchors, new[] {
                    new Extent { LabelKey = "k1", Bounds = new Rectangle(640,700,140,194) },
                    new Extent { LabelKey = "k1", Bounds = new Rectangle(-1904,-375,78,83) },
                    new Extent { LabelKey = "k2", Bounds = new Rectangle(100,340,152,166) }
                });
                return new Snapshot { Client = client, Shell = new IntPtr(1), View = new IntPtr(2),
                    List = new IntPtr(3), Process = 4, Anchors = anchors, Items = items };
            }

            internal static void CheckFixtures()
            {
                Expect(IntPtr.Size == 8 && Marshal.SizeOf(typeof(Point)) == 8 && Marshal.SizeOf(typeof(Edges)) == 16,
                    "x64 HWND, signed POINT and RECT");
                var original = Fixture();
                var rows = Publish(original);
                Expect(rows.Length == 3 && rows[0].Bounds.Left == -1904 && rows[0].Bounds.Top == -375 &&
                    rows[1].Bounds.Width == 152 && rows[2].Bounds.Height == 194,
                    "mixed scale, negative origin, duplicate labels and different provider order");
                Expect(Same(original, Fixture()), "identical repeat");
                var changed = Fixture();
                changed.Anchors[0].Position.X++;
                Expect(!Same(original, changed), "anchor moved");
                changed = Fixture();
                changed.Anchors[2].Stamp = "replaced";
                Expect(!Same(original, changed), "identity changed");
                changed = Fixture();
                changed.Items[1] = new Item(changed.Items[1].Id, new Rectangle(100,340,152,200));
                Expect(!Same(original, changed), "extent changed");
                changed = Fixture();
                changed.View = new IntPtr(5);
                Expect(!Same(original, changed), "view replaced");
                changed = Fixture();
                changed.Process++;
                Expect(!Same(original, changed), "owner changed");

                Rectangle client = new Rectangle(-400,-100,800,800);
                var a = new Anchor { Id="first", Stamp="m", LabelKey="same", Position=new Point(-80,110) };
                var b = new Anchor { Id="second", Stamp="n", LabelKey="same", Position=new Point(5,110) };
                var left = new Extent { LabelKey="same", Bounds=new Rectangle(-80,105,80,90) };
                var right = new Extent { LabelKey="same", Bounds=new Rectangle(0,105,80,90) };
                Expect(Bind(client, new[] {a,b}, new[] {right,left})[1].Bounds.Left == 0,
                    "adjacent boxes with half-open seam");
                Expect(Bind(client, new Anchor[0], new Extent[0]).Length == 0, "confirmed empty");
                Reject(() => Bind(client, new[] {a,b}, new[] {left}), "missing MSAA item");
                Reject(() => Bind(client, new[] {b}, new[] {left}), "anchor outside cell");
                var bad = b;
                bad.Id = a.Id;
                Reject(() => Bind(client, new[] {a,bad}, new[] {left,right}), "duplicate ID");
                bad = b; bad.Position = a.Position;
                Reject(() => Bind(client, new[] {a,bad}, new[] {left,right}), "shared cell");
                bad = b; bad.LabelKey = "mismatch";
                Reject(() => Bind(client, new[] {bad}, new[] {right}), "mismatched independent label");
                bad = b; bad.Stamp = null;
                Reject(() => Bind(client, new[] {bad}, new[] {right}), "unstamped item");
                bad = b; bad.Position.Y = 192;
                Reject(() => Bind(client, new[] {bad}, new[] {right}), "anchor at bottom of label");
                var wrong = right; wrong.Bounds.X = -1;
                Reject(() => Bind(client, new[] {a,b}, new[] {left,wrong}), "overlapping accessible bounds");
                wrong = right; wrong.Bounds.Width = 0;
                Reject(() => Bind(client, new[] {b}, new[] {wrong}), "zero width");
                wrong = right; wrong.Bounds.X = Int32.MaxValue-2;
                Reject(() => Bind(client, new[] {b}, new[] {wrong}), "overflow");
                wrong = right; wrong.Bounds.Height = 610;
                Reject(() => Bind(client, new[] {b}, new[] {wrong}), "outside list");

                int[] indices;
                var chosen = Selection(new[] {rows[2],rows[0]}, out indices);
                Expect(chosen == original && indices.Length == 2 && indices[0] == 2 && indices[1] == 0,
                    "preserve selected order and source indices");
                var other = Publish(Fixture());
                Reject(() => Selection(new[] {rows[0],other[1]}, out indices), "mixed snapshots");
                Reject(() => Selection(new[] {rows[0],rows[0]}, out indices), "duplicate selection");
                Reject(() => Selection(new[] {new Item(rows[0].Id,rows[0].Bounds)}, out indices), "fabricated row");
                Reject(() => Selection(new Item[0], out indices), "empty selection");
                rows[1] = null;
                Expect(original.Items[1] != null, "published array isolated from caller");
                original.Published = Stopwatch.GetTimestamp() - Stopwatch.Frequency * 9;
                Reject(() => Selection(new[] {rows[0]}, out indices), "expired proof");
                using (var denied = new Session(() => false))
                    Reject(denied.Check, "revoked provider authorization");
            }
        }
    }
}
