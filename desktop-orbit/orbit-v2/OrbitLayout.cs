using System;
using System.Drawing;

namespace Amadeus.OrbitV2
{
    internal struct OrbitSlot
    {
        internal int Index;
        internal Rectangle Bounds;
        internal double Opacity;
    }

    // Everything here, including negative origins, is in physical screen pixels.
    // A change of page or monitor never writes to the underlying Shell view.
    internal sealed class OrbitLayout
    {
        const int Steps = 512;
        struct PointD
        {
            internal readonly double X, Y;
            internal double Clear;
            internal PointD(double x, double y, double clear) { X = x; Y = y; Clear = clear; }
        }

        internal int Capacity { get; private set; }
        internal int PageCount { get; private set; }
        internal int Size { get; private set; }
        internal Rectangle Pager { get; private set; }
        readonly PointD[] path = new PointD[Steps + 1];
        readonly double[] distance = new double[Steps + 1];
        int total;
        double length, gap, anchor, fullStart, lastStart, fade;
        Rectangle actor, chat;

        OrbitLayout() { }

        static bool Valid(Rectangle r)
        {
            return r.Width > 0 && r.Height > 0 && r.Right > r.Left && r.Bottom > r.Top;
        }

        internal static OrbitLayout Create(Rectangle work, Rectangle actor, Rectangle chat,
            float scale, int sizeDip, int total)
        {
            if (!Valid(work) || !Valid(actor) || !work.Contains(actor) ||
                (!chat.IsEmpty && !Valid(chat)) || !(scale >= .5f && scale <= 8) ||
                sizeDip < 64 || sizeDip > 72 || total < 1) return null;
            var ring = new OrbitLayout {
                actor = actor, chat = chat, total = total, Size = (int)Math.Round(sizeDip * (double)scale),
                gap = Math.Ceiling(7 * scale), fade = 16 * scale
            };
            if (work.Width < 4 * ring.Size || work.Height < 3 * ring.Size) return null;
            ring.Trace(work);
            if (!ring.PlacePager(work, scale) || !ring.FindAnchor()) return null;
            // Keep discrete slot IDs for the whole turn, including behind the actor.
            // Use spare capacity as breathing room on the last page.
            int count = Math.Min(32, (int)(ring.length / (1.52 * (ring.Size + ring.gap))));
            while (count > 0 && (!ring.Separated(count) || !ring.Separated(total % count))) --count;
            if (count == 0) return null;
            ring.Capacity = count;
            ring.PageCount = 1 + (total - 1) / count;
            ring.fullStart = ring.Start(count);
            ring.lastStart = total % count == 0 ? ring.fullStart : ring.Start(total % count);
            return ring;
        }

        void Trace(Rectangle work)
        {
            // Leave a full tile beside chat when that corridor exists. A narrow
            // corridor is an occlusion, never permission to squeeze the icon.
            double margin = Size / 2.0 + gap;
            double left = work.Left + margin, right = work.Right - margin;
            if (!chat.IsEmpty && work.IntersectsWith(chat)) {
                if (chat.Left - (double)actor.Right >= 2 * margin) right = Math.Min(right, chat.Left - margin);
                if (actor.Left - (double)chat.Right >= 2 * margin) left = Math.Max(left, chat.Right + margin);
            }
            double cx = actor.Left + actor.Width * .5, cy = actor.Top + actor.Height * .5;
            double ry = Math.Min(work.Height * .5 - margin,
                Math.Max(work.Height * .39, actor.Height * .5 + margin + 2 * fade));
            cy = Math.Min(work.Bottom - margin - ry, Math.Max(work.Top + margin + ry, cy));
            double reach = Math.Max(actor.Width * .5 + margin + 2 * fade, 1.1 * ry);
            left = Math.Max(left, cx - reach);
            right = Math.Min(right, cx + reach);
            cx = (left + right) * .5;
            double rx = (right - left) * .5;

            // A circle/ellipse gradually squares off when needed to clear the
            // protected corners. Parameterize this superellipse by distance so
            // a tile neither races through the bends nor stalls at the poles.
            double power = 2;
            foreach (double x in new[] { actor.Left - margin, actor.Right + margin })
                foreach (double y in new[] { actor.Top - margin, actor.Bottom + margin }) {
                    double u = Math.Abs(x - cx) / rx, v = Math.Abs(y - cy) / ry;
                    if (u >= 1 || v >= 1) continue;
                    while (power < 4.5 && Math.Pow(u, power) + Math.Pow(v, power) > 1) power += .125;
                }
            for (int i = 0; i <= Steps; i++) {
                double angle = 2 * Math.PI * i / Steps;
                double x = Math.Cos(angle), y = Math.Sin(angle);
                double radius = Math.Pow(Math.Pow(Math.Abs(x), power) + Math.Pow(Math.Abs(y), power), -1 / power);
                PointD p = path[i] = new PointD(cx + x * radius * rx, cy + y * radius * ry, fade);
                if (i == 0) continue;
                double dx = p.X - path[i - 1].X, dy = p.Y - path[i - 1].Y;
                distance[i] = length += Math.Sqrt(dx * dx + dy * dy);
            }
        }

        static double Wrap(double turns) { return turns - Math.Floor(turns); }

        PointD At(double turns)
        {
            double d = Wrap(turns) * length;
            int i = Array.BinarySearch(distance, d);
            if (i >= 0) return path[i];
            i = ~i;
            PointD a = path[i - 1], b = path[i];
            double f = (d - distance[i - 1]) / (distance[i] - distance[i - 1]);
            return new PointD(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f,
                a.Clear + (b.Clear - a.Clear) * f);
        }

