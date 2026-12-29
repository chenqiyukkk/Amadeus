// In-memory replacement for every native binding. All handles here are integers.
using System;
using System.Drawing;
using System.Text;
namespace Amadeus.OrbitV2 {
    internal sealed partial class WallpaperLease {
        static readonly IntPtr zero=IntPtr.Zero, host=(IntPtr)1, icons=(IntPtr)2, items=(IntPtr)3, art=(IntPtr)4, back=(IntPtr)5;
        static uint styleBits, outputCount, target;
        static int faults;
        static bool unreadable, reorderOnFrame;
        static bool inFront, visible, selection, refused, refuseLower, refuseHide, staleView, invalidHit;
        static int monitors, updates, selectionTimeout;
        static string calls;
        static readonly Rectangle screen=new Rectangle(0,0,3200,2000);
        static void Reset() {
            target=0; faults=0; unreadable=reorderOnFrame=false;
#if PATCHED
            EmergencyDetach=h=>{Need(h==art);++faults;};
#endif
            styleBits=Passive; outputCount=1; monitors=1; visible=true;
            inFront=selection=refused=refuseLower=refuseHide=staleView=invalidHit=false;
            updates=selectionTimeout=0; calls="";
        }
        static uint GetCurrentThreadId(){return 99;}
        static uint GetCurrentProcessId(){return 77;}
        static uint GetWindowThreadProcessId(IntPtr h,out uint pid){
            pid=h==art?77u:(h==icons && staleView?29u:22u);
            return h==art?99u:90u;
        }
        static int GetSystemMetrics(int index){return index==80?monitors:0;}
        static IntPtr MonitorFromWindow(IntPtr h,uint flags){return host;}
        static bool GetMonitorInfoW(IntPtr h,ref MonitorInfo info){
            info.Area.Right=screen.Width; info.Area.Bottom=screen.Height;return true;
        }
        static int GetDisplayConfigBufferSizes(uint flags,out uint n,out uint m){n=outputCount;m=2;return 0;}
        static int QueryDisplayConfig(uint flags,ref uint n,DisplayPath[] a,ref uint m,DisplayMode[] b,IntPtr topology){
            if(unreadable) return 5;
#if PATCHED
            a[0].TargetId=target;
#endif
            a[0].Flags=1;a[0].Technology=11;return 0;
        }
        static IntPtr GetShellWindow(){return host;}
        static IntPtr SendMessageTimeoutW(IntPtr h,uint m,IntPtr w,IntPtr l,uint flags,uint wait,out UIntPtr count){
            count=(UIntPtr)(selection?1u:0u);return selectionTimeout!=0?zero:items;
        }
        static bool IsWindowVisible(IntPtr h){return h!=art||visible;}
        static bool IsWindowEnabled(IntPtr h){return true;}
        static bool IsChild(IntPtr p,IntPtr h){return p==icons && h==items;}
        static IntPtr GetParent(IntPtr h){return h==items?icons:h==host?zero:host;}
        static IntPtr GetWindow(IntPtr h,uint which){
            if(which==FirstChild)return h==host?(inFront?art:icons):zero;
            if(h==icons)return inFront?back:art;
            if(h==art)return inFront?icons:back;
            return zero;
        }
        static bool GetWindowRect(IntPtr h,out Edges e){e=new Edges{Right=3200,Bottom=2000};return true;}
        static IntPtr WindowFromPoint(Point p){
            if(inFront && invalidHit)return back;
            return inFront && visible && (styleBits&Transparent)==0 ? art : items;
        }
        static int GetClassNameW(IntPtr h,StringBuilder s,int n){
            s.Append(h==host?"Progman":h==icons?"SHELLDLL_DefView":h==items?"SysListView32":"WorkerW");
            return s.Length;
        }
        static IntPtr FindWindowExW(IntPtr p,IntPtr after,string name,string title){return items;}
        static bool GetLayeredWindowAttributes(IntPtr h,out uint k,out byte alpha,out uint flags){
            k=0;alpha=255;flags=2;return true;
        }
        static uint GetWindowLongW(IntPtr h,int key){
            if(h==host)return NoRedirection;
            if(h==icons)return Layered;
            return key==Style?(Child | (visible?0x10000000u:0u)):styleBits;
        }
        static void Owned(IntPtr h){if(h!=art)throw new Exception("foreign-write");++updates;}
        static uint SetWindowLongW(IntPtr h,int key,uint bits){
            Owned(h);uint old=styleBits;styleBits=bits;
            calls+=(bits&Transparent)==0?"block ":"pass ";return old;
        }
        static bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int ht,uint flags){
            Owned(h);
            if((flags&Hide)!=0){calls+="hide ";if(refuseHide)return false;visible=false;return true;}
            if((flags&SameOrder)!=0){calls+="frame ";if(reorderOnFrame)inFront=true;return true;}
            if(after==icons){calls+="lower ";if(refuseLower)return false;inFront=false;return true;}
            calls+="raise ";if(refused)return false;inFront=true;return true;
        }
        static void Need(bool value){if(!value)throw new Exception("lease");}
#if PATCHED
        public static int Main(){
            try{return Cases()==0?0:1;}
            catch(Exception){Console.WriteLine("FAIL synthetic lease assertion");return 2;}
        }
#endif
        internal static int Cases() {
            Reset();var obj=TryAcquire(art,screen);
            Need(obj!=null && obj.Healthy && WindowFromPoint(Point.Empty)==art);
            obj.Dispose(); obj.Dispose();
            Need(!inFront && styleBits==Passive && calls=="block raise lower pass frame " && WindowFromPoint(Point.Empty)==items);
            Reset();selection=true;Need(TryAcquire(art,screen)==null && updates==0);
            Reset();selectionTimeout=1;Need(TryAcquire(art,screen)==null && updates==0);
            Reset();outputCount=2;Need(TryAcquire(art,screen)==null && updates==0);
            Reset();monitors=2;Need(TryAcquire(art,screen)==null && updates==0);
            Reset();refused=true;Need(TryAcquire(art,screen)==null && styleBits==Passive && !inFront);
            Reset();invalidHit=true;Need(TryAcquire(art,screen)==null && styleBits==Passive && !inFront);
            Reset();obj=TryAcquire(art,screen);staleView=true;Need(!obj.Healthy);obj.Dispose();Need(!visible);
            Reset();obj=TryAcquire(art,screen);monitors=2;Need(!obj.Healthy);obj.Dispose();Need(!inFront);
            Reset();obj=TryAcquire(art,screen);refuseLower=true;obj.Dispose();Need(!visible && styleBits==Passive);
            Console.WriteLine("PASS simulated lease: normal ordering, rejection, stale view, extended screen and lowering fallback");
            int gaps=0;
#if PATCHED
            Reset(); EmergencyDetach=null; Need(TryAcquire(art,screen)==null && updates==0);
            for(int reason=0;reason<3;reason++){
                for(int input=0;input<2;input++){
                    Reset();obj=TryAcquire(art,screen);Need(obj!=null);
                    outputCount=reason==0?2u:1u;target=reason==1?1u:0u;unreadable=reason==2;
                    if(input==0)obj.outputAt=unchecked(Environment.TickCount-1001);
                    Need(!(input==0?obj.Healthy:obj.ConfirmInput()));
                    Need(faults==1 && !obj.Healthy && !obj.ConfirmInput());
                    obj.Dispose(); Need(!inFront && styleBits==Passive && faults==1);
                }
            }
            Reset();obj=TryAcquire(art,screen);refuseLower=refuseHide=true;obj.Dispose();obj.Dispose();
            Need(faults==1 && inFront && visible && (styleBits&Transparent)==0 && !calls.Contains("pass"));
            Reset();obj=TryAcquire(art,screen);reorderOnFrame=true;obj.Dispose();
            Need(faults==1 && inFront && visible && (styleBits&Transparent)==0);
            Console.WriteLine("PASS patched lease: forced and periodic mirror, target and query failures, double failure blocks, post-frame re-block");
            for(int cause=0;cause<4;cause++){
                Reset();
                var g=new Amadeus.OrbitV3.DriftGuard(PrepareDrift(art,screen),()=>0L);
                invalidHit=cause>=2; refuseLower=refuseHide=(cause%2)==1;
                bool raised=g.Raise(); bool clean=g.Withdraw();
                Need(raised==(cause<2) && !g.Live && clean==g.Withdraw());
                if(cause%2==0){Need(clean && !inFront && faults==0);continue;}
                Need(inFront && visible && faults==1 && (styleBits&Transparent)==0);
                if(clean || !g.Fault){
                    ++gaps;
                    Console.WriteLine("ISSUE V3 adapter: post-raise rejection with failed lower+hide; clean="+clean+" Fault="+g.Fault+" inFront="+inFront+" visible="+visible+" blocked=True queued="+faults);
                }
            }
            Console.WriteLine("PASS V3 normal and rejected raises; active dispose failure retained input block");
#else
            Reset();obj=TryAcquire(art,screen);outputCount=2;
            if(!SingleOutput() && obj.Healthy){
                ++gaps;Console.WriteLine("ISSUE mock mirror after activation: still Healthy before host notification");
            }
            obj.Dispose();
            Reset();obj=TryAcquire(art,screen);refuseLower=refuseHide=true;obj.Dispose();
            if(inFront && visible && (styleBits&Transparent)!=0){
                ++gaps;Console.WriteLine("ISSUE mock lowering and hiding both fail: visible in front with pass-through style, "+calls.Trim());
            }
#endif
            return gaps;
        }
    }
}
