using System;
using System.Drawing;
using System.Threading;

namespace Amadeus.OrbitNext
{
    // Only the synthetic projection is supplied here. A future 01 adapter must
    // own the selected-screen surface and all children. No instructions for
    // changing Shell windows, no callbacks carrying commands or user names.
    internal interface IProjection : IDisposable
    {
        bool Reveal(MonitorPlan plan);
        Sample Inspect();
        bool Intact(MonitorPlan plan);
        void WithdrawInput();
        void HideOwnSurface();
    }

    internal enum StopReason
    {
        None, Original, Covered, Topology, Dpi, Shell, Expired, Changed, Unsafe, Fault, Closed
    }

    // A per-consent reference prevents stale worker results or old clicks from
    // binding to a later opt-in, even when the same panel reconnects.
    internal sealed class Ticket
    {
        internal readonly Display Target;
        internal readonly Display[] Screens;
        internal readonly long Started;
        internal readonly int Size;
        internal readonly bool External;
        volatile bool live=true;
        internal bool Live { get { return live; } }
        internal void Cancel() { live=false; }
        internal Ticket(Display target,Display[] screens,bool external,int size,long now)
        {
            Target=target; Screens=(Display[])screens.Clone(); External=external; Size=size; Started=now;
        }
    }

    // UI-thread state machine. The only value worker code observes is Ticket.Live.
    // A monotonic clock is passed in milliseconds. Use one Stopwatch across readers.
    internal sealed class DualSession : IDisposable
    {
        readonly Func<long> clock;
        readonly int ui=Thread.CurrentThread.ManagedThreadId;
        IProjection projection;
        Ticket current;
        MonitorPlan prepared;
        bool active,disposed,retiring,faulted;
        long pulse,inventory;
        internal bool Active { get { return active; } }
        internal StopReason Reason { get; private set; }
        internal MonitorPlan Plan { get { return active ? prepared : null; } }

        internal DualSession(Func<long> milliseconds)
        {
            if (milliseconds==null) throw new ArgumentNullException("milliseconds");
            clock=milliseconds;
        }
        void UI()
        {
            if (ui!=Thread.CurrentThread.ManagedThreadId) throw new InvalidOperationException("Use the host UI thread.");
        }
        bool Current(Ticket t) { return !disposed && t!=null && t==current && t.Live; }
        static bool Fresh(long now,long stamp,long ms) { return stamp>=0 && now>=stamp && now-stamp<=ms; }

        internal Ticket ChooseFromMenu(Display[] pair,Display chosen,bool allowExternal,int iconDip=68)
        {
            UI();
            if (disposed || retiring || faulted) return null;
            Stop(StopReason.Original);
            if (!MonitorPlan.Pair(pair) || chosen==null || (!chosen.BuiltIn && !allowExternal) ||
                (!chosen.Same(pair[0]) && !chosen.Same(pair[1])) || iconDip<64 || iconDip>72)
            { Reason=StopReason.Unsafe; return null; }
            Reason=StopReason.None;
            return current=new Ticket(chosen,pair,allowExternal,iconDip,clock());
        }

        // Bracket item enumeration with current independent topology, Shell and
        // physical geometry. Never promote a late worker result after revocation.
        internal MonitorPlan Prepare(Ticket t,Sample before,Item[] rows,Sample after)
        {
            UI();
            if (!Current(t) || prepared!=null || projection!=null) return null;
            long now=clock();
            if (!Fresh(now,t.Started,12000) || before==null || after==null ||
                before.Taken<t.Started || after.Taken<before.Taken || !Fresh(now,before.Taken,3500) ||
                !Fresh(now,after.Taken,300) || !MonitorPlan.SamePair(t.Screens,before.Screens))
            { Stop(StopReason.Changed); return null; }
            var candidate=MonitorPlan.Build(t.Target,t.External,before,rows,t.Size);
            if (candidate==null || !candidate.Matches(after,false))
            { Stop(StopReason.Unsafe); return null; }
            inventory=after.Taken;
            return prepared=candidate;
        }

