using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Amadeus.OrbitV3;

namespace Amadeus.OrbitMulti
{
    internal enum Placement { Unknown, InFront, Behind, Hidden, Gone }

    // This observation must come from the original owner, independently of
    // API success codes. Gone means confirmed destruction of this generation.
    internal struct Observation
    {
        internal readonly Placement Position;
        internal readonly bool Blocking,NativeAccessible,OtherIntact;
        internal Observation(Placement position,bool blocked,bool reachable,bool other)
        { Position=position; Blocking=blocked; NativeAccessible=reachable; OtherIntact=other; }
        internal bool Clear { get { return Position==Placement.Behind || Position==Placement.Hidden; } }
        internal bool Restored
        {
            get { return OtherIntact && NativeAccessible &&
                (Position==Placement.Gone || (Clear && !Blocking)); }
        }
    }

    // All operations refer to one disposable, originally invisible projection.
    // No shared Explorer state is writable. Dispose releases drawing resources;
    // independent observation must remain possible after Dispose.
    internal interface IProjection : IDisposable
    {
        bool Reveal(MonitorPlan plan);
        Sample Inspect();
        bool Intact(MonitorPlan plan);
        bool OwnsHit(Hit hit);
        bool Paint(DriftSlot[] frame,int pressed,bool reduced);
        void WithdrawInput();
        void LowerOwn();
        void HideOwn();
        void RestorePassThrough();
        Observation Observe();
        void RequestRemoval();
    }

    internal sealed partial class DualSession
    {
        sealed class Identity : IEqualityComparer<IProjection>
        {
            public bool Equals(IProjection a,IProjection b) { return Object.ReferenceEquals(a,b); }
            public int GetHashCode(IProjection p) { return RuntimeHelpers.GetHashCode(p); }
        }

        readonly Queue<IProjection> queue=new Queue<IProjection>();
        readonly HashSet<IProjection> pending=new HashSet<IProjection>(new Identity());
        // No strong references to old clean projections. A late duplicate must
        // still never get a second Dispose or a second attempt to raise.
        readonly ConditionalWeakTable<IProjection,object> retired=new ConditionalWeakTable<IProjection,object>();
        static readonly object Marker=new object();
        bool draining;
        internal bool Faulted { get; private set; }
        internal int Unconfirmed { get { return pending.Count; } }
        internal bool Restored
        {
            get { return !draining && !busy && projection==null && queue.Count==0 && pending.Count==0; }
        }

        bool Retired(IProjection p)
        {
            object ignored;
            return p!=null && retired.TryGetValue(p,out ignored);
        }
        void Enqueue(IProjection p)
        {
            if (p==null || Retired(p)) return;
            retired.Add(p,Marker);
            queue.Enqueue(p);
        }
        void Fault()
        {
            Faulted=true;
            Revoke(StopReason.Fault);
        }

        void Attempt(Action action)
        {
            try { action(); }
            catch(Exception) { Fault(); }
        }

        Observation Read(IProjection p)
        {
            try { return p.Observe(); }
            catch(Exception) { Fault(); return new Observation(); }
        }

        // Re-entrant Stop invalidates permission synchronously. Cleanup waits
        // for any in-flight Reveal / Inspect / Paint to unwind, then drains
        // stale AND currently active projections if any cleanup step failed.
        void Drain()
        {
            if (busy || draining) return;
            draining=true;
            try
            {
                while(queue.Count>0)
                {
                    var p=queue.Dequeue();
                    Attempt(p.WithdrawInput);
                    var state=Read(p);
                    if (state.Position==Placement.InFront)
                    {
                        Attempt(p.LowerOwn);
                        state=Read(p);
                    }
                    if (!state.Clear && state.Position!=Placement.Gone)
                    {
                        Attempt(p.HideOwn);
                        state=Read(p);
                    }
                    // RestorePassThrough must itself compare ownership and order
                    // immediately before the write, never rely on this snapshot.
                    if (state.Clear && state.Blocking && state.OtherIntact)
                        Attempt(p.RestorePassThrough);
                    Attempt(p.Dispose);
                    state=Read(p);
                    if (!state.Restored)
                    {
                        Fault();
                        pending.Add(p);
                        if (state.Position!=Placement.Gone) Attempt(p.RequestRemoval);
                        // Even an immediate callback is not a receipt. Only a
                        // later owner observation can clear pending status.
                    }
                }
            }
            finally { draining=false; }
        }

        internal bool RecheckRecovery()
        {
            UI();
            if (busy || draining || current!=null) return false;
            draining=true;
            try
            {
                foreach(var p in new List<IProjection>(pending))
                    if (Read(p).Restored) pending.Remove(p);
            }
            finally { draining=false; Drain(); }
            return Restored;
        }
    }
}