        // Square tiles need clearance along at least one axis. Between probes,
        // each tile can move at most half a step from its closest sampled point.
        bool Separated(int n)
        {
            if (n <= 1) return true;
            int probes = n * 32;
            var points = new PointD[probes];
            for (int i = 0; i < probes; i++) points[i] = At((double)i / probes);
            double min = Size + gap + length / probes;
            for (int i = 0; i < probes; i++)
                for (int j = 1; j <= n / 2; j++) {
                    PointD a = points[i], b = points[(i + j * 32) % probes];
                    if (Math.Abs(a.X - b.X) < min && Math.Abs(a.Y - b.Y) < min) return false;
                }
            return true;
        }

        // Signed clearance for the swept square, conservative at the corners.
        double Clearance(PointD a, PointD b, Rectangle r)
        {
            if (r.IsEmpty) return double.PositiveInfinity;
            return Math.Max(Math.Max(Math.Min(a.X, b.X) - r.Right, r.Left - Math.Max(a.X, b.X)),
                Math.Max(Math.Min(a.Y, b.Y) - r.Bottom, r.Top - Math.Max(a.Y, b.Y))) - Size * .5;
        }

        bool PlacePager(Rectangle work, float scale)
        {
            int w = (int)Math.Round(156 * scale), h = (int)Math.Round(36 * scale);
            int pad = (int)Math.Ceiling(14 * scale);
            double best = double.NegativeInfinity;
            foreach (double dy in new[] { 1, 0, .5 })
                foreach (double dx in new[] { 0, 1, .5, .25, .75 }) {
                    var box = new Rectangle(work.Left + pad + (int)((work.Width - w - 2 * pad) * dx),
                        work.Top + pad + (int)((work.Height - h - 2 * pad) * dy), w, h);
                    var safe = Rectangle.Inflate(box, (int)gap, (int)gap);
                    if (safe.IntersectsWith(actor) || (!chat.IsEmpty && safe.IntersectsWith(chat))) continue;
                    double clearance = double.PositiveInfinity;
                    for (int i = 1; i <= Steps; i++)
                        clearance = Math.Min(clearance, Clearance(path[i - 1], path[i], box));
                    if (clearance > best) { best = clearance; Pager = box; }
                    if (best >= fade + gap) return true;
                }
            return !Pager.IsEmpty;
        }

        double Opacity(PointD p)
        {
            double t = p.Clear / fade;
            return t <= 0 ? 0 : t >= 1 ? 1 : t * t * (3 - 2 * t);
        }

        bool FindAnchor()
        {
            // Fade over a fixed length of travel before/after each blocked
            // segment. Passing close to a clear edge never dims an icon.
            for (int i = 1; i <= Steps; i++) {
                PointD a = path[i - 1], b = path[i];
                if (Clearance(a, b, actor) <= 1 || Clearance(a, b, chat) <= 1 || Clearance(a, b, Pager) <= 1)
                    path[i - 1].Clear = path[i].Clear = 0;
            }
            // Twice in each direction propagates across the closed seam.
            for (int lap = 0; lap < 2; lap++) {
                path[0].Clear = Math.Min(path[0].Clear, path[Steps].Clear);
                for (int i = 1; i <= Steps; i++)
                    path[i].Clear = Math.Min(path[i].Clear, path[i - 1].Clear + (distance[i] - distance[i - 1]));
                path[Steps].Clear = Math.Min(path[0].Clear, path[Steps].Clear);
                for (int i = Steps; i >= 1; i--)
                    path[i - 1].Clear = Math.Min(path[i - 1].Clear, path[i].Clear + (distance[i] - distance[i - 1]));
            }
            double best = double.PositiveInfinity;
            for (int i = 0; i < Steps; i++) {
                double t = distance[i] / length;
                double delta = Math.Abs(Wrap(t - .625 + .5) - .5);
                if (path[i].Clear >= fade && delta < best) { anchor = t; best = delta; }
            }
            return !double.IsInfinity(best);
        }

        double Start(int n)
        {
            double best = double.NegativeInfinity, start = anchor;
            for (int k = -16; k < 16; k++) {
                double phase = anchor + (double)k / (32 * n), score = -.001 * Math.Abs(k);
                for (int i = 0; i < n; i++) score += Opacity(At(phase + (double)i / n));
                if (score > best) { best = score; start = phase; }
            }
            return start;
        }

        double Phase(int index, int first, int n)
        {
            return (n == Capacity ? fullStart : lastStart) + (double)(index - first) / n;
        }

        // Keyboard navigation can reveal an occluded item without polling,
        // advancing time, or changing any other item's index.
        internal double PhaseFor(int index)
        {
            if (index < 0 || index >= total) throw new ArgumentOutOfRangeException("index");
            int first = index / Capacity * Capacity;
            return Wrap(anchor - Phase(index, first, Math.Min(Capacity, total - first)));
        }

        internal OrbitSlot[] Sample(int zeroBasedPage, double turns)
        {
            if (zeroBasedPage < 0 || zeroBasedPage >= PageCount ||
                double.IsNaN(turns) || double.IsInfinity(turns)) return new OrbitSlot[0];
            int first = zeroBasedPage * Capacity, n = Math.Min(Capacity, total - first), visible = 0;
            var slots = new OrbitSlot[n];
            for (int i = 0; i < n; i++) {
                PointD p = At(Wrap(turns) + Phase(first + i, first, n));
                double alpha = Opacity(p);
                if (alpha <= 0) continue;
                slots[visible++] = new OrbitSlot {
                    Index = first + i, Opacity = alpha,
                    Bounds = new Rectangle((int)Math.Round(p.X - Size * .5),
                        (int)Math.Round(p.Y - Size * .5), Size, Size)
                };
            }
            if (visible < n) Array.Resize(ref slots, visible);
            return slots;
        }
    }
}