        // Ownership of candidate transfers on entry. It must still be invisible.
        // Dispose must undo even partial reveals and be safe when called twice.
        internal bool Commit(Ticket t,Sample latest,Item[] verified,IProjection candidate)
        {
            UI();
            if (!Current(t) || prepared==null || projection!=null || candidate==null)
            {
                if (candidate!=null && candidate!=projection) Retire(candidate);
                return false;
            }
            projection=candidate;
            try
            {
                long now=clock();
                if (!Fresh(now,t.Started,12000) || !Fresh(now,inventory,8000) ||
                    !prepared.Matches(latest,false) || !Fresh(now,latest.Taken,300) ||
                    latest.Taken<inventory || !prepared.SameItems(verified))
                    return Stop(StopReason.Changed);
                if (!candidate.Reveal(prepared)) return Reject(t,StopReason.Fault);
                if (!Current(t)) return false;
                var check=candidate.Inspect();
                if (!Current(t) || !prepared.Matches(check,true) || check.Taken<latest.Taken ||
                    !Fresh(clock(),check.Taken,300) || !candidate.Intact(prepared) || !Current(t))
                    return Reject(t,StopReason.Unsafe);
                active=true;
                pulse=check.Taken;
                inventory=latest.Taken;
                return true;
            }
            catch(Exception) { return Reject(t,StopReason.Fault); }
        }

        bool Reject(Ticket t,StopReason r) { return Current(t) && Stop(r); }

        // The host polls roughly every 100 ms. Item validation is slower and
        // runs separately on STA. Either timeout must uncover both originals.
        internal bool Pulse(Ticket t,Sample sample)
        {
            UI();
            if (!Current(t) || !active) return false;
            long now=clock();
            if (!Fresh(now,pulse,450) || !Fresh(now,inventory,5000) || sample==null ||
                !Fresh(now,sample.Taken,300) || sample.Taken<pulse) return Stop(StopReason.Expired);
            if (!prepared.Matches(sample,true)) return Stop(StopReason.Changed);
            try
            {
                if (!projection.Intact(prepared)) return Reject(t,StopReason.Unsafe);
                if (!Current(t)) return false;
                pulse=sample.Taken;
                return true;
            }
            catch(Exception) { return Reject(t,StopReason.Fault); }
        }

        internal bool Audit(Ticket t,Item[] rows,long began,long finished)
        {
            UI();
            if (!Current(t) || !active) return false;
            long now=clock();
            if (!Fresh(now,pulse,450) || !Fresh(now,inventory,5000) ||
                began<inventory || !Fresh(finished,began,3000) || !Fresh(now,finished,300) ||
                !prepared.SameItems(rows)) return Stop(StopReason.Changed);
            inventory=finished;
            return true;
        }

        // Called even if a provider has not returned a new sample. No waits
        // and no new worker per tick. A frozen UI thread still needs separate
        // host recovery and cannot be made safe by another UI-thread timer.
        internal bool CheckDeadline()
        {
            UI();
            if (current==null) return false;
            long now=clock();
            if (active ? !Fresh(now,pulse,450) || !Fresh(now,inventory,5000) :
                !Fresh(now,current.Started,12000)) return Stop(StopReason.Expired);
            return true;
        }

        // A negative result never requests a launch. A positive result only
        // permits the host's existing native click and catalog checks to continue.
        internal bool MatchesRelease(Ticket t,Sample fresh,Item[] rows,int page,double turns,
            string id,Rectangle box,Point point)
        {
            UI();
            if (!Pulse(t,fresh)) return false;
            if (!prepared.SameItems(rows)) return Stop(StopReason.Changed);
            return prepared.MatchesPage(page,turns,id,box,point);
        }

        internal bool OnWindowMessage(int message,int taskbarCreated)
        {
            UI();
            if (current==null) return false;
            StopReason reason;
            switch (message)
            {
                case 0x0002: case 0x0010: case 0x0011: case 0x0016:
                    reason=StopReason.Closed; break;
                case 0x007e: case 0x0219: case 0x001a: case 0x0218: case 0x02b1:
                    reason=StopReason.Topology; break;
                case 0x02e0: case 0x02e2: case 0x02e3:
                    reason=StopReason.Dpi; break;
                default:
                    if (taskbarCreated<0xc000 || message!=taskbarCreated) return false;
                    reason=StopReason.Shell; break;
            }
            Stop(reason);
            return true;
        }

        // Revoke first. Release local input, then local visual resources, even
        // when a native callback throws or triggers nested Win32 messages.
        void Retire(IProjection old)
        {
            bool failed=false;
            try { old.WithdrawInput(); } catch(Exception) { failed=true; }
            try { old.HideOwnSurface(); } catch(Exception) { failed=true; }
            try { old.Dispose(); } catch(Exception) { failed=true; }
            if (failed) { faulted=true; Reason=StopReason.Fault; }
        }
        internal bool Stop(StopReason reason)
        {
            UI();
            if (retiring) return false;
            retiring=true;
            try
            {
                if (current!=null) current.Cancel();
                var old=projection;
                current=null; prepared=null; active=false; projection=null;
                Reason=reason;
                if (old!=null) Retire(old);
            }
            finally { retiring=false; }
            return false;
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
