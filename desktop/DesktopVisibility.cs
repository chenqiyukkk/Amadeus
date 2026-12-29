using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Accessibility;

namespace Amadeus
{
    // All coordinates, including MSAA locations, are physical. Observe is
    // read-only. Only a fresh observation may repair our own tool windows.
    internal sealed partial class DesktopVisibility : IDisposable
    {
        const int RefreshMs = 550, ExpireMs = 1200, ReadBudgetMs = 550;
        static readonly Rectangle[] Empty = new Rectangle[0];

        sealed class Desktop
        {
            internal IntPtr Shell, Host, List;
            internal uint Pid;
            internal Rectangle Monitor, Work;
            internal int Margin;
            internal IntPtr Wallpaper;
            internal Func<IntPtr, bool> IsWallpaper;
            internal bool Orbit { get { return IsWallpaper != null; } }
        }

        sealed class Reading
        {
            internal string Stage;
            internal Desktop Desktop;
            internal int Start;
            internal Rectangle[] Raw, Padded;
            internal Point? Tested;
            internal bool Hit;
        }

        volatile Desktop current;
        Task<Reading> pending;
        Reading latest;
        Point? tested;
        bool hit;
        int observed, hitAt, nextTry;
        bool disposed, available, cooling, selecting;
        string reason = "inactive";
        internal string Blocker {get;private set;}
        internal string Reason { get { return reason; } }
        // Counts and categories only. No window title, class, process, or
        // user content is ever copied to the diagnostic log.
        internal string Evidence { get; private set; }
        int passed, isolated, local, outside;
        readonly List<Rectangle> bars = new List<Rectangle>();
        readonly HashSet<IntPtr> owned = new HashSet<IntPtr>();
        readonly Dictionary<IntPtr,Rectangle> helpers = new Dictionary<IntPtr,Rectangle>();

        sealed class Reservation
        {
            internal Rectangle Area;
            internal Func<bool> StillValid;
        }

        readonly List<Reservation> reservations = new List<Reservation>();
        // The host also gates first-time Orbit activation on !Partial.
        internal bool Partial { get { return reservations.Count != 0; } }

        // The permission to expose an unobstructed actor never grants room
        // for desktop controls, the conversation editor, or a topmost pane.
        internal bool BodyOnly { get; private set; }
        Rectangle requestedActor;
        bool ReserveForActor(Desktop d,IntPtr h,Rectangle frame,Rectangle outer,uint style,uint extended)
        {
            if(d.Orbit || requestedActor.IsEmpty || !d.Work.IntersectsWith(requestedActor) ||
               GetAncestor(h,2)!=h || reservations.Count>=32 || outer.Width<1 || outer.Height<1)
                return false;
            uint pid=Owner(h), verified;
            if(pid==0 || pid==GetCurrentProcessId() || !IsWindowEnabled(h))return false;
            if(!Ordinary(style,extended,0) && !NativeInvite.StartHost(h,out verified) &&
               !NativeInvite.ExplorerFolder(h,d.Pid,out verified))return false;
            Rectangle box=Rectangle.Intersect(d.Work,Rectangle.Inflate(Rectangle.Union(frame,outer),d.Margin,d.Margin));
            if(box.IsEmpty || NativeInvite.BodyArea(requestedActor,d.Work,r=>!box.IntersectsWith(r)).IsEmpty)
                return false;
            helpers[h]=box;
            BodyOnly=true;
            reservations.Add(new Reservation {Area=box, StillValid=delegate {
                Edges now;
                return Owner(h)==pid && IsWindowVisible(h) && IsWindowEnabled(h) && !IsIconic(h) &&
                    GetWindowRect(h,out now) && now.Rect==outer;
            }});
            return true;
        }

        internal bool FolderReserved { get; private set; }

        // A restored Explorer window may be the source of an OLE drag.
        // Keep its entire rect clear and never trust a stale position.
        bool ReserveFolder(Desktop d,IntPtr h,Rectangle outer)
        {
            uint pid;
            if (d.Orbit || GetForegroundWindow()!=h ||
                !NativeInvite.ExplorerFolder(h,d.Pid,out pid) || GetWindow(h,4)!=IntPtr.Zero ||
                GetAncestor(h,2)!=h || outer.Contains(d.Work)) return false;
            Rectangle box=Rectangle.Intersect(d.Work,Rectangle.Inflate(outer,d.Margin,d.Margin));
            if(box.Width<=0 || box.Height<=0)return false;
            FolderReserved=true;
            helpers[h]=box; // Exclude only hits actually belonging to this verified folder.
            reservations.Add(new Reservation {Area=box,StillValid=delegate{
                Edges now;
                return GetForegroundWindow()==h && Owner(h)==pid && IsWindowVisible(h) &&
                    !IsIconic(h) && GetWindowRect(h,out now) && now.Rect==outer;
            }});
            return true;
        }

        bool ValidReservations()
        {
            if (!Partial) return true;
            if (current == null || current.Orbit || selecting) return false;
            foreach (var item in reservations) if (!item.StillValid()) return false;
            return true;
        }

        static int Age(int stamp) { return unchecked(Environment.TickCount - stamp); }
        bool Fresh
        {
            get
            {
                Desktop d = current;
                if (!available || d == null || Age(observed) >= 350) return false;
                if (!d.Orbit) return latest != null && latest.Desktop == d && latest.Padded != null &&
                    Age(latest.Start) < ExpireMs;
                // The lease can be returned between a poll and a layout pass.
                try { return d.Wallpaper != IntPtr.Zero && d.IsWallpaper(d.Wallpaper); }
                catch (Exception) { return false; }
            }
        }

        // Return a copy so callers cannot weaken the keep-out test.
        internal Rectangle[] Icons
        {
            get { return Fresh && !current.Orbit ? (Rectangle[])latest.Padded.Clone() : Empty; }
        }

        // Physical screen coordinates. Null means no trustworthy snapshot,
        // not an empty desktop. Free remains the final gate after layout.
        internal Rectangle[] Obstacles()
        {
            if (!Fresh || !ValidReservations()) return null;
            Rectangle[] icons = current.Orbit ? Empty : latest.Padded;
            var result = new Rectangle[icons.Length + bars.Count + reservations.Count];
            icons.CopyTo(result, 0);
            bars.CopyTo(result, icons.Length);
            int index = icons.Length + bars.Count;
            foreach (var item in reservations) result[index++] = item.Area;
            return result;
        }

        internal bool Free(Rectangle r)
        {
            if (!Fresh || r.Width <= 0 || r.Height <= 0 || !Contains(current.Work, r)) return false;
            foreach (var bar in bars) if (bar.IntersectsWith(r)) return false;
            if (!current.Orbit && Intersects(latest.Padded, r)) return false;
            foreach (var item in reservations) if (item.Area.IntersectsWith(r)) return false;
            return ValidReservations();
        }

        // Only for an already visible editor holding focus or receiving IME
        // events. This never authorizes a new placement. Do not chase a
        // candidate window as it follows the caret around the editor.
        internal bool RetainInput(Rectangle r,bool showing)
        {
            if (!showing) return TransientInput(reason,Blocker);
            if (!Fresh || !Contains(current.Work,r) || !ValidReservations()) return false;
            if (!current.Orbit && Intersects(latest.Padded,r)) return false;
            foreach (var item in reservations) if (item.Area.IntersectsWith(r)) return false;
            foreach (var bar in bars) if (bar.IntersectsWith(r) && !helpers.ContainsValue(bar)) return false;
            return true;
        }
        static bool TransientInput(string why,string blocker)
        {
            return why=="icons-pending" || why=="icons-retry" || why=="icons-expired" ||
                why=="window-order" || why=="window-changed" || why=="list-unconfirmed" ||
                why=="window-unknown" || why=="selection" || why=="input-unavailable" ||
                (why=="covered" && (blocker=="overlay" || blocker=="local" || blocker=="tray-popup"));
        }

