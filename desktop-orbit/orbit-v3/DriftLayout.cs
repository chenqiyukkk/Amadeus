using System;
using System.Collections.Generic;
using System.Drawing;

namespace Amadeus.OrbitV3
{
    internal enum CurrentStyle { Quiet, Tide, Swell }

    internal struct DriftSlot
    {
        internal readonly int Index;
        internal readonly Rectangle Bounds;
        internal DriftSlot(int index, Rectangle box) { Index=index; Bounds=box; }
    }

    // Pure, seekable motion. No frame-to-frame solver, wall-clock dependence,
    // random draws at render time, or changes to the ordering of a page.
    internal sealed class DriftLayout
    {
        const double Cycle=2*Math.PI, Quarter=Math.PI/2;
        internal int Capacity { get; private set; }
        internal int PageCount { get; private set; }
        internal int Size { get; private set; }
        internal Rectangle Pager { get; private set; }
        internal bool OpenWater { get { return pools==null; } }
        readonly Particle[] seeds;
        readonly CurrentStyle style;
        readonly double unit,pace,bob;
        double left,right,top,bottom,radius,horizontal,vertical,perimeter,spacing;
        double xRoom1,xRoom2,yRoom1,yRoom2,headroom;
        Rectangle[] pools;
        Rectangle[] eddies=new Rectangle[0];
        readonly Rectangle actor,chat,work;
        readonly int pad;
        readonly double inset;

        struct Particle
        {
            internal readonly double A,B,C,D,E,F,Range,Gap,Period;
            internal Particle(string id)
            {
                uint bits=2166136261;
                foreach(char c in id) bits=unchecked((bits^c)*16777619);
                A=Cycle*Next(ref bits); B=Cycle*Next(ref bits);
                C=Cycle*Next(ref bits); D=Cycle*Next(ref bits);
                E=Cycle*Next(ref bits); F=Cycle*Next(ref bits);
                Range=Next(ref bits); Gap=.13+2.1*Math.Pow(Next(ref bits),2);
                Period=.83+.34*Next(ref bits);
            }
            static double Next(ref uint s)
            {
                uint x=unchecked(s+=0x9e3779b9u);
                x=unchecked((x^(x>>16))*0x21f0aaad);
                x=unchecked((x^(x>>15))*0x735a2d97);
                return (x^(x>>15))/4294967296.0;
            }
        }

        DriftLayout(Rectangle interior,Rectangle portrait,Rectangle card,float scale,
            int dip,string[] ids,CurrentStyle kind)
        {
            work=interior; actor=portrait; chat=card; unit=scale; style=kind;
            Size=(int)Math.Round(dip*(double)scale);
            pad=(int)Math.Ceiling(4*unit);
            inset=Size*.5+pad;
            pace=kind==CurrentStyle.Quiet?.83:kind==CurrentStyle.Tide?1:1.09;
            bob=2.6*unit;
            seeds=new Particle[ids.Length];
            for (int i=0;i<seeds.Length;i++) seeds[i]=new Particle(ids[i]);
        }

        static bool Valid(Rectangle r)
        {
            return r.Width>0 && r.Height>0 && r.Width<=65536 && r.Height<=65536 &&
                r.X>=-131072 && r.Y>=-131072 && (long)r.Left+r.Width<=131072 && (long)r.Top+r.Height<=131072;
        }

        internal static DriftLayout Create(Rectangle work,Rectangle actor,Rectangle chat,
            float scale,int sizeDip,string[] ids,CurrentStyle style)
        {
            if (!(scale>=.5f && scale<=8) || sizeDip<64 || sizeDip>72 || !Valid(work) ||
                !Valid(actor) || !work.Contains(actor) || (!chat.IsEmpty && !Valid(chat)) ||
                ids==null || ids.Length<1 || ids.Length>32768 ||
                (int)style<0 || (int)style>2) return null;
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(string id in ids) if (String.IsNullOrEmpty(id) || id.Length>128 || !seen.Add(id)) return null;
            var model=new DriftLayout(work,actor,chat,scale,sizeDip,ids,style);
            if (!model.PlaceBar() || (!model.Channel() && !model.Pockets())) return null;
            model.PageCount=1+(ids.Length-1)/model.Capacity;
            return model;
        }

        bool PlaceBar()
        {
            int x=(int)Math.Round(156*unit), y=(int)Math.Round(36*unit), m=3*pad;
            foreach (int row in new[]{work.Bottom-y-m,work.Top+m})
                foreach (int col in new[]{work.Left+m,work.Right-x-m})
                {
                    var b=new Rectangle(col,row,x,y);
                    if (work.Contains(b) && !actor.IntersectsWith(b) && (chat.IsEmpty || !chat.IntersectsWith(b)))
                    { Pager=b; return true; }
                }
            return false;
        }

