using System;
using System.Drawing;

namespace Amadeus.OrbitV2
{
    internal static class LayoutChecks
    {
        static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("Orbit geometry: " + message);
        }

        static Rectangle Pixels(float scale, int x, int y, int w, int h)
        {
            return new Rectangle((int)Math.Round(x * scale), (int)Math.Round(y * scale),
                (int)Math.Round(w * scale), (int)Math.Round(h * scale));
        }

        static void CheckSlots(OrbitLayout ring, OrbitSlot[] slots, Rectangle work,
            Rectangle actor, Rectangle chat, int page, int total)
        {
            int prior = page * ring.Capacity - 1;
            Check(slots.Length <= ring.Capacity, "capacity");
            for (int i = 0; i < slots.Length; ++i) {
                OrbitSlot s = slots[i];
                Check(s.Index > prior && s.Index < total && s.Index / ring.Capacity == page, "index");
                prior = s.Index;
                Check(s.Opacity > 0 && s.Opacity <= 1, "alpha");
                Rectangle b = s.Bounds;
                Check(b.Width == ring.Size && b.Height == ring.Size && work.Contains(b), "fixed tile");
                Check(!b.IntersectsWith(actor) && (chat.IsEmpty || !b.IntersectsWith(chat))
                    && !b.IntersectsWith(ring.Pager), "reserved room");
                for (int j = 0; j < i; ++j) Check(!slots[j].Bounds.IntersectsWith(b), "overlap");
            }
        }

        static void CheckCase(Rectangle work, Rectangle actor, Rectangle chat, float scale,
            int size, int total, int frames, bool required, bool fullLap)
        {
            OrbitLayout ring = OrbitLayout.Create(work, actor, chat, scale, size, total);
            if (ring == null) { Check(!required, "usable screen refused"); return; }
            Check(ring.Size == (int)Math.Round(size * (double)scale) &&
                ring.Pager.Size == Pixels(scale, 0, 0, 156, 36).Size, "DPI");
            Check(work.Contains(ring.Pager) && !ring.Pager.IntersectsWith(actor) &&
                (chat.IsEmpty || !ring.Pager.IntersectsWith(chat)), "pager collision");
            Check(ring.Capacity > 0 && ring.PageCount == (total - 1) / ring.Capacity + 1, "paging");
            for (int page = 0; page < ring.PageCount; ++page) {
                // Full pages differ only by their absolute index.
                if (page > 0 && page != ring.PageCount - 1) continue;
                OrbitSlot[] first = ring.Sample(page, 0);
                OrbitSlot[] last = ring.Sample(page, 1);
                Check(first.Length == last.Length && first.Length > 0, "wrap count");
                for (int i = 0; i < first.Length; ++i)
                    Check(first[i].Index == last[i].Index && first[i].Bounds == last[i].Bounds, "loop");
                for (int f = 0; f < frames; ++f) {
                    OrbitSlot[] slots = ring.Sample(page, (double)f / frames);
                    CheckSlots(ring, slots, work, actor, chat, page, total);
                    if (fullLap) {
                        Check(slots.Length == Math.Min(ring.Capacity, total - page * ring.Capacity),
                            "unexpected occlusion");
                        foreach (OrbitSlot slot in slots) Check(slot.Opacity >= .999, "unexpected fade");
                    }
                }
            }
            for (int i = 0; i < total; ++i) {
                double phase = ring.PhaseFor(i);
                bool found = false;
                foreach (OrbitSlot slot in ring.Sample(i / ring.Capacity, phase))
                    if (slot.Index == i && slot.Opacity > .999) found = true;
                Check(phase >= 0 && phase < 1 && found, "keyboard access");
            }
        }

        internal static void Run()
        {
            var area = new Rectangle(0, 46, 1600, 820);
            var body = new Rectangle(671, 146, 258, 590);
            var card = new Rectangle(1140, 180, 440, 610);
            Check(OrbitLayout.Create(area, body, card, float.NaN, 68, 1) == null &&
                OrbitLayout.Create(area, body, card, 1, 63, 1) == null &&
                OrbitLayout.Create(area, body, card, 1, 73, 1) == null &&
                OrbitLayout.Create(area, body, card, 1, 68, 0) == null &&
                OrbitLayout.Create(area, body, area, 1, 68, 1) == null &&
                OrbitLayout.Create(area, Rectangle.Empty, card, 1, 68, 1) == null &&
                OrbitLayout.Create(new Rectangle(0, 0, 90, 100), new Rectangle(20, 20, 12, 50),
                    Rectangle.Empty, 1, 64, 2) == null, "invalid input");
            OrbitLayout single = OrbitLayout.Create(area, body, card, 1, 68, 1);
            Check(single != null && single.Sample(-1, 0).Length == 0 &&
                single.Sample(1, 0).Length == 0 && single.Sample(0, double.NaN).Length == 0, "bad page");
            Rectangle prev = single.Sample(0, 0)[0].Bounds;
            for (int i = 1; i <= 720; i++) {
                Rectangle now = single.Sample(0, i / 720.0)[0].Bounds;
                Check(Math.Abs(now.X - prev.X) <= 6 && Math.Abs(now.Y - prev.Y) <= 6, "motion jump");
                prev = now;
            }
            var tall = OrbitLayout.Create(area, new Rectangle(660, 84, 280, 656), card, 1, 68, 1);
            double previous = 1;
            bool hidden = false;
            for (int i = 0; i <= 3600; ++i) {
                OrbitSlot[] sample = tall.Sample(0, i / 3600.0);
                double alpha = sample.Length == 0 ? 0 : sample[0].Opacity;
                Check(Math.Abs(alpha - previous) < .08, "occlusion jump");
                if (alpha == 0) hidden = true;
                previous = alpha;
            }
            Check(hidden && previous == 1, "occlusion and return");
            foreach (float s in new[] { 1f, 1.25f, 1.5f, 2f, 3f })
                foreach (int size in new[] { 64, 68, 72 }) {
                    Rectangle work = Pixels(s, -1600, -120, 1600, 820);
                    Rectangle chat = Pixels(s, -460, 14, 440, 610);
                    CheckCase(work, Pixels(s, -929, -20, 258, 590), chat, s, size, 63, 400, true, true);
                    CheckCase(work, Pixels(s, -929, -64, 258, 595), chat, s, size, 47, 240, true, false);
                    CheckCase(work, Pixels(s, -1300, 52, 200, 476), chat, s, size, 9, 180, true, true);
                    CheckCase(work, Pixels(s, -540, -80, 280, 656),
                        Pixels(s, -1080, 140, 438, 304), s, size, 27, 120, true, false);
                }
            var random = new Random(3281);
            for (int i = 0; i < 280; ++i) {
                float scale = random.Next(4, 13) / 4f;
                int w = random.Next(460, 2048), h = random.Next(340, 1200);
                int aw = random.Next(96, w / 2), ah = random.Next(h / 2, h - 4);
                Rectangle work = Pixels(scale, -w, 0, w, h);
                Rectangle actor = Pixels(scale, random.Next(-w + 1, -aw), random.Next(h - ah), aw, ah);
                Rectangle chat = i % 3 == 0 ? Rectangle.Empty : Pixels(scale, -420, 120, 400, 256);
                CheckCase(work, actor, chat, scale, random.Next(64, 73), random.Next(1, 89), 24, false, false);
            }
        }
    }
}