        internal bool OverIcon(out Point point)
        {
            point = Point.Empty;
            if (!Fresh || current.Orbit || selecting || !ValidReservations()) return false;
            Point p;
            if (!GetCursorPos(out p) || !current.Work.Contains(p) || WindowFromPoint(p) != current.List ||
                !Intersects(latest.Raw, new Rectangle(p.X, p.Y, 1, 1))) return false;
            // A label's bounding rectangle includes whitespace. Require an
            // actual list-item hit at this pixel before reporting a hover.
            int age = Age(hitAt);
            if (pending == null && (tested != p || age >= 200)) Start(current, p);
            if (tested != p || !hit || age >= 450) return false;
            point = p;
            return true;
        }

        static bool Intersects(Rectangle[] boxes, Rectangle r)
        {
            foreach (Rectangle box in boxes) if (box.IntersectsWith(r)) return true;
            return false;
        }

        static bool Contains(Rectangle outer, Rectangle inner)
        {
            return inner.Width > 0 && inner.Height > 0 && inner.X >= outer.X && inner.Y >= outer.Y &&
                (long)inner.X + inner.Width <= (long)outer.X + outer.Width &&
                (long)inner.Y + inner.Height <= (long)outer.Y + outer.Height;
        }

        internal bool Observe(Rectangle bounds, IntPtr[] own, bool active, Rectangle actor=default(Rectangle))
        {
            requestedActor=active?actor:Rectangle.Empty;
            return ObserveCore(bounds, own, active, null);
        }

        // Independent from wallpaper, Explorer icon reads and IME. Only a
        // confirmed foreground application on this screen should demote
        // the Dock. Unknown shell state must not leave the user without it.
        internal static bool DockExposed(Rectangle bounds, IntPtr[] own)
        {
            try
            {
                IntPtr h=GetForegroundWindow(), shell=GetShellWindow();
                if (h==IntPtr.Zero || h==shell || !IsWindowVisible(h) || IsIconic(h))return true;
                uint pid=Owner(h);
                if (pid==0 || pid==GetCurrentProcessId() || (own!=null && Array.IndexOf(own,h)>=0)) return true;
                string name=Class(h);
                if (name=="Progman" || name=="WorkerW" || name=="Shell_TrayWnd" ||
                    name=="Shell_SecondaryTrayWnd" || name=="#32768" || KnownTrayPopup(name,pid,Owner(shell)))
                    return true;
                uint cloak;
                if (DwmGetWindowAttribute(h,14,out cloak,4)==0 && cloak!=0) return true;
                Edges box;
                if (DwmGetWindowAttribute(h,9,out box,16)!=0 && !GetWindowRect(h,out box)) return true;
                if (!Overlaps(bounds,box.Rect))return true;
                uint style=GetWindowLongW(h,-16), ex=GetWindowLongW(h,-20);
                if (FloatingCandidate(style,ex,false) && !ReceivesAtSamples(h,Rectangle.Intersect(bounds,box.Rect))) return true;
                return !ForegroundApplication(style,ex,box.Rect,bounds);
            }
            catch (ExternalException) { return true; }
            catch (ArgumentException) { return true; }
        }
        static bool ForegroundApplication(uint style,uint ex,Rectangle frame,Rectangle screen)
        {
            if (!Overlaps(screen,frame) || (ex & 0x08000000)!=0) return false;
            if ((ex & 0x40000)!=0 || (style & 0xc00000)==0xc00000) return true;
            if ((ex & (0x20|0x80))!=0) return false;
            return (ex & 0x80000)==0 || Area(Rectangle.Intersect(frame,screen))>=Area(screen)/8;
        }

        // Only while the host has an active, healthy raised lease. Pass the
        // live OrbitTheme.ContainsWindow predicate, never the Enabled flag.
        internal bool ObserveOrbit(Rectangle bounds, IntPtr[] own, Func<IntPtr, bool> isOrbitWallpaper)
        {
            if (isOrbitWallpaper == null) return Reset("orbit-inactive");
            return ObserveCore(bounds, own, true, isOrbitWallpaper);
        }

        bool ObserveCore(Rectangle bounds, IntPtr[] own, bool active, Func<IntPtr, bool> isOrbitWallpaper)
        {
            Blocker=null;
            BodyOnly=FolderReserved=false;
            Evidence=null;
            bool orbit = isOrbitWallpaper != null;
            // Detach the old snapshot before probing. An outstanding COM call
            // may finish, but its Desktop identity will never be reused.
            EnterMode(orbit);
            bool wasShowing = available;
            available = false;
            selecting = false;
            owned.Clear();
            bars.Clear();
            helpers.Clear();
            reservations.Clear();
            if (disposed || !active) return Reset(disposed ? "disposed" : "inactive");
            if (bounds.Width <= 0 || bounds.Height <= 0) return Reset("invalid-screen");
            try
            {
                uint self = GetCurrentProcessId();
                if (own != null)
                    foreach (IntPtr h in own)
                        if (h != IntPtr.Zero && Owner(h) == self) owned.Add(h);
                Desktop d = Locate(bounds);
                if (d == null) return Reset("desktop-unavailable");
                if (orbit)
                {
                    d.IsWallpaper = isOrbitWallpaper;
                    if (d.Host != d.Shell || d.Monitor != bounds) return Reset("orbit-layout");
                    d.Wallpaper = GetWindow(d.Host, 5); // GW_CHILD, top child of raised Progman
                    if (Owner(d.Wallpaper) != self || !isOrbitWallpaper(d.Wallpaper) ||
                        GetWindow(d.Wallpaper, 2) != GetAncestor(d.List, 1))
                        return Reset("orbit-layout");
                }
                if (!Uncovered(d))
                {
                    // A window on either screen can disappear during the walk.
                    // Retry only a raced enumeration, never a known occlusion.
                    if (reason != "window-order") return Reset(reason);
                    bars.Clear();
                    helpers.Clear();
                    reservations.Clear();
                    BodyOnly=FolderReserved=false;
                    if (!Uncovered(d)) return Reset(reason);
                }

                Desktop before = current;
                if (before == null || before.Shell != d.Shell || before.Host != d.Host ||
                    before.List != d.List || before.Pid != d.Pid || before.Monitor != d.Monitor ||
                    before.Work != d.Work || before.Margin != d.Margin || before.Wallpaper != d.Wallpaper)
                {
                    Reset("icons-pending");
                    wasShowing = false;
                }
                else if (!orbit) d = before;
                current = d;
                if (orbit)
                {
                    observed = Environment.TickCount;
                    return CheckInput(d, wasShowing);
                }

                if (pending != null && pending.IsCompleted)
                {
                    var task = pending;
                    pending = null;
                    Reading result = task.Result;
                    if (result.Desktop == d)
                    {
                        if (result.Tested.HasValue)
                        {
                            tested = result.Tested;
                            hitAt = result.Start;
                            hit = result.Hit;
                        }
                        else if (Age(result.Start) > ReadBudgetMs + 200 || result.Raw == null)
                        {
                            latest = null;
                            tested = null;
                            cooling = true;
                            nextTry = Environment.TickCount;
                        }
                        else latest = result;
                    }
                }
                if (cooling && Age(nextTry) < 350) { reason = "icons-retry"; return false; }
                cooling = false;
                if (pending == null && (latest == null || Age(latest.Start) >= RefreshMs))
                    Start(d, null);
                observed = Environment.TickCount;
                if (latest == null) { reason = "icons-pending"; return false; }
                if (Age(latest.Start) >= ExpireMs) { reason = "icons-expired"; return false; }
                return CheckInput(d, wasShowing);
            }
            catch (Exception) { return Reset("probe-error"); }
        }

        bool Reset(string why)
        {
            reason = why;
            current = null;
            latest = null;
            tested = null;
            cooling = available = false;
            return false;
        }

        void EnterMode(bool orbit)
        {
            if (current != null && current.Orbit != orbit) Reset("mode-change");
        }

        public void Dispose()
        {
            disposed = true;
            Reset("disposed");
            owned.Clear();
            bars.Clear();
            reservations.Clear();
        }

        void Start(Desktop d, Point? hover)
        {
            int stamp = Environment.TickCount;
            pending = Task.Run(() => Read(d, stamp, hover));
        }