        // A convex inner clearance boundary, never drawn. At any position the
        // whole outward normal segment belongs to free space. Projecting the
        // moving centers back to this convex set cannot increase their distance.
        bool Channel()
        {
            double x0=work.Left+inset, x1=work.Right-inset;
            double y0=work.Top+inset, y1=work.Bottom-inset;
            foreach(var obstacle in new[]{chat,Pager})
            {
                if (obstacle.IsEmpty || !work.IntersectsWith(obstacle)) continue;
                if (obstacle.Left>=actor.Right) x1=Math.Min(x1,obstacle.Left-inset);
                else if (obstacle.Right<=actor.Left) x0=Math.Max(x0,obstacle.Right+inset);
                else if (obstacle.Bottom<=actor.Top) y0=Math.Max(y0,obstacle.Bottom+inset);
                else if (obstacle.Top>=actor.Bottom) y1=Math.Min(y1,obstacle.Top-inset);
                else return false;
            }
            left=actor.Left-inset; right=actor.Right+inset;
            top=actor.Top-inset; bottom=actor.Bottom+inset;
            yRoom1=top-y0; yRoom2=y1-bottom;
            if (yRoom1<0 || yRoom2<0) return false;
            radius=Math.Min((style==CurrentStyle.Quiet?76:style==CurrentStyle.Tide?54:43)*unit,
                Math.Min((bottom-top)*.21,Math.Min(left-x0,x1-right)*.72));
            if (radius<38*unit) return false;
            xRoom1=Math.Min(left-radius-x0,Math.Min(work.Height*.57,(bottom-top)*.61));
            xRoom2=Math.Min(x1-right-radius,Math.Min(work.Height*.57,(bottom-top)*.61));
            headroom=Math.Min(22*unit,Math.Min(Math.Min(xRoom1,xRoom2),Math.Min(yRoom1,yRoom2)));
            horizontal=right-left;
            vertical=bottom-top-2*radius;
            // For an arc straddling a quarter bend, the shortest chord spans
            // equal arc distances either side. Past the bend that chord is
            // (d + (2 - pi/2) * radius) / sqrt(2). Include bob and rounding.
            double clearance=Size+pad+2*bob+2;
            spacing=Math.Max(1.59*clearance,2*clearance-.42*radius);
            if (Math.Min(horizontal,vertical)<spacing) return false;
            perimeter=2*horizontal+2*vertical+Cycle*radius;
            Capacity=Math.Min(24,(int)(perimeter/(spacing+5*unit)));
            if (style!=CurrentStyle.Quiet && seeds.Length>=4 && Capacity>=4)
            {
                eddies=FarField();
                Capacity+=eddies.Length;
            }
            return Capacity>=2;
        }

        // The broad, outer currents occupy the free bays beside the faster
        // through-flow. They turn back before the chat card rather than drifting
        // through it. The partition is constant for the lifetime of the layout.
        Rectangle[] FarField()
        {
            var west=new List<Rectangle>();
            var east=new List<Rectangle>();
            foreach(bool a in new[]{true,false})
            {
                var output=a?west:east;
                bool blocked=!chat.IsEmpty && work.IntersectsWith(chat) &&
                    (a?chat.Right<=actor.Left:chat.Left>=actor.Right);
                double limit=a?left-radius:right+radius;
                double space=a?xRoom1:xRoom2;
                double margin=Math.Min(space,(style==CurrentStyle.Tide?2.96:2.26)*Size);
                int boundary=(int)Math.Round(limit+(a?-1:1)*(margin+inset+pad));
                int l=a?work.Left:boundary, r=a?boundary:work.Right;
                if (r-l<Size*2.2) continue;
                int topEdge=work.Top, baseEdge=work.Bottom;
                if (l<Pager.Right && r>Pager.Left)
                {
                    if (Pager.Top>work.Top+work.Height/2) baseEdge=Pager.Top;
                    else topEdge=Pager.Bottom;
                }
                int count=style==CurrentStyle.Swell?4:3;
                if (blocked)
                {
                    AddBays(output,l,topEdge,r,Math.Min(baseEdge,chat.Top),1);
                    AddBays(output,l,Math.Max(topEdge,chat.Bottom),r,baseEdge,1);
                }
                else AddBays(output,l,topEdge,r,baseEdge,count);
                if (output.Count>0)
                {
                    if (a) xRoom1=margin;
                    else xRoom2=margin;
                }
            }
            var result=new List<Rectangle>();
            for(int i=0;i<Math.Max(west.Count,east.Count);i++)
            {
                if (i<west.Count) result.Add(west[(i+west.Count/2)%west.Count]);
                if (i<east.Count) result.Add(east[i]);
            }
            return result.ToArray();
        }

