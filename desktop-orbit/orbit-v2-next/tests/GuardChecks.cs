using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Amadeus.OrbitV2;

namespace Amadeus.OrbitNext
{
    internal static class GuardChecks
    {
        internal static void Expect(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Dual guard: "+reason);
        }
        static string Id(int i) { return i.ToString("x32"); }
        static readonly Display Internal=new Display(Id(101),new Rectangle(0,0,3200,2000),
            new Rectangle(0,0,3200,1916),192,true);
        static readonly Display External=new Display(Id(102),new Rectangle(-2560,-120,2560,1440),
            new Rectangle(-2560,-120,2560,1380),144,false);
        internal static readonly Display[] Pair={Internal,External};

        internal static Item[] Rows()
        {
            var list=new List<Item>();
            foreach(var d in Pair)
            {
                int k=d.BuiltIn?0:500;
                for(int i=0;i<(d.BuiltIn?45:13);i++)
                    list.Add(new Item(Id(1000+k+i),new Rectangle(d.Bounds.Left+20+(i/8)*160,
                        d.Bounds.Top+12+(i%8)*160,122,131)));
            }
            return list.ToArray();
        }
        internal static Sample Frame(Display d,long time,bool raised=false,Display[] monitors=null,
            int birth=1,int list=3,bool safe=true,int actualDpi=0,Rectangle? surface=null)
        {
            var stamp=new ShellStamp(77,birth,(IntPtr)1,(IntPtr)2,(IntPtr)list,(IntPtr)4,(IntPtr)5);
            float s=d.Dpi/96f;
            var inner=Rectangle.Inflate(d.Work,0,-(int)(50*s));
            int center=inner.Left+inner.Width/2;
            var actor=new Rectangle(center-(int)(129*s),inner.Top+(int)(inner.Height*.12),
                (int)(258*s),(int)(inner.Height*.72));
            var chat=new Rectangle(inner.Right-(int)(458*s),inner.Top+inner.Height/2-(int)(152*s),
                (int)(438*s),(int)(304*s));
            return new Sample(monitors??Pair,stamp,surface??d.Bounds,actualDpi==0?d.Dpi:actualDpi,
                inner,actor,chat,time,raised,safe);
        }

        sealed class Projection : IProjection
        {
            internal readonly List<string> Events=new List<string>();
            internal bool Good=true,Rejected,ThrowInput;
            internal Sample After;
            internal Action Reenter;
            internal Projection(Sample post) { After=post; }
            public bool Reveal(MonitorPlan p)
            {
                Events.Add("show");
                if (Reenter!=null) Reenter();
                return !Rejected;
            }
            public Sample Inspect() { return After; }
            public bool Intact(MonitorPlan p) { return Good; }
            public void WithdrawInput()
            {
                Events.Add("revoke");
                if (ThrowInput) throw new InvalidOperationException();
            }
            public void HideOwnSurface() { Events.Add("hide"); }
            public void Dispose() { Events.Add("dispose"); }
            internal void Check(bool shown=true)
            {
                Expect(String.Join("/",Events)==(shown?"show/":"")+"revoke/hide/dispose","rollback sequence");
            }
        }

        sealed class Demo : IDisposable
        {
            internal long Now=100;
            internal DualSession Host;
            internal Ticket Key;
            internal Projection Layer;
            internal Item[] Items=Rows();
            internal Display Chosen;
            internal Demo(Display target=null)
            {
                Chosen=target??Internal;
                Host=new DualSession(()=>Now);
                Key=Host.ChooseFromMenu(Pair,Chosen,!Chosen.BuiltIn);
                Expect(Key!=null && Key.Live,"menu consent");
                Layer=new Projection(Frame(Chosen,Now,true));
            }
            internal MonitorPlan Stage()
            {
                var plan=Host.Prepare(Key,Frame(Chosen,Now),Items,Frame(Chosen,Now));
                Expect(plan!=null && !Host.Active && Host.Plan==null,"hidden prepare");
                return plan;
            }
            internal bool Commit()
            {
                return Host.Commit(Key,Frame(Chosen,Now),Items.Reverse().ToArray(),Layer);
            }
            internal void Start() { Stage(); Expect(Commit() && Host.Active,"active"); }
            public void Dispose() { Host.Dispose(); }
        }

