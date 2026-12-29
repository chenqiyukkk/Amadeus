using System;

namespace Amadeus
{
    // Explorer can publish successive wallpaper workers during a crossfade.
    // Allow the original child to survive a short gap, but never renew the
    // deadline on another failed attempt or on a different WorkerW.
    internal sealed class LayerContinuity
    {
        internal const int LimitMs = 2250;
        internal enum Decision { Ready, Wait, Recover }
        IntPtr pending;
        long since;

        internal Decision Observe(IntPtr layer, long now, bool healthy, bool sameHost)
        {
            if (healthy || layer == IntPtr.Zero || !sameHost) {
                pending = IntPtr.Zero;
                return healthy ? Decision.Ready : Decision.Recover;
            }
            if (pending != layer) { pending = layer; since = now; }
            return now - since < LimitMs ? Decision.Wait : Decision.Recover;
        }
    }

    // Only identical, successive, unoccupied WorkerW samples count. Losing
    // monitor identity or seeing another wallpaper cancels the recovery.
    internal sealed class LayerRecovery
    {
        internal const int Samples = 10;
        internal enum Decision { Wait, Stop, Recreate }
        IntPtr previous;
        int seen;
        bool done;

        internal Decision Observe(bool originalMonitor, bool conflict, IntPtr freeWorker, bool busy)
        {
            if (done) return Decision.Stop;
            done = true;
            if (!originalMonitor || conflict) return Decision.Stop;
            if (!busy && freeWorker != IntPtr.Zero && previous == freeWorker)
                return Decision.Recreate;
            if (++seen >= Samples) return Decision.Stop;
            previous = freeWorker;
            done = false;
            return Decision.Wait;
        }
    }
}
