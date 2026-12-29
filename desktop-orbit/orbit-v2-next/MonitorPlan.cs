using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Amadeus.OrbitV2;

namespace Amadeus.OrbitNext
{
    internal sealed class Display
    {
        internal readonly string Id;
        internal readonly Rectangle Bounds,Work;
        internal readonly int Dpi;
        internal readonly bool BuiltIn;
        internal Display(string id,Rectangle bounds,Rectangle work,int dpi,bool builtIn)
        {
            Id=id; Bounds=bounds; Work=work; Dpi=dpi; BuiltIn=builtIn;
        }
        internal bool Same(Display d)
        {
            return d!=null && Id==d.Id && Bounds==d.Bounds && Work==d.Work &&
                Dpi==d.Dpi && BuiltIn==d.BuiltIn;
        }
    }

    internal sealed class Item
    {
        internal readonly string Id;
        internal readonly Rectangle Bounds;
        internal Item(string id,Rectangle bounds) { Id=id; Bounds=bounds; }
    }

    // Include process start time. Even PID and HWND reuse must not authorize a new Explorer.
    internal sealed class ShellStamp
    {
        readonly uint pid;
        readonly long started;
        readonly IntPtr root,view,list,background,surface;
        internal ShellStamp(uint processId,long birth,IntPtr shell,IntPtr folder,
            IntPtr icons,IntPtr worker,IntPtr ours)
        {
            pid=processId; started=birth; root=shell; view=folder;
            list=icons; background=worker; surface=ours;
        }
        internal bool Valid
        {
            get
            {
                var ids=new[]{root,view,list,background,surface};
                return pid!=0 && started>0 && !ids.Contains(IntPtr.Zero) && ids.Distinct().Count()==ids.Length;
            }
        }
        internal bool Same(ShellStamp s)
        {
            return s!=null && pid==s.pid && started==s.started && root==s.root && view==s.view &&
                list==s.list && background==s.background && surface==s.surface;
        }
    }

    // A host sample has no user labels, commands, PIDs exposed to callers or file paths.
    // Bounds and work areas are physical virtual-screen pixels, including negative origins.
    internal sealed class Sample
    {
        internal readonly Display[] Screens;
        internal readonly ShellStamp Shell;
        internal readonly Rectangle Surface,Interior,Actor,Chat;
        internal readonly int SurfaceDpi;
        internal readonly long Taken;
        internal readonly bool Raised,Safe;
        internal Sample(Display[] screens,ShellStamp shell,Rectangle surface,int dpi,Rectangle interior,
            Rectangle actor,Rectangle chat,long now,bool raised,bool safe)
        {
            Screens=screens==null ? null : (Display[])screens.Clone();
            Shell=shell; Surface=surface; SurfaceDpi=dpi; Interior=interior;
            Actor=actor; Chat=chat; Taken=now; Raised=raised; Safe=safe;
        }
    }

    internal sealed class MonitorPlan
    {
        internal readonly Display Target,Other;
        internal readonly OrbitLayout Layout;
        internal readonly Rectangle Interior,Actor,Chat;
        readonly ShellStamp shell;
        readonly Item[] chosen;
        readonly Dictionary<string,Rectangle> positions;
        internal Item[] Selected { get { return (Item[])chosen.Clone(); } }
        internal int Count { get { return chosen.Length; } }

        MonitorPlan(Sample sample,Display target,Display other,Item[] selected,
            Dictionary<string,Rectangle> items,OrbitLayout layout)
        {
            Target=target; Other=other; Layout=layout; shell=sample.Shell;
            Interior=sample.Interior; Actor=sample.Actor; Chat=sample.Chat;
            chosen=selected; positions=items;
        }

        static bool GoodId(string id)
        {
            return id!=null && id.Length==32 && id.All(c=>(c>='0' && c<='9') || (c>='a' && c<='f'));
        }
        internal static bool Rect(Rectangle r)
        {
            return r.Width>0 && r.Height>0 && r.Width<=65535 && r.Height<=65535 &&
                r.Left>=-131072 && r.Top>=-131072 && (long)r.Left+r.Width<=131072 &&
                (long)r.Top+r.Height<=131072;
        }
        static bool Valid(Display d)
        {
            return d!=null && GoodId(d.Id) && Rect(d.Bounds) && Rect(d.Work) &&
                d.Bounds.Contains(d.Work) && d.Dpi>=96 && d.Dpi<=768;
        }