        internal static void Run()
        {
            foreach (var d in Pair)
            using (var f=new Demo(d))
            {
                f.Start();
                var plan=f.Host.Plan;
                var chosen=plan.Selected;
                Expect(chosen.Length==(d.BuiltIn?45:13) && plan.Layout.Size==68*d.Dpi/96,"mixed DPI partition");
                Expect(chosen.All(i=>d.Bounds.Contains(i.Bounds) && f.Items.Contains(i)),"keep reference identities");
                Expect(ShellReader.Points(d.Work).Distinct().Count()==9 && ShellReader.Points(d.Work).All(pt=>d.Work.Contains(pt)),
                    "probe edges");
                for(int page=0;page<plan.Layout.PageCount;page++)
                    for(int j=0;j<720;j++)
                    {
                        foreach(var slot in plan.Layout.Sample(page,j/720.0))
                            Expect(plan.Interior.Contains(slot.Bounds) && !plan.Other.Bounds.IntersectsWith(slot.Bounds) &&
                                !plan.Actor.IntersectsWith(slot.Bounds) && !plan.Chat.IntersectsWith(slot.Bounds),
                                "strict one-screen rendering");
                    }
                var hit=plan.Layout.Sample(0,0).First(s=>s.Opacity>=.9);
                var p=new Point(hit.Bounds.Left+6,hit.Bounds.Top+6);
                var s2=Frame(d,f.Now,true,Pair.Reverse().ToArray());
                Expect(f.Host.MatchesRelease(f.Key,s2,f.Items,0,0,chosen[hit.Index].Id,hit.Bounds,p),"authorized release geometry");
                var foreign=f.Items.First(i=>!d.Bounds.Contains(i.Bounds));
                Expect(!f.Host.MatchesRelease(f.Key,s2,f.Items,0,0,foreign.Id,hit.Bounds,p),"other display ID");
                Expect(!f.Host.MatchesRelease(f.Key,s2,f.Items,0,0,chosen[hit.Index].Id,hit.Bounds,foreign.Bounds.Location),
                    "other display point");
                for(int i=0;i<42;i++) Expect(f.Host.Pulse(f.Key,Frame(d,f.Now+=100,true)),"heartbeat");
                Expect(f.Host.Audit(f.Key,f.Items,4100,f.Now),"inventory audit");
                f.Host.Stop(StopReason.Original);
                Expect(!f.Host.Active && !f.Key.Live && f.Host.Plan==null,"revocation");
                f.Layer.Check();
            }

            var before=Frame(Internal,0);
            foreach(var bad in new[] {
                new Item(Id(700),new Rectangle(-20,40,100,80)),
                new Item(Id(701),new Rectangle(-200,1520,60,100)),
                new Item(Id(702),new Rectangle(int.MaxValue-5,80,44,32)),
                new Item(Id(1000),new Rectangle(3000,40,60,64)),null })
                Expect(MonitorPlan.Build(Internal,false,before,Rows().Concat(new[]{bad}).ToArray(),68)==null,"ambiguous item");
            Expect(MonitorPlan.Build(External,false,Frame(External,0),Rows(),68)==null,"no implicit external consent");
            Expect(MonitorPlan.Build(External,true,Frame(External,0),Rows().Take(45).ToArray(),68)==null,"empty selected monitor");
            var mirror=new Display(External.Id,Internal.Bounds,Internal.Work,96,false);
            Expect(!MonitorPlan.Pair(new[]{Internal,mirror}) && !MonitorPlan.Pair(new[]{Internal}) &&
                !MonitorPlan.Pair(new[]{External,External}),"no clone or fallback ordinal");
            using(var f=new Demo())
            {
                var late=f.Key;
                Expect(f.Host.OnWindowMessage(0x7e,0),"cancel pending");
                f.Key=f.Host.ChooseFromMenu(Pair,External,true);
                Expect(f.Host.Prepare(late,before,f.Items,before)==null && !late.Live && f.Key.Live,"late worker");
                Expect(!f.Host.Commit(late,before,f.Items,f.Layer) && f.Key.Live,"stale worker cannot revoke new ticket");
                f.Layer.Check(false);
            }
            var swapped=new Display(Id(200),External.Bounds,External.Work,144,false);
            var resized=new Display(External.Id,External.Bounds,Rectangle.Inflate(External.Work,-10,0),144,false);
            var scaled=new Display(External.Id,External.Bounds,External.Work,120,false);
            foreach (var bad in new[]{
                Frame(Internal,110,true,new[]{Internal}), Frame(Internal,110,true,new[]{Internal,swapped}),
                Frame(Internal,110,true,new[]{Internal,resized}),Frame(Internal,110,true,new[]{Internal,scaled}),
                Frame(Internal,110,true,birth:2),Frame(Internal,110,true,list:33),
                Frame(Internal,110,true,actualDpi:144),Frame(Internal,110,true,safe:false),
                Frame(Internal,110,true,surface:Rectangle.Union(Internal.Bounds,External.Bounds)),
                Frame(Internal,110,false),null })
            using(var f=new Demo())
            {
                f.Start(); f.Now=110;
                Expect(!f.Host.Pulse(f.Key,bad) && !f.Host.Active && !f.Key.Live,"foreign geometry or shell");
                f.Layer.Check();
            }
            foreach(var message in new[]{0x7e,0x219,0x1a,0x218,0x2b1,0x2e0,0x2e2,0x2e3,0xc01b,2,16,17,22})
            using(var f=new Demo())
            {
                f.Start();
                Expect(!f.Host.OnWindowMessage(15,0xc01b) && f.Host.Active,"irrelevant notification");
                Expect(f.Host.OnWindowMessage(message,0xc01b) && !f.Host.Active && !f.Key.Live,"prompt invalidation");
                f.Layer.Check();
            }
            using(var f=new Demo())
            {
                f.Stage(); f.Layer.Rejected=true;
                Expect(!f.Commit() && !f.Key.Live,"failed raise");
                f.Layer.Check();
            }
            using(var f=new Demo())
            {
                f.Stage(); f.Layer.Reenter=()=>f.Host.OnWindowMessage(0x219,0);
                Expect(!f.Commit() && !f.Key.Live,"nested revoke");
                f.Layer.Check();
            }
            using(var f=new Demo())
            {
                f.Stage(); f.Layer.After=Frame(Internal,100,true,list:27);
                Expect(!f.Commit() && !f.Key.Live,"shell replacement during reveal");
                f.Layer.Check();
            }
            using(var f=new Demo())
            {
                f.Start(); f.Layer.Good=false; f.Layer.ThrowInput=true;
                Expect(!f.Host.Pulse(f.Key,Frame(Internal,f.Now,true)) && f.Host.Reason==StopReason.Fault,"cleanup failure");
                Expect(f.Host.ChooseFromMenu(Pair,Internal,false)==null,"no retry on failed cleanup");
                f.Layer.Check();
            }
            using(var f=new Demo())
            {
                f.Start(); f.Now+=451;
                Expect(!f.Host.Pulse(f.Key,Frame(Internal,f.Now,true)) && !f.Key.Live,"lost heartbeat");
                f.Layer.Check();
            }
            using(var f=new Demo())
            {
                f.Now+=12001;
                Expect(!f.Host.CheckDeadline() && !f.Key.Live && !f.Host.Active,"blocked before activation");
            }
            using(var f=new Demo())
            {
                f.Start(); f.Now+=451;
                Expect(!f.Host.CheckDeadline() && !f.Key.Live,"blocked after activation");
                f.Layer.Check();
            }
            using(var f=new Demo())
            {
                f.Stage(); f.Items[1]=new Item(f.Items[1].Id,new Rectangle(600,600,120,90));
                Expect(!f.Commit() && !f.Key.Live,"move before activation");
                f.Layer.Check(false);
            }
            using(var f=new Demo())
            {
                f.Start(); f.Host.Stop(StopReason.Covered);
                Expect(!f.Host.Active && !f.Key.Live && !f.Host.Pulse(f.Key,Frame(Internal,f.Now,true)),"covered");
                f.Layer.Check();
            }
            using(var f=new Demo())
            {
                f.Start();
                for(int i=0;i<50;i++) Expect(f.Host.Pulse(f.Key,Frame(Internal,f.Now+=100,true)),"audit wait");
                Expect(!f.Host.Pulse(f.Key,Frame(Internal,++f.Now,true)) && !f.Key.Live,"lost inventory");
                f.Layer.Check();
            }
            using(var f=new Demo())
            {
                f.Start();
                f.Items[0]=new Item(f.Items[0].Id,new Rectangle(-184,40,100,80));
                Expect(!f.Host.Audit(f.Key,f.Items,f.Now,++f.Now) && !f.Key.Live,"item moved across displays");
                f.Layer.Check();
            }
        }
    }
}
