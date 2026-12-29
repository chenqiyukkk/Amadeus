using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace Amadeus.OrbitNext
{
    // Read-only candidate for 01. This class cannot mount, hide, move or detach a
    // window. Keep existing foreground, app-coverage, selection, input and per-
    // point hit checks in 01. Parent-relative probes only establish sibling order.
    internal static class ShellReader
    {
        const uint Next=2,First=5;
        const int Ex=-20,Style=-16;
        const uint Layered=0x80000,Transparent=0x20;
        static bool Named(IntPtr h,string name)
        {
            var b=new StringBuilder(64);
            return GetClassNameW(h,b,64)>0 && b.ToString()==name;
        }
        static uint Owner(IntPtr h)
        {
            uint pid;
            return h!=IntPtr.Zero && GetWindowThreadProcessId(h,out pid)!=0 ? pid : 0;
        }
        static bool Covers(IntPtr h,Display[] pair)
        {
            Edges e;
            return GetWindowRect(h,out e) && e.Box.Contains(pair[0].Bounds) && e.Box.Contains(pair[1].Bounds);
        }

        // Check the top immediate child at a grid on each work area even if
        // foreground applications currently obscure the other display.
        static bool Probe(IntPtr parent,Rectangle work,IntPtr expected)
        {
            foreach (var point in Points(work))
            {
                Point local=point;
                if (!ScreenToClient(parent,ref local)) return false;
                var back=local;
                if (!ClientToScreen(parent,ref back) || back!=point ||
                    ChildWindowFromPointEx(parent,local,1|2|4)!=expected) return false;
            }
            return true;
        }
        internal static Point[] Points(Rectangle work)
        {
            int[] x={work.Left,work.Left+work.Width/2,work.Right-1};
            int[] y={work.Top,work.Top+work.Height/2,work.Bottom-1};
            var points=new Point[9];
            for(int r=0;r<3;r++) for(int c=0;c<3;c++) points[r*3+c]=new Point(x[c],y[r]);
            return points;
        }

        // Run on the wallpaper owner thread. Topology may come from a separate
        // PMv2 reader, but its start timestamp must be retained, never restamped.
        internal static Sample Inspect(IntPtr wallpaper,Display target,Display[] pair,Rectangle interior,
            Rectangle actor,Rectangle chat,long capturedAt,bool raised,Func<bool> hostSafe)
        {
            if (wallpaper==IntPtr.Zero || target==null || !MonitorPlan.Pair(pair) ||
                hostSafe==null || capturedAt<0 ||
                (!target.Same(pair[0]) && !target.Same(pair[1]))) return null;
            try
            {
                if (!hostSafe() || GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext())!=2)
                    return null;
                var other=target.Same(pair[0]) ? pair[1] : pair[0];
                IntPtr root=GetShellWindow();
                uint pid=Owner(root),ours;
                if (pid==0 || pid==GetCurrentProcessId() || !Named(root,"Progman") ||
                    (GetWindowLongW(root,Ex)&0x200000)==0 || !Covers(root,pair) ||
                    GetWindowThreadProcessId(wallpaper,out ours)!=GetCurrentThreadId() ||
                    ours!=GetCurrentProcessId() || GetParent(wallpaper)!=root) return null;
                long started;
                using (var p=Process.GetProcessById(checked((int)pid))) started=p.StartTime.ToUniversalTime().Ticks;
                IntPtr view=FindWindowExW(root,IntPtr.Zero,"SHELLDLL_DefView",null);
                if (Owner(view)!=pid || (GetWindowLongW(view,Ex)&Layered)==0) return null;
                IntPtr list=FindWindowExW(view,IntPtr.Zero,"SysListView32",null);
                var first=raised?wallpaper:view;
                var second=raised?view:wallpaper;
                IntPtr worker=GetWindow(second,Next);
                if (Owner(list)!=pid || Owner(worker)!=pid || !Named(worker,"WorkerW") ||
                    !IsWindowVisible(worker) || !IsWindowVisible(list) || !IsWindowEnabled(list) ||
                    !Covers(view,pair) || !Covers(list,pair) || !Covers(worker,pair) ||
                    GetWindow(root,First)!=first || GetWindow(first,Next)!=second) return null;
                uint attrs=GetWindowLongW(wallpaper,Ex),color,mode;
                byte alpha;
                Edges rect;
                const uint required=0x08000080 | Layered;
                if ((GetWindowLongW(wallpaper,Style)&0xc0000000)!=0x40000000 ||
                    (attrs&(required|Transparent|0x40000))!=(raised?required:required|Transparent) ||
                    !IsWindowVisible(wallpaper) || !IsWindowEnabled(wallpaper) ||
                    !GetLayeredWindowAttributes(wallpaper,out color,out alpha,out mode) || mode!=2 || alpha!=255 ||
                    !GetWindowRect(wallpaper,out rect) || rect.Box!=target.Bounds ||
                    rect.Box.IntersectsWith(other.Bounds) || GetDpiForWindow(wallpaper)!=target.Dpi) return null;
                if (!Probe(root,target.Work,first) || !Probe(root,other.Work,view) ||
                    !hostSafe() || GetShellWindow()!=root || Owner(root)!=pid ||
                    Owner(view)!=pid || Owner(list)!=pid || GetParent(list)!=view ||
                    GetWindow(root,First)!=first || GetWindow(first,Next)!=second ||
                    GetWindow(second,Next)!=worker || !GetWindowRect(wallpaper,out rect) ||
                    rect.Box!=target.Bounds || GetDpiForWindow(wallpaper)!=target.Dpi) return null;
                var shell=new ShellStamp(pid,started,root,view,list,worker,wallpaper);
                return new Sample(pair,shell,rect.Box,target.Dpi,interior,actor,chat,capturedAt,raised,true);
            }
            catch(Exception) { return null; }
        }

        [StructLayout(LayoutKind.Sequential)] struct Edges
        {
            internal int L,T,R,B;
            internal Rectangle Box { get { return Rectangle.FromLTRB(L,T,R,B); } }
        }
        [DllImport("user32.dll")] static extern IntPtr GetThreadDpiAwarenessContext();
        [DllImport("user32.dll")] static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint which);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Edges edges);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h,out uint key,out byte a,out uint flags);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h,ref Point p);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref Point p);
        [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr h,Point point,uint flags);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll",ExactSpelling=true)] static extern uint GetWindowLongW(IntPtr h,int field);
        [DllImport("user32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
        static extern int GetClassNameW(IntPtr h,StringBuilder text,int count);
        [DllImport("user32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
        static extern IntPtr FindWindowExW(IntPtr p,IntPtr last,string type,string title);
    }
}
