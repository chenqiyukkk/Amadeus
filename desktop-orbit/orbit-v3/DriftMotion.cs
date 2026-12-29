using System;
using System.Collections.Generic;
using System.Drawing;

namespace Amadeus.OrbitV3
{
    // No wall clock or HWND dependencies. All timestamps are monotonic milliseconds.
    internal sealed class DriftMotion
    {
        internal const int None = -1, Controls = -2;
        internal readonly DriftLayout Layout;
        internal readonly int Total;
        internal double Elapsed { get; private set; }
        internal int Page { get; private set; }
        internal int Hover { get; private set; }
        internal int Focus { get; private set; }
        internal int Pressed { get; private set; }
        internal bool Paused;
        internal bool Busy;
        internal int Attention { get { return Hover >= 0 ? Hover : Focus; } }
        internal bool Held { get { return Hover != None || Focus >= 0 || Pressed != None || Busy; } }
        internal int Seconds { get; private set; }
        long previous, released, since, pressedAt, accepted = -1000;
        Point origin;
        Rectangle button;
        readonly Dictionary<int,double> heat = new Dictionary<int,double>();

        internal DriftMotion(DriftLayout layout, int count, int seconds, long now)
        {
            if (layout == null || seconds < 90 || seconds > 150 || count < 1)
                throw new ArgumentOutOfRangeException();
            Layout = layout;
            Total = count;
            Hover = Pressed = Focus = None;
            Seconds = seconds;
            previous = now;
            released = now - 1000;
        }

        DriftSlot[] positions;
        int preparedPage=-1;
        double preparedTime=-1;
        internal DriftSlot[] Slots()
        {
            if (preparedPage!=Page || preparedTime!=Elapsed)
            {
                positions=Layout.Sample(Page,Elapsed);
                preparedPage=Page;
                preparedTime=Elapsed;
            }
            return positions;
        }

        internal void Enter(int index, long now)
        {
            if (index == Hover || index < Controls || index >= Total ||
                (index >= 0 && index / Layout.Capacity != Page)) return;
            Hover = index;
            since = now;
            if (index != Pressed) Pressed = None;
        }

        internal void Leave(int index, long now)
        {
            if (Hover != index) return;
            Enter(None, now);
            released = now;
        }

        // Focus never changes motion time or shifts a tile to center it.
        internal void Select(int index, long now)
        {
            if (Busy || index < None || index >= Total) return;
            ClearInput(now);
            Focus = index;
            if (index < 0) return;
            Page = index / Layout.Capacity;
        }

        internal void Step(int direction, long now)
        {
            if (Busy || (direction != -1 && direction != 1)) return;
            if (Paused || Layout.PageCount == 1)
            {
                int start = Focus >= 0 ? Focus : (direction > 0 ? Page * Layout.Capacity - 1 : Page * Layout.Capacity);
                Select((start + Total + direction) % Total, now);
                return;
            }
            ClearInput(now);
            Page = (Page + direction + Layout.PageCount) % Layout.PageCount;
        }

        internal void ClearInput(long now)
        {
            Focus = Hover = Pressed = None;
            since = released = now;
        }

        internal bool ReadyToLook(long now) { return Attention >= 0 && now - since >= 85 && !Busy; }
        internal double Heat(int index)
        {
            double value;
            return heat.TryGetValue(index, out value) ? value : 0;
        }

        internal void Advance(long now, bool reduced)
        {
            long elapsed = Math.Max(0, Math.Min(100, now - previous));
            previous = now;
            if (Pressed != None && now - pressedAt > 1100) Pressed = None;
            bool stop = reduced || Paused || Held;
            if (stop) released = now;
            else
            {
                // Hold the last hit for 160 ms, then smoothly regain speed.
                double x = Math.Min(1, Math.Max(0, (now - released - 160) / 430.0));
                // Time remains continuous through the reference revolution.
                Elapsed += x*x*(3-2*x)*elapsed*.001*(132.0/Seconds);
            }
            int target = Attention;
            if (target >= 0 && !heat.ContainsKey(target)) heat.Add(target, 0);
            if (heat.Count == 0) return;
            var keys = new int[heat.Count];
            heat.Keys.CopyTo(keys, 0);
            foreach (var key in keys)
            {
                double goal = key == target ? 1 : 0;
                double amount = reduced ? 1 : 1 - Math.Exp(-elapsed / (goal > 0 ? 69.0 : 84.0));
                double v = heat[key] + (goal - heat[key]) * amount;
                if (Math.Abs(v - goal) < .012) v = goal;
                if (v == 0 && goal == 0) heat.Remove(key);
                else heat[key] = v;
            }
        }

        internal bool Down(int index, Rectangle box, Point p, bool trusted, long now)
        {
            Pressed = None;
            if (!trusted || Busy || index == None || index != Hover || !box.Contains(p)) return false;
            button = box;
            origin = p;
            Pressed = index;
            pressedAt = now;
            return true;
        }

        internal bool Up(int index, Rectangle box, Point p, bool trusted, long now, Size threshold)
        {
            int down = Pressed;
            Pressed = None;
            if (!trusted || Busy || down == None || index != down || index != Hover ||
                now - pressedAt > 1100 || now < pressedAt || box != button || !box.Contains(p) ||
                Math.Abs(p.X - origin.X) >= threshold.Width || Math.Abs(p.Y - origin.Y) >= threshold.Height)
                return false;
            if (index >= 0)
            {
                if (now - accepted < 550) return false;
                accepted = now;
            }
            return true;
        }

        internal void CancelPress() { Pressed = None; }
    }
}