        internal static bool Pair(Display[] screens)
        {
            if (screens==null || screens.Length!=2 || !Valid(screens[0]) || !Valid(screens[1]) ||
                screens[0].Id==screens[1].Id) return false;
            var a=screens[0].Bounds;
            var b=screens[1].Bounds;
            return ((a.Right==b.Left || b.Right==a.Left) && a.Top<b.Bottom && b.Top<a.Bottom) ||
                ((a.Bottom==b.Top || b.Bottom==a.Top) && a.Left<b.Right && b.Left<a.Right);
        }

        internal static bool SamePair(Display[] a,Display[] b)
        {
            return Pair(a) && Pair(b) && a.All(d=>b.Any(d.Same));
        }

        static bool ValidSample(Sample sample,Display target)
        {
            if (sample==null || !sample.Safe || sample.Shell==null || !sample.Shell.Valid ||
                !Pair(sample.Screens) || !Valid(target) || !sample.Screens.Any(target.Same) ||
                sample.Surface!=target.Bounds || sample.SurfaceDpi!=target.Dpi ||
                !Rect(sample.Interior) || !target.Work.Contains(sample.Interior) ||
                !Rect(sample.Actor) || !sample.Interior.Contains(sample.Actor)) return false;
            return sample.Chat.IsEmpty || (Rect(sample.Chat) && sample.Interior.Contains(sample.Chat) &&
                !sample.Actor.IntersectsWith(sample.Chat));
        }

        // Pass the display object selected in the native picker, never a mutable
        // Screen.AllScreens ordinal, a primary flag, or a nearest-monitor guess.
        internal static MonitorPlan Build(Display target,bool externalConsent,Sample sample,Item[] items,int sizeDip)
        {
            if (!ValidSample(sample,target) || sample.Raised || (!target.BuiltIn && !externalConsent) ||
                items==null || items.Length==0 || items.Length>2048) return null;
            var other=sample.Screens.First(d=>d.Id!=target.Id);
            var all=new Dictionary<string,Rectangle>(StringComparer.Ordinal);
            var selected=new List<Item>();
            foreach(var item in items)
            {
                if (item==null || !GoodId(item.Id) || !Rect(item.Bounds) || all.ContainsKey(item.Id)) return null;
                bool primary=target.Bounds.Contains(item.Bounds);
                bool secondary=other.Bounds.Contains(item.Bounds);
                if (primary==secondary) return null;
                all.Add(item.Id,item.Bounds);
                if (primary) selected.Add(item);
            }
            if (selected.Count==0) return null;
            var layout=OrbitLayout.Create(sample.Interior,sample.Actor,sample.Chat,
                target.Dpi/96f,sizeDip,selected.Count);
            return layout==null ? null : new MonitorPlan(sample,target,other,selected.ToArray(),all,layout);
        }

        internal bool Matches(Sample s,bool raised)
        {
            return ValidSample(s,Target) && s.Raised==raised && s.Screens.Any(Other.Same) &&
                shell.Same(s.Shell) && s.Interior==Interior && s.Actor==Actor && s.Chat==Chat;
        }

        // Catalog order can change. Compare the complete ID-to-position map,
        // including the nonselected display, independently from rendering order.
        internal bool SameItems(Item[] rows)
        {
            if (rows==null || rows.Length!=positions.Count) return false;
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in rows)
            {
                Rectangle box;
                if (item==null || item.Id==null || !seen.Add(item.Id) ||
                    !positions.TryGetValue(item.Id,out box) || item.Bounds!=box) return false;
            }
            return true;
        }

        internal bool MatchesPage(int page,double turns,string id,Rectangle actual,Point pointer)
        {
            if (!Rect(actual) || !Interior.Contains(actual) || !actual.Contains(pointer) ||
                Other.Bounds.IntersectsWith(actual)) return false;
            foreach (var s in Layout.Sample(page,turns))
                if (s.Opacity>=.75 && s.Bounds==actual && chosen[s.Index].Id==id) return true;
            return false;
        }
    }
}
