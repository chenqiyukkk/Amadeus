using System;
using System.Drawing;
using System.Threading;
using Amadeus.OrbitV3;

namespace Amadeus.OrbitMulti
{
    internal enum StopReason { None, Original, Covered, Display, Dpi, Shell, Expired, Changed, Unsafe, OwnerLost, Fault, Closed }

    internal sealed class Ticket
    {
        internal readonly Display Target;
        internal readonly PathPair Paths;
        internal readonly Foreground Front;
        internal readonly ShellStamp Shell;
        readonly Display[] screens;
        internal readonly long Started;
        internal readonly int Size;
        internal readonly bool External;
        volatile bool live=true;
        internal bool Live { get { return live; } }
        internal bool Same(Display[] pair) { return MonitorPlan.SamePair(screens,pair); }
        internal void Cancel() { live=false; }
        internal Ticket(Display target,Sample initial,bool external,int size,long now)
        {
            Target=target; screens=initial.Screens; External=external; Size=size; Started=now;
            Paths=initial.Routes; Front=initial.Front; Shell=initial.Shell;
        }
    }

    // UI thread only. A single monotonic millisecond timebase spans the host,
    // its inventory worker and the synthetic projection. No Shell or launch code.
    internal sealed partial class DualSession : IDisposable
    {
        readonly Func<long> clock;
        readonly int ui=Thread.CurrentThread.ManagedThreadId;
        IProjection projection;
        Ticket current;
        MonitorPlan prepared;
        DriftMotion motion;
        Hit pressed;
        bool active,disposed,busy,reduced;
        long pulse,inventory;
        internal bool Active { get { return active && !busy && !draining && Current(current); } }
        internal StopReason Reason { get; private set; }
        internal MonitorPlan Plan { get { return Active ? prepared : null; } }
        internal DriftSlot[] Frame
        { get { return Active ? (DriftSlot[])motion.Slots().Clone() : new DriftSlot[0]; } }

        internal DualSession(Func<long> milliseconds)
        {
            if (milliseconds==null) throw new ArgumentNullException("milliseconds");
            clock=milliseconds;
        }

        void UI()
        {
            if (ui!=Thread.CurrentThread.ManagedThreadId) throw new InvalidOperationException("Use the host UI thread.");
        }
        bool Current(Ticket t) { return !disposed && !Faulted && t!=null && t==current && t.Live; }
        static bool Fresh(long now,long stamp,long budget) { return stamp>=0 && now>=stamp && now-stamp<=budget; }

        void Revoke(StopReason reason)
        {
            if (current!=null) current.Cancel();
            current=null;
            active=false;
            pressed=null;
            if (motion!=null) motion.Busy=true;
            motion=null;
            prepared=null;
            Enqueue(projection);
            projection=null;
            Reason=Faulted ? StopReason.Fault : reason;
        }
        internal bool Stop(StopReason reason)
        {
            UI();
            Revoke(reason);
            Drain();
            return false;
        }

        // Host has observed death of the exact owner process. The caller must
        // keep the ticket with its original wait handle, never look up by PID.
        internal bool OwnerLost(Ticket owner)
        {
            UI();
            if (!Current(owner)) return false;
            Stop(StopReason.OwnerLost);
            return true;
        }

        bool Run(Ticket t,Func<bool> action)
        {
            if (busy || draining || !Current(t)) return false;
            busy=true;
            bool ok=false;
            try { ok=action(); }
            catch(Exception) { Fault(); }
            finally { busy=false; Drain(); }
            if (!Current(t)) return false;
            if (active && !Timely(t)) return false;
            return ok;
        }

        internal Ticket ChooseFromMenu(Sample initial,Display chosen,bool allowExternal,int iconDip=68)
        {
            UI();
            if (disposed || busy || draining || Faulted) return null;
            Stop(StopReason.Original);
            if (Faulted || disposed || !Restored) return null;
            long now=clock();
            if (!MonitorPlan.ValidSample(initial,chosen) || initial.Raised || !Fresh(now,initial.Taken,300) ||
                (!chosen.BuiltIn && !allowExternal) ||
                iconDip<64 || iconDip>72)
            { Reason=StopReason.Unsafe; return null; }
            Reason=StopReason.None;
            return current=new Ticket(chosen,initial,allowExternal,iconDip,now);
        }

        internal MonitorPlan Prepare(Ticket t,Sample before,Item[] rows,Sample after)
        {
            UI();
            if (busy || draining || !Current(t) || prepared!=null || projection!=null) return null;
            long now=clock();
            if (!Fresh(now,t.Started,12000) || before==null || after==null ||
                before.Taken<t.Started || after.Taken<before.Taken || !Fresh(now,before.Taken,3500) ||
                !Fresh(now,after.Taken,300) || !t.Same(before.Screens) ||
                !t.Paths.Same(before.Routes) || !t.Front.Same(before.Front) || !t.Shell.Same(before.Shell))
            { Stop(StopReason.Changed); return null; }
            var plan=MonitorPlan.Build(t.Target,t.External,before,rows,t.Size);
            if (plan==null || !plan.Matches(after,false) || !Fresh(clock(),after.Taken,300) ||
                !Fresh(clock(),t.Started,12000))
            { Stop(StopReason.Unsafe); return null; }
            inventory=after.Taken;
            return prepared=plan;
        }

