// Wall-time sampling in this child only. No HWNDs, timer changes or enumeration.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
namespace Amadeus.OrbitV3 {
    internal static class Soak {
        static double P(double[] a, int n, double q) {
            Array.Sort(a,0,n); return a[(int)Math.Ceiling(n*q)-1];
        }
        static int Main(string[] args) {
            System.Threading.Thread.CurrentThread.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
            int duration=Int32.Parse(args[0])*1000;
            var ids=new string[14];
            for (int i=0;i<ids.Length;i++) ids[i]="synthetic-"+i;
            var work=new Rectangle(0,0,3200,1640);
            var actor=new Rectangle(1342,200,516,1180);
            var chat=new Rectangle(2280,268,880,1220);
            var layout=DriftLayout.Create(work,actor,chat,2,68,ids,CurrentStyle.Tide);
            if(layout==null || !layout.OpenWater || layout.PageCount!=1) return 2;
            var motion=new DriftMotion(layout,14,132,0);
            int n=0, gaps=0, missed=0, frozen=0, entries=0, updates=0, faults=0;
            var dt=new double[duration/32+5];
            var compute=new double[dt.Length];
            long now=0,next=0,last=0,lastMemory=-10000;
            var own=Process.GetCurrentProcess();
            long privateStart=own.PrivateMemorySize64,high=privateStart;
            var prev=motion.Slots();
            var start=own.TotalProcessorTime;
            var clock=Stopwatch.StartNew();
            while ((now=clock.ElapsedMilliseconds)<duration) {
                if (now<next) { Thread.Sleep((int)(next-now)); continue; }
                if(n>0) { dt[n-1]=now-last; if(dt[n-1]>=100) gaps++; }
                last=now; missed+=(int)((now-next)/32); next=(now/32+1)*32;
                int phase=(int)(now%30000);
                int target=phase>=5000 && phase<7500 ? (int)(now/30000)%14 : -1;
                long before=clock.ElapsedTicks;
                if(target>=0 && motion.Hover<0) {motion.Enter(target,now);entries++;}
                if(target<0 && motion.Hover>=0) motion.Leave(motion.Hover,now);
                motion.Paused=phase>=20000 && phase<23000;
                motion.Advance(now,false);
                var current=motion.Slots();
                compute[n++]=(clock.ElapsedTicks-before)*1000000.0/Stopwatch.Frequency;
                if(motion.Paused || motion.Held) frozen++;
                if(current.Length!=14) return 2;
                for (int i=0;i<current.Length;i++) {
                    Rectangle box=current[i].Bounds;
                    if(box!=prev[i].Bounds) {updates++; if(motion.Paused||motion.Held) faults++;}
                    if(!work.Contains(box)||box.IntersectsWith(actor)||box.IntersectsWith(chat)||box.IntersectsWith(layout.Pager)) faults++;
                    for(int j=0;j<i;j++) if(current[j].Bounds.IntersectsWith(box)) faults++;
                }
                prev=current;
                if(now-lastMemory>=10000) {
                    own.Refresh();high=Math.Max(high,own.PrivateMemorySize64);lastMemory=now;
                    Console.WriteLine("sample_ms={0} private_KiB={1} heap_KiB={2}",now,own.PrivateMemorySize64/1024,GC.GetTotalMemory(false)/1024);
                }
            }
            own.Refresh();
            if(n<2)return 2;
            Console.WriteLine("wall_ms={0} cpu_ms={1:0} count={2} missed_slots={3} gaps100ms={4} peak_delta_KiB={5}",clock.ElapsedMilliseconds,(own.TotalProcessorTime-start).TotalMilliseconds,n,missed,gaps,(high-privateStart)/1024);
            Console.WriteLine("interval_ms_p50={0} p95={1} p99={2} max={3}",P(dt,n-1,.5),P(dt,n-1,.95),P(dt,n-1,.99),P(dt,n-1,1));
            Console.WriteLine("logic_us_p50={0:0.00} p95={1:0.00} p99={2:0.00} max={3:0.00}",P(compute,n,.5),P(compute,n,.95),P(compute,n,.99),P(compute,n,1));
            Console.WriteLine("hover_entries={0} held_samples={1} moved_tiles={2} geometry_or_hold_errors={3}",entries,frozen,updates,faults);
            return faults==0 && updates>0 && entries>0 && frozen>0 ? 0 : 1;
        }
    }
}
