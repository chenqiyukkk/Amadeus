using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Amadeus {
    // This alternative Main is only in the transient test assembly. No service,
    // browser, wallpaper, private file, system input or actual microphone.
    static class GlassCheck {
#if PRIOR_RENDER
        const string basis="prior";
#else
        const string basis="current";
#endif
#if MINIMIZE_ONLY
        const string caseName=basis+"-minimize";
#else
        const string caseName=basis;
#endif
        internal static void Note(string s) {File.AppendAllText(caseName+".log",s+Environment.NewLine);}
        [STAThread]
        static int Main(string[] args) {
            if(args.Length!=1 || args[0]!="--verify-glass")return 6;
            GlassPixels.RequirePrivate();
            if(!String.Equals(Environment.CurrentDirectory,Path.Combine(Program.Root,@"integration\visibility-lab"),StringComparison.OrdinalIgnoreCase))
                return 5;
            using(var timeout=new System.Threading.Timer(s=>Environment.Exit(9),null,42000,Timeout.Infinite)) {
                File.WriteAllText(caseName+".log","Isolated private HWND check. Synthetic marker. "+caseName+Environment.NewLine);
                try {
                    Program.Args=args;Program.Native=true;Program.Local=true;Program.Verify=true;
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                    Run();
                    Note("PASS private UI");
                    return 0;
                } catch(Exception ex){Note("FAIL "+ex.GetType().Name+" "+ex.Message+" "+ex.StackTrace);return 1;}
                finally{DesktopGlass.Clear();}
            }
        }
        sealed class Marker:Form {
            internal Bitmap Still;
            internal Marker(Rectangle b) {
                AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;
                FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
                DoubleBuffered=true;Bounds=b; BackColor=Color.Fuchsia;
            }
            protected override void OnPaint(PaintEventArgs e) {
                if(Still!=null){e.Graphics.DrawImageUnscaled(Still,0,0);return;}
                e.Graphics.Clear(Color.Fuchsia);
                for(int y=0;y<80;y+=24)TextRenderer.DrawText(e.Graphics,"屏幕 1   3200 × 2000",Font,new Point(2,y),Color.Black);
            }
        }
        internal static void Pump() {
            for(int i=0;i<4;i++){Application.DoEvents();Thread.Sleep(9);}
            GlassPixels.RequirePrivate();
        }
        static int CountMarker(Bitmap picture) {
            int count=0;
            for(int y=4;y<picture.Height-4;y+=2)for(int x=4;x<picture.Width-4;x+=2){
                var p=picture.GetPixel(x,y);
                if(p.R>230 && p.G<20 && p.B>230)count++;
            }
            return count;
        }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int relation);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        delegate bool EachWindow(IntPtr handle,IntPtr unused);
        [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint id,EachWindow visit,IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        static void LocalHint(NativeChat card,Form host) {
            GlassPixels.RequirePrivate();
            int found=0;
            using(var hint=new ToolTip{ShowAlways=true}){
                hint.Show("本机提示",card,54,110,900);
                Pump();
                EnumThreadWindows(GetCurrentThreadId(),(h,p)=>{
                    if(IsWindowVisible(h) && DesktopVisibility.OwnHint(h))found++;
                    return true;
                },IntPtr.Zero);
                hint.Hide(card);Pump();
            }
            Note("localHint visible="+found+" ordinaryForm="+DesktopVisibility.OwnHint(host.Handle));
            if(found==0 || DesktopVisibility.OwnHint(host.Handle))throw new InvalidOperationException("Hint isolation");
        }
        internal static string Probe(Form tool,Form host,Point[] targets,bool repair,string step) {
            GlassPixels.RequirePrivate();
            var before=GetForegroundWindow();
            var result=(string)typeof(DesktopVisibility).GetMethod("CheckPanel",BindingFlags.Static|BindingFlags.NonPublic)
                .Invoke(null,new object[]{tool.Handle,tool.Bounds,targets,host.Handle,repair});
            bool stable=GetForegroundWindow()==before;
            bool hit=true;
            foreach(var p in targets)hit&=GetAncestor(WindowFromPoint(p),2)==tool.Handle;
            Note(step+" visible="+tool.Visible+" probe="+result+" points="+targets.Length+" allHit="+hit+" foregroundStable="+stable);
            if(!stable || (result=="hit" && !hit))throw new InvalidOperationException("Invalid presentation result");
            return result;
        }
        internal static void Raise(Form marker) {
            GlassPixels.RequirePrivate();
            if(!SetWindowPos(marker.Handle,IntPtr.Zero,0,0,0,0,1|2|16|512))throw new InvalidOperationException("Test z-order");
            Pump();
        }
        internal static bool HasContent(NativeChat card,string phase) {
            // Only the known, dark-blue test scene is used here. A visible
            // HWND or a successful point hit does not prove it was painted.
            using(var pixels=GlassPixels.ReadClient(card)){
                int material=0,glyphs=0,total=0;
                for(int y=24;y<pixels.Height-24;y+=3)
                    for(int x=42;x<pixels.Width-42;x+=3) {
                        var c=pixels.GetPixel(x,y);
                        if(c.B>c.R+12 && c.B>65 && c.B<170 && c.G>c.R)material++;
                        if(c.R>200 && c.G>202 && c.B>204)glyphs++;
                        total++;
                    }
                Note("paint "+phase+" material="+material+" highlights="+glyphs+" samples="+total);
                return material>total*8/10 && glyphs>40;
            }
        }
        static readonly Dictionary<DesktopBar,Bitmap> layers=new Dictionary<DesktopBar,Bitmap>();
        internal static void Submission(DesktopBar bar,Point origin,Size size,IntPtr bits) {
            GlassPixels.RequirePrivate();
            if(bits==IntPtr.Zero || new Rectangle(origin,size)!=bar.Planned ||
               size.Width<1 || size.Height<1 || (long)size.Width*size.Height>2000000)
                throw new InvalidOperationException("Unexpected layer");
            Bitmap old;
            if(layers.TryGetValue(bar,out old))old.Dispose();
            // Own a copy before the presenting call releases its Win32 DIB.
            // GDI+ Clone may keep a reference to the external backing store.
            var saved=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
            layers[bar]=saved;
            var data=saved.LockBits(new Rectangle(Point.Empty,size),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
            try {
                int stride=size.Width*4;
                if(data.Stride!=stride)throw new InvalidOperationException("Unexpected stride");
                byte[] owned=new byte[stride*size.Height];
                Marshal.Copy(bits,owned,0,owned.Length);
                Marshal.Copy(owned,0,data.Scan0,owned.Length);
            } finally {saved.UnlockBits(data);}
        }
        internal static void Receipt(string phase,Form host,NativeChat chat,params DesktopBar[] bars) {
            Note(phase+" preparing controlled composition");
            // Collect only our own application buffers on the inactive desktop.
            // This is a comparison assembly, never a photograph of Explorer.
            using(var scene=GlassPixels.ReadClient(host))
            using(var card=GlassPixels.ReadClient(chat)){
                using(var g=Graphics.FromImage(scene)) {
                    foreach(var bar in bars) {
                        var pixels=layers[bar];
                        if(bar.Bounds!=bar.Planned || bar.Bounds.Size!=pixels.Size)
                            throw new InvalidOperationException("Bar has moved since presentation");
                        foreach(var pt in bar.Targets)
                            if(pixels.GetPixel(pt.X-bar.Left,pt.Y-bar.Top).A<20 ||
                                GetAncestor(WindowFromPoint(pt),2)!=bar.Handle)
                                throw new InvalidOperationException("Missing visible bar target");
                        g.DrawImageUnscaled(pixels,bar.Left-host.Left,bar.Top-host.Top);
                    }
                    var state=g.Save();
                    g.TranslateTransform(chat.Left-host.Left,chat.Top-host.Top);
                    if(chat.Region!=null)g.SetClip(chat.Region,System.Drawing.Drawing2D.CombineMode.Intersect);
                    g.DrawImageUnscaled(card,0,0);
                    g.Restore(state);
                }
                scene.Save(caseName+"-"+phase+".png",ImageFormat.Png);
            }
            Note(phase+" source=private-still-and-card-DC+accepted-ULW-buffers centres=hit+alpha taskbarReserved=True");
        }
        static void VerifyStack(Rectangle work,NativeChat card,Rectangle rect) {
            using(var host=new Marker(work))
            using(var app=new Marker(rect))
            using(var top=new DesktopBar(false,null,null))
            using(var dock=new DesktopBar(true,null,null))
            using(var still=new Bitmap(Path.Combine(Program.Root,@"integration\test-output\native-centered.png"))){
                if(work.Size==still.Size)host.Still=still;
                host.Show();Pump();
                var space=new Rectangle(work.X,work.Y,work.Width,work.Height-96);
                card.Reveal(space,Rectangle.Empty,2,false,rect,false);
                var reserved=new Rectangle(space.Left,space.Top,202,202);
                top.Place(space,2,true,r=>!reserved.IntersectsWith(r),"离线规则",false,true,true);
                dock.Place(space,2,true,r=>!reserved.IntersectsWith(r),"离线规则",false,true,true);
                Pump();
                var points=new Point[]{new Point(rect.Left+50,rect.Top+60),new Point(rect.Left+rect.Width/2,rect.Top+rect.Height/2),new Point(rect.Right-65,rect.Bottom-64)};
                if(!top.Visible || !dock.Visible)throw new InvalidOperationException("No native toolbars");
                Probe(card,host,points,false,"before");
                Probe(top,host,top.Targets,false,"top-initial");
                Probe(dock,host,dock.Targets,false,"dock-initial");
                Raise(host);
                var buried=Probe(card,host,points,false,"buried");
                var repaired=Probe(card,host,points,true,"repair");
                var topResult=Probe(top,host,top.Targets,true,"top-repair");
                var dockResult=Probe(dock,host,dock.Targets,true,"dock-repair");
                if(buried!="behind" || repaired!="hit" || topResult!="hit" || dockResult!="hit")
                    throw new InvalidOperationException("Missing tool layer repair");
                Pump();
                var gap=new Point(work.Left+work.Width/2,space.Top+22);
                var taskbar=new Point(work.Left+work.Width/2,work.Bottom-28);
                if(GetAncestor(WindowFromPoint(gap),2)!=host.Handle ||
                   GetAncestor(WindowFromPoint(taskbar),2)!=host.Handle)
                    throw new InvalidOperationException("Bar captured an unused area");
                Receipt("restacked",host,card,top,dock);
                LocalHint(card,host);
                app.Show();Raise(app);
                if(Probe(card,host,points,true,"covered")!="obstructed" ||
                   GetAncestor(WindowFromPoint(points[1]),2)!=app.Handle)throw new InvalidOperationException("Overlay safety");
                top.Place(space,2,false,r=>false,"离线规则",false,true,false);
                dock.Place(space,2,false,r=>false,"离线规则",false,true,false);
                card.Park();Pump();
                if(card.Visible || top.Visible || dock.Visible || !card.Expanded)
                    throw new InvalidOperationException("Missing parking transition");
                app.Hide();Pump();
                var fg=GetForegroundWindow();
                card.Reveal(space,Rectangle.Empty,2,false,rect,false);
                top.Place(space,2,true,r=>!reserved.IntersectsWith(r),"离线规则",false,true,true);
                dock.Place(space,2,true,r=>!reserved.IntersectsWith(r),"离线规则",false,true,true);
                Pump();
                if(Probe(card,host,points,true,"app-hidden")!="hit" || !card.Expanded || card.ContainsFocus ||
                   GetForegroundWindow()!=fg || card.Draft.Text!="验证草稿")throw new InvalidOperationException("Passive resume");
                Note("restored noFocus=True draft=True");
                Receipt("restored",host,card,top,dock);
                card.WindowState=FormWindowState.Minimized;
                dock.WindowState=FormWindowState.Minimized;
                top.WindowState=FormWindowState.Minimized;
                Pump();
                if(Probe(card,host,points,false,"minimized")!="hidden")
                    throw new InvalidOperationException("Minimized card reported usable");
                var before=GetForegroundWindow();
                card.Reveal(space,Rectangle.Empty,2,false,rect,false);
                top.Place(space,2,true,r=>!reserved.IntersectsWith(r),"离线规则",false,true,true);
                dock.Place(space,2,true,r=>!reserved.IntersectsWith(r),"离线规则",false,true,true);
                Pump();
                if(Probe(card,host,points,true,"unminimized")!="hit" ||
                    Probe(top,host,top.Targets,true,"unminimized-top")!="hit" ||
                    Probe(dock,host,dock.Targets,true,"unminimized-dock")!="hit" ||
                    before!=GetForegroundWindow() || card.ContainsFocus || card.Draft.Text!="验证草稿")
                    throw new InvalidOperationException("Minimize recovery");
                if(space.Width>=3000 && space.Height>=1800){
                    var obstacle=new Rectangle(rect.Left,rect.Top,370,380);
                    var actor=new Rectangle(space.Left+space.Width/2-200,space.Top+258,400,1190);
                    using(var block=new Marker(obstacle)) {
                        card.WindowState=FormWindowState.Minimized;Pump();
                        card.Park();block.Show();Pump();
                        var front=GetForegroundWindow();
                        var moved=ControlWindow.ChatSpace(space,actor,1.5f,
                            r=>!r.IntersectsWith(obstacle),false,new[]{obstacle});
                        if(moved.IsEmpty || moved.IntersectsWith(obstacle) || moved.IntersectsWith(actor))
                            throw new InvalidOperationException("Moved obstacle");
                        card.Reveal(space,actor,1.5f,false,moved,false);
                        Pump();
                        Note("shifted visible="+card.Visible+" expected="+moved+" actual="+card.Bounds+
                            " state="+card.WindowState+" focused="+card.ContainsFocus+" changed="+(front!=GetForegroundWindow())+
                            " draft="+(card.Draft.Text=="验证草稿")+" viewSize="+card.Controls[0].ClientSize);
                        var target=new Point(moved.Left+moved.Width/2,moved.Top+moved.Height/2);
                        if(card.Bounds!=moved || card.Draft.Text!="验证草稿" || card.ContainsFocus ||
                           front!=GetForegroundWindow() || Probe(card,host,new[]{target},true,"parked-minimized-moved")!="hit" ||
                           GetAncestor(WindowFromPoint(new Point(obstacle.Left+70,obstacle.Top+70)),2)!=block.Handle)
                            throw new InvalidOperationException("Moved minimize restore");
                        Note("minimized then parked, 200 to 150 percent, displaced area stays available, draft preserved");
                    }
                }
                card.Park();
                using(var folded=new DesktopComposer(()=>{})) {
                    var first=new Rectangle(space.Right-600,space.Top+205,536,88);
                    var next=new Rectangle(space.Right-745,space.Top+435,402,66);
                    folded.Place(first,"和我聊聊…");Pump();
                    folded.WindowState=FormWindowState.Minimized;Pump();
                    folded.Place(Rectangle.Empty,"");Pump();
                    var front=GetForegroundWindow();
                    folded.Place(next,"和我聊聊…");Pump();
                    if(folded.Bounds!=next || Probe(folded,host,new[]{new Point(next.Left+40,next.Top+33)},true,"folded-relocated")!="hit" ||
                        front!=GetForegroundWindow() || folded.ContainsFocus || folded.Region.IsVisible(next.Width-1,0))
                        throw new InvalidOperationException("Folded composer recovery");
                }
                top.Hide();dock.Hide();
                using(var controller=new ControlWindow()){
                    controller.ProvePlacement(space,host,app,card,host.Still);
                }
                foreach(var buffer in layers.Values)buffer.Dispose();
                layers.Clear();
            }
        }
        static void PaintAfterMarker(Marker marker,Control c,bool partial=false) {
                // Reuse the same UI thread's buffer as an immediately preceding
                // unrelated test form paint. Never paint into the chat's DC.
                marker.Refresh();
                using(var dc=marker.CreateGraphics())
                using(var seed=BufferedGraphicsManager.Current.Allocate(dc,new Rectangle(0,0,218,88))){
                    seed.Graphics.Clear(Color.Fuchsia);
                    TextRenderer.DrawText(seed.Graphics,"屏幕 1   3200 × 2000",marker.Font,new Point(3,4),Color.Black);
                    seed.Render();
                }
                if(partial)c.Invalidate(new Rectangle(1,1,c.Width/2,c.Height-2));
                else c.Invalidate();
                c.Update();
        }
        // In the compact layout the outer two corners of the rectangular
        // send button cross the composer outline. They must match the actual
        // pixels painted by the parent when the child is temporarily hidden.
        static int EdgeDiff(NativeChat card,string stage) {
            var send=card.SendButton;
            var parent=send.Parent;
            Rectangle box=send.Bounds;
            var start=card.PointToClient(parent.PointToScreen(box.Location));
            int side=Math.Max(2,box.Height/11),changed=0,peak=0;
            using(var shown=GlassPixels.ReadClient(card)) {
                try {
                    send.Hide();parent.Invalidate(box);parent.Update();
                    using(var bare=GlassPixels.ReadClient(card)) {
                        foreach(int dir in new[]{0,1})
                            for(int j=0;j<side;j++)for(int i=0;i<side;i++){
                                int x=start.X+box.Width-i-1,y=start.Y+(dir==0?j:box.Height-j-1);
                                var a=shown.GetPixel(x,y);var b=bare.GetPixel(x,y);
                                int delta=Math.Max(Math.Abs(a.B-b.B),Math.Max(Math.Abs(a.R-b.R),Math.Abs(a.G-b.G)));
                                if(delta>4)changed++;
                                peak=Math.Max(peak,delta);
                            }
                    }
                } finally { send.Show();send.Update(); }
            }
            Note("edge "+stage+" focus="+card.Draft.Focused+" changed="+changed+" maxDelta="+peak);
            return changed;
        }
        static int Measure(NativeChat card,Marker marker,string stage) {
            int bad=0,all=0,good=0,black=0;
            foreach(Control c in card.Controls[0].Controls){
                if(!c.Visible || (!(c is Button) && c!=card.Status))continue;
                PaintAfterMarker(marker,c,stage=="half-repaint");
                using(var shot=GlassPixels.ReadClient(c)) {
                    int n=CountMarker(shot);bad+=n;
                    int max=0,min=255;
                    for(int y=3;y<shot.Height-3;y+=2)for(int x=3;x<shot.Width-3;x+=2) {
                        Color p=shot.GetPixel(x,y);
                        if(p.R<=8 && p.G<=8 && p.B<=8)black++;
                        int b=p.B;max=Math.Max(max,b);min=Math.Min(min,b);
                    }
                    if(max-min>8)good++;
                    if(stage=="first" && (c==card.Source || c==card.Voice))
                        shot.Save(caseName+(c==card.Source?"-header.png":"-voice.png"),ImageFormat.Png);
                }
                ++all;
            }
            Note(stage+" visible="+all+" varied="+good+" markerPixels="+bad+" unexpectedBlack="+black+" draftPreserved="+(card.Draft.Text=="验证草稿"));
            if(all!=(card.ShowingInfo?7:9))throw new InvalidOperationException("Missing test child");
            if(good<4 && bad==0)throw new InvalidOperationException("Insufficient actual pixels");
            if(card.Draft.Text!="验证草稿")throw new InvalidOperationException("Unexpected draft");
            return bad+black;
        }
        static void Run() {
            var work=Screen.PrimaryScreen.Bounds;
            if(work.Width<1220 || work.Height<900)throw new InvalidOperationException("Small private work area");
            Note("private size="+work.Size);
            var tex=new Bitmap(640,400);
            using(var g=Graphics.FromImage(tex))g.Clear(Color.FromArgb(60,85,105));
            var privateStatic=BindingFlags.Static|BindingFlags.NonPublic;
            typeof(DesktopGlass).GetField("texture",privateStatic).SetValue(null,tex);
            typeof(DesktopGlass).GetField("screen",privateStatic).SetValue(null,work);
            var book=new ChatBook();
            book.Ask("你好","本机");book.Finish("你好。","本机","こんにちは。");
            var rect=new Rectangle(work.Right-906,work.Top+20,876,824);
            using(var marker=new Marker(new Rectangle(work.X+20,work.Y+20,246,120)))
            using(var card=new NativeChat(book,text=>{},()=>{},()=>{},()=>{},()=>{})){
                marker.Show();Pump();
                using(var mark=GlassPixels.ReadClient(marker)){
                    int n=CountMarker(mark);
                    Note("sentinel="+n);
                    if(n<1000 || n>6650)throw new InvalidOperationException("Marker DC not available");
                }
                card.State("离线规则","","静音",false,false,"");
                card.Reveal(work,Rectangle.Empty,2,false,rect,true);
                card.Draft.Text="验证草稿";Pump();
#if !MINIMIZE_ONLY
                Note("opaque="+typeof(Control).GetMethod("GetStyle",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(card.Source,new object[]{ControlStyles.Opaque}));
                using(var direct=GlassPixels.ReadClient(card))direct.Save(caseName+"-natural.png",ImageFormat.Png);
                int bad=Measure(card,marker,"first");
                using(var direct=GlassPixels.ReadClient(card))direct.Save(caseName+"-client.png",ImageFormat.Png);
                using(var print=GlassPixels.PrintClient(card))print.Save(caseName+"-print.png",ImageFormat.Png);
#if CURRENT_RENDER
                int edge=EdgeDiff(card,"first");
#endif
                bad+=Measure(card,marker,"half-repaint");
                card.Source.PerformClick();Pump();
                if(!card.ShowingInfo || !card.Retry.Visible)throw new InvalidOperationException("Missing retry");
                bad+=Measure(card,marker,"status");
                card.Source.PerformClick();
                book.Ask("测试","本机");card.Latest();Pump();
                if(card.SendButton.Text!="取消")throw new InvalidOperationException("Missing cancel");
                bad+=Measure(card,marker,"cancel");
#if CURRENT_RENDER
                edge+=EdgeDiff(card,"cancel");
#endif
                book.Finish("完成","本机");card.Latest();card.Back.PerformClick();
                if(card.Index!=0)throw new InvalidOperationException("History not selected");
                var scales=new[]{2f,1.5f,1f,1.25f,1.75f,2.25f,2.5f,2f};
                for(int i=0;i<scales.Length;i++) {
                    card.Park();marker.Activate();Pump();
                    float scale=scales[i];
                    var box=new Rectangle(work.Right-(int)Math.Round(438*scale)-30-15*(i%3),rect.Top+8*(i%2),
                        (int)Math.Round(438*scale),(int)Math.Round((i%3==0?304:412)*scale));
                    if(!work.Contains(box))throw new InvalidOperationException("Private size is insufficient");
                    card.Reveal(work,Rectangle.Empty,scale,false,box,i%2==0);
                    Pump();
                    if(card.Index!=0)throw new InvalidOperationException("History changed");
                    bad+=Measure(card,marker,"reopen"+i+" scale="+(int)(scale*100));
#if CURRENT_RENDER
                    edge+=EdgeDiff(card,"reopen"+i);
#endif
                }
#if CURRENT_RENDER
                card.Park();
                card.Reveal(work,Rectangle.Empty,2,false,new Rectangle(rect.Location,new Size(764,540)),true);
                Pump();
                bad+=Measure(card,marker,"compact");
                using(var direct=GlassPixels.ReadClient(card))direct.Save(caseName+"-compact.png",ImageFormat.Png);
                edge+=EdgeDiff(card,"compact");
                if(edge>0)throw new InvalidOperationException("Input corners overwritten by child control");
#endif
                card.Park();
                using(var sheet=new DesktopSettings(new Rectangle(work.X+300,work.Top+12,975,654),id=>{})){
                    sheet.Page=3;sheet.Build();sheet.Show();Pump();
                    int n=0,count=0;
                    foreach(Control c in sheet.Controls)if(c is Button && c.Visible) {
                        PaintAfterMarker(marker,c);
                        using(var part=GlassPixels.ReadClient(c))n+=CountMarker(part);
                        count++;
                    }
                    Note("settings visible="+count+" markerPixels="+n);
                    using(var img=GlassPixels.ReadClient(sheet))img.Save(caseName+"-settings.png",ImageFormat.Png);
                    if(count<6)throw new InvalidOperationException("No settings buttons");
                    bad+=n;
                }
                if(bad>0)throw new InvalidOperationException("Unexpected buffer pixels in widgets");
#else
                card.Park();
#endif
                VerifyStack(work,card,new Rectangle(work.Left+work.Width/2+Math.Min(320,work.Width/2-886),
                    work.Top+(work.Height-240-824)/2,876,824));
            }
        }
    }
}
