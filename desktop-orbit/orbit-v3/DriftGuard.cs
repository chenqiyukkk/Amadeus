using System;

namespace Amadeus.OrbitV3
{
    // Prepared on the host's UI thread. Construction must not raise a window.
    // The host owns its disposable wallpaper surface; no operation on Explorer.
    internal interface IDriftCover
    {
        bool ConfirmOutput();         // Fresh active path, monitor identity, desktop and consent.
        bool Raise();                 // Block click-through before raising. May fail partway.
        bool Intact();                // Own surface, tree, bounds, order and blocked input.
        bool SelectionClear();
        bool ContainsWindow(IntPtr window);
        bool Restore();               // Only confirmed lower/hide permits restoring click-through.
        bool Retire();                // Destroy own still-blocking layer and verify withdrawal.
    }

    // A grant is one-shot, even after a transient output change. Never keep a
    // previous positive result after a failed, expired or re-entrant inspection.
    internal sealed class DriftGuard
    {
        readonly IDriftCover cover;
        readonly Func<long> time;
        long sampled;
        bool attempted, live, closed, restored;
        internal bool Fault { get; private set; }
        internal bool Live { get { return live; } }

        internal DriftGuard(IDriftCover layer,Func<long> elapsed)
        {
            if (layer==null || elapsed==null) throw new ArgumentNullException();
            cover=layer; time=elapsed;
        }

        internal bool Raise()
        {
            if (attempted || closed) return false;
            attempted=true;
            long start=time();
            try
            {
                if (cover.ConfirmOutput() && !closed && time()-start<=380 && cover.Raise() && !closed)
                {
                    live=true;
                    if (Check(true) && SelectionClear() && time()-start<=380 && live) return true;
                }
            }
            catch(Exception) { }
            Withdraw();
            return false;
        }

        internal bool Check(bool fresh)
        {
            if (!live) return false;
            long start=time();
            try
            {
                if (fresh || start-sampled>=1500)
                {
                    if (!cover.ConfirmOutput() || !live) return Revoke();
                    sampled=start;
                }
                if (cover.Intact() && live && time()-start<=380) return true;
            }
            catch(Exception) { }
            return Revoke();
        }

        internal bool SelectionClear()
        {
            if (!live) return false;
            try { if (cover.SelectionClear() && live) return true; }
            catch(Exception) { }
            return Revoke();
        }

        internal bool ContainsWindow(IntPtr window)
        {
            if (!live) return false;
            try { return cover.ContainsWindow(window) && live; }
            catch(Exception) { return Revoke(); }
        }

        bool Revoke() { live=false; return false; }

        internal bool Withdraw()
        {
            if (closed) return restored;
            closed=true;
            live=false;
            if (!attempted) return restored=true;
            try { if (cover.Restore()) return restored=true; }
            catch(Exception) { }
            Fault=true; // force host remount and fresh consent, even if retirement succeeds
            try { return restored=cover.Retire(); }
            catch(Exception) { return false; }
        }
    }
}
