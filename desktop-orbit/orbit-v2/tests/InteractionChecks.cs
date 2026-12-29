using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amadeus.OrbitV2
{
    internal static class InteractionChecks
    {
        internal static void Require(bool ok,string detail)
        {
            if (!ok) throw new InvalidOperationException("Interaction: "+detail);
        }

        internal static void Run()
        {
            var work=new Rectangle(0,46,1600,820);
            var actor=new Rectangle(671,146,258,595);
            var card=new Rectangle(1140,180,440,610);
            var layout=OrbitLayout.Create(work,actor,card,1,68,84);
            var m=new OrbitMotion(layout,84,120,0);
            for (int i=1;i<=1200;i++) m.Advance(i*50,false);
            Require(Math.Abs(m.Turns-.5)<.000001,"half turn per minute");
            for (int i=1201;i<=2400;i++) m.Advance(i*50,false);
            Require(Math.Min(m.Turns,1-m.Turns)<.000001,"turn duration");
            int tick=120000;
            var slot=m.Slots()[0];
            int id=slot.Index;
            var r=slot.Bounds;
            var p=new Point(r.X+34,r.Y+34);
            var drag=new Size(6,6);
            m.Enter(id,tick);
            double frozen=m.Turns;
            for (int i=0;i<90;i++) m.Advance(tick+=32,false);
            Require(m.Turns==frozen && m.Heat(id)==1 && m.ReadyToLook(tick),"hover freeze");
            Require(!m.Down(id,r,p,false,tick) && !m.Up(id,r,p,true,tick,drag),"untrusted input");
            Require(m.Down(id,r,p,true,tick) && !m.Up(id,r,p,false,tick,drag),"untrusted release");
            Require(m.Down(id,r,p,true,tick) && !m.Up(id,r,new Point(p.X+8,p.Y),true,tick,drag),"drag");
            Require(m.Down(id,r,p,true,tick) && !m.Up(id,r,p,true,tick+=1101,drag),"long press");
            Require(m.Down(id,r,p,true,tick) && !m.Up(id+1,r,p,true,tick,drag),"different target");
            Require(m.Down(id,r,p,true,tick) && !m.Up(id,Rectangle.Inflate(r,2,2),p,true,tick,drag),"moved target");
            Require(m.Down(id,r,p,true,tick) && m.Up(id,r,p,true,tick+=100,drag),"direct click");
            Require(m.Down(id,r,p,true,tick) && !m.Up(id,r,p,true,tick+=150,drag),"double-click suppression");
            m.Busy=true;
            Require(!m.Down(id,r,p,true,tick),"one outstanding action");
            m.Busy=false;
            m.Leave(id,tick);
            m.Advance(tick+=100,false);
            Require(m.Turns==frozen && m.Heat(id)<1 && m.Heat(id)>0,"smooth leave");
            for(int i=0;i<20;i++) m.Advance(tick+=50,false);
            Require(m.Turns!=frozen && m.Heat(id)==0,"resume");
            m.Advance(tick+=50000,true);
            frozen=m.Turns;
            m.Advance(tick+=1000,true);
            Require(m.Turns==frozen,"power saver");
            m.Select(83,tick);
            frozen=m.Turns;
            m.Advance(tick+=1000,false);
            Require(m.Focus==83 && m.Turns==frozen && m.Slots().Any(s=>s.Index==83),"focus last");
            m.Paused=true;
            m.Step(1,tick);
            Require(m.Focus==0 && m.Page==0,"paused stepping");
            m.Paused=false;
            m.Step(-1,tick);
            Require(m.Page==layout.PageCount-1 && m.Focus<0,"page wrap");
            m.ClearInput(tick);
            Require(!m.Held && !m.ReadyToLook(tick),"reset");
            var blank=new OrbitEntry("test","test",new Bitmap(48,48));
            using (blank.Icon) Require(!blank.Ink.IsEmpty,"invisible icon fallback");
            OrbitTheme.TestOffscreen();
        }
    }

    internal sealed partial class OrbitTheme
    {
        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);

        internal static void TestOffscreen()
        {
            var fg=GetActiveWindow();
            int looks=0,leaves=0;
            Action<double,double> cue=(x,y)=>{
                if (Double.IsNaN(x) && Double.IsNaN(y)) leaves++;
                else
                {
                    InteractionChecks.Require(x>0 && x<1 && y>0 && y<1,"normalized cues");
                    looks++;
                }
            };
            using (var t=new OrbitTheme(()=>false,cue,s=>{throw new InvalidOperationException("unexpected notice");}))
            {
                // The live entry point must never enumerate when the host denies access.
                t.Configure(70,130);
                t.EnableFromMenu();
                t.Update(new IntPtr(1),new Rectangle(0,0,1600,1000),new Rectangle(0,0,1600,1000),
                    new Rectangle(671,146,258,595),Rectangle.Empty,1,true,false);
                InteractionChecks.Require(!t.Active && t.Enabled && !t.loading && t.catalog==null,"host denial");
                t.Disable();
                t.EnableFromMenu();
                int left=SystemInformation.VirtualScreen.Left-3000;
                t.monitor=new Rectangle(left,0,1600,1000);
                if (SystemInformation.VirtualScreen.IntersectsWith(t.monitor)) throw new InvalidOperationException();
                t.work=new Rectangle(left,46,1600,820);
                t.actor=new Rectangle(left+671,146,258,595);
                t.chat=new Rectangle(left+1140,180,440,610);
                t.scale=1;
                t.catalog=ShellCatalog.Fixtures(49);
                t.motion=new OrbitMotion(OrbitLayout.Create(t.work,t.actor,t.chat,1,68,49),49,120,0);
                // Only the renderer is exercised here. No lease and no executing catalog.
                t.CreateWindows();
                t.Paint(0);
                InteractionChecks.Require(t.pointer!=IntPtr.Zero && t.ControlsIntact() &&
                    t.Handles.Length==t.motion.Slots().Length+1,
                    "native cursor and layered windows");
                var item=t.motion.Slots()[0];
                for(int i=1;i<=30;i++) t.Paint(i*32);
                var hit=t.tiles[item.Index];
                InteractionChecks.Require(hit.Box!=item.Bounds && !SystemInformation.VirtualScreen.IntersectsWith(hit.Box),"movement");
                var before=hit.Box;
                t.motion.Enter(item.Index,960);
                for(int i=31;i<52;i++) t.Paint(i*32);
                InteractionChecks.Require(before==hit.Box && looks==1 && t.plate.Shown,"native hover");
                t.motion.Leave(item.Index,1700);
                t.Paint(1730);
                InteractionChecks.Require(leaves==1 && !t.plate.Shown,"native gaze leave");
                IntPtr handle=hit.Handle;
                t.motion.Step(1,1740);
                t.Paint(1760);
                InteractionChecks.Require(!IsWindow(handle) && t.tiles.Keys.All(k=>k>=t.motion.Layout.Capacity),"stale tiles");
                var handles=t.Handles;
                t.bar.Hide();
                InteractionChecks.Require(!t.ControlsIntact(),"hidden exit guard");
                t.Suspend();
                InteractionChecks.Require(t.Handles.Length==0 && handles.All(w=>!IsWindow(w)) && t.Enabled,"teardown");
                t.Disable();
                InteractionChecks.Require(!t.Active && !t.Enabled && t.catalog==null && t.pointer==IntPtr.Zero,"disable");
            }
            InteractionChecks.Require(fg==GetActiveWindow(),"no activation");
        }
    }
}
