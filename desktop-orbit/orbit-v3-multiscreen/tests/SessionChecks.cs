using System;
using System.Drawing;
using System.Linq;

namespace Amadeus.OrbitMulti
{
    static class SessionChecks
    {
        static void Must(bool ok,string label)
        {
            if(!ok) throw new InvalidOperationException(label);
        }
        static void Stopped(Scenario s,string label)
        {
            Must(!s.Session.Active && !s.Ticket.Live && s.Session.Plan==null && s.Session.Frame.Length==0 &&
                !s.Session.Pulse(s.Ticket,s.Read(true)) && !s.Session.CheckDeadline() &&
                !s.Session.Audit(s.Ticket,s.Rows,s.Time,s.Time) && !s.Session.Release(s.Ticket,null,s.Rows,Scenario.Drag) &&
                s.View.Withdraws==1 && s.View.Releases==1 && s.View.LastPressed<0,label);
        }

        static void Legacy()
        {
            var s=new Scenario().Stage();
            var old=s.Ticket;
            var late=s.View;
            s.View=new Layer(s);
            s.Live();
            Must(s.Press(),"legitimate pre-fault press");
            bool nested=false;
            late.ThrowInput=true;
            late.OnRetire=()=>{ nested=!s.Session.Active && !s.Release() &&
                !s.Session.Commit(old,s.Read(false),s.Rows,late); };
            Must(!s.Session.Commit(old,s.Read(false),s.Rows,late),"late result");
            Stopped(s,"stale cleanup revocation");
            Must(nested && late.Withdraws==1 && late.Releases==1 && s.Session.Faulted &&
                s.Session.Reason==StopReason.Fault && s.Session.ChooseFromMenu(s.Read(false),Scenario.Right,false)==null,
                "stale cleanup must poison both generations");

            s=new Scenario().Stage();
            old=s.Ticket; late=s.View; s.View=new Layer(s);
            s.Live();
            Must(!s.Session.Commit(old,s.Read(false),s.Rows,late) &&
                s.Session.Active && s.Press() && s.Release() && late.Releases==1,"clean late result");
            s.Session.Dispose();

            foreach(int stage in new[]{0,1,2,3})
                foreach(int delay in new[]{301,5001,12001})
                {
                    s=new Scenario().Stage();
                    if(stage==0) s.View.RevealCost=delay;
                    if(stage==1) s.View.InspectCost=delay;
                    if(stage==2) s.View.IntactCost=delay;
                    if(stage==3) s.View.PaintCost=delay;
                    Must(!s.Start() && s.Session.Reason==StopReason.Expired,"delayed activation");
                    Stopped(s,"reject late "+stage);
                }
            s=new Scenario();
            s.Ticket=s.Session.ChooseFromMenu(s.Read(false),Scenario.Right,false);
            s.Time+=11900;
            s.Plan=s.Session.Prepare(s.Ticket,s.Read(false),s.Rows,s.Read(false));
            s.View.RevealCost=101;
            Must(!s.Start() && s.Session.Restored,"fresh inventory cannot renew start");
            s=new Scenario().Stage(); s.Time+=4900; s.View.IntactCost=101;
            Must(!s.Start() && s.Session.Restored,"inventory expires after intact");
            s=new Scenario().Stage(); s.View.RevealCost=300;
            Must(s.Start(),"exact preflight deadline");
            s.View.IntactCost=301;
            Must(!s.Session.Pulse(s.Ticket,s.Read(true)),"late pulse inspection");
            Stopped(s,"late pulse");
            Console.WriteLine("PASS  stale cleanup faults retire both generations; 12 stalled callouts, absolute start, inventory and pulse deadlines");
        }

