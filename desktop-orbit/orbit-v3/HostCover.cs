using System;
using System.Drawing;
using Amadeus.OrbitV3;

namespace Amadeus.OrbitV2
{
    // Compile beside the host's recovery-patched OrbitV2.g.cs. The old,
    // unpatched WallpaperLease deliberately cannot satisfy this bridge.
    internal sealed partial class WallpaperLease
    {
        internal static IDriftCover PrepareDrift(IntPtr hwnd,Rectangle screen)
        {
            if (EmergencyDetach==null || hwnd==IntPtr.Zero) return null;
            return new HostCover(hwnd,screen,EmergencyDetach);
        }

        sealed class HostCover : IDriftCover
        {
            readonly IntPtr hwnd;
            readonly Rectangle bounds;
            readonly Action<IntPtr> emergency;
            WallpaperLease current;
            bool attempted,returned;
            internal HostCover(IntPtr handle,Rectangle screen,Action<IntPtr> callback)
            {
                hwnd=handle; bounds=screen; emergency=callback;
            }
            public bool ConfirmOutput()
            {
                // The acquisition path performs both a pre- and post-raise
                // path check. Later clicks must always force a fresh probe.
                return emergency==EmergencyDetach && (!attempted ||
                    (current!=null && current.ConfirmInput()));
            }
            public bool Raise()
            {
                if (attempted || emergency!=EmergencyDetach) return false;
                attempted=true;
                current=TryAcquire(hwnd,bounds);
                returned=true;
                return current!=null;
            }
            public bool Intact() { return current!=null && current.Healthy; }
            public bool SelectionClear() { return current!=null && current.SelectionClear(); }
            public bool ContainsWindow(IntPtr window) { return current!=null && current.ContainsWindow(window); }

            public bool Restore()
            {
                // A rejected TryAcquire releases any partial raise itself.
                if (current==null) return !attempted || returned;
                current.Dispose();
                return current.released && !current.faulted && current.Lowered();
            }
            public bool Retire()
            {
                // Fault() normally notified the owning UI before reaching us.
                // Do not equate a queued detach request with a visible desktop.
                if (current==null || !current.faulted) emergency(hwnd);
                return current!=null && (current.Lowered() || current.Hidden());
            }
        }
    }
}
namespace Amadeus.OrbitV3
{
    internal sealed partial class DriftTheme
    {
        internal DriftTheme(Func<bool> allowed,Action<double,double> look,Action<string> message)
            : this(allowed,look,message,Amadeus.OrbitV2.WallpaperLease.PrepareDrift) { }
    }
}
