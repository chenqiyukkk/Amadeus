using System;
using System.Drawing;

namespace Amadeus.OrbitV3
{
    internal static class DriftLabels
    {
        internal static Rectangle Place(Rectangle work,Rectangle actor,Rectangle card,Rectangle pager,
            DriftSlot[] slots,int active,float scale,string text)
        {
            var tile=Rectangle.Empty;
            foreach (var slot in slots) if (slot.Index==active) tile=slot.Bounds;
            if (tile.IsEmpty) return tile;
            int gap=(int)Math.Ceiling(5*scale), h=(int)Math.Ceiling(30*scale);
            int desired=(int)Math.Ceiling(Math.Min(335,Math.Max(70,text.Length*14+26))*scale);
            int cx=tile.X+tile.Width/2,cy=tile.Y+tile.Height/2;
            foreach (int w in new[]{desired,Math.Min(desired,(int)Math.Ceiling(132*scale))})
            {
                int x=Math.Max(work.Left,Math.Min(cx-w/2,work.Right-w));
                int y=cy-h/2;
                foreach (var box in new[]{
                    new Rectangle(x,tile.Bottom+gap,w,h),new Rectangle(x,tile.Top-gap-h,w,h),
                    new Rectangle(tile.Right+gap,y,w,h),new Rectangle(tile.Left-gap-w,y,w,h),
                    new Rectangle(pager.Left,pager.Top-gap-h,w,h),new Rectangle(pager.Left,pager.Bottom+gap,w,h),
                    new Rectangle(pager.Right-w,pager.Top-gap-h,w,h),new Rectangle(pager.Right-w,pager.Bottom+gap,w,h)})
                    if (Clear(box,work,actor,card,pager,slots)) return box;
                // Rare dense-page case. Search nearby free space on a DIP grid once per hover.
                int stride=Math.Max(1,(int)Math.Round(8*scale));
                long best=long.MaxValue;
                Rectangle result=Rectangle.Empty;
                for(int l=work.Left;l<=work.Right-w;l+=stride)
                    for(int t=work.Top;t<=work.Bottom-h;t+=stride)
                    {
                        long dx=l+w/2-cx,dy=t+h/2-cy,score=dx*dx+dy*dy;
                        if(score>=best) continue;
                        var b=new Rectangle(l,t,w,h);
                        if (!Clear(b,work,actor,card,pager,slots)) continue;
                        best=score; result=b;
                    }
                if(!result.IsEmpty) return result;
            }
            return Rectangle.Empty;
        }

        static bool Clear(Rectangle b,Rectangle work,Rectangle actor,Rectangle card,Rectangle pager,DriftSlot[] slots)
        {
            if (!work.Contains(b) || b.IntersectsWith(actor) || (!card.IsEmpty && b.IntersectsWith(card)) ||
                b.IntersectsWith(pager)) return false;
            foreach(var slot in slots) if (slot.Bounds.IntersectsWith(b)) return false;
            return true;
        }
    }
}