        void AddBays(List<Rectangle> output,int l,int t,int r,int b,int count)
        {
            for(int j=0;j<count;j++)
            {
                var area=Rectangle.FromLTRB(l,t+(b-t)*j/count,r,t+(b-t)*(j+1)/count);
                area.Inflate(-pad*2,-pad*2);
                if (area.Width<Size*1.5 || area.Height<Size*1.25 || !work.Contains(area) ||
                    area.IntersectsWith(actor) || area.IntersectsWith(Pager) ||
                    (!chat.IsEmpty && area.IntersectsWith(chat))) continue;
                output.Add(area);
            }
        }

        // When even one full-size tile cannot traverse the top or bottom, a
        // complete revolution is impossible. Divide the free side areas into
        // irregular pools instead. Each one contains a local eddy and a soft
        // bias toward the same direction of flow, with no teleport or fade.
        bool Pockets()
        {
            var zones=new List<Rectangle>();
            foreach (bool west in new[]{true,false})
            {
                int l=west?work.Left:actor.Right+pad, r=west?actor.Left-pad:work.Right;
                if (!chat.IsEmpty && chat.IntersectsWith(work))
                {
                    if (west && chat.Right<=actor.Left) l=Math.Max(l,chat.Right+pad);
                    if (!west && chat.Left>=actor.Right) r=Math.Min(r,chat.Left-pad);
                }
                int t=work.Top, b=work.Bottom;
                if (Pager.Left<r && Pager.Right>l)
                {
                    if (Pager.Top>work.Top+work.Height/2) b=Pager.Top-pad;
                    else t=Pager.Bottom+pad;
                }
                var rect=Rectangle.FromLTRB(l+pad,t+pad,r-pad,b-pad);
                if (rect.Width>=Size && rect.Height>=Size &&
                    (chat.IsEmpty || !chat.IntersectsWith(rect))) zones.Add(rect);
            }
            var parts=new List<Rectangle>();
            foreach (var zone in zones)
            {
                int cols=Math.Min(3,Math.Max(1,(int)(zone.Width/(2.8*Size))));
                int rows=Math.Min(6,Math.Max(1,(int)(zone.Height/(1.75*Size))));
                for (int c=0;c<cols;c++)
                    for (int r=0;r<rows;r++)
                    {
                        var b=Rectangle.FromLTRB(zone.Left+c*zone.Width/cols,zone.Top+r*zone.Height/rows,
                            zone.Left+(c+1)*zone.Width/cols,zone.Top+(r+1)*zone.Height/rows);
                        b.Inflate(-pad,-pad);
                        if (b.Width>=Size && b.Height>=Size) parts.Add(b);
                    }
            }
            if (parts.Count==0) return false;
            // Fill the largest spatial holes first, interleaving the two sides.
            var ordered=new List<Rectangle>();
            while (parts.Count>0 && ordered.Count<24)
            {
                int best=0;
                double far=-1;
                for (int i=0;i<parts.Count;i++)
                {
                    var box=parts[i];
                    double score=ordered.Count==0 ? 1.0/(1+Distance2(box,actor)):double.MaxValue;
                    foreach (var prior in ordered) score=Math.Min(score,Distance2(box,prior));
                    if (score>far) { best=i; far=score; }
                }
                ordered.Add(parts[best]); parts.RemoveAt(best);
            }
            pools=ordered.ToArray(); Capacity=pools.Length;
            return true;
        }

        static double Distance2(Rectangle a,Rectangle b)
        {
            double x=a.X-b.X+(a.Width-b.Width)*.5, y=a.Y-b.Y+(a.Height-b.Height)*.5;
            return x*x+y*y;
        }

        static double Blend(double x) { return x*x*(3-2*x); }

        double Layer(Particle p,double t)
        {
            double wave=.53*Math.Sin(.100*t+p.A)+.31*Math.Sin(.187*t+p.B)+.16*Math.Sin(.293*t+p.C);
            // Distinct depth envelopes, with slow exchange between near and far.
            double reach=style==CurrentStyle.Quiet?.105:style==CurrentStyle.Tide?.24:.36;
            double level=.5+(p.Range-.5)*(1.66-1.65*reach)+reach*wave;
            return .025+.95*Blend(Math.Max(0,Math.Min(1,level)));
        }

        DriftSlot At(int i,double x,double y)
        {
            return new DriftSlot(i,new Rectangle((int)Math.Round(x-Size*.5),
                (int)Math.Round(y-Size*.5),Size,Size));
        }

