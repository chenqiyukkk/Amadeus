using System;
using System.Drawing;

namespace Amadeus.OrbitMulti
{
    // Attestations from a trusted future native sampler. epoch must change
    // even on a brief A->B->A transition; no inference from a timer alone.
    internal sealed class Foreground
    {
        internal readonly long Owner,Epoch;
        readonly bool allowed;
        internal Foreground(long owner,long epoch,bool desktopOrApprovedHost)
        { Owner=owner; Epoch=epoch; allowed=desktopOrApprovedHost; }
        internal bool Valid { get { return allowed && Owner>0 && Epoch>0; } }
        internal bool Same(Foreground f)
        { return Valid && f!=null && f.Valid && Owner==f.Owner && Epoch==f.Epoch; }
    }

    internal sealed class PathPair
    {
        internal sealed class Path
        {
            readonly string panel,source,target;
            internal Path(string panel,string source,string target)
            { this.panel=panel; this.source=source; this.target=target; }
            internal bool Maps(Display d)
            { return panel==d.Id && !String.IsNullOrEmpty(source) && !String.IsNullOrEmpty(target); }
            internal bool Distinct(Path p) { return panel!=p.panel && source!=p.source && target!=p.target; }
            internal bool Same(Path p) { return panel==p.panel && source==p.source && target==p.target; }
        }

        readonly Path[] paths;
        readonly long epoch;
        internal PathPair(long displayGeneration,params Path[] active)
        { epoch=displayGeneration; paths=active==null?null:(Path[])active.Clone(); }
        internal bool Valid(Display[] screens)
        {
            return MonitorPlan.Pair(screens) && epoch>0 && paths!=null && paths.Length==2 &&
                paths[0]!=null && paths[1]!=null && paths[0].Distinct(paths[1]) &&
                ((paths[0].Maps(screens[0]) && paths[1].Maps(screens[1])) ||
                 (paths[0].Maps(screens[1]) && paths[1].Maps(screens[0])));
        }
        internal bool Same(PathPair other)
        {
            return other!=null && other.epoch==epoch && other.paths!=null && other.paths.Length==2 &&
                other.paths[0]!=null && other.paths[1]!=null &&
                ((paths[0].Same(other.paths[0]) && paths[1].Same(other.paths[1])) ||
                 (paths[0].Same(other.paths[1]) && paths[1].Same(other.paths[0])));
        }
    }

    internal sealed class Hit
    {
        // Direct is the conjunction of physical unmodified input, matching
        // local pixel hit, window ownership, cursor and message coordinates.
        internal readonly int Index;
        internal readonly string Id;
        internal readonly Rectangle Box;
        internal readonly Point Point;
        internal readonly long Window,At;
        internal readonly bool Direct;
        internal readonly Foreground Front;
        internal Hit(int index,string id,Rectangle box,Point location,long window,long at,bool direct,Foreground front)
        { Index=index; Id=id; Box=box; Point=location; Window=window; At=at; Direct=direct; Front=front; }
    }
}
