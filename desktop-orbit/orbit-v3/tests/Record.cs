using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace Amadeus.OrbitV3
{
    // Only the in-memory controller receives this synthetic timeline.
    internal static class Record
    {
        internal static void Interaction()
        {
            using(var studio=new Studio(CurrentStyle.Tide,14))
            using(var frame=new Bitmap(Studio.Width,Studio.Height,PixelFormat.Format32bppPArgb))
            using(var g=Graphics.FromImage(frame))
            using(var video=new Video("interaction"))
            {
                var m=new DriftMotion(studio.Layout,14,132,0);
                double gx=0,gy=0;
                Point? cursor=null;
                Rectangle icon=Rectangle.Empty;
                for(int f=0;f<Studio.Duration*Studio.Fps;f++)
                {
                    long now=(long)Math.Round(1000.0*f/Studio.Fps);
                    bool reduced=now>=20500 && now<25200;
                    if (f==210)
                    {
                        icon=m.Slots()[0].Bounds;
                        cursor=new Point(icon.X+43,icon.Y+43);
                        m.Enter(0,now);
                    }
                    if (f==285 && !m.Down(0,icon,cursor.Value,true,now)) throw new InvalidOperationException();
                    if (f==291 && !m.Up(0,icon,cursor.Value,true,now,new Size(4,4))) throw new InvalidOperationException();
                    if (f==360) { m.Leave(0,now); cursor=null; }
                    if (f==645) m.Select(5,now);
                    if (f==729) m.Select(-1,now);
                    m.Advance(now,reduced);
                    var slots=m.Slots();
                    bool look=m.ReadyToLook(now);
                    if (cursor!=null && icon!=slots[0].Bounds) throw new InvalidOperationException("unsteady pointer");
                    gx+=((look && !reduced ? (icon.X+34-800)/430.0 : 0)-gx)*.24;
                    gy+=((look && !reduced ? (icon.Y+34-455)/440.0 : 0)-gy)*.24;
                    studio.Paint(g,slots,m.Attention,m.Heat(m.Attention),m.Pressed>=0,gx,gy,look,cursor,reduced);
                    string status=now<7000 ? "向同一方向流动，每枚图标独立漂移" :
                        now<9500 ? "悬停即停住，显示名称和视线反馈" :
                        now<12000 ? "本地模拟点按，图标保持原位" :
                        now<20500 ? "移开指针，逐渐恢复流速" :
                        reduced ? "减少动态效果，静止时仍可聚焦查看名称" : "恢复流动，延续暂停位置";
                    Studio.Text(g,status,50,932,21,Color.FromArgb(236,244,255),false);
                    Studio.Text(g,"交互演示     /     合成输入",1300,937,16,Color.FromArgb(214,229,248),false);
                    if(f==265) frame.Save("proof/hover.png",ImageFormat.Png);
                    video.Add(frame);
                }
            }
        }
    }
}
