using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Amadeus.OrbitV2
{
    // Windowed, local, synthetic. No route to desktop opt-in or Shell activation.
    internal sealed class Example : IDisposable
    {
        internal const int Width=1600, Height=1000;
        internal static readonly Rectangle Work=new Rectangle(0,48,1600,876);
        internal static readonly Rectangle Actor=new Rectangle(664,163,272,634);
        internal static readonly Rectangle Chat=new Rectangle(1140,316,438,304);
        readonly ShellCatalog data;
        readonly Bitmap backdrop=new Bitmap(Width,Height);
        internal readonly OrbitMotion State;
        internal int Part=-1;
        int downPart=-1;
        float dx,dy;
        string selected;
        internal string Selected { get { return selected; } }
        long now;

        internal Example(int count)
        {
            data=ShellCatalog.Fixtures(count);
            State=new OrbitMotion(OrbitLayout.Create(Work,Actor,Chat,1,68,count),count,120,0);
            using(var g=Graphics.FromImage(backdrop))
            using(var picture=Image.FromFile(Path.GetFullPath(@"..\..\desktop\wallpaper\dusk.png")))
            {
                Fit(g);
                int w=(int)Math.Ceiling(Height*picture.Width/(double)picture.Height);
                g.DrawImage(picture,(Width-w)/2,0,w,Height);
                using(var tint=new SolidBrush(Color.FromArgb(52,6,16,42))) g.FillRectangle(tint,0,0,Width,Height);
                using(var shade=new LinearGradientBrush(new Point(0,0),new Point(0,142),Color.FromArgb(186,4,11,25),Color.FromArgb(0,4,11,25)))
                    g.FillRectangle(shade,0,0,Width,142);
                using(var a=new SolidBrush(Color.FromArgb(255,207,128))) g.FillEllipse(a,40,38,9,9);
                Label(g,"AMADEUS    /    ORBIT",62,28,18,Color.White,true);
                Label(g,"合成桌面预览",62,61,14,Muted,false);
                Label(g,"68 DIP     ·     120 秒 / 圈",1352,32,16,Color.White,false);
                Label(g,"悬停锁定    ·    ← → 选择    ·    空格暂停    ·    Esc 退出",1090,941,16,Color.White,false);
            }
        }
        static readonly Color Muted=Color.FromArgb(187,211,241);
        static readonly Color Warm=Color.FromArgb(255,218,150);
        static void Fit(Graphics g)
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        }
        static void Label(Graphics g,string text,int x,int y,int size,Color color,bool bold)
        {
            using(var brush=new SolidBrush(color))
            using(var f=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
                g.DrawString(text,f,brush,x,y);
        }
        static GraphicsPath Box(float x,float y,float w,float h,float r)
        {
            var path=new GraphicsPath();
            path.AddArc(x,y,2*r,2*r,180,90); path.AddArc(x+w-2*r,y,2*r,2*r,270,90);
            path.AddArc(x+w-2*r,y+h-2*r,2*r,2*r,0,90); path.AddArc(x,y+h-2*r,2*r,2*r,90,90);
            path.CloseFigure();
            return path;
        }

        // Original neutral test subject, visibly tracking only anonymous icon centers.
        void Assistant(Graphics g)
        {
            var old=g.Save();
            g.TranslateTransform(800,470);
            using(var arc=new Pen(Color.FromArgb(128,181,227,254),1.5f))
            using(var metal=new LinearGradientBrush(new Point(-40,-72),new Point(44,112),
                Color.FromArgb(253,253,255),Color.FromArgb(116,146,195)))
            using(var visor=new LinearGradientBrush(new Point(0,-60),new Point(0,62),
                Color.FromArgb(21,42,78),Color.FromArgb(8,16,41)))
            using(var light=new SolidBrush(Color.FromArgb(135,243,255)))
            using(var chime=new SolidBrush(Warm))
            using(var body=Box(-99,-75,198,154,68))
            using(var face=Box(-84,-53,168,103,46))
            {
                g.DrawEllipse(arc,-83,132,166,19);
                g.DrawEllipse(arc,-48,135,96,11);
                g.RotateTransform(dx*3f);
                arc.Width=5; arc.Color=Color.FromArgb(30,59,98);
                g.DrawLine(arc,18,-57,40,-102);
                g.FillEllipse(chime,31,-111,18,18);
                g.FillEllipse(visor,-116,-26,232,54);
                g.FillEllipse(chime,-110,-21,220,44);
                g.FillPath(metal,body);
                g.FillPath(visor,face);
                arc.Width=2; arc.Color=Color.FromArgb(208,255,255,255);
                g.DrawPath(arc,body);
                arc.Color=Color.FromArgb(72,188,244);
                g.DrawPath(arc,face);
                g.TranslateTransform(dx*17,dy*16);
                foreach(int x in new[]{-33,33})
                {
                    using(var eye=Box(x-7,-17,14,28,7)) g.FillPath(light,eye);
                }
                using(var smile=new Pen(Warm,3))
                {
                    smile.StartCap=smile.EndCap=LineCap.Round;
                    g.DrawArc(smile,-7,3,14,11,15,150);
                }
            }
            g.Restore(old);
        }

        internal void Advance(long ms)
        {
            float k=1-(float)Math.Exp(-Math.Max(0,ms-now)/140.0);
            now=ms;
            State.Advance(ms,false);
            int index=State.ReadyToLook(now)?State.Attention:-1;
            var slot=State.Slots().FirstOrDefault(s=>s.Index==index);
            var center=slot.Bounds;
            dx+=((center.IsEmpty?0:(center.X+34-800)/400f)-dx)*k;
            dy+=((center.IsEmpty?0:(center.Y+34-470)/400f)-dy)*k;
        }

        internal int Move(Point p)
        {
            int hit=OrbitMotion.None;
            foreach(var slot in State.Slots())
                if (slot.Opacity>=.745 && slot.Bounds.Contains(p)) { hit=slot.Index; break; }
            Part=OrbitVisual.Part(State.Layout.Pager,p);
            if (Part>=0) hit=OrbitMotion.Controls;
            if (State.Hover!=hit)
            {
                State.Leave(State.Hover,now);
                State.Enter(hit,now);
            }
            return hit;
        }

        internal void Click(Point p,bool down,Action exit)
        {
            int hit=Move(p);
            Rectangle r=hit<0 ? State.Layout.Pager : State.Slots().First(s=>s.Index==hit).Bounds;
            if (down) { downPart=Part; State.Down(hit,r,p,true,now); return; }
            if (!State.Up(hit,r,p,true,now,new Size(6,6))) return;
            if (hit>=0) selected=data.Items[hit].Label;
            else if (Part==downPart)
            {
                if (Part==0 || Part==2) State.Step(Part==0?-1:1,now);
                else if (Part==3) Pause();
                else if (Part==4) exit();
                else if (Part==1) { State.ClearInput(now); selected=null; }
            }
        }

        internal void Pause()
        {
            State.Paused=State.Focus<0 && !State.Paused;
            State.Select(-1,now);
        }

        internal void Paint(Graphics g,Point? mark)
        {
            Fit(g);
            g.DrawImageUnscaled(backdrop,0,0);
            Assistant(g);
            using(var bubble=Box(Chat.Left+34,380,364,178,26))
            using(var dark=new SolidBrush(Color.FromArgb(215,13,26,52)))
            using(var edge=new Pen(Color.FromArgb(150,156,217,248),1))
            {
                g.FillPath(dark,bubble); g.DrawPath(edge,bubble);
                Label(g,"对话预留区",1206,405,14,Muted,false);
                Label(g,selected!=null ? "已选择 · "+selected :
                    State.Attention>=0 ? "已锁定 · "+data.Items[State.Attention].Label :
                    State.Paused ? "环绕已暂停" : "将鼠标移到图标上",1204,439,23,Color.White,true);
                Label(g,selected!=null ? "仅预览，未发起打开请求。" :
                    State.Attention>=0 ? "图标停稳了，点一下即可试选。" :
                    "试试看，图标会等你点击。",1206,493,16,Warm,false);
            }
            var slots=State.Slots();
            foreach(var s in slots)
                using(var b=OrbitVisual.Tile(data.Items[s.Index],s.Bounds.Width,State.Heat(s.Index),State.Pressed==s.Index))
                    g.DrawImageUnscaled(b,s.Bounds.Location);
            if (State.ReadyToLook(now))
            {
                string label=data.Items[State.Attention].Label;
                var pos=OrbitVisual.Caption(Work,Actor,Chat,State.Layout.Pager,slots,State.Attention,1,label);
                if (!pos.IsEmpty)
                    using(var b=OrbitVisual.Nameplate(pos.Size,label)) g.DrawImageUnscaled(b,pos.Location);
            }
            using(var b=OrbitVisual.Bar(State,Part)) g.DrawImageUnscaled(b,State.Layout.Pager.Location);
            if (mark.HasValue)
                using(var b=OrbitVisual.Pointer(1)) g.DrawImageUnscaled(b,mark.Value.X-3,mark.Value.Y-3);
        }

        public void Dispose() { data.Dispose(); backdrop.Dispose(); }
    }

    internal sealed class Preview : Form
    {
        readonly Example scene=new Example(38);
        readonly Timer timer=new Timer {Interval=32};
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Bitmap frame=new Bitmap(Example.Width,Example.Height);
        readonly IntPtr pointer;
        readonly Cursor hand;
        Rectangle viewport;
        protected override bool ShowWithoutActivation { get { return true; } }

        internal Preview()
        {
            Text="Amadeus · Orbit v2   /   离线预览 · 38 个合成项目";
            BackColor=Color.FromArgb(9,17,34);
            DoubleBuffered=true;
            StartPosition=FormStartPosition.CenterScreen;
            var work=Screen.PrimaryScreen.WorkingArea;
            ClientSize=new Size((int)(work.Width*.83),(int)(work.Height*.83));
            pointer=OrbitWindow.CreatePointer(Math.Max(1f,ClientSize.Width/1600f));
            hand=pointer!=IntPtr.Zero ? new Cursor(pointer) : null;
            timer.Tick+=(s,e)=>{ scene.Advance(clock.ElapsedMilliseconds); Invalidate(); };
            timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ClientSize.Width<=0 || ClientSize.Height<=0) return;
            double k=Math.Min(ClientSize.Width/(double)frame.Width,ClientSize.Height/(double)frame.Height);
            int w=(int)(k*frame.Width),h=(int)(k*frame.Height);
            viewport=new Rectangle((ClientSize.Width-w)/2,(ClientSize.Height-h)/2,w,h);
            using(var g=Graphics.FromImage(frame)) scene.Paint(g,null);
            e.Graphics.DrawImage(frame,viewport);
        }

        internal static void CheckWindow()
        {
            // Same 38-item form as the user entry point. Never show it or send input to Windows.
            using (var demo=new Preview())
            using (var b=new Bitmap(1280,720))
            using (var g=Graphics.FromImage(b))
            using (var e=new PaintEventArgs(g,new Rectangle(0,0,1280,720)))
            {
                demo.timer.Stop();
                demo.ClientSize=b.Size;
                demo.OnPaint(e);
                var state=demo.scene.State;
                var pager=state.Layout.Pager;
                var p=new Point(pager.Left+68,pager.Top+18);
                var v=demo.viewport;
                int x=v.Left+p.X*v.Width/Example.Width, y=v.Top+p.Y*v.Height/Example.Height;
                var mouse=new MouseEventArgs(MouseButtons.Left,1,x,y,0);
                demo.OnMouseDown(mouse);
                demo.OnMouseUp(mouse);
                InteractionChecks.Require(state.Page==1 && state.Total==38 && !demo.Visible,"windowed page hit");
                var msg=new Message();
                demo.ProcessCmdKey(ref msg,Keys.Space);
                InteractionChecks.Require(state.Paused,"local pause");
                demo.ProcessCmdKey(ref msg,Keys.Right);
                InteractionChecks.Require(state.Focus==0 && state.Held,"keyboard select");
                demo.ProcessCmdKey(ref msg,Keys.Left);
                InteractionChecks.Require(state.Focus==37 && state.Page==1,"keyboard wrap");
                demo.OnPaint(e);
            }
        }
        Point Local(Point p)
        {
            if (viewport.IsEmpty) return new Point(-1,-1);
            return new Point((p.X-viewport.Left)*frame.Width/viewport.Width,(p.Y-viewport.Top)*frame.Height/viewport.Height);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            Cursor=scene.Move(Local(e.Location))!=OrbitMotion.None ? (hand??Cursors.Hand) : Cursors.Default;
        }
        protected override void OnMouseLeave(EventArgs e) { scene.Move(new Point(-1,-1)); Cursor=Cursors.Default; }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button==MouseButtons.Left) scene.Click(Local(e.Location),true,Close);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button==MouseButtons.Left) scene.Click(Local(e.Location),false,Close);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key)
        {
            if (key==Keys.Escape) Close();
            else if (key==Keys.Space) scene.Pause();
            else if (key==Keys.Left || key==Keys.Right)
            {
                int i=scene.State.Focus, n=scene.State.Total;
                scene.State.Select(i<0 ? 0 : (i+n+(key==Keys.Left?-1:1))%n,clock.ElapsedMilliseconds);
            }
            else return base.ProcessCmdKey(ref msg,key);
            return true;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                timer.Dispose(); frame.Dispose(); scene.Dispose();
                Cursor=Cursors.Default;
                if (hand!=null) hand.Dispose();
                OrbitWindow.ReleasePointer(pointer);
            }
            base.Dispose(disposing);
        }
    }
}