        // At most one outstanding COM request. A blocked Explorer provider
        // expires the snapshot without blocking the UI or starting more workers.
        Reading Read(Desktop d, int start, Point? hover)
        {
            var result = new Reading { Desktop = d, Start = start, Tested = hover };
            IAccessible acc = null;
            object[] children = null;
            try
            {
                Guid iid = typeof(IAccessible).GUID;
                result.Stage = "window";
                if (d.Orbit || current != d || Owner(d.List) != d.Pid || GetShellWindow() != d.Shell) return result;
                result.Stage = "acquire";
                if (AccessibleObjectFromWindow(d.List, 0xfffffffc, ref iid, out acc) != 0 || acc == null) return result;
                result.Stage = "role";
                if (current != d || !Equals(acc.get_accRole(0), 0x21) || current != d) return result;
                if (hover.HasValue)
                {
                    Point p = hover.Value;
                    object child = acc.accHitTest(p.X, p.Y);
                    try
                    {
                        var item = child as IAccessible;
                        result.Hit = item != null ? Equals(item.get_accRole(0), 0x22) :
                            child is int && (int)child > 0 && Equals(acc.get_accRole(child), 0x22);
                    }
                    finally { Release(child); }
                    return result;
                }
                result.Stage = "items";
                int count = acc.accChildCount;
                if (current != d || count < 0 || count > 2048) return result;
                int received;
                result.Stage = "children";
                children = new object[count];
                if (count != 0 && (AccessibleChildren(acc, 0, count, children, out received) != 0 ||
                    received != count)) return result;
                var raw = new List<Rectangle>();
                var padded = new List<Rectangle>();
                foreach (object child in children)
                {
                    result.Stage = "expired";
                    if (current != d || Age(start) > ReadBudgetMs) return result;
                    int x, y, w, h;
                    // The ordinal is not an MSAA child ID. Explorer may supply
                    // either a simple element ID or a full IDispatch object.
                    IAccessible node = child as IAccessible;
                    result.Stage = "identity";
                    if (node == null && (!(child is int) || (int)child <= 0)) return result;
                    IAccessible owner = node ?? acc;
                    object id = node == null ? child : (object)0;
                    result.Stage = "item-role";
                    if (!Equals(owner.get_accRole(id), 0x22))
                    {
                        // Some list views include a hidden non-item control.
                        // Never treat a missing icon rectangle as blank space.
                        object state = owner.get_accState(id);
                        if (state is int && ((int)state & 0x8000) != 0) continue;
                        return result;
                    }
                    result.Stage = node == null ? "simple-location" : "object-location";
                    owner.accLocation(out x, out y, out w, out h, id);
                    result.Stage = "size";
                    if (w <= 0 || h <= 0 || x < int.MinValue + d.Margin || y < int.MinValue + d.Margin ||
                        (long)x + w + d.Margin > int.MaxValue || (long)y + h + d.Margin > int.MaxValue ||
                        w > int.MaxValue - 2 * d.Margin || h > int.MaxValue - 2 * d.Margin) return result;
                    var item = new Rectangle(x, y, w, h);
                    var margin = Rectangle.Inflate(item, d.Margin, d.Margin);
                    if (margin.IntersectsWith(d.Monitor))
                    {
                        raw.Add(item);
                        padded.Add(Rectangle.Intersect(margin, d.Monitor));
                    }
                }
                result.Stage = "consistency";
                if (current == d && Age(start) <= ReadBudgetMs && acc.accChildCount == count)
                {
                    result.Stage = "on-screen";
                    result.Raw = raw.ToArray();
                    result.Padded = padded.ToArray();
                }
            }
            catch (Exception e) { result.Stage += "-" + e.GetType().Name; return result; }
            finally
            {
                if (children != null) foreach (object item in children) Release(item);
                Release(acc);
            }
            return result;
        }

        static void Release(object item)
        {
            if (item != null && Marshal.IsComObject(item)) Marshal.ReleaseComObject(item);
        }

        static Desktop Locate(Rectangle bounds)
        {
            var info = new Monitor { Size = Marshal.SizeOf(typeof(Monitor)) };
            IntPtr monitor = MonitorFromPoint(bounds.Location, 0);
            int percent;
            if (monitor == IntPtr.Zero || !GetMonitorInfoW(monitor, ref info) ||
                (info.Area.Rect != bounds && info.Work.Rect != bounds) ||
                !Contains(info.Area.Rect, info.Work.Rect) || GetScaleFactorForMonitor(monitor, out percent) != 0 ||
                percent < 100 || percent > 500) return null;
            IntPtr shell = GetShellWindow();
            uint pid = Owner(shell);
            if (pid == 0 || Class(shell) != "Progman") return null;
            IntPtr host = shell;
            IntPtr view = FindWindowExW(host, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view == IntPtr.Zero)
            {
                host = IntPtr.Zero;
                for (int i = 0; i < 128 && view == IntPtr.Zero; ++i)
                {
                    host = FindWindowExW(IntPtr.Zero, host, "WorkerW", null);
                    if (host == IntPtr.Zero) return null;
                    if (Owner(host) == pid) view = FindWindowExW(host, IntPtr.Zero, "SHELLDLL_DefView", null);
                }
            }
            if (view == IntPtr.Zero || Owner(view) != pid) return null;
            IntPtr list = FindWindowExW(view, IntPtr.Zero, "SysListView32", null);
            Edges area;
            if (Owner(list) != pid || !IsWindowVisible(list) || !IsWindowEnabled(list) ||
                !GetWindowRect(list, out area) || !Contains(area.Rect, info.Work.Rect)) return null;
            return new Desktop { Shell = shell, Host = host, List = list, Pid = pid,
                Monitor = info.Area.Rect, Work = info.Work.Rect, Margin = (percent * 8 + 99) / 100 };
        }

        internal static IntPtr IconHost(Rectangle bounds) {
            var d=Locate(bounds);
            return d==null ? IntPtr.Zero : d.Host;
        }

        // A form can be Visible and still be underneath Explorer after Show
        // Desktop. Confirm native hit targets, never sample the user's screen.
        internal int Repairs {get;private set;}
        internal string Panel(IntPtr window, Rectangle bounds, Point[] targets, bool repair)
        {
            Desktop d=current;
            if(!Fresh || d==null || !ValidReservations() || !Contains(d.Work,bounds) ||
               GetShellWindow()!=d.Shell || Owner(d.Host)!=d.Pid || GetAncestor(d.List,2)!=d.Host)
                return "stale";
            string seen=CheckPanel(window,bounds,targets,d.Host,false);
            if(seen!="behind" || !repair || selecting || ButtonDown())return seen;
            ++Repairs;
            return CheckPanel(window,bounds,targets,d.Host,true);
        }

        static bool HitPanel(IntPtr window,Rectangle bounds,Point[] targets)
        {
            if(targets==null || targets.Length==0)return false;
            foreach(Point p in targets)
                if(!bounds.Contains(p) || GetAncestor(WindowFromPoint(p),2)!=window)return false;
            return true;
        }

        static string CheckPanel(IntPtr window,Rectangle bounds,Point[] targets,IntPtr anchor,bool repair)
        {
            Edges rect;
            uint cloak;
            if(window==IntPtr.Zero || Owner(window)!=GetCurrentProcessId() ||
               GetAncestor(window,2)!=window || (GetWindowLongW(window,-20)&0x40088)!=0x80 ||
               !IsWindowVisible(window) || IsIconic(window))return "hidden";
            if(!GetWindowRect(window,out rect) || rect.Rect!=bounds)return "bounds";
            if(DwmGetWindowAttribute(window,14,out cloak,4)!=0 || cloak!=0)return "cloaked";
            if(HitPanel(window,bounds,targets))return "hit";
            // Never raise above another application. Only repair a confirmed
            // inversion of our tool and the validated desktop host, by inserting
            // it immediately above that host in the ordinary (non-topmost) band.
            IntPtr h=window;
            for(int n=0;n<512 && h!=anchor && h!=IntPtr.Zero;n++)h=GetWindow(h,3);
            if(h!=anchor || anchor==IntPtr.Zero || anchor==window)return "obstructed";
            if(!repair)return "behind";
            IntPtr above=GetWindow(anchor,3);
            if(above!=IntPtr.Zero && GetWindow(above,2)!=anchor)return "order-changed";
            IntPtr after=above!=IntPtr.Zero && (GetWindowLongW(above,-20)&8)!=0 ? IntPtr.Zero : above;
            const uint keepGeometryNoActivate=1|2|0x10|0x200|0x400;
            if(!IsWindowVisible(anchor) || GetWindow(anchor,3)!=above ||
               !SetWindowPos(window,after,0,0,0,0,keepGeometryNoActivate))return "behind";
            return CheckPanel(window,bounds,targets,anchor,false);
        }

