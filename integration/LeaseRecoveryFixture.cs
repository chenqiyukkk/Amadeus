// Memory-only twins for the native calls removed by test-lease-recovery.py.
// Handles, ticks, display paths and catalog entries are synthetic integers.
namespace Amadeus.OrbitV2
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Text;

    internal sealed partial class WallpaperLease
    {
        static readonly IntPtr ShellId=(IntPtr)101, ViewId=(IntPtr)102, ListId=(IntPtr)103,
            Art=(IntPtr)104, WorkerId=(IntPtr)105;
        static readonly Rectangle ScreenArea=new Rectangle(0,0,3200,2000);
        static class Environment { public static int TickCount; }
        enum Result { Apply, Reject, Unchanged }
        static Result lower, hide;
        static bool front, visible, staleView, badHit, selected, lostOutput, changedIdentity;
        static bool unsafeStyle, foreign, sawHidden, sawOrdered, inherited, reorderAtFrame, reorderAtCheck;
        static int events, monitors, queries, orderReads;
        static uint bits, outputs;
        static readonly List<string> trace=new List<string>();
        static readonly List<string> notes=new List<string>();

        static void Reset()
        {
            front=staleView=badHit=selected=lostOutput=changedIdentity=false;
            unsafeStyle=foreign=sawHidden=sawOrdered=false;
            inherited=reorderAtFrame=reorderAtCheck=false;
            visible=true; bits=Passive; outputs=1; monitors=1; events=queries=orderReads=0;
            lower=hide=Result.Apply;
            Environment.TickCount=17000;
            trace.Clear();
            EmergencyDetach=delegate(IntPtr handle) {
                Own(handle); events++;trace.Add("fault");
            };
        }
        static void Own(IntPtr h) { if(h!=Art)foreign=true; }
        static uint GetCurrentThreadId() {return 50;}
        static uint GetCurrentProcessId() {return 60;}
        static uint GetWindowThreadProcessId(IntPtr handle,out uint pid)
        {
            pid=handle==Art?60u:(staleView && handle==ViewId?71u:70u);
            return handle==Art?50u:51u;
        }
        static int GetSystemMetrics(int which) {return which==80?monitors:0;}
        static IntPtr MonitorFromWindow(IntPtr handle,uint flags) {return (IntPtr)500;}
        static bool GetMonitorInfoW(IntPtr handle,ref MonitorInfo info)
        {
            info.Area.Right=ScreenArea.Width;info.Area.Bottom=ScreenArea.Height;return true;
        }
        static int GetDisplayConfigBufferSizes(uint flags,out uint paths,out uint modes)
        {
            paths=outputs;modes=2;return 0;
        }
        static int QueryDisplayConfig(uint flags,ref uint paths,DisplayPath[] results,
            ref uint modes,DisplayMode[] unused,IntPtr topology)
        {
            queries++;
            if(lostOutput)return 1;
            for(int i=0;i<results.Length;i++) {
                results[i].Technology=11;results[i].Flags=1;
                results[i].TargetId=changedIdentity?7u:(uint)i;
            }
            return 0;
        }
        static IntPtr GetShellWindow(){return ShellId;}
        static IntPtr SendMessageTimeoutW(IntPtr h,uint msg,IntPtr a,IntPtr b,uint flags,uint wait,out UIntPtr count)
        {
            if(h!=ListId || msg!=0x1000+50 || a!=IntPtr.Zero || b!=IntPtr.Zero)foreign=true;
            count=new UIntPtr(selected?1u:0u);return (IntPtr)1;
        }
        static bool IsWindowVisible(IntPtr h)
        {
            if(h==Art && !visible)sawHidden=true;
            return h!=Art || (visible && !(inherited && trace.Contains("hide")));
        }
        static bool IsWindowEnabled(IntPtr h){return true;}
        static bool IsChild(IntPtr p,IntPtr h){return p==ViewId && h==ListId;}
        static IntPtr GetParent(IntPtr h)
        {
            return h==ListId?ViewId:h==ShellId?IntPtr.Zero:ShellId;
        }
        static IntPtr GetWindow(IntPtr h,uint which)
        {
            if(which==FirstChild)return h==ShellId?(front?Art:ViewId):IntPtr.Zero;
            if(h==ViewId) {
                if(!front && trace.Contains("lower")) {
                    if(++orderReads==2 && reorderAtCheck)front=true;
                    sawOrdered=!front;
                }
                return front?WorkerId:Art;
            }
            if(h==Art)return front?ViewId:WorkerId;
            return IntPtr.Zero;
        }
        static bool GetWindowRect(IntPtr h,out Edges rect)
        {
            rect=new Edges{Right=ScreenArea.Width,Bottom=ScreenArea.Height};return true;
        }
        static IntPtr WindowFromPoint(Point point)
        {
            if(front && badHit)return WorkerId;
            return front && visible && (bits&Transparent)==0 ? Art : ListId;
        }
        static int GetClassNameW(IntPtr h,StringBuilder name,int capacity)
        {
            name.Append(h==ShellId?"Progman":h==ViewId?"SHELLDLL_DefView":h==ListId?"SysListView32":"WorkerW");
            return name.Length;
        }
        static IntPtr FindWindowExW(IntPtr h,IntPtr from,string type,string text){return ListId;}
        static bool GetLayeredWindowAttributes(IntPtr h,out uint key,out byte alpha,out uint flags)
        {
            key=0;alpha=255;flags=2;return true;
        }
        static uint GetWindowLongW(IntPtr h,int key)
        {
            if(h==ShellId)return NoRedirection;
            if(h==ViewId)return Layered;
            return key==Style?Child|(visible?0x10000000u:0u):bits;
        }
        static uint SetWindowLongW(IntPtr h,int key,uint style)
        {
            Own(h);
            uint prev=bits;
            if((style&Transparent)!=0) {
                // Check the instant the write is attempted, not just final state.
                if((front&&visible) || (!sawOrdered&&!sawHidden))unsafeStyle=true;
                trace.Add("pass");
            } else trace.Add("block");
            bits=style;
            return prev;
        }
        static bool SetWindowPos(IntPtr h,IntPtr after,int left,int top,int w,int ht,uint flags)
        {
            Own(h);
            if((flags&Hide)!=0) {
                trace.Add("hide");
                if(hide==Result.Apply)visible=false;
                return hide!=Result.Reject;
            }
            if((flags&SameOrder)!=0){trace.Add("frame");if(reorderAtFrame)front=true;return true;}
            if(after==ViewId) {
                trace.Add("lower");
                if(lower==Result.Apply)front=false;
                return lower!=Result.Reject;
            }
            trace.Add("raise");front=true;return true;
        }

        static void Require(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException(message);
        }
        static WallpaperLease Acquire()
        {
            var grant=TryAcquire(Art,ScreenArea);
            Require(grant!=null && grant.Healthy && grant.ContainsWindow(Art) && grant.SelectionClear() &&
                front && visible && (bits&Transparent)==0 && WindowFromPoint(Point.Empty)==Art,"raise");
            return grant;
        }
        static void Released(WallpaperLease grant,int faults)
        {
            grant.Dispose();
            int n=trace.Count;
            grant.Dispose();
            Require(n==trace.Count && !grant.Healthy && !grant.ConfirmInput() && !grant.ContainsWindow(Art) &&
                !grant.SelectionClear(),"stale-input-or-repeat-release");
            Require(events==faults,"fault-notification-count");
        }
        static void Revoke(WallpaperLease grant)
        {
            Require(events==1,"missing-synchronous-fault");
            outputs=1;lostOutput=changedIdentity=staleView=false;monitors=1;
            Require(!grant.Healthy && !grant.ConfirmInput() && !grant.ContainsWindow(Art) && !grant.SelectionClear(),
                "restoring-device-revived-stale-grant");
            Released(grant,1);
        }
        static void Lowering(Result position,Result hiding)
        {
            var grant=Acquire();
            lower=position;hide=hiding;
            Released(grant,1);
            Require(trace.Contains("lower") && trace.Contains("hide"),"fallback-not-attempted");
            if(hiding==Result.Apply)
                Require(!visible && sawHidden && bits==Passive,"hidden-fallback");
            else
                Require(front && visible && (bits&Transparent)==0 && !trace.Contains("pass"),"visible-pass-through");
        }

        static int failed;
        static void Case(string title,Action run)
        {
            Reset();
            string problem=null;
            try {
                run();
                Require(!foreign,"foreign-handle-write");
                Require(!unsafeStyle,"pass-before-confirmation");
            } catch(Exception ex) {
                problem=ex is InvalidOperationException?ex.Message:ex.GetType().Name;
                failed++;
            } finally { EmergencyDetach=null; }
            notes.Add((problem==null?"PASS ":"FAIL ")+title+
                " events="+events+" queries="+queries+" ops="+String.Join(">",trace)+
                (problem==null?"":" reason="+problem));
        }

        internal static string RunFixture()
        {
            failed=0;notes.Clear();
            Case("registered-callback-required",delegate {
                EmergencyDetach=null;
                Require(TryAcquire(Art,ScreenArea)==null && trace.Count==0,"unreported-lease");
            });
            Case("normal-release-repeat",delegate {
                var grant=Acquire();Released(grant,0);
                Require(!front && visible && sawOrdered && bits==Passive && WindowFromPoint(Point.Empty)==ListId &&
                    trace.IndexOf("lower")<trace.IndexOf("pass"),"release-order");
            });
            Case("blocked-selection",delegate {
                selected=true;Require(TryAcquire(Art,ScreenArea)==null && trace.Count==0,"selection");
            });
            Case("initial-mirror",delegate {
                outputs=2;Require(TryAcquire(Art,ScreenArea)==null && trace.Count==0,"initial-mirror");
            });
            Case("failed-lower-then-hide",()=>Lowering(Result.Reject,Result.Apply));
            Case("ineffective-lower-then-hide",()=>Lowering(Result.Unchanged,Result.Apply));
            Case("failed-lower-and-hide",()=>Lowering(Result.Reject,Result.Reject));
            Case("ineffective-lower-and-hide",()=>Lowering(Result.Unchanged,Result.Unchanged));
            Case("inherited-invisibility-only",delegate {
                inherited=true;Lowering(Result.Reject,Result.Unchanged);
            });
            Case("order-lost-before-style",delegate {
                var grant=Acquire();reorderAtCheck=true;Released(grant,1);
                Require(front && !trace.Contains("pass"),"second-order-check");
            });
            Case("order-lost-during-frame",delegate {
                var grant=Acquire();reorderAtFrame=true;Released(grant,1);
                Require(front && (bits&Transparent)==0 && trace.Contains("pass"),"missing-reblock");
            });
            Case("reentrant-fault",delegate {
                WallpaperLease grant=null;
                EmergencyDetach=delegate(IntPtr h) {
                    Own(h);events++;trace.Add("fault");
                    Require(!grant.Healthy && !grant.ConfirmInput() && !grant.SelectionClear() &&
                        !grant.ContainsWindow(Art),"revocation-before-callback");
                    grant.Dispose();
                };
                grant=Acquire();outputs=2;lower=hide=Result.Reject;
                Require(!grant.ConfirmInput(),"mirror-lease");
                Released(grant,1);
            });
            Case("cached-emergency-callback",delegate {
                var grant=Acquire();EmergencyDetach=null;lower=hide=Result.Reject;Released(grant,1);
                Require(!trace.Contains("pass"),"unconfirmed-pass");
            });
            Case("raise-rollback-double-failure",delegate {
                badHit=true;lower=hide=Result.Reject;
                Require(TryAcquire(Art,ScreenArea)==null && front && visible && !trace.Contains("pass") &&
                    events==1,"invalid-rollback");
            });
            Case("view-identity-changed",delegate {
                var grant=Acquire();staleView=true;
                Require(!grant.Healthy && events==1,"foreign-view");
                Released(grant,1);Require(!visible && !trace.Contains("lower"),"stale-view-used");
            });
            Case("mirror-immediate-confirm",delegate {
                var grant=Acquire();outputs=2;
                Require(!grant.ConfirmInput(),"input-on-mirror");Revoke(grant);
            });
            Case("mirror-periodic-health",delegate {
                var grant=Acquire();int n=queries;
                for(int i=0;i<24;i++) {
                    Environment.TickCount+=30;
                    Require(grant.Healthy,"short-lease");
                }
                Require(n==queries,"display-polled-every-tick");
                outputs=2;Environment.TickCount+=281;
                Require(!grant.Healthy,"stale-mirror");Revoke(grant);
            });
            Case("mirror-uptime-wrap",delegate {
                Environment.TickCount=Int32.MaxValue-400;
                var grant=Acquire();outputs=2;
                Environment.TickCount=unchecked(Environment.TickCount+1100);
                Require(!grant.Healthy,"clock-wrap");Revoke(grant);
            });
            Case("changed-target-same-geometry",delegate {
                var grant=Acquire();changedIdentity=true;
                Require(!grant.ConfirmInput(),"target-swap");Revoke(grant);
            });
            Case("display-query-failure",delegate {
                var grant=Acquire();lostOutput=true;
                Require(!grant.ConfirmInput(),"display-query");Revoke(grant);
            });
            Case("extended-after-raise",delegate {
                var grant=Acquire();monitors=2;
                Require(!grant.Healthy,"extended-monitor");Revoke(grant);
            });
            foreach(string point in new[]{"normal","down","up","commit","bar"}) {
                string phase=point;
                Case("input-"+phase,delegate {
                    var grant=Acquire();
                    OrbitTheme.Scenario(grant,phase,()=>outputs=2);
                    if(phase=="normal") Released(grant,0);
                    else Revoke(grant);
                });
            }
            foreach (string input in new[]{"normal","down","up","commit","bar","selection","reduced",
                "hold","move","double","untrusted","stale","hide-failed","rollback-failed"}) {
                string phase=input;
                Case("v3-"+phase,delegate {
                    bool failedRelease=phase=="hide-failed" || phase=="rollback-failed";
                    if(failedRelease)lower=hide=Result.Reject;
                    if(phase=="rollback-failed")badHit=true;
                    int expected=failedRelease || phase=="down" || phase=="up" ||
                        phase=="bar" || phase=="commit" ? 1 : 0;
                    Amadeus.OrbitV3.DriftTheme.Scenario(Art,ScreenArea,phase,()=>outputs=2,()=>selected=true);
                    Require(events==expected,"v3-notification-count");
                    Require(failedRelease ? front && (bits&Transparent)==0 && !trace.Contains("pass") :
                        !front && bits==Passive && trace.Contains("pass"),"v3-withdrawal");
                });
            }
            Case("v3-tide-layout",Amadeus.OrbitV3.DriftTheme.LayoutChecks);
            notes.Add("RESULT cases="+notes.Count+" failed="+failed);
            return String.Join("\n",notes);
        }
    }

    // Real Receive / Authorized / OpenFromClick + real OrbitMotion. Cursor,
    // application windows, time and the catalog callback remain pure doubles.
    internal sealed partial class OrbitTheme
    {
        sealed class OrbitWindow {
            internal int Index;
            internal IntPtr Handle=(IntPtr)300;
            internal Rectangle Box=new Rectangle(30,30,68,68);
            internal bool UnderPointer(){return true;}
            internal static bool DesktopOrHost(){return true;}
        }
        static class OrbitVisual { internal static int Part(Rectangle box,Point point){return 4;} }
        static class SystemInformation { internal static Size DragSize {get{return new Size(4,4);}} }
        sealed class Clock {internal long ElapsedMilliseconds=500;}
        sealed class Catalog {
            internal sealed class Item {internal string Id="synthetic";}
            internal readonly Item[] Items={new Item()};
            internal Action BeforeCommit;
            internal int requested,accepted;
            internal bool Open(string id,IntPtr h,Func<bool> confirm) {
                requested++;
                if(BeforeCommit!=null)BeforeCommit();
                if(!confirm())return false;
                accepted++;return true;
            }
        }
        bool disposed=false,stopping=false,powerSave=false,paused=false;
        int part=-1,downPart=-1;
        long observed=500;
        readonly Clock clock=new Clock();
        readonly Dictionary<int,OrbitWindow> tiles=new Dictionary<int,OrbitWindow>();
        readonly OrbitWindow bar=new OrbitWindow{Index=OrbitMotion.Controls};
        readonly Catalog catalog=new Catalog();
        WallpaperLease lease;
        OrbitMotion motion;
        bool permitted(){return true;}
        void notice(string message){}
        void Fail(string message){throw new InvalidOperationException("receive-exception");}
        void Disable(){Enabled=false;}
        void Refresh(){throw new InvalidOperationException("unexpected-refresh");}
        internal static void Scenario(WallpaperLease grant,string phase,Action mirror)
        {
            var fixture=new OrbitTheme {lease=grant,Enabled=true};
            var layout=OrbitLayout.Create(new Rectangle(0,0,1920,1080),new Rectangle(800,130,300,780),
                Rectangle.Empty,1f,68,1);
            fixture.motion=new OrbitMotion(layout,1,120,500);
            fixture.tiles[0]=new OrbitWindow{Index=0};
            var tile=phase=="bar"?fixture.bar:fixture.tiles[0];
            if(phase=="down" || phase=="bar")mirror();
            var point=new Point(55,55);
            fixture.Receive(tile,0x201,point,true);
            if((phase=="down"||phase=="bar") && fixture.motion.Pressed!=OrbitMotion.None)
                throw new InvalidOperationException("accepted-invalid-down");
            if(phase=="up")mirror();
            if(phase=="commit")fixture.catalog.BeforeCommit=mirror;
            fixture.clock.ElapsedMilliseconds+=50;
            fixture.Receive(tile,0x202,point,true);
            if(fixture.catalog.requested!=((phase=="normal"||phase=="commit")?1:0) ||
               fixture.catalog.accepted!=(phase=="normal"?1:0) || !fixture.Enabled ||
               fixture.motion.Pressed!=OrbitMotion.None || fixture.motion.Busy)
                throw new InvalidOperationException("simulated-input-authorized-incorrectly");
        }
    }

    public static class RecoveryFixture {
        public static string Run(){return WallpaperLease.RunFixture();}
    }
}

