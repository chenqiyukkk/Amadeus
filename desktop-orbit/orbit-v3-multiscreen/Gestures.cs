using System;
using System.Drawing;

namespace Amadeus.OrbitMulti
{
    internal sealed partial class DualSession
    {
        bool Cancel(Ticket t)
        {
            if (!Current(t)) return false;
            bool draw=pressed!=null;
            if (!draw && !motion.Held) return false;
            pressed=null;
            motion.ClearInput(clock());
            if (draw) Draw(t);
            return false;
        }

        // Inspect() must force a fresh path and foreground identity sample.
        // Both edges are checked even if no animation tick occurred between.
        bool Target(Ticket t,Hit hit,Item[] rows)
        {
            if (!Timely(t)) return false;
            if (hit==null || !hit.Direct || !Fresh(clock(),hit.At,100)) return Cancel(t);
            if (!prepared.Front.Same(hit.Front)) return Stop(StopReason.Covered);
            if (!prepared.SameItems(rows)) return Stop(StopReason.Changed);
            if (!prepared.Owns(motion.Slots(),hit) || !projection.OwnsHit(hit)) return Cancel(t);
            if (!Timely(t)) return false;
            var latest=projection.Inspect();
            if (!Check(t,latest)) return false;
            if (latest.Taken<hit.At || !Fresh(clock(),hit.At,100)) return Cancel(t);
            return true;
        }

        internal bool Hover(Ticket t,Hit hit)
        {
            UI();
            return active && Run(t,()=>{
                if (!Timely(t)) return false;
                if (hit==null) { Cancel(t); return Timely(t); }
                if (!prepared.Owns(motion.Slots(),hit) || !projection.OwnsHit(hit)) return Cancel(t);
                if (!Timely(t)) return false;
                if (pressed!=null && (hit.Window!=pressed.Window || hit.Index!=pressed.Index)) Cancel(t);
                if (!Timely(t)) return false;
                motion.Enter(hit.Index,clock());
                return true;
            });
        }

        internal bool Press(Ticket t,Hit hit,Item[] rows)
        {
            UI();
            return active && Run(t,()=>{
                if (pressed!=null) return Cancel(t);
                if (!Target(t,hit,rows)) return false;
                motion.Enter(hit.Index,clock());
                if (!motion.Down(hit.Index,hit.Box,hit.Point,true,hit.At)) return Cancel(t);
                pressed=hit;
                // Synchronous presentation, also for reduced motion. No
                // minimum launch duration and no timer-based authorization.
                if (!Draw(t) || !Timely(t)) return false;
                if (!Fresh(clock(),hit.At,100)) return Cancel(t);
                return true;
            });
        }

        // True is only the result of a synthetic pairing check. There is no
        // launch API. Any future native activation needs its own last check.
        internal bool Release(Ticket t,Hit hit,Item[] rows,Size drag)
        {
            UI();
            bool paired=active && Run(t,()=>{
                var down=pressed;
                if (down==null || hit==null || down.Window!=hit.Window || down.Index!=hit.Index ||
                    down.Id!=hit.Id || down.Box!=hit.Box || drag.Width<=0 || drag.Height<=0 ||
                    drag.Width>hit.Box.Width || drag.Height>hit.Box.Height) return Cancel(t);
                if (!Target(t,hit,rows)) return false;
                bool ok=motion.Up(hit.Index,hit.Box,hit.Point,true,hit.At,drag);
                pressed=null;
                if (!Draw(t) || !Timely(t)) return false;
                return ok && Target(t,hit,rows);
            });
            return paired && Fresh(clock(),hit.At,100);
        }

        internal bool PageFromNativeUi(Ticket t,int direction)
        {
            UI();
            return active && Run(t,()=>{
                if (direction!=1 && direction!=-1) return false;
                if (!Timely(t) || !Check(t,projection.Inspect())) return false;
                pressed=null;
                motion.Step(direction,clock());
                return Draw(t) && Timely(t);
            });
        }
    }
}