        bool Ours(IntPtr h)
        {
            return h != IntPtr.Zero && (owned.Contains(h) || owned.Contains(GetAncestor(h, 2)));
        }

        bool CheckInput(Desktop d, bool wasShowing)
        {
            Point p;
            if (!GetCursorPos(out p)) return Reset("input-unavailable");
            if (d.Orbit)
            {
                if (d.Work.Contains(p))
                {
                    // A moving tile can pass under the cursor. Accept a local
                    // tile, but never let it mask a list hit or foreign capture.
                    Hits pointer = Classify(d, WindowFromPoint(p));
                    if (!OrbitTarget(pointer)) return Reset("orbit-pointer");
                    var gui = new Gui { Size = Marshal.SizeOf(typeof(Gui)) };
                    if (!GetGUIThreadInfo(0, ref gui)) return Reset("input-unavailable");
                    if (gui.Capture != IntPtr.Zero)
                    {
                        Hits capture = Classify(d, gui.Capture);
                        if (!OrbitTarget(capture)) return Reset("orbit-capture");
                        selecting = capture == Hits.Wallpaper;
                    }
                    else selecting = pointer == Hits.Wallpaper && ButtonDown();
                }
                if (!d.IsWallpaper(d.Wallpaper)) return Reset("orbit-inactive");
            }
            else selecting = SelectionInProgress(d, p) && !(wasShowing && (BodyOnly || (FolderReserved && reservations.Count==1)));
            if (Partial && (selecting || !ValidReservations()))
                return Reset(selecting ? "selection" : "window-changed");
            reason = DisplayPolicy(selecting, wasShowing);
            available = reason == "visible";
            if (available && Partial) reason = BodyOnly?"visible-actor":"visible-partial";
            return available;
        }

        static bool ButtonDown()
        {
            return GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || GetAsyncKeyState(4) < 0 ||
                GetAsyncKeyState(5) < 0 || GetAsyncKeyState(6) < 0;
        }

        // Focus can remain on the taskbar or a different monitor when this
        // monitor is fully exposed. Mouse capture is only relevant to gestures.
        bool SelectionInProgress(Desktop d, Point p)
        {
            if (!d.Work.Contains(p)) return false;
            var gui = new Gui { Size = Marshal.SizeOf(typeof(Gui)) };
            if (GetGUIThreadInfo(0, ref gui) && gui.Capture != IntPtr.Zero)
            {
                if (Ours(gui.Capture)) return false;
                if (gui.Capture == d.List || GetAncestor(gui.Capture, 2) == d.Host) return true;
            }
            return ButtonDown() && !Ours(WindowFromPoint(p));
        }

        static string DisplayPolicy(bool selecting, bool alreadyVisible)
        {
            // A held button must never cause new UI to appear under a desktop
            // drag. Existing controls need not vanish during a short click.
            return selecting && !alreadyVisible ? "selection" : "visible";
        }

        sealed class Inspection
        {
            internal bool Complete, PossibleOverlay;
        }

        [Flags]
        enum Hits { None = 0, List = 1, Local = 2, Unknown = 4, Wallpaper = 8 }

        static bool Exposed(Hits hits, bool orbit = false)
        {
            return (hits & ~Hits.Local) == (orbit ? Hits.Wallpaper : Hits.List);
        }

        static bool OrbitTarget(Hits h) { return h == Hits.Local || h == Hits.Wallpaper; }

        Hits Classify(Desktop d, IntPtr hit)
        {
            if (hit == IntPtr.Zero || hit == d.Host) return Hits.Unknown;
            if (hit == d.List) return Hits.List;
            // Only the surface and its actual WebView descendants are trusted
            // by the lease. The renderer can have a different process ID.
            if (d.Orbit && GetAncestor(hit, 2) == d.Host)
                return d.IsWallpaper(hit) ? Hits.Wallpaper : Hits.Unknown;
            return Ours(hit) ? Hits.Local : Hits.Unknown;
        }

        bool ListExposed(Desktop d)
        {
            // Verify actual hit testing at several separated locations. Local
            // controls cannot substitute for a real list or raised surface hit.
            var hits = Hits.None;
            Rectangle work = d.Work;
            for (int row = 1; row <= 3; row++)
                for (int col = 1; col <= 3; col++)
                {
                    var p = new Point(work.Left + work.Width * col / 4, work.Top + work.Height * row / 4);
                    IntPtr target = WindowFromPoint(p);
                    Rectangle box;
                    // A point inside the exact keep-out rectangle for a
                    // helper provides NO positive evidence about the desktop.
                    if (helpers.Count != 0 && helpers.TryGetValue(GetAncestor(target,2), out box) && box.Contains(p))
                        continue;
                    hits |= Classify(d, target);
                }
            return Exposed(hits, d.Orbit) && GetShellWindow() == d.Shell &&
                Owner(d.List) == d.Pid && GetAncestor(d.List, 2) == d.Host && IsWindowVisible(d.List);
        }

        static bool Overlaps(Rectangle screen, Rectangle frame)
        {
            return frame.Width > 0 && frame.Height > 0 && screen.IntersectsWith(frame);
        }

        static string Obstruction(Rectangle monitor, Rectangle frame, bool tray, bool menu)
        {
            if (!Overlaps(monitor, frame)) return null;
            if (tray) return "taskbar";
            return menu ? "menu" : "covered";
        }

        // Geometry by itself never authorizes showing controls over a window.
        // Only an inactive, enabled, conventional resizable application window
        // qualifies. Reject popups, menus, maximized windows and overlay styles.
        static bool Ordinary(uint style, uint extended, uint status)
        {
            const uint required = 0x10000000 | 0x00c00000 | 0x00080000 | 0x00040000;
            const uint excluded = 0x80000000 | 0x40000000 | 0x20000000 | 0x08000000 | 0x01000000;
            const uint overlay = 0x08000000 | 0x00200000 | 0x00080000 | 0x80 | 0x20 | 8 | 1;
            return (style & required) == required && (style & excluded) == 0 &&
                (extended & overlay) == 0 && status == 0;
        }

        static long Area(Rectangle r) { return (long)r.Width * r.Height; }

        static Rectangle ReserveArea(Desktop d, Rectangle home, Rectangle frame, Rectangle outer, long used)
        {
            if (d.Orbit || !Overlaps(d.Monitor, frame) || !Contains(outer, frame) ||
                !Contains(d.Monitor, d.Work) || !home.Contains(frame.Left + frame.Width / 2, frame.Top + frame.Height / 2))
                return Rectangle.Empty;
            if (home == d.Monitor)
            {
                if (!Contains(home, frame)) return Rectangle.Empty;
            }
            else
            {
                // A one-pixel intersection can still be a genuine obstruction.
                // Require a real, adjacent monitor on the far side of that edge.
                bool vertical = (home.Left == d.Monitor.Right || home.Right == d.Monitor.Left) &&
                    Math.Max(home.Top, d.Monitor.Top) < Math.Min(home.Bottom, d.Monitor.Bottom);
                bool horizontal = (home.Top == d.Monitor.Bottom || home.Bottom == d.Monitor.Top) &&
                    Math.Max(home.Left, d.Monitor.Left) < Math.Min(home.Right, d.Monitor.Right);
                if (!vertical && !horizontal) return Rectangle.Empty;
            }
            // Keep out the entire input rectangle, including transparent resize
            // borders. The aggregate budget is one strip of the 4x4 probe grid.
            Rectangle clipped = Rectangle.Intersect(outer, d.Monitor);
            Rectangle padded = Rectangle.Intersect(Rectangle.Inflate(clipped, d.Margin, d.Margin), d.Monitor);
            if (padded.Width <= 0 || padded.Height <= 0 || used + Area(padded) > Area(d.Work) / 4)
                return Rectangle.Empty;
            return padded;
        }