        static void Recovery()
        {
            foreach(bool partial in new[]{false,true})
            {
                var s=new Scenario().Stage();
                s.View.NoLower=s.View.NoHide=true;
                s.View.Refuse=partial;
                if (partial) Must(!s.Start(),"failed partial raise");
                else { Must(s.Start() && s.Press(),"active recovery"); s.Session.Stop(StopReason.Original); }
                Stopped(s,"failed removal");
                Must(!s.Session.Restored && s.Session.Faulted && s.View.Blocked &&
                    s.View.Where==Placement.InFront && s.View.Passes==0 && s.View.Requests==1 &&
                    s.Session.Unconfirmed==1 && !s.Session.RecheckRecovery(),"never report queued as restored");
                s.Session.Dispose();
                s.View.Where=Placement.Gone;
                s.View.NoOriginal=true;
                Must(!s.Session.RecheckRecovery(),"missing original after owner loss");
                s.View.NoOriginal=false;
                Must(s.Session.RecheckRecovery() && s.Session.Faulted && s.View.Requests==1,"verified removal still revoked");
            }

            foreach(int variant in Enumerable.Range(0,9))
            {
                var s=new Scenario().Live();
                switch(variant)
                {
                    case 0: s.View.ThrowDispose=true; break;
                    case 1: s.View.ThrowInput=true; break;
                    case 2: s.View.Reorder=true; break;
                    case 3: s.View.NoOriginal=true; break;
                    case 4: s.View.OtherTouched=true; break;
                    case 5: s.View.Unknown=true; break;
                    case 6: s.View.FailRemove=s.View.NoLower=s.View.NoHide=true; break;
                    case 7: s.View.ThrowIntact=true; break;
                    case 8: s.View.ThrowInspect=true; break;
                }
                if (variant>=7) Must(!s.Press(),"inspection exception");
                else s.Session.Stop(StopReason.Original);
                Stopped(s,"fault variant "+variant);
                Must(s.Session.Faulted && s.View.Requests<=1,"fault latch");
                if (variant>=2 && variant<=6) Must(!s.Session.Restored,"unconfirmed");
            }
            var c=new Scenario().Live();
            c.View.NoLower=true;
            c.Session.Stop(StopReason.Original);
            Must(c.Session.Restored && !c.Session.Faulted && c.View.Where==Placement.Hidden &&
                !c.View.Blocked && c.View.Passes==1,"hide fallback");
            c=new Scenario().Stage();
            c.View.Reenter=()=>c.Session.Stop(StopReason.Covered);
            Must(!c.Start() && c.Session.Restored && c.View.Where==Placement.Behind,"stop inside reveal");
            Stopped(c,"reentrant cleanup");
            c=new Scenario().Live();
            c.View.ThrowInput=true;
            Must(c.Session.ChooseFromMenu(c.Read(false),Scenario.Right,false)==null && c.Session.Faulted,"fault during choose");
            Console.WriteLine("PASS  partial and complete raise failures: blocked, no pass, one retirement request, no success until independently observed");
        }

        static void Inputs()
        {
            int cases=0;
            foreach(var pair in new[]{new[]{32,16},new[]{32,50},new[]{90,45}})
                for(int offset=1;offset<pair[0];offset++)
                {
                    var s=new Scenario().Live(pair[0]==90);
                    s.Time+=offset;
                    var a=s.Finger();
                    Must(s.Press() && s.View.DownFrames==1 && s.View.LastPressed==0,"immediate down feedback");
                    int until=offset+pair[1];
                    for(int frame=pair[0];frame<until;frame+=pair[0])
                    { s.Time=100+frame; Must(s.Session.Tick(s.Ticket,pair[0]==90),"held tick"); }
                    s.Time=100+until;
                    Must(s.Finger().Box==a.Box && s.Release() && s.View.LastPressed==-1 &&
                        !s.Release() && !s.Session.Press(s.Ticket,s.Finger(trusted:false),s.Rows),"one release");
                    s.Session.Dispose();
                    cases++;
                }

            foreach(int variant in Enumerable.Range(0,15))
            {
                var s=new Scenario().Live();
                var prior=s.Finger();
                if (variant==0)
                {
                    s.Front=new Foreground(88,2,false);
                    Must(!s.Press(),"application gained foreground");
                    s.Time+=30; s.Front=new Foreground(11,3,true);
                    Must(!s.Release() && s.View.DownFrames==0,"foreground returned before release");
                    continue;
                }
                Must(s.Press(),"control press");
                s.Time+=30;
                Hit h=s.Finger();
                switch(variant)
                {
                    case 1: s.Front=new Foreground(88,2,false); break;
                    case 2: s.Front=new Foreground(11,3,true); break;
                    case 3: s.Front=new Foreground(12,1,true); break;
                    case 4: s.Front=null; break;
                    case 5: h=s.Finger(window:99); break;
                    case 6: h=s.Finger(1); break;
                    case 7: h=s.Finger(distance:12); break;
                    case 8: h=s.Finger(trusted:false); break;
                    case 9: s.View.NoHit=true; break;
                    case 10: s.Time+=1071; break;
                    case 11: s.View.PaintCost=101; break;
                    case 12: s.View.FailPaint=true; break;
                    case 13: s.Session.PageFromNativeUi(s.Ticket,1); break;
                    case 14: s.Session.Hover(s.Ticket,null); break;
                }
                Must(!s.Session.Release(s.Ticket,h,s.Rows,Scenario.Drag) &&
                    !s.Session.Release(s.Ticket,prior,s.Rows,Scenario.Drag),"rejected gesture "+variant);
                s.Session.Dispose();
            }
            Must(cases==151,"phase coverage");
            Console.WriteLine("PASS  151/151 direct short presses presented before release, 151 untrusted presses denied, 15 foreground and gesture counterexamples");
        }

