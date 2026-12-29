using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Amadeus
{
    // A single transparent, rounded target receives clicks on the actor only.
    // Update is called after DesktopVisibility.Observe on the chrome UI tick.
    internal sealed class NativeInvite : IDisposable
    {
        Action summon;
        Action<double,double> hover,tap;
        Func<Rectangle,bool> free;
        Func<IntPtr,bool> leased;
        Rectangle actor, work;
        IntPtr editor;
        BodyTarget target;
        Point lastLook;
        int updated;
        float scale;
        bool disposed, looking;
        bool dropPending;
        readonly Action<DropStage,bool> feedback;
        readonly Func<bool,bool> allowBodyDrop;
        internal static readonly bool Elevated=IsElevated();
        static bool IsElevated() {
            using(var identity=System.Security.Principal.WindowsIdentity.GetCurrent())
                return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(
                    System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        bool DropAllowed(bool presented=false) {
            return !Elevated && !disposed && feedback!=null && allowBodyDrop!=null && allowBodyDrop(presented);
        }

        internal IntPtr VisibleBodyHandle
        {
            get { return target!=null && !target.IsDisposed && target.IsHandleCreated && target.Visible ? target.Handle : IntPtr.Zero; }
        }

        internal NativeInvite(Action summon, Action<double,double> hover = null, Action<double,double> tap = null,
            Action<DropStage,bool> feedback=null,Func<bool,bool> allowBodyDrop=null)
        {
            if (summon == null) throw new ArgumentNullException("summon");
            this.summon = summon;
            this.hover = hover;
            this.tap = tap;
            this.feedback=feedback;this.allowBodyDrop=allowBodyDrop;
        }

        internal void Update(Rectangle actorPhysical, Rectangle workingPhysical, bool enabled,
            Func<Rectangle,bool> free, float scale,Func<IntPtr,bool> ringBackground=null,IntPtr chat=default(IntPtr))
        {
            if (disposed) return;
            var body = Rectangle.Intersect(actorPhysical, workingPhysical);
            if (dropPending && target!=null && enabled) return; // Keep the release HWND until its queued validation runs.
            if (!enabled || dropPending || !Program.Native || Program.Verify || Program.NativeTest ||
                free==null || !(scale>=1 && scale<=5) || body.Width<12 || body.Height<64)
            {
                Hide();
                return;
            }
            try
            {
                if (body!=actor || work!=workingPhysical || this.scale!=scale || leased!=ringBackground || editor!=chat) Hide();
                editor=chat;
                leased=ringBackground;
                actor=body;
                work=workingPhysical;
                this.free=free;
                this.scale=scale;
                updated=Environment.TickCount;
                Point p;
                bool down=ButtonsDown();
                if (!GetCursorPos(out p) || (down && (target==null||(!target.Pressed&&!KeepDrop()))))
                {
                    Hide();
                    return;
                }
                Rectangle center=BodyArea(actorPhysical,workingPhysical,free);
                if (target!=null && (center!=target.Area || !Live(target))) Remove(target);
                if (down) return; // Never introduce a target midway through a desktop gesture.
                if (target==null && !center.IsEmpty && free(center))
                {
                    IntPtr icons;
                    if (Available(center,out icons)) Reveal(center,icons);
                }
                BodyFeedback(p);
            }
            catch (Exception) { Hide(); }
        }

        void Remove(BodyTarget old)
        {
            if (old==null) return;
            if (old==target) target=null;
            old.Dispose();
        }

        internal void Hide()
        {
            Remove(target);
            free=null;
            leased=null;
            editor=IntPtr.Zero;
            Leave();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed=true;
            Hide();
            summon=null;
            hover=tap=null;
        }

        static int Age(int when) { return unchecked(Environment.TickCount-when); }
        static Point Center(Rectangle r) { return new Point(r.Left+r.Width/2,r.Top+r.Height/2); }

        bool Available(Rectangle r,out IntPtr icons)
        {
            icons=WindowFromPoint(Center(r));
            return Desktop(icons,false,true) && Uncovered(r,icons,IntPtr.Zero);
        }

        // Never recenter the hit region on a clipped actor. All coordinates are
        // physical units from the current avatar layout, not the desktop origin.
        internal static Rectangle BodyArea(Rectangle person,Rectangle work,Func<Rectangle,bool> free=null)
        {
            if(person.Width<12 || person.Height<64)return Rectangle.Empty;
            // The actor's layout includes hand clearance. Try the full standing
            // silhouette first, then the core, face and torso if an icon lies
            // near one end. Keep the original centre even on a cropped display.
            for(int part=0;part<4;part++){
                double width=part==0?.198:part==2?.101:.155;
                int w=Math.Min((int)(person.Height*width),person.Width*(part==0?62:50)/100);
                int y=person.Top+(int)Math.Ceiling(person.Height*(part==3?.17:.022));
                int h=person.Top+(int)(person.Height*(part==0?.944:part==2?.16:.59))-y;
                if(w<4 || h<w)continue;
                var bounds=new Rectangle(person.Left+(person.Width-w)/2,y,w,h);
                if(person.Contains(bounds) && work.Contains(bounds) && (free==null || free(bounds)))return bounds;
            }
            return Rectangle.Empty;
        }

        static GraphicsPath BodyPath(int w,int h)
        {
            var path=new GraphicsPath();
            if(h>=w*4.1 && w>=10) {
                // Keep the open space beside the head and between the legs
                // transparent to native desktop clicks. No rectangular panel.
                var left=new[]{
                    new PointF(.50f,0),new PointF(.35f,.002f),new PointF(.27f,.032f),
                    new PointF(.25f,.11f),new PointF(.24f,.16f),new PointF(.075f,.192f),
                    new PointF(.022f,.24f),new PointF(0,.416f),new PointF(.095f,.47f),
                    new PointF(.17f,.511f),new PointF(.22f,.635f),new PointF(.195f,.73f),
                    new PointF(.228f,.922f),new PointF(.218f,1),new PointF(.36f,1),
                    new PointF(.355f,.925f),new PointF(.394f,.76f),new PointF(.385f,.672f),
                    new PointF(.464f,.535f),new PointF(.50f,.505f)
                };
                var points=new PointF[2*left.Length-2];
                for(int i=0;i<left.Length;i++) {
                    points[i]=new PointF(w*left[i].X,h*left[i].Y);
                    if(i>0 && i<left.Length-1)points[points.Length-i]=new PointF(w*(1-left[i].X),h*left[i].Y);
                }
                path.AddPolygon(points);
            } else {
                path.AddArc(0,0,w,w,180,180);
                path.AddArc(0,h-w,w,w,0,180);
                path.CloseFigure();
            }
            return path;
        }

        void Reveal(Rectangle next,IntPtr icons)
        {
            var candidate=target=new BodyTarget(this,next,icons);
            IntPtr handle=candidate.Handle;
            if (candidate.Bounds!=next || ButtonsDown() || !Desktop(icons,false,true) || !free(next) ||
                !Uncovered(next,icons,IntPtr.Zero))
            {
                Remove(candidate);
                return;
            }
            candidate.Show();
            if (GetForegroundWindow()==handle || !Live(candidate) || ButtonsDown()) Remove(candidate);
        }

        bool Live(BodyTarget source)
        {
            if (disposed || source==null || source!=target ||
                source.IsDisposed || !source.IsHandleCreated || !source.Visible || !source.Enabled ||
                Age(updated)>=350 || free==null) return false;
            var area=source.Area;
            return source.Bounds==area && work.Contains(area) && free(area) &&
                Desktop(source.Icons,!source.Pressed&&(KeepDrop()||source.Dragging),true) && Uncovered(area,source.Icons,source.Handle);
        }

        bool KeepDrop()
        {
            return DropAllowed() && leased==null &&
                GetAsyncKeyState(1)<0 && !OtherButtons();
        }

        // Metrics are opt-in for a single isolated fixture directory.
        // The path stays in native code even in a review session.
        internal bool ReviewingFixture { get; private set; }
        internal static bool TestSelection(string path,string tag)
        {
            Guid nonce;
            if(!Guid.TryParseExact(tag,"N",out nonce) || String.IsNullOrEmpty(path))return false;
            try {
                string leaf=System.IO.Path.GetFileName(path);
                if(leaf!="Amadeus-QA-Direct.exe" && leaf!="Amadeus-QA-File.txt" &&
                   leaf!="Amadeus-QA-App.lnk")return false;
                return System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path))==
                    "DropTest-"+nonce.ToString("N");
            } catch(ArgumentException){return false;}
        }

        void QueueDrop(BodyTarget source,string path,Point point)
        {
            var context=System.Threading.SynchronizationContext.Current as WindowsFormsSynchronizationContext;
            if(context==null||dropPending||!DropAllowed())return;
            dropPending=true;
            try {
                context.Post(async delegate {
                    try {
                        if(!DropAllowed()||target!=source||ButtonsDown()||!Live(source))return;
                        var originalArea=source.Area;
                        var originalIcons=source.Icons;
                        Hide();
                        bool presented=false;
                        var pickup=ActorDrop.PickupFeedback(ActorDrop.AppVisual(path),feedback);
                    ReviewingFixture=TestSelection(path,Environment.GetEnvironmentVariable("AMADEUS_DROP_REVIEW"));
                        // Inspect and the original menu authorization stay in ActorDropMenu.
                        // Only its Received signal may interrupt a running performance.
                        // A slow preflight must not raise a dialog over an
                        // app that became active after the original release.
                        await ActorDropMenu.PresentAsync(path,point,()=>DropAllowed(presented) &&
                            (presented || (!ButtonsDown() && Desktop(originalIcons) &&
                                Uncovered(originalArea,originalIcons,IntPtr.Zero))),stage=>{
                            if(stage==DropStage.Received)presented=true;
                            pickup(stage);
                        });
                    } catch(InvalidOperationException){}catch(ExternalException){}
                    finally {ReviewingFixture=false;dropPending=false;}
                },null);
            } catch(Exception){dropPending=false;}
        }

        void BodyFeedback(Point point)
        {
            bool onBody=target!=null && target.Area.Contains(point) && VisibleBodyHandle!=IntPtr.Zero &&
                WindowFromPoint(point)==VisibleBodyHandle && free(target.Area);
            if (onBody || (NearActor(actor,point) &&
                free(new Rectangle(point,new Size(1,1))) && Desktop(WindowFromPoint(point)))) {
                if (!looking || point!=lastLook) {
                    lastLook=point;
                    looking=true;
                    if (hover!=null) hover((point.X-work.Left)/(double)work.Width,(point.Y-work.Top)/(double)work.Height);
                }
                return;
            }
            Leave();
        }

        // This conservative silhouette is only a hover hint. Never hit-test
        // or consume input on the full bounding rectangle of the character.
        static bool NearActor(Rectangle r,Point p)
        {
            if (!r.Contains(p)) return false;
            double x=Math.Abs((p.X-r.Left)/(double)r.Width-.5);
            double y=(p.Y-r.Top)/(double)r.Height;
            return x < (y<.2 ? .31 : y<.63 ? .36 : y<.79 ? .41 : .27);
        }

        void Leave()
        {
            if (!looking) return;
            looking=false;
            if (hover!=null) hover(Double.NaN,Double.NaN);
        }

        void PointerChanged(BodyTarget source)
        {
            if (source!=target || disposed) return;
            try
            {
                Point p;
                if (Live(source) && !ButtonsDown() && GetCursorPos(out p)) BodyFeedback(p);
            }
            catch (ExternalException) { Leave(); }
        }

        bool CanPress(BodyTarget source)
        {
            // A hardware down/up pair may already be queued on a busy frame.
            // The body also verifies the input source on both messages.
            try { return source==target && !dropPending && Desktop(source.Icons,false,true) && Live(source); }
            catch (Exception) { return false; }
        }

        void Click(BodyTarget source)
        {
            if (source!=target) return;
            Point p=Point.Empty;
            bool openChat=editor==IntPtr.Zero;
            bool valid=false;
            try
            {
                valid=!ButtonsDown() && Live(source) && GetCursorPos(out p) &&
                    source.Area.Contains(p) && WindowFromPoint(p)==source.Handle;
            }
            catch (Exception) { valid=false; }
            finally { Hide(); }
            if (!valid || disposed) return;
            if (tap!=null) tap((p.X-work.Left)/(double)work.Width,(p.Y-work.Top)/(double)work.Height);
            if (openChat && !disposed && summon!=null) summon();
        }

        static bool ButtonsDown()
        {
            // Selection modifiers and physical mouse buttons only.
            return GetAsyncKeyState(1)<0 || OtherButtons();
        }
        static bool OtherButtons()
        {
            return GetAsyncKeyState(2)<0 || GetAsyncKeyState(4)<0 ||
                GetAsyncKeyState(5)<0 || GetAsyncKeyState(6)<0 || GetAsyncKeyState(16)<0 ||
                GetAsyncKeyState(17)<0 || GetAsyncKeyState(18)<0 ||
                GetAsyncKeyState(91)<0 || GetAsyncKeyState(92)<0;
        }

        static bool IsClass(IntPtr h,string expected)
        {
            var text=new StringBuilder(64);
            return h!=IntPtr.Zero && GetClassNameW(h,text,text.Capacity)>0 && text.ToString()==expected;
        }

        static bool SameShell(IntPtr h,uint pid)
        {
            uint id;
            return h!=IntPtr.Zero && GetWindowThreadProcessId(h,out id)!=0 && id==pid &&
                IsWindowVisible(h) && IsWindowEnabled(h);
        }

        // Closing a local palette can return activation to our own host
        // before Explorer. Never accept a foreign tool or a focused editor.
        static bool PassiveTool(uint pid,uint self,uint ex,bool modal,bool childFocus)
        {
            const uint tool=0x80, app=0x40000, dialog=1;
            return pid!=0 && pid==self && (ex&(tool|app|dialog))==tool && !modal && !childFocus;
        }

        static bool OurTool(IntPtr fg,IntPtr focus)
        {
            uint pid, self=GetCurrentProcessId();
            if (fg==IntPtr.Zero || GetWindowThreadProcessId(fg,out pid)==0 || pid!=self ||
                !IsWindowVisible(fg) || !IsWindowEnabled(fg)) return false;
            Form form=Control.FromHandle(fg) as Form;
            return form!=null && !form.IsDisposed && !form.InvokeRequired &&
                PassiveTool(pid,self,GetWindowLongW(fg,-20),form.Modal,focus!=IntPtr.Zero && focus!=fg);
        }

        // Windows can isolate folder windows in a second explorer.exe.
        // A matching class name by itself is insufficient.
        internal static bool ExplorerFolder(IntPtr h,uint shellPid,out uint folderPid)
        {
            folderPid=0;
            if ((!IsClass(h,"CabinetWClass") && !IsClass(h,"ExploreWClass")) ||
                GetWindowThreadProcessId(h,out folderPid)==0 || folderPid==0 ||
                !IsWindowVisible(h) || !IsWindowEnabled(h))return false;
            if (folderPid==shellPid)return true;
            IntPtr process=OpenProcess(0x1000,false,folderPid);
            if(process==IntPtr.Zero)return false;
            try {
                int count=1024;
                var path=new StringBuilder(count);
                return QueryFullProcessImageNameW(process,0,path,ref count) &&
                    String.Equals(path.ToString(),System.IO.Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                        StringComparison.OrdinalIgnoreCase);
            } finally {CloseHandle(process);}
        }
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern bool QueryFullProcessImageNameW(IntPtr h,uint flags,StringBuilder path,ref int count);

        internal static bool StartHost(IntPtr h,out uint pid)
        {
            pid=0;
            if(h==IntPtr.Zero || !IsWindowVisible(h) || !IsWindowEnabled(h) ||
               GetWindowThreadProcessId(h,out pid)==0 || pid==0)return false;
            IntPtr process=OpenProcess(0x1000,false,pid);
            if(process==IntPtr.Zero)return false;
            try {
                int count=1024;
                var path=new StringBuilder(count);
                if(!QueryFullProcessImageNameW(process,0,path,ref count))return false;
                var windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                foreach(var suffix in new[]{
                    @"SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\StartMenuExperienceHost.exe",
                    @"SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy\SearchHost.exe"})
                    if(String.Equals(path.ToString(),System.IO.Path.Combine(windows,suffix),
                        StringComparison.OrdinalIgnoreCase))return true;
                return false;
            } finally {CloseHandle(process);}
        }

        // Arm an empty patch of the verified desktop even when the active
        // window is elsewhere. During OLE we require a Shell source again.
        bool Desktop(IntPtr icons,bool existingDrag=false,bool standby=false)
        {
            if(leased!=null)return leased(icons);
            if (!IsClass(icons,"SysListView32")) return false;
            IntPtr view=GetParent(icons), root=GetParent(view), shell=GetShellWindow();
            uint pid;
            if (!IsClass(shell,"Progman") || GetWindowThreadProcessId(shell,out pid)==0 || pid==0 ||
                !IsClass(view,"SHELLDLL_DefView") || (root!=shell && !IsClass(root,"WorkerW")) ||
                !SameShell(icons,pid) || !SameShell(view,pid) || !SameShell(root,pid)) return false;
            IntPtr fg=GetForegroundWindow();
            var gui=new GuiInfo { Size=Marshal.SizeOf(typeof(GuiInfo)) };
            uint captor,folderPid=0;
            bool folder=DropAllowed() && (ExplorerFolder(fg,pid,out folderPid) || StartHost(fg,out folderPid));
            if (!GetGUIThreadInfo(0,ref gui) || gui.Active!=fg ||
                (gui.Capture!=IntPtr.Zero && (!existingDrag ||
                    GetWindowThreadProcessId(gui.Capture,out captor)==0 || (captor!=pid && (!folder || captor!=folderPid)))) ||
                gui.Menu!=IntPtr.Zero || gui.Move!=IntPtr.Zero || (gui.Flags&0x1e)!=0) return false;
            // Explorer may own the foreground and capture while handing a file
            // to the desktop. Still require the verified shell PID, exposed
            // list, icon-free region and a valid capture on this thread.
            return fg==shell || fg==root ||
                folder ||
                (editor!=IntPtr.Zero && fg==editor && SameShell(fg,GetCurrentProcessId()) &&
                    (gui.Focus==IntPtr.Zero || gui.Focus==fg || IsChild(fg,gui.Focus))) ||
                (SameShell(fg,pid) && (IsClass(fg,"Shell_TrayWnd") || IsClass(fg,"Shell_SecondaryTrayWnd"))) ||
                OurTool(fg,gui.Focus) || (standby && !existingDrag && fg!=IntPtr.Zero &&
                    gui.Capture==IntPtr.Zero && IsWindowVisible(fg) && IsWindowEnabled(fg));
        }

        // DesktopVisibility.Free already excludes native icon bounds and
        // other applications. Also reject intersections with our own controls.
        static bool Uncovered(Rectangle r,IntPtr icons,IntPtr button)
        {
            if (WindowFromPoint(Center(r))!=(button==IntPtr.Zero ? icons : button)) return false;
            foreach (int x in new[]{r.Left,r.Left+r.Width/2,r.Right-1})
            foreach (int y in new[]{r.Top,r.Top+r.Height/2,r.Bottom-1})
            {
                IntPtr h=WindowFromPoint(new Point(x,y));
                if (h==IntPtr.Zero || (h!=icons && h!=button)) return false;
            }
            return true;
        }

        sealed class BodyTarget : Form
        {
            readonly NativeInvite owner;
            internal readonly IntPtr Icons;
            internal Rectangle Area { get; private set; }
            Point down;
            int stamp;
            internal bool Pressed { get; private set; }
            internal bool Dragging { get; private set; }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get
                {
                    var cp=base.CreateParams;
                    cp.ExStyle=(cp.ExStyle & ~0x40000) | 0x08000000 | 0x80;
                    return cp;
                }
            }

            internal BodyTarget(NativeInvite owner, Rectangle box, IntPtr icons)
            {
                this.owner=owner;
                Area=box;
                Icons=icons;
                FormBorderStyle=FormBorderStyle.None;
                AutoScaleMode=AutoScaleMode.None;
                StartPosition=FormStartPosition.Manual;
                ShowInTaskbar=TopMost=MaximizeBox=MinimizeBox=false;
                DoubleBuffered=true;
                BackColor=Color.FromArgb(23,31,52);
                Opacity=1.0/255.0; // One alpha step: local hit testing, no visible panel.
                AccessibleName="点击人物对话";
                AccessibleRole=AccessibleRole.PushButton;
                Bounds=box;
                Cursor=DesktopChrome.Pointer;
                AllowDrop=!Elevated && owner.feedback!=null && owner.allowBodyDrop!=null && owner.leased==null;
                using (var path=BodyPath(box.Width,box.Height))
                    Region=new Region(path);
            }

            sealed class DropHint : Form
            {
                protected override bool ShowWithoutActivation { get { return true; } }
                protected override CreateParams CreateParams {
                    get {
                        var cp=base.CreateParams;
                        cp.ExStyle=(cp.ExStyle & ~0x40000)|0x08000000|0x80|0x20|0x80000;
                        return cp;
                    }
                }
                internal DropHint(Rectangle box,string label) {
                    FormBorderStyle=FormBorderStyle.None;
                    AutoScaleMode=AutoScaleMode.None;
                    StartPosition=FormStartPosition.Manual;
                    ShowInTaskbar=TopMost=MaximizeBox=MinimizeBox=false;
                    BackColor=Color.FromArgb(24,36,54);
                    AccessibleName=label;
                    DoubleBuffered=true;
                    Bounds=box;
                    Opacity=.97;
                    using(var p=new GraphicsPath()){
                        int d=box.Height;
                        p.AddArc(0,0,d,d,90,180);
                        p.AddArc(box.Width-d,0,d,d,270,180);
                        p.CloseFigure();
                        Region=new Region(p);
                    }
                }
                protected override void OnPaint(PaintEventArgs e) {
                    base.OnPaint(e);
                    var g=e.Graphics;
                    float h=ClientSize.Height;
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    using(var line=new Pen(Color.FromArgb(103,234,209),h*.062f)) {
                        line.StartCap=line.EndCap=LineCap.Round;
                        g.DrawLine(line,h*.56f,h*.30f,h*.56f,h*.62f);
                        g.DrawLines(line,new[]{new PointF(h*.41f,h*.49f),new PointF(h*.56f,h*.64f),new PointF(h*.71f,h*.49f)});
                        g.DrawLine(line,h*.37f,h*.75f,h*.75f,h*.75f);
                    }
                    using(var f=new Font("Microsoft YaHei UI",h*.42f,FontStyle.Bold,GraphicsUnit.Pixel))
                    using(var format=new StringFormat{LineAlignment=StringAlignment.Center}) {
                        g.DrawString(AccessibleName,f,Brushes.White,new RectangleF(h*.95f,0,Width-h*.95f,h),format);
                    }
                }
            }
            DropHint hint;
            void Hint(bool show,string label="松开选择操作") {
                if(hint!=null && hint.AccessibleName!=label){hint.Dispose();hint=null;}
                if(!show) {
                    if(hint!=null){hint.Dispose();hint=null;}
                    return;
                }
                if(hint!=null || IsDisposed || !IsHandleCreated)return;
                int h=Math.Max(24,(int)(34*owner.scale)),w=h*Math.Max(4,2+label.Length/2);
                int y=Area.Top+(int)(Area.Height*.68);
                foreach(int x in new[]{Area.Right+h/2,Area.Left-w-h/2,Area.Left+(Area.Width-w)/2}){
                    var box=new Rectangle(x,y,w,h);
                    if(!owner.work.Contains(box)||owner.free==null||!owner.free(box))continue;
                    hint=new DropHint(box,label);
                    hint.Show(this);
                    break;
                }
            }
            protected override void Dispose(bool disposing) {
                if(disposing)Hint(false);
                base.Dispose(disposing);
            }
            string pendingPath;
            bool Hit(DragEventArgs e)
            {
                var p=new Point(e.X,e.Y);
                return !Pressed && !owner.dropPending && owner.DropAllowed() && !OtherButtons() && Area.Contains(p) &&
                    owner.Desktop(Icons,true) && owner.Live(this) && WindowFromPoint(p)==Handle;
            }
            protected override void OnDragEnter(DragEventArgs e)
            {
                pendingPath=null;
                e.Effect=DragDropEffects.None;
                try {
                    if(e.KeyState==1 && Hit(e))pendingPath=ActorDropShell.ReadSelection(e.Data);
                    Dragging=e.KeyState==1 && Hit(e);
                    OnDragOver(e);
                } catch(Exception){Dragging=false;pendingPath=null;}
            }
            protected override void OnDragOver(DragEventArgs e)
            {
                e.Effect=DragDropEffects.None;
                try {
                    if(Dragging && e.KeyState==1 && Hit(e)) {
                        if(pendingPath==null){Hint(true,"请拖单个本地文件或应用");return;}
                        e.Effect=ActorDrop.Offer(e.AllowedEffect);
                        if(e.Effect==DragDropEffects.None){Hint(true,"请从资源管理器拖入");return;}
                    }
                } catch(Exception){Dragging=false;}
                Hint(e.Effect!=DragDropEffects.None);
            }
            protected override void OnDragLeave(EventArgs e) {Dragging=false;pendingPath=null;Hint(false);}
            protected override void OnDragDrop(DragEventArgs e)
            {
                // No transfer, including when the source advertises Move.
                e.Effect=DragDropEffects.None;
                try {
                    if(Dragging && pendingPath!=null && !ButtonsDown() && ActorDrop.SameSelection(pendingPath,
                        ActorDropShell.ReadSelection(e.Data),e.KeyState,e.AllowedEffect,Hit(e)))
                        owner.QueueDrop(this,pendingPath,new Point(e.X,e.Y));
                } catch(Exception){}
                finally {Dragging=false;pendingPath=null;Hint(false);}
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); owner.PointerChanged(this); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); owner.PointerChanged(this); }

            bool WithinClick()
            {
                Point now;
                return Pressed && Age(stamp)<1000 && GetCursorPos(out now) && WindowFromPoint(now)==Handle &&
                    Math.Abs(now.X-down.X)<SystemInformation.DragSize.Width &&
                    Math.Abs(now.Y-down.Y)<SystemInformation.DragSize.Height;
            }

            bool ActiveMouse()
            {
                InputSource input;
                return GetCurrentInputMessageSource(out input) && input.Device==2 && input.Origin==1;
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg==0x21) { m.Result=(IntPtr)3; return; } // MA_NOACTIVATE
                // Handle the complete click locally. No default capture, no
                // forwarding to Explorer, no synthetic input or global hook.
                if (m.Msg==0x201)
                {
                    stamp=Environment.TickCount;
                    Pressed=ActiveMouse() && m.WParam.ToInt64()==1 && ModifierKeys==Keys.None &&
                        GetCursorPos(out down) && WindowFromPoint(down)==Handle && owner.CanPress(this);
                    Invalidate();
                    return;
                }
                if (m.Msg==0x202)
                {
                    bool valid=ActiveMouse() && m.WParam==IntPtr.Zero && WithinClick();
                    Pressed=false;
                    Invalidate();
                    if (valid) owner.Click(this);
                    return;
                }
                if (m.Msg>=0x203 && m.Msg<=0x20d && m.Msg!=0x20a)
                {
                    Pressed=false;
                    Invalidate();
                    return;
                }
                if (Pressed && (m.Msg==0x2a3 || m.Msg==0x1f || m.Msg==0x215 ||
                    (m.Msg==0x200 && ((m.WParam.ToInt64()&1)==0 || !WithinClick()))))
                {
                    Pressed=false;
                    Invalidate();
                }
                base.WndProc(ref m);
            }
        }

        internal static string Verify()
        {
            if (!PassiveTool(7,7,0x08080080,false,false) || PassiveTool(7,8,0x80,false,false) ||
                PassiveTool(0,0,0x80,false,false) || PassiveTool(7,7,0,false,false) ||
                PassiveTool(7,7,0x40080,false,false) || PassiveTool(7,7,0x81,false,false) ||
                PassiveTool(7,7,0x80,true,false) || PassiveTool(7,7,0x80,false,true))
                throw new InvalidOperationException("Invite foreground identity and focus");
            int count=0;
            foreach (float ratio in new[]{1f,1.25f,1.5f,2f,3f,5f})
            {
                var area=new Rectangle(-3960,82,3840,2040);
                foreach (int x in new[]{-3940,-2300,-770})
                {
                    int height=(int)(ratio*300);
                    var person=new Rectangle(x,240,(int)(height*.32),height);
                    if (!NearActor(person,Center(person)) || NearActor(person,new Point(person.Right+1,person.Top)))
                        throw new InvalidOperationException("Actor hover bounds");
                    var core=BodyArea(person,area);
                    if (core.IsEmpty || !person.Contains(core) || core.Width>person.Height*.20 ||
                        core.Width<person.Height*.19 || core.Top<person.Top+person.Height*.02 ||
                        core.Bottom>person.Top+person.Height*.945 ||
                        Math.Abs(Center(core).X-Center(person).X)>1 ||
                        !BodyArea(person,new Rectangle(Center(core).X,core.Top,core.Width,core.Height)).IsEmpty ||
                        !BodyArea(person,area,r=>false).IsEmpty)
                        throw new InvalidOperationException("Actor click bounds");
                    var face=BodyArea(person,area,r=>!r.Contains(Center(core)));
                    var torso=BodyArea(person,area,r=>!r.IntersectsWith(face));
                    if(face.IsEmpty || torso.IsEmpty || face.IntersectsWith(torso) ||
                        !core.Contains(face) || !core.Contains(torso) ||
                        !face.Contains(Center(person).X,person.Top+person.Height/10) || !torso.Contains(Center(core)))
                        throw new InvalidOperationException("Actor icon avoidance");
                    using (var shape=BodyPath(core.Width,core.Height))
                        if (!shape.IsVisible(core.Width/2,core.Height/2) || shape.IsVisible(0,0) ||
                            shape.IsVisible(core.Width-1,core.Height-1) ||
                       shape.IsVisible(core.Width/2,core.Height*3/4) ||
                       !shape.IsVisible(core.Width*3/10,core.Height*3/4))
                            throw new InvalidOperationException("Actor click rounding");
                    ++count;
                }
            }
            return "Actor only "+count+" synthetic placements, blocked regions, DPI and face/torso bounds";
        }

        [StructLayout(LayoutKind.Sequential)] struct InputSource { public int Device,Origin; }
        [DllImport("user32.dll")] static extern bool GetCurrentInputMessageSource(out InputSource source);
        [StructLayout(LayoutKind.Sequential)] struct Edges { public int Left,Top,Right,Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct GuiInfo
        {
            public int Size,Flags;
            public IntPtr Active,Focus,Capture,Menu,Move,Caret;
            public Edges Rect;
        }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent,IntPtr child);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll",ExactSpelling=true)] static extern uint GetWindowLongW(IntPtr h,int index);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint id,ref GuiInfo info);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
        static extern int GetClassNameW(IntPtr h,StringBuilder name,int capacity);
    }
}
