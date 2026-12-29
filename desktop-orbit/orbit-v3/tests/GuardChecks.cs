using System;

namespace Amadeus.OrbitV3
{
    internal static class GuardChecks
    {
        sealed class Fake : IDriftCover
        {
            internal bool mirrored, stolen, raised, partial, lower=true, hide=true, retire=true;
            internal bool block, selected;
            internal int destroyed, restored, probes;
            internal long clock, stall;
            internal Action onRetire;
            public bool ConfirmOutput() { probes++; return !mirrored; }
            public bool Raise() { block=raised=true; return !partial; }
            public bool Intact() { clock+=stall; return raised && block && !stolen; }
            public bool SelectionClear() { return !selected; }
            public bool ContainsWindow(IntPtr ignored) { return raised; }
            public bool Restore()
            {
                restored++;
                if (!raised) return true;
                if (!lower && !hide) return false;
                raised=false; block=false;
                return true;
            }
            public bool Retire()
            {
                destroyed++;
                if (onRetire!=null) onRetire();
                if (!retire) throw new InvalidOperationException();
                raised=false;
                return true;
            }
        }

        internal static void Run()
        {
            Action<bool,string> check=InteractionChecks.Require;
            var host=new Fake();
            var g=new DriftGuard(host,()=>host.clock);
            check(g.Raise() && g.Check(false) && host.probes==2,"acquire and post-check");
            host.mirrored=true;
            check(!g.Check(true),"change before release");
            host.mirrored=false;
            check(!g.Check(true) && !g.SelectionClear() && !g.ContainsWindow(new IntPtr(1)),"revoked grant");
            check(g.Withdraw() && g.Withdraw() && host.restored==1 && !g.Raise(),"one-way restore");

            host=new Fake();
            g=new DriftGuard(host,()=>host.clock);
            check(g.Raise(),"second grant");
            host.mirrored=true;
            host.clock+=1500;
            check(!g.Check(false) && g.Withdraw(),"periodic monitor check");
            host=new Fake{stolen=true};
            g=new DriftGuard(host,()=>host.clock);
            check(!g.Raise() && !host.raised,"lost ownership");
            host=new Fake{selected=true};
            g=new DriftGuard(host,()=>host.clock);
            check(!g.Raise() && !host.raised,"selection veto");
            host=new Fake{partial=true,lower=false};
            g=new DriftGuard(host,()=>host.clock);
            check(!g.Raise() && !host.raised && host.destroyed==0,"failed raise, hide fallback");
            host=new Fake{stall=381};
            g=new DriftGuard(host,()=>host.clock);
            check(!g.Raise() && !host.raised,"late inspection");
            foreach(bool retire in new[]{true,false})
            {
                host=new Fake{lower=false,hide=false,retire=retire};
                g=new DriftGuard(host,()=>host.clock);
                bool safe=false;
                host.onRetire=()=>safe=!g.Check(true) && !g.Live && !g.Withdraw() && host.block;
                check(g.Raise() && g.Withdraw()==retire && g.Fault && safe && !g.Live &&
                    !g.Check(true) && host.raised!=retire && host.block && host.destroyed==1,
                    "lower and hide failed; deny pass-through and retire once");
            }
        }
    }
}