namespace Amadeus.OrbitV3
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;

    // Keep the real HostCover -> WallpaperLease chain, DriftGuard, geometry,
    // motion and input methods. No WinForms types, external handles or devices.
    internal sealed partial class DriftTheme
    {
        sealed class OrbitWindow
        {
            internal int Index;
            internal IntPtr Handle=(IntPtr)500;
            internal Rectangle Box=new Rectangle(30,30,68,68);
            internal bool UnderPointer(){return true;}
            internal static bool DesktopOrHost(){return true;}
            internal static void ReleasePointer(IntPtr h){}
            internal void Dispose(){}
        }
        sealed class Clock {internal long ElapsedMilliseconds=500;}
        sealed class Timer {internal void Stop(){}}
        static class SystemInformation {internal static Size DragSize {get{return new Size(4,4);}}}
        static class OrbitVisual {internal static int Part(Rectangle box,Point p){return 4;}}
        sealed class Catalog
        {
            internal sealed class Item {internal string Id="synthetic";}
            internal readonly Item[] Items={new Item()};
            internal Action BeforeCommit;
            internal int accepted,attempts;
            internal bool Open(string id,IntPtr h,Func<bool> confirm)
            {
                attempts++;
                if(BeforeCommit!=null)BeforeCommit();
                if(!confirm())return false;
                accepted++;return true;
            }
        }
        readonly Func<bool> permitted;
        readonly Func<IntPtr,Rectangle,IDriftCover> prepare;
        readonly Action<double,double> gaze;
        readonly Action<string> notice;
        readonly Timer animation=new Timer();
        readonly Clock clock=new Clock();
        readonly Dictionary<int,OrbitWindow> tiles=new Dictionary<int,OrbitWindow>();
        readonly Catalog catalog=new Catalog();
        OrbitWindow bar=new OrbitWindow{Index=DriftMotion.Controls},plate;
        DriftGuard lease;
        DriftMotion motion;
        IntPtr pointer;
        Rectangle monitor;
        bool powerSave,disposed,paused,stopping,preparing,fault;
        long observed=500;
        int generation;
        DriftTheme(Func<bool> allowed,Action<double,double> look,Action<string> message,
            Func<IntPtr,Rectangle,IDriftCover> prepareCover)
        {
            permitted=allowed; gaze=look; notice=message; prepare=prepareCover;
        }
        void Disable(){Enabled=false;Suspend();}
        void Fail(string message){throw new InvalidOperationException("v3-receive-exception");}
        void Refresh(){throw new InvalidOperationException("v3-unexpected-refresh");}
        static void Need(bool value,string label){if(!value)throw new InvalidOperationException(label);}

        internal static void Scenario(IntPtr hwnd,Rectangle screen,string phase,Action mirror,Action select)
        {
            int looks=0;
            var f=new DriftTheme(()=>true,(x,y)=>{if(!Double.IsNaN(x))looks++;},s=>{});
            Need(!f.Enabled && !f.Active && f.style==CurrentStyle.Tide && f.sizeDip==68 &&
                f.seconds==132,"v3-initial-state");
            f.monitor=screen;
            f.EnableFromMenu();
            if(phase=="rollback-failed"){
                Need(!f.Acquire(hwnd,screen) && !f.Active,"v3-rollback");return;
            }
            Need(f.Acquire(hwnd,screen) && f.Healthy && f.ContainsWindow(hwnd),"v3-acquire");
            var layout=DriftLayout.Create(new Rectangle(0,0,1920,1080),new Rectangle(800,130,300,780),
                Rectangle.Empty,1f,f.sizeDip,new[]{"synthetic"},f.style);
            f.motion=new DriftMotion(layout,1,f.seconds,500);
            f.tiles[0]=new OrbitWindow{Index=0};
            var tile=phase=="bar"?f.bar:f.tiles[0];
            var p=new Point(55,55);
            if(phase=="down"||phase=="bar")mirror();
            f.Receive(tile,0x201,p,phase!="untrusted");
            if(phase=="up")mirror();
            if(phase=="selection")select();
            if(phase=="commit")f.catalog.BeforeCommit=mirror;
            if(phase=="move")tile.Box.Offset(1,0);
            if(phase=="reduced"){
                f.ConfigureMotion(CurrentStyle.Tide,true);
                Need(f.motion.Paused && f.motion.Pressed==DriftMotion.None,"v3-reduced-cancel");
                f.Look(0,tile.Box);
                Need(looks==0,"v3-reduced-gaze");
                f.motion.ClearInput(500);
                f.motion.Advance(590,true);
                Need(f.motion.Elapsed==0,"v3-reduced-motion");
                f.ConfigureMotion(CurrentStyle.Tide,false);
                Need(!f.motion.Paused,"v3-resume");
            }
            f.clock.ElapsedMilliseconds+=phase=="hold"?1101:phase=="stale"?381:50;
            if(phase=="hold")f.observed=f.clock.ElapsedMilliseconds;
            f.Receive(tile,0x202,p,true);
            if(phase=="double"){
                f.clock.ElapsedMilliseconds+=40;
                f.Receive(tile,0x201,p,true);
                f.clock.ElapsedMilliseconds+=40;
                f.Receive(tile,0x202,p,true);
            }
            int accepted=phase=="normal"||phase=="double"||phase=="hide-failed"?1:0;
            Need(f.catalog.accepted==accepted && f.catalog.attempts==(phase=="commit"?1:accepted) &&
                !f.motion.Busy && f.motion.Pressed==DriftMotion.None,"v3-input-count");
            if(phase=="down" || phase=="up" || phase=="commit" || phase=="bar" ||
                phase=="selection" || phase=="stale") Need(!f.Active,"v3-lease-survived");
            f.Suspend(); f.Suspend();
            if(phase=="hide-failed")Need(f.fault && !f.Enabled,"v3-unrecovered-fault");
            Need(!f.Active && !f.ContainsWindow(hwnd),"v3-stale-window");
        }

        internal static void LayoutChecks()
        {
            foreach(int dpi in new[]{100,125,150,175,200,225,250,300})
            {
                float scale=dpi/100f;
                Func<int,int,int,int,Rectangle> rect=(x,y,w,h)=>new Rectangle(
                    (int)Math.Round((x-1600)*scale),(int)Math.Round((y-100)*scale),
                    (int)Math.Round(w*scale),(int)Math.Round(h*scale));
                var work=rect(0,0,1600,820);
                var actor=rect(671,100,258,590);
                foreach(var card in new[]{rect(1140,134,440,610),rect(1200,400,268,44)}) {
                    var ids=new string[49];
                    for(int i=0;i<ids.Length;i++)ids[i]="sample"+i;
                    var layout=DriftLayout.Create(work,actor,card,scale,68,ids,CurrentStyle.Tide);
                    Need(layout!=null && !layout.Pager.IntersectsWith(card),"v3-layout");
                    foreach(double t in new[]{0,0.1,13,66,131.999,132,132.001,3456}) {
                        var seen=new HashSet<int>();
                        for(int page=0;page<layout.PageCount;page++){
                            var row=layout.Sample(page,t);
                            for(int i=0;i<row.Length;i++){
                                var b=row[i].Bounds;
                                Need(seen.Add(row[i].Index) && work.Contains(b) && !card.IntersectsWith(b) &&
                                    !actor.IntersectsWith(b) && !layout.Pager.IntersectsWith(b),"v3-overlap");
                                for(int k=0;k<i;k++)Need(!row[k].Bounds.IntersectsWith(b),"v3-collision");
                            }
                        }
                        Need(seen.Count==ids.Length,"v3-missing-items");
                    }
                }
            }
        }
    }
}