        bool QuietForeground(IntPtr foreground)
        {
            var gui = new Gui { Size = Marshal.SizeOf(typeof(Gui)) };
            return foreground != IntPtr.Zero && GetForegroundWindow() == foreground &&
                GetGUIThreadInfo(0, ref gui) && gui.Active == foreground && (gui.Flags & 0x1e) == 0 &&
                gui.Menu == IntPtr.Zero && gui.Move == IntPtr.Zero &&
                (gui.Capture == IntPtr.Zero || Ours(gui.Capture));
        }

        // A small tray flyout may live longer than our menu. Reserve its
        // complete input frame, including a margin, instead of withdrawing
        // everything on that monitor. Unknown popups remain hard blockers.
        static bool KnownTrayPopup(string name,uint pid,uint shellPid)
        {
            return pid!=0 && pid==shellPid && (name=="NotifyIconOverflowWindow" ||
                name=="TopLevelWindowForOverflowXamlIsland" || name=="tooltips_class32");
        }
        // NativeChat's ToolTip is its own top-level HWND, created lazily by
        // WinForms. It is not an application covering the selected desktop.
        internal static bool OwnHint(IntPtr h)
        {
            uint pid;
            if(h==IntPtr.Zero || GetWindowThreadProcessId(h,out pid)!=GetCurrentThreadId() ||
               pid!=GetCurrentProcessId())return false;
            string kind=Class(h);
            return String.Equals(kind,"tooltips_class32",StringComparison.OrdinalIgnoreCase) ||
                kind.StartsWith("WindowsForms10.tooltips_class32.",StringComparison.OrdinalIgnoreCase);
        }
        bool ReserveTrayPopup(Desktop d,IntPtr h,string name,Rectangle outer)
        {
            if(d.Orbit || !KnownTrayPopup(name,Owner(h),d.Pid) || !Contains(d.Monitor,outer) ||
               GetAncestor(h,2)!=h || Area(outer)>Area(d.Work)/8)return false;
            IntPtr fg=GetForegroundWindow();
            if((!Ours(fg) && Owner(fg)!=d.Pid) || !QuietForeground(fg))return false;
            long used=0;
            foreach(var item in reservations)used+=Area(item.Area);
            Rectangle area=ReserveArea(d,d.Monitor,outer,outer,used);
            if(area.IsEmpty)return false;
            reservations.Add(new Reservation {
                Area=area,
                StillValid=delegate {
                    Edges now;
                    return QuietForeground(fg) && Owner(h)==d.Pid && IsWindowVisible(h) &&
                        !IsIconic(h) && GetWindowRect(h,out now) && now.Rect==outer;
                }
            });
            return true;
        }

        // Some text input components create their own small, top-level windows
        // on a helper thread of this process. Never trust a name by itself.
        // Protect the complete input frame and a gap, without reclassifying the
        // HWND as a control of ours or accepting it as a desktop hit.
        static bool InputHelperAtEdge(Desktop d,Rectangle outer,string name,uint pid,uint self,uint thread,uint ui)
        {
            if(d.Orbit || self==0 || pid!=self || thread==0 || thread==ui ||
               name.IndexOf("Input",StringComparison.OrdinalIgnoreCase)<0 ||
               !Contains(d.Monitor,outer) || Area(outer)>Area(d.Work)/64)return false;
            return outer.Width<=16*d.Margin && outer.Height<=8*d.Margin &&
                   outer.Left>=d.Monitor.Right-Math.Min(d.Monitor.Width/6,16*d.Margin) &&
                   outer.Top>=d.Work.Bottom-Math.Min(d.Work.Height/6,16*d.Margin);
        }
        bool ReserveInputHelper(Desktop d,IntPtr h,string name,Rectangle frame,Rectangle outer)
        {
            uint pid;
            uint thread=GetWindowThreadProcessId(h,out pid);
            if(!InputHelperAtEdge(d,outer,name,pid,GetCurrentProcessId(),thread,GetCurrentThreadId()) ||
               GetAncestor(h,2)!=h || GetForegroundWindow()==h || !Contains(outer,frame))return false;
            long used=0;
            foreach(var item in reservations)used+=Area(item.Area);
            var area=ReserveArea(d,d.Monitor,frame,outer,used);
            if(area.IsEmpty)return false;
            reservations.Add(new Reservation {
                Area=area,
                StillValid=delegate {
                    Edges now;
                    uint currentPid;
                    return GetWindowThreadProcessId(h,out currentPid)==thread && currentPid==pid &&
                        GetForegroundWindow()!=h && IsWindowVisible(h) && !IsIconic(h) &&
                        GetWindowRect(h,out now) && now.Rect==outer;
                }
            });
            return true;
        }

        bool ReserveWindow(Desktop d, IntPtr h, Rectangle frame, Rectangle outer)
        {
            IntPtr foreground = GetForegroundWindow();
            if (d.Orbit || (foreground != d.Host && foreground != d.Shell && !Ours(foreground)) ||
                !QuietForeground(foreground) || GetAncestor(h, 2) != h || GetWindow(h, 4) != IntPtr.Zero)
                return false;
            uint pid = Owner(h);
            if (pid == 0 || pid == d.Pid || pid == GetCurrentProcessId() || pid == Owner(foreground))
                return false;
            var state = new WindowInfo { Size = (uint)Marshal.SizeOf(typeof(WindowInfo)) };
            if (!GetWindowInfo(h, ref state) || !Ordinary(state.Style, state.ExStyle, state.Status)) return false;
            IntPtr home = MonitorFromWindow(h, 0);
            var info = new Monitor { Size = Marshal.SizeOf(typeof(Monitor)) };
            if (home == IntPtr.Zero || !GetMonitorInfoW(home, ref info)) return false;
            long used = 0;
            foreach (var item in reservations) used += Area(item.Area);
            Rectangle area = ReserveArea(d, info.Area.Rect, frame, outer, used);
            if (area.IsEmpty) return false;
            reservations.Add(new Reservation {
                Area = area,
                StillValid = delegate {
                    Edges now;
                    return QuietForeground(foreground) && Owner(h) == pid && IsWindowVisible(h) &&
                        !IsIconic(h) && GetWindowRect(h, out now) && now.Rect == outer;
                }
            });
            return true;
        }

        // A layered window need not be an overlay. A regular app may use
        // one too. Keep foreground windows, task-switchable apps and normal
        // captioned/minimizable windows on the strict application path.
        static bool FloatingCandidate(uint style, uint extended, bool foreground)
        {
            const uint noActivate=0x08000000, tool=0x80, through=0x20, layered=0x80000;
            const uint app=0x40000, child=0x40000000, caption=0x00c00000, minimize=0x20000;
            if (foreground || (extended & app)!=0 || (style & child)!=0) return false;
            if ((extended & (noActivate|through))!=0) return true;
            if ((style & caption)==caption || (style & minimize)!=0) return false;
            return (extended & (tool|layered))!=0;
        }

        static string Shape(uint style, uint extended)
        {
            return ((extended & 0x08000000)!=0 ? "nonactivating" :
                    (extended & 0x80)!=0 ? "tool" : (style & 0x80000000)!=0 ? "popup" : "ordinary")
                + ((extended & 0x80000)!=0 ? "-layered" : "")
                + ((extended & 0x20)!=0 ? "-transparent" : "");
        }

        static IntPtr HitRoot(Point p)
        {
            IntPtr hit=WindowFromPoint(p);
            return hit==IntPtr.Zero ? IntPtr.Zero : GetAncestor(hit,2);
        }

        static bool ReceivesAtSamples(IntPtr h,Rectangle visible,Func<Point,IntPtr> rootAt=null)
        {
            if(rootAt==null) rootAt=HitRoot;
            // WS_EX_TRANSPARENT on its own is not an input guarantee.
            // Require the actual hit-test chain to agree. A full-screen
            // helper with per-pixel alpha can leave all these points free.
            for(int y=1;y<=3;y++) for(int x=1;x<=3;x++)
            {
                var p=new Point(visible.Left+visible.Width*x/4,visible.Top+visible.Height*y/4);
                IntPtr root=rootAt(p);
                if (root==IntPtr.Zero || root==h) return true;
            }
            return false;
        }

