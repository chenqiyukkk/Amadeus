using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class DockWindow
    {
        DockStatus systemArea;
        void PositionStatus() {
            if(!Visible || deposed || plan==null || Program.NativeTest) {
                if(systemArea!=null)systemArea.Hide();
                return;
            }
            if(systemArea==null)systemArea=new DockStatus(Ratio,action=>{
                if(action=="sound")Start("ms-settings:sound");
                else if(action=="menu")ShowCommands(plan.Centers.Length-1);
                else command(action);
            });
            systemArea.Place(monitor.Bounds,plan.Box.Left+(int)plan.Glass.Right);
        }
    }

    // The status strip is separate from the Dock so the Dock stays centred
    // when apps open or close. In narrow layouts its commands live in the menu.
    internal sealed class DockStatus : Form
    {
        readonly Action<string> pick;
        readonly float scale;
        readonly Font face,caption;
        readonly ToolTip hint=new ToolTip{InitialDelay=320,ReshowDelay=100};
        string minute;
        int hot=-1,pressed=-1;
        int P(float n){return (int)Math.Round(scale*n);}
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{
            var p=base.CreateParams;p.ExStyle=(p.ExStyle&~0x40000)|0x08000088;return p;
        }}
        internal DockStatus(float s,Action<string> action) {
            scale=s;pick=action;DoubleBuffered=true;Cursor=Cursors.Hand;
            ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;AccessibleName=Text="Amadeus 系统区";
            face=new Font("Segoe UI",13*s,FontStyle.Bold,GraphicsUnit.Pixel);
            caption=new Font("Microsoft YaHei UI",10*s,GraphicsUnit.Pixel);
            BackColor=Color.FromArgb(219,231,244);
        }
        internal static Rectangle Position(Rectangle b,int right,float s) {
            int w=(int)Math.Round(156*s), h=(int)Math.Round(48*s);
            int x=b.Right-(int)Math.Round(14*s)-w;
            return x<right+32*s ? Rectangle.Empty : new Rectangle(x,b.Bottom-(int)Math.Round(62*s),w,h);
        }
        internal void Place(Rectangle screen,int dockRight) {
            var next=Position(screen,dockRight,scale);
            if(next.IsEmpty){if(Visible)Hide();return;}
            if(Bounds!=next) {
                Bounds=next;
                using(var shape=DockArt.Round(ClientRectangle,P(15))) {
                    var prev=Region;Region=new Region(shape);if(prev!=null)prev.Dispose();
                }
            }
            string mark=DateTime.Now.ToString("yyyyMMddHHmm");
            if(mark!=minute){minute=mark;Invalidate();}
            if(!Visible)Show();
        }
        int Part(int x){return x<P(38)?0:x<P(78)?1:2;}
        protected override void OnMouseMove(MouseEventArgs e) {
            int index=Part(e.X);if(index==hot)return;
            hot=index;hint.SetToolTip(this,index==0?"后台应用与插件 · 展开系统托盘 30 秒":index==1?"声音设置":"日历");
            Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e){hot=pressed=-1;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){pressed=Part(e.X);}
        protected override void OnMouseUp(MouseEventArgs e){
            if(pressed<0 || pressed!=Part(e.X) || !ClientRectangle.Contains(e.Location))return;
            int i=pressed;pressed=-1;
            if(e.Button==MouseButtons.Right)pick("menu");
            else if(e.Button==MouseButtons.Left)pick(i==0?"notification-area":i==1?"sound":"calendar");
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            DockArt.Gradient(g,ClientRectangle,P(15),Color.FromArgb(239,246,252),Color.FromArgb(191,208,230));
            if(hot>=0)DockArt.Fill(g,new RectangleF(P(hot==0?3:hot==1?38:78),P(4),P(hot==2?74:34),P(40)),P(11),Color.FromArgb(120,255,255,255));
            var ink=Color.FromArgb(31,49,72);
            var now=DateTime.Now;
            var label=TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g,now.ToString("HH:mm"),face,new Rectangle(P(78),P(6),P(74),P(18)),ink,label);
            TextRenderer.DrawText(g,now.ToString("M/d ddd",CultureInfo.GetCultureInfo("zh-CN")),caption,new Rectangle(P(77),P(24),P(76),P(17)),ink,label);
            g.ScaleTransform(scale,scale);
            using(var p=new Pen(ink,1.75f)) {
                p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                g.DrawLines(p,new[]{new Point(14,26),new Point(20,20),new Point(26,26)});
                using(var b=new SolidBrush(ink))g.FillPolygon(b,new[]{new Point(45,21),new Point(49,21),new Point(55,16),new Point(55,32),new Point(49,27),new Point(45,27)});
                g.DrawArc(p,52,19,9,10,-54,108);g.DrawArc(p,47,15,18,18,-49,98);
                p.Color=Color.FromArgb(40,24,40,72);p.Width=.8f;g.DrawLine(p,76,12,76,36);
            }
        }
        protected override void Dispose(bool disposing){
            if(disposing){hint.Dispose();face.Dispose();caption.Dispose();}
            base.Dispose(disposing);
        }
    }
}
