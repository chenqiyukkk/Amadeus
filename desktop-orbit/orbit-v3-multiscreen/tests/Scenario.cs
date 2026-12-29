using System;
using System.Drawing;
using System.Linq;
using Amadeus.OrbitV3;

namespace Amadeus.OrbitMulti
{
    // No HWNDs or physical displays. Numeric handles below are inert tokens.
    internal sealed class Scenario
    {
        internal static string Id(int i) { return i.ToString("x32"); }
        internal static readonly Display Left=new Display(Id(902),new Rectangle(-2560,-120,2560,1440),
            new Rectangle(-2560,-120,2560,1380),144,false);
        internal static readonly Display Right=new Display(Id(901),new Rectangle(0,0,3200,2000),
            new Rectangle(0,0,3200,1916),192,true);
        internal static readonly Size Drag=new Size(8,8);
        internal long Time=100;
        internal Foreground Front=new Foreground(11,1,true);
        internal Display[] Screens={Right,Left};
        internal PathPair Routes=Paths();
        internal int Birth=1,ActualDpi=192;
        internal bool Safe=true;
        internal Rectangle Surface=Right.Bounds;
        internal Rectangle Interior=new Rectangle(0,64,3200,1644);
        internal Rectangle Actor=new Rectangle(1402,264,396,1176);
        internal Rectangle Chat=new Rectangle(2284,474,876,824);
        internal Item[] Rows;
        internal DualSession Session;
        internal Ticket Ticket;
        internal Layer View;
        internal MonitorPlan Plan;

        internal static PathPair Paths(long generation=1,string source="s2",string target="t2")
        {
            return new PathPair(generation,new PathPair.Path(Right.Id,"s1","t1"),
                new PathPair.Path(Left.Id,source,target));
        }

        internal Scenario(int count=14)
        {
            Rows=Enumerable.Range(0,count+6).Select(i=>{
                bool inner=i<count;
                int offset=inner?i:i-count;
                var panel=inner?Right:Left;
                return new Item(Id(i+1),new Rectangle(panel.Bounds.Left+24+offset/7*172,
                    panel.Bounds.Top+24+offset%7*168,100,100));
            }).ToArray();
            Session=new DualSession(()=>Time);
            View=new Layer(this);
        }
        internal Sample Read(bool raised)
        {
            return new Sample(Screens,new ShellStamp(8,Birth,(IntPtr)1,(IntPtr)2,(IntPtr)3,(IntPtr)4,(IntPtr)5),
                Surface,ActualDpi,Interior,Actor,Chat,Time,raised,Safe,Routes,Front);
        }
        internal Scenario Stage()
        {
            Ticket=Session.ChooseFromMenu(Read(false),Right,false);
            if (Ticket==null) throw new Exception("consent refused");
            Plan=Session.Prepare(Ticket,Read(false),Rows,Read(false));
            if (Plan==null) throw new Exception("plan refused");
            return this;
        }
        internal bool Start(bool reduced=false) { return Session.Commit(Ticket,Read(false),Rows,View,reduced); }
        internal Scenario Live(bool reduced=false)
        {
            Stage();
            if (!Start(reduced)) throw new Exception("unexpected commit refusal");
            return this;
        }
        internal Hit Finger(int local=0,long window=44,bool trusted=true,int distance=0)
        {
            var slot=View.Frame[local];
            var b=slot.Bounds;
            return new Hit(slot.Index,Plan.Selected[slot.Index].Id,b,new Point(b.X+b.Width/2+distance,b.Y+b.Height/2),
                window,Time,trusted,Front);
        }
        internal bool Press() { return Session.Press(Ticket,Finger(),Rows); }
        internal bool Release() { return Session.Release(Ticket,Finger(),Rows,Drag); }
    }

    internal sealed class Layer : IProjection
    {
        readonly Scenario scene;
        internal Layer(Scenario scenario) { scene=scenario; }
        internal long RevealCost,InspectCost,IntactCost,PaintCost;
        internal bool Refuse,ThrowInput,ThrowInspect,ThrowIntact,ThrowDispose,NoLower,NoHide,NoHit,
            Reorder,FailPaint,NoOriginal,FailRemove,Unknown,OtherTouched;
        internal Action Reenter,OnRetire;
        internal bool Blocked,Disposed;
        internal int Requests,Passes,Releases,DownFrames,Withdraws;
        internal Placement Where=Placement.Hidden;
        internal DriftSlot[] Frame;
        internal int LastPressed=-1;
        public bool Reveal(MonitorPlan plan)
        {
            Blocked=true;
            if (Reenter!=null) Reenter();
            scene.Time+=RevealCost;
            Where=Placement.InFront;
            return !Refuse;
        }
        public Sample Inspect()
        {
            if (ThrowInspect) throw new Exception("inspection");
            scene.Time+=InspectCost;
            return scene.Read(Where==Placement.InFront);
        }
        public bool Intact(MonitorPlan plan)
        {
            scene.Time+=IntactCost;
            if (ThrowIntact) throw new Exception("intact");
            return Where==Placement.InFront && Blocked && !Disposed && !OtherTouched;
        }
        public bool OwnsHit(Hit h) { return !NoHit && !Disposed && Blocked; }
        public bool Paint(DriftSlot[] frame,int pressed,bool reduced)
        {
            scene.Time+=PaintCost;
            Frame=frame;
            if (pressed>=0) DownFrames++;
            LastPressed=pressed;
            return !FailPaint;
        }
        public void WithdrawInput()
        {
            Withdraws++; LastPressed=-1;
            if (OnRetire!=null) OnRetire();
            if (ThrowInput) throw new Exception("withdraw");
        }
        public void LowerOwn() { if (!NoLower) Where=Placement.Behind; }
        public void HideOwn() { if (!NoHide) Where=Placement.Hidden; }
        public void RestorePassThrough()
        {
            Passes++;
            if (Where==Placement.InFront) throw new Exception("unsafe pass");
            Blocked=false;
            if (Reorder) { Where=Placement.InFront; Blocked=true; }
        }
        public Observation Observe()
        {
            return new Observation(Unknown?Placement.Unknown:Where,Blocked,
                Where!=Placement.InFront && !NoOriginal,!OtherTouched);
        }
        public void Dispose()
        {
            Releases++; Disposed=true;
            if (ThrowDispose) throw new Exception("failed dispose");
        }
        public void RequestRemoval()
        {
            ++Requests;
            if (FailRemove) throw new Exception("queued removal failed");
        }
    }
}