        // Keep actual clickable floating palettes clear of all generated
        // controls. This includes the outer resize border and a DPI margin.
        // There must remain an independent hit on Explorer (or its leased
        // wallpaper) in ListExposed, even if helpers span the probe grid.
        static Rectangle HelperArea(Desktop d,Rectangle outer,long used)
        {
            Rectangle visible=Rectangle.Intersect(d.Work,outer);
            if (visible.Width<=0 || visible.Height<=0) return Rectangle.Empty;
            var area=Rectangle.Intersect(d.Work,Rectangle.Inflate(visible,d.Margin,d.Margin));
            return used+Area(area)>Area(d.Work)/4 ? Rectangle.Empty : area;
        }

        bool AllowHelper(Desktop d,IntPtr h,Rectangle outer,uint style,uint extended)
        {
            if (!FloatingCandidate(style,extended,h==GetForegroundWindow())) return false;
            Rectangle visible=Rectangle.Intersect(d.Work,outer);
            if (visible.Width<=0 || visible.Height<=0) {++outside;return true;}
            if (!ReceivesAtSamples(h,visible))
            {
                ++passed;
                return true;
            }
            long used=0;
            foreach(var currentArea in helpers.Values) used+=Area(currentArea);
            Rectangle box=HelperArea(d,outer,used);
            if (box.IsEmpty || h==GetForegroundWindow()) return false;
            helpers[h]=box;
            bars.Add(box);
            ++isolated;
            return true;
        }
        string Summary(string detail)
        {
            if(detail==null && passed+isolated+local+outside==0)return null;
            return (detail==null?"":detail+" ")+"pass="+passed+" avoid="+isolated+" local="+local+" edge="+outside;
        }
        bool Uncovered(Desktop d, Inspection inspection = null)
        {
            passed=isolated=local=outside=0;
            // Win+D may raise the desktop over windows that are still visible
            // by style. Only inspect the Z-order above the actual icon host.
            reason = "window-order";
            IntPtr top = d.Host;
            for (int i = 0; ; i++)
            {
                if (i > 2048) return false;
                IntPtr h = GetWindow(top, 3);
                if (h == IntPtr.Zero) break;
                top = h;
                if (owned.Contains(h) || !IsWindowVisible(h) || IsIconic(h)) continue;
                if(inspection==null && OwnHint(h)){owned.Add(h);continue;}
                Edges rect;
                if (!GetWindowRect(h, out rect)) return false;
                if (!Overlaps(d.Monitor, rect.Rect)) continue;
                uint cloak;
                if (DwmGetWindowAttribute(h, 14, out cloak, 4) != 0)
                {
                    if (IsWindowVisible(h) && !IsIconic(h)) reason = "window-unknown";
                    return false;
                }
                if (cloak != 0) continue;
                // Invisible resize borders on a neighboring screen do not
                // count as an obstruction on this one.
                var outer = rect.Rect;
                Edges frame;
                bool confirmed = DwmGetWindowAttribute(h, 9, out frame, 16) == 0 &&
                    frame.Right > frame.Left && frame.Bottom > frame.Top;
                if (confirmed) rect = frame;
                string name = Class(h);
                bool tray = (name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd") && Owner(h) == d.Pid;
                string obstruction = Obstruction(d.Monitor, rect.Rect, tray, name == "#32768");
                if (obstruction == null) continue;
                if (obstruction == "taskbar") bars.Add(Rectangle.Intersect(d.Monitor, rect.Rect));
                else if (inspection == null)
                {
                    uint pid=Owner(h);
                    uint style=GetWindowLongW(h,-16), extended=GetWindowLongW(h,-20);
                    if (obstruction=="covered" && pid!=0 && name.Length>0 && name!="#32770")
                    {
                        // All top-level controls of this exact host, including
                        // lazy IME/tool windows and transient owned popups. A
                        // foreign window never becomes local by class name.
                        if (pid==GetCurrentProcessId() && ((extended&0x08000080)!=0 ||
                            Ours(GetWindow(h,4))))
                        {
                            owned.Add(h);++local;continue;
                        }
                        if (!Overlaps(d.Work,outer) && !Overlaps(d.Work,rect.Rect))
                        {
                            ++outside;continue;
                        }
                        if (!KnownTrayPopup(name,pid,d.Pid) && AllowHelper(d,h,outer,style,extended)) continue;
                        if (!d.Orbit && confirmed && (ReserveFolder(d,h,outer) || ReserveTrayPopup(d,h,name,outer) ||
                            ReserveInputHelper(d,h,name,rect.Rect,outer) ||
                            ReserveWindow(d,h,rect.Rect,outer) ||
                            ReserveForActor(d,h,rect.Rect,outer,style,extended))) continue;
                    }
                    // Diagnostic categories only. Never log a title, class,
                    // process name, coordinates, text, or user pixels.
                    Blocker=obstruction=="menu"?"menu":KnownTrayPopup(name,pid,d.Pid)?"tray-popup":
                        pid==d.Pid?"shell":pid==GetCurrentProcessId()?"local":
                        h==GetForegroundWindow()?"foreground":PossibleOverlay(h)?"overlay":"window";
                    Evidence=Summary("kind="+Shape(style,extended));
                    reason = obstruction;
                    return false;
                }
                else if (PossibleOverlay(h)) inspection.PossibleOverlay = true;
            }
            if (GetTopWindow(IntPtr.Zero) != top || GetShellWindow() != d.Shell) return false;
            if (inspection != null) { inspection.Complete = true; return false; }
            reason = d.Orbit ? "orbit-unconfirmed" : "list-unconfirmed";
            Evidence=Summary(null);
            return ListExposed(d);
        }

        // Only synthetic geometry and decisions. No Monitor, HWND, input,
        // accessibility, file or logging calls are made on this path.
        static void VerifyReservations()
        {
            if(!KnownTrayPopup("NotifyIconOverflowWindow",7,7) || !KnownTrayPopup("TopLevelWindowForOverflowXamlIsland",7,7) ||
               KnownTrayPopup("tooltips_class32",8,7) || KnownTrayPopup("tooltips_class32",0,0) ||
               KnownTrayPopup("#32768",7,7) || KnownTrayPopup("unknown",7,7))
                throw new InvalidOperationException("Tray popup identity");
            const uint window = 0x10cf0000;
            const uint popup=0x90000000, glass=0x080800a8;
            if (!FloatingCandidate(popup,glass,false) || !FloatingCandidate(popup,0x80000,false) ||
                FloatingCandidate(popup,glass,true) || FloatingCandidate(window,0x80000,false) ||
                FloatingCandidate(popup,0x80000|0x40000,false) || FloatingCandidate(window,0,false))
                throw new InvalidOperationException("Overlay classification");
            var probe=new Rectangle(-3200,-80,3200,2000);
            IntPtr overlay=(IntPtr)1, desktop=(IntPtr)2;
            var samples=new HashSet<Point>();
            if (ReceivesAtSamples(overlay,probe,p=>{samples.Add(p); return desktop;}) || samples.Count!=9 ||
                !ReceivesAtSamples(overlay,probe,p=>p==new Point(-800,1420) ? overlay : desktop) ||
                !ReceivesAtSamples(overlay,probe,p=>p==new Point(-1600,920) ? IntPtr.Zero : desktop))
                throw new InvalidOperationException("Physical overlay probes");
            if (!TransientInput("icons-pending",null) || !TransientInput("covered","local") ||
                !TransientInput("covered","overlay") || TransientInput("covered","foreground") ||
                TransientInput("inactive",null) || TransientInput("desktop-unavailable",null))
                throw new InvalidOperationException("IME continuity");
            if (!Ordinary(window, 0, 0) || Ordinary(0, 0, 0) || Ordinary(window, 0, 1) ||
                Ordinary(window | 0x80000000, 0, 0) || Ordinary(window | 0x01000000, 0, 0) ||
                Ordinary(window, 0x80000, 0) || Ordinary(window, 0x08000000, 0) ||
                Ordinary(window, 0x20, 0) || Ordinary(window, 8, 0))
                throw new InvalidOperationException("Visibility unknown, popup, foreground or overlay");

            foreach (int dpi in new[] { 96, 120, 144, 168, 192, 216, 240, 288 })
            {
                int w = 1600 * dpi / 96, h = 1000 * dpi / 96;
                var screen = new Rectangle(-w, -180, w, h);
                var other = new Rectangle(0, 0, w, h);
                var work = new Rectangle(-w, -180, w, h - 48 * dpi / 96);
                var bar = Rectangle.FromLTRB(screen.Left, work.Bottom, screen.Right, screen.Bottom);
                var edge = new Rectangle(-1, 0, 20, 20);
                var outer = Rectangle.Inflate(edge, 4, 4);
                var d = new Desktop { Monitor = screen, Work = work, Margin = 8 * dpi / 96 };
                var smallInput=new Rectangle(work.Right-10*d.Margin,work.Bottom-4*d.Margin,8*d.Margin,3*d.Margin);
                if(!InputHelperAtEdge(d,smallInput,"Input",71,71,32,4) ||
                    InputHelperAtEdge(d,smallInput,"Input",72,71,32,4) ||
                    InputHelperAtEdge(d,smallInput,"Input",71,71,4,4) ||
                    InputHelperAtEdge(d,smallInput,"unknown",71,71,32,4) ||
                    InputHelperAtEdge(d,new Rectangle(-w/2,h/2,30,20),"Input",71,71,32,4) ||
                    InputHelperAtEdge(d,work,"Input",71,71,32,4))
                    throw new InvalidOperationException("Local auxiliary input exclusion");
                var reserved = ReserveArea(d, other, edge, outer, 0);
                var corner = new Rectangle(screen.Left + 20, screen.Top + 20, 240, 100);
                if (!ForegroundApplication(window,0,corner,screen) ||
                    !ForegroundApplication(window,0x80000,work,screen) ||
                    !ForegroundApplication(popup,0x40000,corner,screen) ||
                    !ForegroundApplication(popup,0x80000,work,screen) ||
                    ForegroundApplication(popup,glass,work,screen) ||
                    ForegroundApplication(popup,0x80,corner,screen) ||
                    ForegroundApplication(window,0,other,screen))
                    throw new InvalidOperationException("Dock foreground application vs auxiliary");
                var palette=HelperArea(d,corner,0);
                if(!palette.Contains(corner) || !HelperArea(d,work,0).IsEmpty ||
                    !HelperArea(d,corner,Area(work)/4).IsEmpty || !HelperArea(d,bar,0).IsEmpty ||
                    !HelperArea(d,other,0).IsEmpty)
                    throw new InvalidOperationException("Non-activating helper exclusion");
                var local = ReserveArea(d, screen, corner, corner, Area(reserved));
                if (reserved.Width != d.Margin + 5 || reserved.Right != 0 || !reserved.Contains(-1, 0) ||
                    !local.Contains(corner) || !ReserveArea(d, screen, edge, outer, 0).IsEmpty ||
                    !ReserveArea(d, new Rectangle(2, 0, w, h), edge, outer, 0).IsEmpty ||
                    !ReserveArea(d, screen, work, work, 0).IsEmpty ||
                    !ReserveArea(d, screen, corner, corner, Area(work) / 4).IsEmpty)
                    throw new InvalidOperationException("Visibility adjacent and partial geometry");
                using (var v = new DesktopVisibility())
                {
                    var icon = new Rectangle(screen.Left + w / 2, 0, 64, 64);
                    var free = new Rectangle(-300, 20, 100, 80);
                    int stamp = Environment.TickCount;
                    bool valid = true;
                    v.current = d;
                    v.latest = new Reading { Desktop = d, Start = stamp, Padded = new[] { icon } };
                    v.observed = stamp;
                    v.available = true;
                    v.bars.Add(palette);
                    v.helpers.Add((IntPtr)1,palette);
                    if (v.Free(corner) || !v.Free(free) || !v.RetainInput(corner,true) || v.RetainInput(icon,true))
                        throw new InvalidOperationException("IME helper follows existing editor only");
                    v.helpers.Clear();
                    v.bars.Clear();
                    v.bars.Add(bar);
                    v.reservations.Add(new Reservation { Area = reserved, StillValid = () => valid });
                    v.reservations.Add(new Reservation { Area = local, StillValid = () => valid });
                    Rectangle[] snapshot = v.Obstacles();
                    if (!v.Partial || snapshot == null || snapshot.Length != 4 || snapshot[0] != icon ||
                        snapshot[1] != bar || snapshot[2] != reserved || snapshot[3] != local)
                        throw new InvalidOperationException("Visibility obstacle snapshot");
                    Array.Clear(snapshot, 0, snapshot.Length);
                    if (!v.Free(free) || v.Free(corner) || v.Free(icon) || v.Free(bar) ||
                        v.Free(new Rectangle(-1, 0, 1, 1)) || v.Free(new Rectangle(-5, 0, 1, 1)))
                        throw new InvalidOperationException("Visibility protected boundaries");
                    v.selecting = true;
                    if (v.Free(free) || v.Obstacles() != null) throw new InvalidOperationException("Visibility held drag");
                    v.selecting = false;
                    valid = false;
                    if (v.Free(free) || v.Obstacles() != null) throw new InvalidOperationException("Visibility stale geometry");
                    d.IsWallpaper = handle => true;
                    if (!ReserveArea(d, other, edge, outer, 0).IsEmpty || !ReserveArea(d, screen, corner, corner, 0).IsEmpty)
                        throw new InvalidOperationException("Visibility no partial Orbit");
                }
            }
        }

        internal static string VerifyPolicy()
        {
            VerifyReservations();
            var display = new Rectangle(-1920, -180, 1920, 1080);
            var other = new Rectangle(0, 0, 2560, 1440);
            var tray = new Rectangle(-1920, 860, 1920, 40);
            var popup = new Rectangle(-5, 4, 180, 140);
            if (Obstruction(display, other, false, false) != null ||
                Obstruction(display, other, false, true) != null ||
                Obstruction(display, tray, true, false) != "taskbar" ||
                Obstruction(display, tray, false, false) != "covered" ||
                Obstruction(display, popup, false, true) != "menu" ||
                Obstruction(display, new Rectangle(-1, 0, 20, 20), false, false) != "covered")
                throw new InvalidOperationException("Visibility monitor isolation");
            if (!Exposed(Hits.List) || !Exposed(Hits.List | Hits.Local) ||
                Exposed(Hits.Local) || Exposed(Hits.None) || Exposed(Hits.List | Hits.Unknown))
                throw new InvalidOperationException("Visibility desktop hit evidence");
            for (int i = 0; i < 16; i++)
            {
                Hits sample = (Hits)i;
                if (Exposed(sample, true) != (sample == Hits.Wallpaper || sample == (Hits.Wallpaper | Hits.Local)) ||
                    Exposed(sample) != (sample == Hits.List || sample == (Hits.List | Hits.Local)) ||
                    OrbitTarget(sample) != (sample == Hits.Local || sample == Hits.Wallpaper))
                    throw new InvalidOperationException("Visibility Orbit hit isolation");
            }
            if (DisplayPolicy(false, false) != "visible" || DisplayPolicy(false, true) != "visible" ||
                DisplayPolicy(true, false) != "selection" || DisplayPolicy(true, true) != "visible")
                throw new InvalidOperationException("Visibility selection continuity");

            using (var v = new DesktopVisibility())
            {
                int stamp = Environment.TickCount;
                v.current = new Desktop { Monitor = display, Work = display };
                v.latest = new Reading { Desktop = v.current, Start = stamp,
                    Padded = new[] { new Rectangle(-80, 0, 60, 80) } };
                v.bars.Add(tray);
                v.observed = stamp;
                v.available = true;
                if (!v.Free(new Rectangle(-480, 120, 100, 50)) || v.Free(tray) || v.Free(other) ||
                    v.Free(new Rectangle(-100, 20, 30, 15)))
                    throw new InvalidOperationException("Visibility reserved geometry");
                v.latest.Start = unchecked(stamp - ExpireMs - 1);
                if (v.Free(new Rectangle(-480, 120, 100, 50)) || v.Icons.Length != 0 || v.Obstacles() != null ||
                    v.Observe(display, null, false) || v.Reason != "inactive")
                    throw new InvalidOperationException("Visibility stale or disabled");

                var old = new Desktop { Monitor = display, Work = display };
                var icon = new Rectangle(-80, 0, 60, 80);
                var delayed = new Reading { Desktop = old, Start = stamp, Padded = new[] { icon } };
                v.current = old;
                v.latest = delayed;
                v.tested = icon.Location;
                v.available = true;
                v.EnterMode(true);
                if (v.current != null || v.latest != null || v.tested.HasValue || v.available)
                    throw new InvalidOperationException("Visibility Orbit invalidation");
                bool leased = true;
                var surface = new IntPtr(11);
                v.current = new Desktop { Monitor = display, Work = display, Wallpaper = surface,
                    IsWallpaper = h => leased && h == surface };
                v.bars.Add(tray);
                v.observed = Environment.TickCount;
                v.available = true;
                Point hitPoint;
                if (!v.Free(icon) || v.Free(tray) || v.Free(other) || v.Icons.Length != 0 ||
                    v.Obstacles() == null || v.Obstacles().Length != 1 || v.Obstacles()[0] != tray ||
                    v.OverIcon(out hitPoint) || v.pending != null)
                    throw new InvalidOperationException("Visibility Orbit geometry");
                leased = false;
                if (v.Free(icon) || v.Obstacles() != null) throw new InvalidOperationException("Visibility Orbit lease return");
                v.EnterMode(false);
                if (v.current != null || v.latest != null || v.available)
                    throw new InvalidOperationException("Visibility native recheck");
                v.current = new Desktop { Monitor = display, Work = display };
                v.available = true;
                v.latest = delayed;
                if (v.Free(new Rectangle(-480, 120, 100, 50)) || v.Icons.Length != 0 ||
                    v.ObserveOrbit(display, null, null) || v.Reason != "orbit-inactive")
                    throw new InvalidOperationException("Visibility stale native identity");
            }
            return "PASS display isolation, taskbar, popup, list hits, drag, reserved space, expiry and disable, " +
                "floating helpers, focused input continuity, foreground Dock isolation, " +
                "Orbit hit isolation, geometry, lease return and native recheck, " +
                "8 scales of adjacent 1px and partial reservations, snapshots and invalidation";
        }

        static bool PossibleOverlay(IntPtr h)
        {
            uint style = GetWindowLongW(h, -20);
            if ((style & 0x20) != 0 || (style & 0x08200000) == 0x08200000) return true;
            if ((style & 0x80000) == 0) return false;
            uint key, flags;
            byte alpha;
            return !GetLayeredWindowAttributes(h, out key, out alpha, out flags) || flags != 2 || alpha != 255;
        }

        // Explicit read-only diagnostic only. No controller, UI, input or logging.
        // Require the same independent internal panel and a foreground app.
        // Return pass bits only, never any monitor or item identifiers/geometry.
        internal static string CheckStage = "guard";
        internal static int CheckForTest()
        {
            CheckStage = "dpi";
            IntPtr old = SetThreadDpiAwarenessContext(new IntPtr(-4));
            if (old == IntPtr.Zero) return 0;
            try
            {
                CheckStage = "internal-panel";
                var screens = System.Windows.Forms.Screen.AllScreens;
                if (screens.Length != 1 || System.Windows.Forms.SystemInformation.TerminalServerSession ||
                    !PanelIdentity.IsInternal(screens[0])) return 0;
                CheckStage = "locate";
                Desktop d = Locate(screens[0].Bounds);
                if (d == null) return 0;
                CheckStage = "foreground";
                IntPtr foreground = GetForegroundWindow();
                Edges r;
                if (d == null || foreground == IntPtr.Zero || foreground == d.Host || foreground == d.Shell ||
                    !IsWindowVisible(foreground) || IsIconic(foreground) ||
                    !GetWindowRect(foreground, out r) || !r.Rect.IntersectsWith(d.Work) ||
                    Class(foreground) == "Shell_TrayWnd" || Class(foreground) == "Shell_SecondaryTrayWnd") return 0;
                using (var audit = new DesktopVisibility())
                {
                    CheckStage = "window-order";
                    audit.current = d;
                    var scan = new Inspection();
                    audit.Uncovered(d, scan);
                    int bits = 1;
                    if (scan.Complete && !scan.PossibleOverlay) bits |= 4;
                    Rectangle[] prior = null;
                    for (int pass = 0; pass < 2; ++pass)
                    {
                        CheckStage = "screen-change";
                        if (GetForegroundWindow() != foreground || GetShellWindow() != d.Shell ||
                            System.Windows.Forms.Screen.AllScreens.Length != 1 ||
                            !PanelIdentity.IsInternal(screens[0])) return 0;
                        audit.Start(d, null);
                        CheckStage = "timeout";
                        if (!audit.pending.Wait(1500)) return bits;
                        CheckStage = audit.pending.Result.Stage;
                        Rectangle[] raw = audit.pending.Result.Raw;
                        if (raw == null || raw.Length == 0 || !Intersects(raw, d.Work)) return bits;
                        if (prior != null)
                        {
                            CheckStage = "changed";
                            if (raw.Length != prior.Length) return bits;
                            for (int i = 0; i < raw.Length; i++) if (raw[i] != prior[i]) return bits;
                        }
                        prior = raw;
                    }
                    bits |= 2;
                    // Probe MSAA geometry only. No cursor, input dispatch,
                    // desktop activation, title lookup or pixel inspection.
                    CheckStage = "icon-hit";
                    foreach (Rectangle item in prior)
                    {
                        var p = new Point(item.Left + item.Width / 2, item.Top + item.Height / 3);
                        if (!d.Work.Contains(p)) continue;
                        if (GetForegroundWindow() != foreground || GetShellWindow() != d.Shell ||
                            System.Windows.Forms.Screen.AllScreens.Length != 1 ||
                            !PanelIdentity.IsInternal(screens[0])) return 0;
                        audit.Start(d, p);
                        if (audit.pending.Wait(1200) && audit.pending.Result.Hit) bits |= 8;
                        break;
                    }
                    return GetForegroundWindow() == foreground ? bits : 0;
                }
            }
            finally { SetThreadDpiAwarenessContext(old); }
        }

        static uint Owner(IntPtr h)
        {
            uint id;
            return h != IntPtr.Zero && GetWindowThreadProcessId(h, out id) != 0 ? id : 0;
        }

        static string Class(IntPtr h)
        {
            var buffer = new StringBuilder(64);
            return GetClassNameW(h, buffer, buffer.Capacity) > 0 ? buffer.ToString() : "";
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Edges
        {
            public int Left, Top, Right, Bottom;
            internal Rectangle Rect { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Monitor { public int Size; public Edges Area, Work; public uint Flags; }
        [StructLayout(LayoutKind.Sequential)]
        struct WindowInfo
        {
            public uint Size;
            public Edges Window, Client;
            public uint Style, ExStyle, Status, BorderX, BorderY;
            public ushort Atom, Version;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Gui
        {
            public int Size, Flags;
            public IntPtr Active, Focus, Capture, Menu, Move, Caret;
            public Edges Rect;
        }
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll", ExactSpelling = true)] static extern uint GetWindowLongW(IntPtr h, int index);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(
            IntPtr h, out uint key, out byte alpha, out uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint relation);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint relation);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Edges rect);
        [DllImport("user32.dll")] static extern bool GetWindowInfo(IntPtr h, ref WindowInfo info);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint id, ref Gui info);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point, uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll", ExactSpelling = true)] static extern bool GetMonitorInfoW(IntPtr h, ref Monitor info);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int GetClassNameW(IntPtr h, StringBuilder name, int capacity);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string name, string title);
        [DllImport("shcore.dll")] static extern int GetScaleFactorForMonitor(IntPtr h, out int percent);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, uint key, out uint cloak, uint size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, uint key, out Edges rect, uint size);
        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h, uint id,
            ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IAccessible acc);
        [DllImport("oleacc.dll")] static extern int AccessibleChildren(IAccessible parent, int first, int count,
            [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.Struct, SizeParamIndex = 2)]
            object[] children, out int received);
    }
}
