using System;
using System.Drawing;
using System.Linq;
using Amadeus.OrbitV2;
namespace Amadeus.OrbitNext {
    sealed class Replay : IProjection {
        static Display Left=new Display(new string('a',32),new Rectangle(-2560,-120,2560,1440),new Rectangle(-2560,-120,2560,1380),144,false);
        static Display Right=new Display(new string('b',32),new Rectangle(0,0,3200,2000),new Rectangle(0,0,3200,1916),192,true);
        Display[] pair={Right,Left};
        Item[] rows={new Item(new string('c',32),new Rectangle(20,20,66,80)),new Item(new string('d',32),new Rectangle(-180,120,54,60))};
        long now=100,delay;
        string log="";
        bool failReveal,failCleanup,throwCheck;
        DualSession session;
        Ticket ticket;
        MonitorPlan plan;
        static void Must(bool ok){if(!ok)throw new Exception("next");}
        Sample Read(bool active,uint owner=8){
            var shell=new ShellStamp(owner,45,(IntPtr)1,(IntPtr)2,(IntPtr)3,(IntPtr)4,(IntPtr)5);
            return new Sample(pair,shell,Right.Bounds,192,new Rectangle(0,80,3200,1620),
                new Rectangle(1360,220,480,1180),Rectangle.Empty,now,active,true);
        }
        void Setup(){
            session=new DualSession(()=>now);
            Must(session.ChooseFromMenu(pair,Left,false)==null);
            ticket=session.ChooseFromMenu(pair,Right,false);
            plan=session.Prepare(ticket,Read(false),rows,Read(false));
            Must(plan!=null && plan.Count==1 && plan.Selected[0]==rows[0]);
        }
        bool Start(){return session.Commit(ticket,Read(false),rows,this);}
        public bool Reveal(MonitorPlan p){log+="show "; now+=delay;return !failReveal;}
        public Sample Inspect(){return Read(true);}
        public bool Intact(MonitorPlan p){if(throwCheck)throw new Exception("synthetic");return true;}
        public void WithdrawInput(){log+="withdraw ";if(failCleanup)throw new Exception("synthetic");}
        public void HideOwnSurface(){log+="hide ";}
        public void Dispose(){log+="dispose ";}
        bool Release(){
            var slot=plan.Layout.Sample(0,0).First(s=>s.Opacity>=.75);
            return session.MatchesRelease(ticket,Read(true),rows,0,0,rows[0].Id,slot.Bounds,
                new Point(slot.Bounds.Left+1,slot.Bounds.Top+1));
        }
        void Gone(){ Must(!ticket.Live && !session.Active && log=="show withdraw hide dispose "); }
        static int NextCases(){
            foreach(var msg in new[]{0x7e,0x219,0x2e0,0x2e2,0x2e3,0xc030,0x218,0x10}){
                var test=new Replay();test.Setup();Must(test.Start() && test.Release());
                Must(test.session.OnWindowMessage(msg,0xc030));test.Gone();
                Must(!test.Release() && !test.session.Audit(test.ticket,test.rows,100,100));
            }
            var x=new Replay();x.Setup();Must(x.Start());x.now+=451;Must(!x.session.CheckDeadline());x.Gone();
            x=new Replay();x.Setup();Must(x.Start());Must(!x.session.Pulse(x.ticket,x.Read(true,10)));x.Gone();
            x=new Replay();x.Setup();Must(x.Start());x.rows[0]=new Item(x.rows[0].Id,new Rectangle(-80,10,66,80));
            Must(!x.Release());x.Gone();
            x=new Replay();x.Setup();x.failReveal=true;Must(!x.Start());x.Gone();
            x=new Replay();x.Setup();Must(x.Start());x.throwCheck=true;Must(!x.Release());x.Gone();
            x=new Replay();x.Setup();Must(x.Start());x.failCleanup=true;x.session.Stop(StopReason.Original);x.Gone();
            Must(x.session.ChooseFromMenu(x.pair,Right,false)==null);
            Console.WriteLine("PASS prototype only: selection, stale clicks, 8 messages, changed identity, timeout, cross-screen item and recovery errors");
            int gaps=0;
            // A candidate from a previous generation completes after a new projection is active.
            var late=new Replay();late.failCleanup=true;
            x=new Replay();x.Setup();var old=x.ticket;x.Setup();Must(x.Start());
            Must(!x.session.Commit(old,x.Read(false),x.rows,late));
            Must(late.log=="withdraw hide dispose ");
            if(x.session.Reason==StopReason.Fault && x.session.Active && x.Release()){
                ++gaps;Console.WriteLine("ISSUE prototype: stale candidate cleanup fault still permits current release check");
            }
            x.session.Dispose();
            x=new Replay();x.Setup();x.delay=12001;
            if(x.Start() && x.session.Active && x.now-x.ticket.Started>12000){
                ++gaps;Console.WriteLine("ISSUE prototype: reveal crosses 12s, commit accepted until next deadline poll");
            }
            x.session.Dispose();
            return gaps;
        }
        public static int Main(){
            try{
                int a=WallpaperLease.Cases(),b=NextCases();
                Console.WriteLine("OBSERVED production gaps="+a+" prototype gaps="+b);
                return a+b==0?0:1;
            }catch(Exception){Console.WriteLine("FAIL synthetic safety assertion");return 2;}
        }
    }
}
