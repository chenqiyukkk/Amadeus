using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;

namespace Amadeus.OrbitNext
{
    // Diagram of the synthetic extent fixtures. No screenshot or outside pixels.
    internal static class Proof
    {
        static readonly Color White=Color.FromArgb(239,246,255), Blue=Color.FromArgb(135,218,244),
            Grey=Color.FromArgb(170,189,212), Amber=Color.FromArgb(255,205,130);
        const float K=.175f;

        static void Text(Graphics g,string s,float x,float y,float size,Color c,bool heavy=false)
        {
            using(var font=new Font("Microsoft YaHei UI",size,heavy?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var ink=new SolidBrush(c)) g.DrawString(s,font,ink,x,y);
        }
        static Rectangle Box(Display d,Rectangle r)
        {
            return new Rectangle((int)Math.Round((r.Left-d.Bounds.Left)*K),
                (int)Math.Round((r.Top-d.Bounds.Top)*K),(int)Math.Round(r.Width*K),(int)Math.Round(r.Height*K));
        }
        static Bitmap Panel(Display d,MonitorPlan p,Item[] rows)
        {
            var canvas=new Bitmap((int)(K*d.Bounds.Width),(int)(K*d.Bounds.Height));
            using(var g=Graphics.FromImage(canvas))
            using(var fill=new LinearGradientBrush(new Point(0,0),new Point(canvas.Width,canvas.Height),
                Color.FromArgb(30,63,95),Color.FromArgb(17,34,61)))
            using(var tile=new SolidBrush(Blue))
            using(var warm=new SolidBrush(Amber))
            using(var trim=new Pen(Color.FromArgb(96,153,202),1))
            {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.FillRectangle(fill,0,0,canvas.Width,canvas.Height);
                var work=Box(d,d.Work);
                g.DrawLine(trim,0,work.Bottom,canvas.Width,work.Bottom);
                if (p!=null && p.Target.Id==d.Id)
                {
                    var actor=Box(d,p.Actor);
                    var chat=Box(d,p.Chat);
                    using(var veil=new SolidBrush(Color.FromArgb(46,168,223,241)))
                    {
                        g.FillRectangle(veil,chat);
                        g.FillEllipse(veil,actor);
                    }
                    Text(g,"人物",actor.Left+actor.Width/2-17,actor.Top+actor.Height/2-10,14,White);
                    Text(g,"对话",chat.Left+chat.Width/2-17,chat.Top+chat.Height/2-10,14,White);
                    var slots=p.Layout.Sample(0,.13);
                    foreach (var s in slots)
                    {
                        var hit=Box(d,s.Bounds);
                        hit.Inflate(-2,-2);
                        g.FillEllipse(warm,hit);
                    }
                    var b=Box(d,p.Layout.Pager);
                    g.FillRectangle(warm,b);
                    Text(g,slots.Length+" / "+p.Count,canvas.Width-84,14,15,Amber,true);
                }
                else
                {
                    int count=0;
                    foreach(var row in rows.Where(i=>d.Bounds.Contains(i.Bounds)))
                    {
                        var b=Box(d,row.Bounds);
                        b.Inflate(-3,-3);
                        g.FillRectangle(tile,b);
                        count++;
                    }
                    Text(g,count+" 项",canvas.Width-72,14,15,Blue,true);
                }
                g.DrawRectangle(trim,0,0,canvas.Width-1,canvas.Height-1);
            }
            return canvas;
        }
        static bool Equal(Bitmap a,Bitmap b)
        {
            if (a.Size!=b.Size) return false;
            for (int y=0;y<a.Height;y++)
                for (int x=0;x<a.Width;x++)
                    if (a.GetPixel(x,y)!=b.GetPixel(x,y)) return false;
            return true;
        }

        internal static void Run()
        {
            var pair=GuardChecks.Pair;
            var rows=GuardChecks.Rows();
            using(var art=new Bitmap(1464,1390))
            using(var g=Graphics.FromImage(art))
            {
                g.Clear(Color.FromArgb(9,19,34));
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                Text(g,"ORBIT    /    02      双屏隔离演练",48,34,31,White,true);
                Text(g,"合成坐标示意   ·   蓝色为原有位置，金色为环绕项目   ·   右上角显示本页数量和总数",50,88,17,Grey);
                Text(g,"左侧外屏    2560 × 1440    150%",392,138,17,Blue,true);
                Text(g,"右侧内屏    3200 × 2000    200%",854,138,17,Blue,true);
                for(int row=0;row<3;row++)
                {
                    int y=183+row*390;
                    var target=pair[row==1?1:0];
                    var sample=GuardChecks.Frame(target,100);
                    var p=row==2 ? null : MonitorPlan.Build(target,row==1,sample,rows,68);
                    GuardChecks.Expect(row==2 || p!=null,"proof scene");
                    var head=new[]{"选择内屏","明确选择外屏","撤层后"}[row];
                    var note=new[]{"45 项进入内屏环，分多页。","13 项进入外屏环。","两个原视图均可见。"}[row];
                    var extra=new[]{"外屏 13 项仍在原位。","内屏 45 项仍在原位。","没有写入图标坐标。"}[row];
                    Text(g,"0"+(row+1),50,y+64,18,Amber,true);
                    Text(g,head,50,y+100,27,White,true);
                    Text(g,note,50,y+158,18,Grey);
                    Text(g,extra,50,y+194,18,Grey);
                    for(int i=0;i<2;i++)
                    using(var plain=Panel(pair[i],null,rows))
                    using(var b=Panel(pair[i],p,rows))
                    {
                        GuardChecks.Expect(Equal(plain,b)==(p==null || p.Target.Id!=pair[i].Id),
                            "offscreen non-selected pixels unchanged");
                        g.DrawImageUnscaled(b,i==0?854:392,y+(i==0?21:0));
                    }
                }
                Text(g,"图中仅有合成项目。独立的进程退出演练检查子窗口归属、层序和两侧命中结果。",50,1342,16,Grey);
                art.Save(@"proof\two-displays.png",ImageFormat.Png);
            }
        }
    }
}
