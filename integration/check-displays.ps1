# No windows created, no messages sent, no window titles, device IDs or screenshots.
$ErrorActionPreference = 'Stop'
if (!('Amadeus.DisplayProbe' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace Amadeus {
    public static class DisplayProbe {
        [StructLayout(LayoutKind.Sequential)] struct Rect {
            public int x,y,x1,y1;
            public override string ToString() {
                return (x1-x)+"x"+(y1-y)+"@("+x+","+y+")";
            }
        }
        [StructLayout(LayoutKind.Sequential)] struct Info {
            public int size;
            public Rect bounds, work;
            public int flags;
        }
        delegate bool Each(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, Each callback, IntPtr data);
        [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr monitor, ref Info info);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int mode, out uint x, out uint y);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string kind, string name);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        public static string[] Read() {
            var rows = new List<string>();
            IntPtr prior=SetThreadDpiAwarenessContext(new IntPtr(-4));
            if(prior==IntPtr.Zero) throw new InvalidOperationException("Per-monitor DPI not available");
            try {
                if (!EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero, delegate(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data) {
                    var i=new Info{size=Marshal.SizeOf(typeof(Info))};
                    uint x,y;
                    if (!GetMonitorInfoW(monitor,ref i) || GetDpiForMonitor(monitor,0,out x,out y)!=0) return false;
                    rows.Add("monitor="+i.bounds+" work="+i.work+" primary="+((i.flags&1)!=0)+" effectiveDPI="+x+"x"+y);
                    return true;
                },IntPtr.Zero)) throw new InvalidOperationException("Display probe incomplete");
                foreach (string kind in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd","WorkerW","Progman"}) {
                    IntPtr h=IntPtr.Zero;
                    for(int n=0;n<32;n++){
                        h=FindWindowExW(IntPtr.Zero,h,kind,null);
                        if(h==IntPtr.Zero) break;
                        Rect r;
                        if(IsWindowVisible(h) && GetWindowRect(h,out r)) rows.Add("visible "+kind+"="+r);
                    }
                }
            } finally { SetThreadDpiAwarenessContext(prior); }
            return rows.ToArray();
        }
    }
}
'@
}
$result = @((Get-Date -Format o), 'Read-only window geometry. No attach or input.')
$result += [Amadeus.DisplayProbe]::Read()
$result | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'test-output\displays-v04.txt') -Encoding UTF8
$result
