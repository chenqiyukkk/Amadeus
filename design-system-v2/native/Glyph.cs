using System.Drawing;
using System.Drawing.Drawing2D;

namespace Amadeus.ClearUI
{
    internal static class Glyph
    {
        internal static void Ribbon(Graphics g,bool reversed,bool contrast) {
            Color a=contrast?SystemColors.WindowText:reversed?Color.FromArgb(255,223,214):Color.FromArgb(192,65,71);
            Color b=contrast?SystemColors.WindowText:reversed?Color.FromArgb(255,170,165):Color.FromArgb(136,36,54);
            using(var paper=new SolidBrush(a))
            using(var edge=new SolidBrush(b)) {
                g.FillPolygon(paper,new[]{new Point(1,26),new Point(13,4),new Point(17,4),new Point(8,26)});
                g.FillPolygon(edge,new[]{new Point(13,4),new Point(17,4),new Point(29,26),new Point(22,26)});
                g.FillPolygon(paper,new[]{new Point(7,20),new Point(18,15),new Point(20,20)});
            }
        }
        internal static void Paint(Graphics g,string id,float x,float y,float k,Color ink) {
            var state=g.Save();
            g.TranslateTransform(x,y);g.ScaleTransform(k,k);
            using(var p=new Pen(ink,id=="send"?2f:1.65f))
            using(var fill=new SolidBrush(ink)) {
                p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                switch(id){
                    case "prev":case "next":case "fold":
                        if(id=="prev")g.RotateTransform(180);
                        if(id=="fold")g.RotateTransform(90);
                        g.DrawLines(p,new[]{new Point(-2,-6),new Point(3,0),new Point(-2,6)});break;
                    case "prefs":
                        for(int i=-4;i<=4;i+=8) {
                            int a=i*3/4;
                            g.DrawLine(p,-8,i,a-2,i);g.DrawLine(p,a+2,i,8,i);
                            g.DrawEllipse(p,a-2.4f,i-2.4f,4.8f,4.8f);
                        }
                        break;
                    case "clear":
                        g.DrawLine(p,-7,-5,7,-5);
                        g.DrawLine(p,-2,-8,2,-8);
                        g.DrawLines(p,new[]{new Point(-5,-3),new Point(-4,7),new Point(4,7),new Point(5,-3)});
                        g.DrawLine(p,-1.6f,-1,-1.6f,4);g.DrawLine(p,1.6f,-1,1.6f,4);break;
                    case "mic":
                        using(var tube=GlassSurface.Rounded(new RectangleF(-3,-8,6,10),3))g.DrawPath(p,tube);
                        g.DrawArc(p,-6,-7,12,12,0,180);g.DrawLine(p,0,5,0,8);break;
                    case "send":
                        g.DrawLine(p,0,7,0,-7);
                        g.DrawLines(p,new[]{new Point(-6,-1),new Point(0,-7),new Point(6,-1)});break;
                    case "stop":
                        using(var stop=GlassSurface.Rounded(new RectangleF(-5,-5,10,10),2))g.FillPath(fill,stop);break;
                }
            }
            g.Restore(state);
        }
    }
}