        DriftSlot Pool(int i,Rectangle q,double time)
        {
            var p=seeds[i];
            double t=time*p.Period*pace;
            double w=.5*(q.Width-Size),h=.5*(q.Height-Size);
            t*=Math.Min(1,205*unit/Math.Max(w,h));
            double theta=t*.126+p.B+.26*Math.Sin(t*.17+p.F);
            double sign=q.Right<actor.Left?1:-1;
            double x=.64*Math.Cos(theta)+.29*Math.Sin(.094*t+p.E);
            double y=.72*sign*Math.Sin(theta)+.24*Math.Sin(.26*t+p.A);
            return At(i,q.Left+q.Width*.5+w*x,q.Top+q.Height*.5+h*y);
        }

        DriftSlot Flow(int i,double progress,double time)
        {
            var p=seeds[i];
            double t=time*p.Period;
            double z=Layer(p,t);
            double d=progress-Math.Floor(progress/perimeter)*perimeter;
            double half=perimeter*.5;
            bool lower=d>=half;
            if (lower) d-=half;
            double x,y,nx,ny,room=headroom,curve=radius*Quarter;
            if (d<horizontal)
            {
                double u=d/horizontal;
                x=left+d; y=top; nx=0; ny=-1;
                double v=Math.Sin(Math.PI*u);
                room+=((lower?yRoom2:yRoom1)-headroom)*v*v;
            }
            else if ((d-=horizontal)<curve)
            {
                double a=d/radius;
                nx=Math.Sin(a); ny=-Math.Cos(a);
                x=right+radius*nx; y=top+radius*(1+ny);
            }
            else if ((d-=curve)<vertical)
            {
                x=right+radius; y=top+radius+d; nx=1; ny=0;
                double u=d/vertical;
                double v=Math.Sin(Math.PI*u);
                double broad=v*v*(1.46-.46*v*v);
                room+=((lower?xRoom1:xRoom2)-headroom)*broad;
            }
            else
            {
                double a=(d-vertical)/radius;
                nx=Math.Cos(a); ny=Math.Sin(a);
                x=right+radius*nx; y=bottom-radius*(1-ny);
            }
            double r=room*z;
            x+=nx*r; y+=ny*r;
            if (lower) { x=left+right-x; y=top+bottom-y; }
            double amplitude=style==CurrentStyle.Quiet?.56:style==CurrentStyle.Tide?.86:1;
            y+=bob*amplitude*(.68*Math.Sin(t*.75+p.F)+.32*Math.Sin(t*1.14+p.C));
            x+=.47*bob*amplitude*Math.Sin(t*.54+p.A);
            return At(i,x,y);
        }

        internal DriftSlot[] Sample(int zeroBasedPage,double seconds)
        {
            if (zeroBasedPage<0 || zeroBasedPage>=PageCount || !(seconds>=0 && seconds<1e10))
                return new DriftSlot[0];
            int start=zeroBasedPage*Capacity,n=Math.Min(Capacity,seeds.Length-start);
            var slots=new DriftSlot[n];
            if (pools!=null)
            {
                for(int j=0;j<n;j++) slots[j]=Pool(start+j,pools[j],seconds);
                return slots;
            }
            int distant=Math.Min(eddies.Length,(int)Math.Floor(n*(style==CurrentStyle.Swell?.48:.34)));
            distant=Math.Max(distant,n-(Capacity-eddies.Length));
            n-=distant;
            for(int j=0;j<distant;j++) slots[n+j]=Pool(start+n+j,eddies[j],seconds);
            double t=seconds*pace;
            // Only the spare arc length varies. Neighbor ordering and a hard
            // minimum gap are independent of the individual seeded speed waves.
            double slack=perimeter-n*spacing, total=0;
            double variation=style==CurrentStyle.Quiet?.22:style==CurrentStyle.Tide?.48:.65;
            // A sparse last page may have thousands of unused pixels. Bound
            // their changing share or a pair of distant items can surge.
            variation*=Math.Min(1,360*unit/Math.Max(1,slack));
            var weights=new double[n];
            for(int j=0;j<n;j++)
            {
                Particle p=seeds[start+j];
                double v=.65*Math.Sin(t*.074*p.Period+p.D)+.35*Math.Sin(t*.131+p.E);
                total+=weights[j]=p.Gap*(1+variation*v);
            }
            var first=seeds[start];
            double s=perimeter*(t/132.0+.018*Math.Sin(t*.057+first.D)+first.E/Cycle);
            for(int j=0;j<n;j++)
            {
                slots[j]=Flow(start+j,s,t);
                s+=spacing+slack*weights[j]/total;
            }
            return slots;
        }
    }
}