        // A freshly timestamped Inspect cannot renew an expired start, old
        // inventory, or old preflight sample. Check all after each callout.
        bool Preparing(Ticket t,long preflight)
        {
            if (!Current(t)) return false;
            long now=clock();
            return (Fresh(now,t.Started,12000) && Fresh(now,inventory,5000) &&
                Fresh(now,preflight,300)) || Stop(StopReason.Expired);
        }

        internal bool Commit(Ticket t,Sample latest,Item[] verified,IProjection candidate,bool reduceMotion=false)
        {
            UI();
            if (busy || draining || !Current(t) || prepared==null || projection!=null ||
                candidate==null || Retired(candidate))
            {
                if (candidate!=projection) Enqueue(candidate);
                Drain();
                return false;
            }
            projection=candidate;
            bool published=Run(t,()=>{
                if (!prepared.Matches(latest,false) || latest.Taken<inventory || !prepared.SameItems(verified))
                    return Stop(StopReason.Changed);
                if (!Preparing(t,latest.Taken)) return false;
                reduced=reduceMotion;
                motion=new DriftMotion(prepared.Layout,prepared.Count,132,clock());
                if (!candidate.Reveal(prepared)) return Stop(StopReason.Unsafe);
                if (!Preparing(t,latest.Taken) || !Draw(t) || !Preparing(t,latest.Taken)) return false;
                var check=candidate.Inspect();
                if (!Preparing(t,latest.Taken)) return false;
                if (!prepared.Matches(check,true) || check.Taken<latest.Taken || !Fresh(clock(),check.Taken,300))
                    return Stop(StopReason.Unsafe);
                if (!candidate.Intact(prepared)) return Stop(StopReason.Unsafe);
                if (!Preparing(t,latest.Taken)) return false;
                if (!Fresh(clock(),check.Taken,300)) return Stop(StopReason.Expired);
                pulse=check.Taken;
                inventory=latest.Taken;
                active=true;
                return true;
            });
            // A nested, stale Commit can enqueue extra work in Drain.
            if (published && (!Fresh(clock(),latest.Taken,300) || !Fresh(clock(),t.Started,12000)))
                return Stop(StopReason.Expired);
            return published;
        }

        bool Draw(Ticket t)
        {
            if (!Current(t)) return false;
            var slots=(DriftSlot[])motion.Slots().Clone();
            return projection.Paint(slots,motion.Pressed,reduced) && Current(t) || Stop(StopReason.Unsafe);
        }

        bool Timely(Ticket t)
        {
            if (!Current(t)) return false;
            long now=clock();
            return (active && Fresh(now,pulse,450) && Fresh(now,inventory,5000)) || Stop(StopReason.Expired);
        }

        internal bool CheckDeadline()
        {
            UI();
            if (busy || draining || !Current(current)) return false;
            if (active) return Timely(current);
            return Fresh(clock(),current.Started,12000) &&
                (prepared==null || Fresh(clock(),inventory,5000)) || Stop(StopReason.Expired);
        }

        bool Check(Ticket t,Sample sample)
        {
            if (!Timely(t)) return false;
            if (!prepared.Matches(sample,true) || sample.Taken<pulse || !Fresh(clock(),sample.Taken,300))
                return Stop(StopReason.Changed);
            if (!projection.Intact(prepared)) return Stop(StopReason.Unsafe);
            if (!Timely(t)) return false;
            if (!Fresh(clock(),sample.Taken,300)) return Stop(StopReason.Expired);
            pulse=sample.Taken;
            return true;
        }

        internal bool Pulse(Ticket t,Sample sample)
        {
            UI();
            return active && Run(t,()=>Check(t,sample));
        }

        internal bool Audit(Ticket t,Item[] rows,long began,long finished)
        {
            UI();
            return active && Run(t,()=>{
                if (!Timely(t)) return false;
                if (began<inventory || !Fresh(finished,began,3000) || !Fresh(clock(),finished,300) ||
                    !prepared.SameItems(rows)) return Stop(StopReason.Changed);
                if (!Timely(t)) return false;
                inventory=finished;
                return true;
            });
        }

        internal bool Tick(Ticket t,bool stationary,bool paused=false)
        {
            UI();
            return active && Run(t,()=>{
                if (!Timely(t)) return false;
                bool redraw=stationary!=reduced || motion.Paused!=paused;
                if (redraw) { motion.CancelPress(); pressed=null; }
                reduced=stationary;
                motion.Paused=paused;
                var old=motion.Slots();
                motion.Advance(clock(),reduced);
                if (pressed!=null && motion.Pressed<0) { pressed=null; redraw=true; }
                if ((redraw || old!=motion.Slots()) && !Draw(t)) return false;
                return Timely(t);
            });
        }

        internal bool OnWindowMessage(int message,int taskbarCreated)
        {
            UI();
            if (current==null) return false;
            StopReason reason;
            switch(message)
            {
                case 2: case 0x10: case 0x11: case 0x16: reason=StopReason.Closed; break;
                case 0x7e: case 0x219: case 0x1a: case 0x218: case 0x2b1: reason=StopReason.Display; break;
                case 0x2e0: case 0x2e2: case 0x2e3: reason=StopReason.Dpi; break;
                case 8: case 0x1c: case 0x1f: case 0x215: reason=StopReason.Covered; break;
                default:
                    if (taskbarCreated<0xc000 || message!=taskbarCreated) return false;
                    reason=StopReason.Shell; break;
            }
            Stop(reason);
            return true;
        }

        public void Dispose()
        {
            UI();
            if (disposed) return;
            disposed=true;
            Stop(StopReason.Closed);
        }
    }
}