        static void Topology()
        {
            foreach(int msg in new[]{2,0x10,0x11,0x16,0x7e,0x219,0x1a,0x218,0x2b1,0x2e0,0x2e2,0x2e3,8,0x1c,0x1f,0x215,0xc030})
            {
                var s=new Scenario().Live();
                Must(s.Press() && s.Session.OnWindowMessage(msg,0xc030),"synchronous invalidation");
                Stopped(s,"notification");
            }
            foreach(int variant in Enumerable.Range(0,13))
            {
                var s=new Scenario().Live();
                Must(s.Press(),"topology control");
                switch(variant)
                {
                    case 0: s.Routes=Scenario.Paths(2); break;
                    case 1: s.Routes=Scenario.Paths(1,"s1"); break;
                    case 2: s.Routes=Scenario.Paths(1,"s2","t1"); break;
                    case 3: s.Routes=Scenario.Paths(1,"s2","replaced"); break;
                    case 4: s.Screens=new[]{Scenario.Right}; break;
                    case 5: s.ActualDpi=144; break;
                    case 6: s.Birth++; break;
                    case 7: s.Rows[0]=new Item(s.Rows[0].Id,new Rectangle(-1,100,88,100)); break;
                    case 8: s.Rows[19]=new Item(s.Rows[19].Id,new Rectangle(-831,100,88,100)); break;
                    case 9: s.Surface.Offset(-1,0); break;
                    case 10: s.Safe=false; break;
                    case 11: s.Interior.Offset(0,1); break;
                    case 12: s.Time+=451; break;
                }
                Must(!s.Release(),"topology mismatch "+variant);
                Stopped(s,"topology stop");
            }
            var demo=new Scenario(45).Live();
            var seen=demo.Session.Frame;
            Must(demo.Plan.Count==45 && demo.Plan.Layout.PageCount>1,"paging");
            for(int n=1;n<=120;n++)
            {
                demo.Time+=100;
                Must(demo.Session.Pulse(demo.Ticket,demo.Read(true)) && demo.Session.Tick(demo.Ticket,false),"continuous");
                if (n%30==0) Must(demo.Session.Audit(demo.Ticket,demo.Rows.Reverse().ToArray(),demo.Time-20,demo.Time),"audit");
            }
            Must(seen.Length==demo.Session.Frame.Length && seen[0].Bounds!=demo.Session.Frame[0].Bounds,"motion");
            Must(demo.Session.PageFromNativeUi(demo.Ticket,1) && demo.Session.Frame[0].Index==demo.Plan.Layout.Capacity &&
                demo.Press() && demo.Release(),"second page click");
            demo.Session.Dispose();
            Console.WriteLine("PASS  17 messages and 13 silent changes revoke; Tide animation with 45 selected + 6 external items, inventory reorder and manual pages");
        }

        internal static int Main()
        {
            try { Legacy(); Recovery(); Inputs(); Topology(); return 0; }
            catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
