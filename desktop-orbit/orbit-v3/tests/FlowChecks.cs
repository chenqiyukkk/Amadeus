using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace Amadeus.OrbitV3
{
    // Synthetic coordinates and IDs only. No desktop enumeration, clock or input.
    internal static class FlowChecks
    {
        static readonly CurrentStyle[] Styles = { CurrentStyle.Quiet, CurrentStyle.Tide, CurrentStyle.Swell };
        static readonly Rectangle Work = new Rectangle(0, 0, 1600, 820);
        static readonly Rectangle Actor = new Rectangle(671, 100, 258, 590);
        static readonly Rectangle Chat = new Rectangle(1140, 134, 440, 610);
        static readonly Dictionary<CurrentStyle, string> reports = new Dictionary<CurrentStyle, string>();

        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Flow: " + message);
        }
        static double Length(double x, double y) { return Math.Sqrt(x * x + y * y); }
        static string[] Ids(int n)
        {
            var ids = new string[n];
            for (int i = 0; i < n; i++) ids[i] = (i + 1).ToString("x32", CultureInfo.InvariantCulture);
            return ids;
        }
        static Rectangle Pixels(Rectangle box, Point origin, float scale)
        {
            if (box.IsEmpty) return Rectangle.Empty;
            return new Rectangle(origin.X + (int)Math.Round(scale * box.X), origin.Y + (int)Math.Round(scale * box.Y),
                (int)Math.Round(scale * box.Width), (int)Math.Round(scale * box.Height));
        }

        sealed class Probe
        {
            internal readonly DriftLayout Layout;
            internal readonly Rectangle[] Slots;
            internal readonly Rectangle Body;
            readonly Rectangle work, chat;
            readonly double scale;
            readonly int[] pageOf, seen;
            readonly string scenario;
            int frame;
            double prior;

            internal Probe(CurrentStyle style, int count, Rectangle area, Rectangle actor, Rectangle card,
                Point origin, float dpi, int dip, string[] ids = null)
            {
                work = Pixels(area, origin, dpi);
                Body = Pixels(actor, origin, dpi);
                chat = Pixels(card, origin, dpi);
                scale = dpi;
                scenario = String.Format(CultureInfo.InvariantCulture,
                    "{0}, count={1}, {2} DIP, scale={3}, area={4}, actor={5}, chat={6}",
                    style, count, dip, dpi, work, Body, chat);
                Layout = DriftLayout.Create(work, Body, chat, dpi, dip, ids ?? Ids(count), style);
                Check(Layout != null, "normal layout refused: " + scenario);
                Slots = new Rectangle[count];
                pageOf = new int[count];
                seen = new int[count];
                Check(Layout.Capacity > 0 && Layout.PageCount == 1 + (count - 1) / Layout.Capacity, "paging");
                Check(Math.Abs(Layout.Size - dip * scale) <= .501, "DPI conversion");
                Check(Free(Layout.Pager), "pager outside safe area");
            }

            bool Free(Rectangle b)
            {
                return b.Width > 0 && b.Height > 0 && work.Contains(b) && !Body.IntersectsWith(b) &&
                    (chat.IsEmpty || !chat.IntersectsWith(b));
            }

            // Addresses slots by absolute item index. Draw order is irrelevant.
            internal void Sample(double t)
            {
                try { SampleFrame(t); }
                catch (Exception ex) {
                    throw new InvalidOperationException(scenario + ", t=" + t.ToString("R", CultureInfo.InvariantCulture)
                        + ", " + ex.Message, ex);
                }
            }

            void SampleFrame(double t)
            {
                ++frame;
                double dt = t - prior;
                double speedLimit = 100 * Math.Max(1, Math.Max(work.Width / (1600 * scale), work.Height / (820 * scale)));
                for (int page = 0; page < Layout.PageCount; ++page) {
                    DriftSlot[] row = Layout.Sample(page, t);
                    Check(row != null && row.Length > 0 && row.Length <= Layout.Capacity, "page size");
                    foreach (DriftSlot slot in row) {
                        int i = slot.Index;
                        Rectangle b = slot.Bounds;
                        Check(i >= 0 && i < Slots.Length && seen[i] != frame, "duplicate or unknown item");
                        Check(frame == 1 || pageOf[i] == page, "page changed during movement");
                        Check(b.Width == Layout.Size && b.Height == Layout.Size, "size changed");
                        Check(Free(b) && !Layout.Pager.IntersectsWith(b), "reserved area hit");
                        if (frame > 1 && dt >= 0 && dt <= 1) {
                            double step = Length(b.X - Slots[i].X, b.Y - Slots[i].Y);
                            // Both sampled positions round to physical pixels.
                            Check(step <= speedLimit * scale * dt + Math.Sqrt(2) + .001, "motion discontinuity");
                        }
                        pageOf[i] = page;
                        Slots[i] = b;
                        seen[i] = frame;
                    }
                    for (int i = 1; i < row.Length; ++i)
                        for (int j = 0; j < i; ++j)
                            Check(!row[i].Bounds.IntersectsWith(row[j].Bounds), "item collision");
                }
                for (int i = 0; i < Slots.Length; ++i) Check(seen[i] == frame, "item disappeared");
                prior = t;
            }
        }

        static void Sweep(Probe probe, int samples)
        {
            probe.Sample(0);
            probe.Sample(.000001);
            probe.Sample(.125);
            var expected = (Rectangle[])probe.Slots.Clone();
            for (int i = 1; i <= samples; ++i) probe.Sample(.125 + i * 120.0 / samples);
            // Catch cycle seams and time accumulated over a long-running session.
            foreach (double t in new[] { 30, 60, 90, 120, 3600, 86400 }) {
                probe.Sample(t - .01);
                probe.Sample(t);
                probe.Sample(t + .01);
            }
            probe.Sample(.125);
            for (int i = 0; i < expected.Length; ++i)
                Check(expected[i] == probe.Slots[i], "same instant depends on sample order");
        }

        struct Stats
        {
            int n;
            double mean, variance;
            internal double Min, Max;
            internal void Add(double x)
            {
                if (n == 0 || x < Min) Min = x;
                if (n == 0 || x > Max) Max = x;
                double d = x - mean;
                mean += d / ++n;
                variance += d * (x - mean);
            }
            internal double CV { get { return mean > 0 ? Math.Sqrt(variance / n) / mean : 0; } }
        }

        // A 120 s loop sampled at 30 Hz on a synthetic 2x display. Half-second
        // chords suppress single-pixel rounding noise in travel and acceleration.
        internal static string Metrics(CurrentStyle style)
        {
            string cached;
            if (reports.TryGetValue(style, out cached)) return cached;
            const int n = 14, fps = 30, duration = 120, frames = fps * duration, dpi = 2;
            var p = new Probe(style, n, Studio.Work, Studio.Actor, Studio.Chat, new Point(-3200, -240), dpi, 68);
            Check(p.Layout.PageCount == 1 && p.Layout.OpenWater, "14 items should circulate on the reference desktop");
            var xs = new Stats[n]; var ys = new Stats[n]; var radial = new Stats[n];
            var pairs = new Stats[n, n];
            var last = new Rectangle[n]; var coarse = new Rectangle[n];
            var travel = new double[n]; var vx = new double[n]; var vy = new double[n];
            var steps = new double[frames * n];
            var previousStep = new Point[n];
            int reversals = 0;
            double peak = 0, acceleration = 0;
            for (int f = 0; f <= frames; ++f) {
                p.Sample((double)f / fps);
                for (int i = 0; i < n; i++) {
                    Rectangle b = p.Slots[i];
                    double x = (b.X - p.Body.X + (b.Width - p.Body.Width) * .5) / dpi;
                    double y = (b.Y - p.Body.Y + (b.Height - p.Body.Height) * .5) / dpi;
                    xs[i].Add(x); ys[i].Add(y); radial[i].Add(Length(x, y));
                    if (f > 0) {
                        var step = new Point(b.X - last[i].X, b.Y - last[i].Y);
                        steps[(f - 1) * n + i] = Length(step.X, step.Y) / dpi;
                        if (step.X * previousStep[i].X + step.Y * previousStep[i].Y < 0) ++reversals;
                        previousStep[i] = step;
                    }
                    last[i] = b;
                    if (f % (fps / 2) != 0) continue;
                    for (int j = 0; j < i; ++j)
                        pairs[i, j].Add(Length(b.X - p.Slots[j].X, b.Y - p.Slots[j].Y) / dpi);
                    if (f > 0) {
                        double dx = 2.0 * (b.X - coarse[i].X) / dpi, dy = 2.0 * (b.Y - coarse[i].Y) / dpi;
                        double speed = Length(dx, dy);
                        travel[i] += .5 * speed;
                        peak = Math.Max(peak, speed);
                        if (f >= fps) acceleration = Math.Max(acceleration, 2 * Length(dx - vx[i], dy - vy[i]));
                        vx[i] = dx; vy[i] = dy;
                    }
                    coarse[i] = b;
                }
            }
            double meanTravel = 0, spanX = 0, spanY = 0, radiusCV = 0, pairCV = 0;
            for (int i = 0; i < n; ++i) {
                Check(travel[i] > 60 && xs[i].Max - xs[i].Min > 4 && ys[i].Max - ys[i].Min > 4,
                    "stationary or one-dimensional track");
                meanTravel += travel[i] / n;
                spanX += (xs[i].Max - xs[i].Min) / n;
                spanY += (ys[i].Max - ys[i].Min) / n;
                radiusCV += radial[i].CV / n;
                for (int j = 0; j < i; ++j) pairCV += pairs[i, j].CV * 2 / (n * (n - 1));
            }
            Array.Sort(steps);
            Check(meanTravel / duration >= 2 && meanTravel / duration <= 45 && peak < 100, "speed envelope");
            Check(acceleration < 150, "abrupt velocity reversal");
            // A rounded coordinate can occasionally cross a pixel boundary and
            // immediately return. Repeated alternating steps indicate jitter.
            Check(reversals < steps.Length / 100, "frame-to-frame jitter");
            Check(radiusCV > .005 && pairCV > .005, "rigid formation");
            return reports[style] = String.Format(CultureInfo.InvariantCulture,
                "{0} 14 items 120s @30Hz | speed mean/peak {1:F2}/{2:F2} DIP/s | mean travel {3:F1} DIP | " +
                "mean span X/Y {4:F1}/{5:F1} DIP | radial/pair CV {6:F1}%/{7:F1}% | " +
                "frame step p95/max {8:F2}/{9:F2} DIP | peak acceleration {10:F1} DIP/s^2 | reversals {11}/{12}",
                style, meanTravel / duration, peak, meanTravel, spanX, spanY, 100 * radiusCV, 100 * pairCV,
                steps[(int)(steps.Length * .95) - 1], steps[steps.Length - 1], acceleration, reversals, steps.Length);
        }

        static void Limits()
        {
            var ids = Ids(7);
            const CurrentStyle style = CurrentStyle.Tide;
            Check(DriftLayout.Create(Work, Actor, Chat, 1, 68, null, style) == null &&
                DriftLayout.Create(Work, Actor, Chat, 1, 68, new string[0], style) == null &&
                DriftLayout.Create(Work, Actor, Chat, 1, 68, new[] { "a", "a" }, style) == null &&
                DriftLayout.Create(Work, Actor, Chat, 1, 68, new[] { "a", null }, style) == null &&
                DriftLayout.Create(Work, Actor, Chat, 1, 68, new[] { new string('0', 129) }, style) == null &&
                DriftLayout.Create(Work, Actor, Chat, 1, 68, new string[32769], style) == null, "invalid IDs");
            Check(DriftLayout.Create(Work, Actor, Chat, float.NaN, 68, ids, style) == null &&
                DriftLayout.Create(Work, Actor, Chat, 0, 68, ids, style) == null &&
                DriftLayout.Create(Work, Actor, Chat, 1, 63, ids, style) == null &&
                DriftLayout.Create(Work, Actor, Chat, 1, 73, ids, style) == null &&
                DriftLayout.Create(Work, Actor, Chat, 1, 68, ids, (CurrentStyle)99) == null &&
                DriftLayout.Create(Work, Rectangle.Empty, Chat, 1, 68, ids, style) == null &&
                DriftLayout.Create(Work, new Rectangle(-1, 10, 160, 450), Chat, 1, 68, ids, style) == null &&
                DriftLayout.Create(Work, Actor, Work, 1, 68, ids, style) == null, "invalid layout");
            var narrow = new Probe(style, 49, Work, new Rectangle(671, 12, 258, 675),
                Chat, Point.Empty, 1.5f, 68);
            Check(!narrow.Layout.OpenWater && narrow.Layout.PageCount > 1, "tight gap fallback");
            Sweep(narrow, 360);
            var layout = narrow.Layout;
            Check(layout.Sample(-1, 0).Length == 0 && layout.Sample(layout.PageCount, 0).Length == 0 &&
                layout.Sample(0, double.NaN).Length == 0 && layout.Sample(0, double.PositiveInfinity).Length == 0 &&
                layout.Sample(0, -.01).Length == 0, "out-of-range sample");
        }

        static void Stress()
        {
            // Vary seeds as well as dimensions so sparse final pages, corner
            // clearances and neighboring particles follow different phases.
            var random = new Random(8811);
            var bytes = new byte[16];
            for (int k = 0; k < 1400; k++) {
                int height = random.Next(480, 1320), width = (int)(height * (1.45 + random.NextDouble()));
                var area = new Rectangle(0, 0, width, height);
                int ah = random.Next((int)(height * .54), (int)(height * .82));
                int aw = (int)(ah * (.36 + .14 * random.NextDouble()));
                int cx = width * (1 + k % 3) / 4;
                var body = new Rectangle(cx - aw / 2, random.Next(4, height - ah), aw, ah);
                var card = new Rectangle(k % 3 == 2 ? 16 : width - 454, (height - 304) / 2, 438, 304);
                if (card.IntersectsWith(body) || k % 5 == 0) card = Rectangle.Empty;
                var ids = new string[random.Next(1, 61)];
                for (int j = 0; j < ids.Length; j++) {
                    random.NextBytes(bytes);
                    ids[j] = new Guid(bytes).ToString("N");
                }
                var probe = new Probe(Styles[(k / 3) % 3], ids.Length, area, body, card,
                    new Point(random.Next(-6000, 1), random.Next(-1500, 500)),
                    random.Next(4, 13) / 4f, random.Next(64, 73), ids);
                Sweep(probe, 181);
            }
        }

        internal static void Run()
        {
            Limits();
            foreach (CurrentStyle style in Styles) {
                Metrics(style);
                Check(DriftLayout.Create(Work, Work, Rectangle.Empty, 1, 68, Ids(1), style) == null,
                    "no usable area");
                foreach (int count in new[] { 1, 5, 9, 14, 24, 49, 113 })
                    Sweep(new Probe(style, count, Work, Actor, Chat, Point.Empty, 1, 68), 240);
                int k = 0;
                foreach (float dpi in new[] { 1f, 1.25f, 1.5f, 1.75f, 2f, 2.25f, 3f }) {
                    var offset = new Point(-5120, -280);
                    int size = new[] { 64, 68, 72 }[k++ % 3];
                    Sweep(new Probe(style, 24, Work, Actor, Chat, offset, dpi, size), 80);
                    Sweep(new Probe(style, 9, Work, new Rectangle(268, 35, 270, 685),
                        Rectangle.Empty, offset, dpi, size), 48);
                    Sweep(new Probe(style, 14, Work, new Rectangle(1060, 34, 280, 665),
                        new Rectangle(540, 232, 438, 304), offset, dpi, size), 48);
                    Sweep(new Probe(style, 5, new Rectangle(0, 0, 1280, 560), new Rectangle(552, 24, 176, 462),
                        new Rectangle(865, 98, 390, 326), offset, dpi, size), 48);
                }
            }
            Stress();
        }
    }
}
