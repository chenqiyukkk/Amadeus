using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

using Amadeus.OrbitV2;
using Amadeus.OrbitV3;

namespace Amadeus.OrbitV2
{
    internal sealed partial class ShellCatalog
    {
        internal static ShellCatalog DriftFixtures(int count)
        {
            var data=new ShellCatalog(IntPtr.Zero);
            var ids=Studio.Ids(count);
            for(int i=0;i<count;i++)
                data.entries.Add(new OrbitEntry(ids[i],ExampleIcons.Label(i),ExampleIcons.Draw(i,96)));
            return data;
        }
    }
}

namespace Amadeus.OrbitV3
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
            var layout=DriftLayout.Create(work,actor,card,1,68,Studio.Ids(84),CurrentStyle.Tide);
            var m=new DriftMotion(layout,84,120,0);
            for (int i=1;i<=1200;i++) m.Advance(i*50,false);
            Require(Math.Abs(m.Elapsed-66)<.000001,"half turn per minute");
            for (int i=1201;i<=2400;i++) m.Advance(i*50,false);
            Require(Math.Abs(m.Elapsed-132)<.000001,"turn duration");
            int tick=120000;
            var slot=m.Slots()[0];
            int id=slot.Index;
            var r=slot.Bounds;
            var p=new Point(r.X+34,r.Y+34);
            var drag=new Size(6,6);
            m.Enter(id,tick);
            double frozen=m.Elapsed;
            var fixedSlots=m.Slots();
            for (int i=0;i<90;i++) m.Advance(tick+=32,false);
            Require(m.Elapsed==frozen && m.Heat(id)==1 && m.ReadyToLook(tick),"hover freeze");
            Require(Object.ReferenceEquals(fixedSlots,m.Slots()),"no layout work while held");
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
            Require(m.Elapsed==frozen && m.Heat(id)<1 && m.Heat(id)>0,"smooth leave");
            for(int i=0;i<20;i++) m.Advance(tick+=50,false);
            Require(m.Elapsed!=frozen && m.Heat(id)==0,"resume");
            m.Advance(tick+=50000,true);
            frozen=m.Elapsed;
            m.Advance(tick+=1000,true);
            Require(m.Elapsed==frozen,"power saver");
            m.Select(83,tick);
            frozen=m.Elapsed;
            m.Advance(tick+=1000,false);
            Require(m.Focus==83 && m.Elapsed==frozen && m.Slots().Any(s=>s.Index==83),"focus last");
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
            DriftTheme.TestOffscreen();
            foreach(float scale in new[]{1.25f,1.5f,2f}) DriftTheme.TestWindowScale(scale);
        }
    }

    internal sealed partial class DriftTheme
    {
        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);

        internal static void TestWindowScale(float dpi)
        {
            var boundary=SystemInformation.VirtualScreen;
            int x=boundary.Left-4200;
            Func<int,int> px=v=>(int)Math.Round(v*dpi);
            using(var theme=new DriftTheme(()=>false,(a,b)=>{},s=>{throw new InvalidOperationException();}))
            {
                theme.scale=dpi;
                theme.monitor=new Rectangle(x,-220,px(1600),px(1000));
                if (theme.monitor.IntersectsWith(boundary)) throw new InvalidOperationException();
                theme.work=new Rectangle(x,-220+px(32),px(1600),px(816));
                theme.actor=new Rectangle(x+px(701),-220+px(132),px(198),px(588));
                theme.chat=new Rectangle(x+px(1142),-220+px(234),px(438),px(412));
                theme.catalog=ShellCatalog.DriftFixtures(14);
                var layout=DriftLayout.Create(theme.work,theme.actor,theme.chat,dpi,68,Studio.Ids(14),CurrentStyle.Tide);
                InteractionChecks.Require(layout.OpenWater && layout.PageCount==1,"host-shaped layout");
                theme.motion=new DriftMotion(layout,14,132,0);
                theme.CreateWindows();
                theme.Paint(0);
                theme.motion.Enter(2,0);
                theme.Paint(100);
                foreach(var slot in theme.motion.Slots())
                    InteractionChecks.Require(slot.Bounds.Width==px(68) && slot.Bounds==theme.tiles[slot.Index].Box &&
                        theme.tiles[slot.Index].Intact() && !boundary.IntersectsWith(slot.Bounds),"scaled HWND");
                InteractionChecks.Require(theme.plate.Intact() && theme.bar.Intact(),"scaled label and bar");
            }
        }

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
            using (var t=new DriftTheme(()=>false,cue,s=>{throw new InvalidOperationException("unexpected notice");},
                (w,r)=>{throw new InvalidOperationException("host denial bypass");}))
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
                t.catalog=ShellCatalog.DriftFixtures(49);
                t.motion=new DriftMotion(DriftLayout.Create(t.work,t.actor,t.chat,1,68,Studio.Ids(49),CurrentStyle.Tide),49,132,0);
                // Only the renderer is exercised here. No lease and no executing catalog.
                t.CreateWindows();
                t.Paint(0);
                InteractionChecks.Require(t.pointer!=IntPtr.Zero && t.ControlsIntact() &&
                    t.Handles.Length==t.motion.Slots().Length+1,
                    "native cursor and layered windows");
                foreach(var s in t.motion.Slots())
                    InteractionChecks.Require(s.Bounds==t.tiles[s.Index].Box && t.tiles[s.Index].Intact(),"actual HWND geometry");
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
                t.ConfigureMotion(CurrentStyle.Tide,true);
                t.Paint(1740);
                t.motion.Enter(item.Index,1740);
                for(int i=55;i<76;i++) t.Paint(i*32);
                InteractionChecks.Require(before==hit.Box && looks==1 && t.plate.Shown,"reduced motion holds position and gaze");
                t.ConfigureMotion(CurrentStyle.Tide,false);
                t.motion.Leave(item.Index,2430);
                t.Paint(2440);
                IntPtr handle=hit.Handle;
                t.motion.Step(1,2450);
                t.Paint(2480);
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
