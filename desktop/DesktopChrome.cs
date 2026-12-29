using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amadeus
{
    // One private cursor for Amadeus controls. The Explorer cursor, global
    // theme, user files and Windows cursor table are never modified.
    internal static class DesktopChrome
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Info {internal int Icon, X, Y; internal IntPtr Mask, Color;}
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h,out Info i);
        [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref Info i);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        static Cursor local;
        internal static Cursor Pointer {
            get {
                if(!Program.NativeTest)return Cursors.Hand;
                if(local!=null)return local;
                int n=Math.Max(32, Math.Min(72,SystemInformation.CursorSize.Width));
                using(var image=new Bitmap(n,n))
                using(var g=Graphics.FromImage(image))
                using(var edge=new Pen(Color.FromArgb(12,35,62),1.6f)) {
                    g.ScaleTransform(n/32f,n/32f);g.SmoothingMode=SmoothingMode.AntiAlias;
                    var outline=new[]{new Point(3,2),new Point(24,15),new Point(15,16),
                        new Point(20,26),new Point(16,28),new Point(11,18),new Point(5,24)};
                    g.FillPolygon(Brushes.White,outline);g.DrawPolygon(edge,outline);
                    g.FillPolygon(Brushes.DeepSkyBlue,new[]{new Point(6,7),new Point(16,13),new Point(10,14),new Point(7,17)});
                    IntPtr icon=image.GetHicon();
                    Info info;
                    try {
                        if(!GetIconInfo(icon,out info))return Cursors.Hand;
                        try {
                            info.Icon=0;info.X=n*3/32;info.Y=n*2/32;
                            IntPtr cursor=CreateIconIndirect(ref info);
                            return local=cursor==IntPtr.Zero?Cursors.Hand:new Cursor(cursor);
                        }
                        finally {DeleteObject(info.Mask);DeleteObject(info.Color);}
                    }
                    finally {DestroyIcon(icon);}
                }
            }
        }
        internal static Rectangle Interior(Rectangle work,float scale) {
            int top=(int)Math.Ceiling(32*scale), bottom=(int)Math.Ceiling(104*scale);
            // WorkingArea already excludes the Explorer taskbar.
            if(Program.Native && !Program.NativeTest)bottom=(int)Math.Ceiling(12*scale);
            return work.Height>top+bottom+210*scale ? Rectangle.FromLTRB(
                work.Left,work.Top+top,work.Right,work.Bottom-bottom) : work;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Placement {
            internal int Size, Flags, Show;
            internal Point Min,Max;
            internal int Left,Top,Right,Bottom;
        }
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowLongW(IntPtr h,int index);
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h,ref Placement placement);
        [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h,ref Placement placement);
        internal static bool Minimized(Form form) {
            return form.WindowState==FormWindowState.Minimized || (form.IsHandleCreated && IsIconic(form.Handle));
        }
        // A hidden minimized Form can still have an iconic Win32 client even
        // after its managed WindowState changes. Restore the checked tool rect
        // without activating it, before preparing any child or layered surface.
        internal static bool RestoreTool(Form form,Rectangle target) {
            if(!Minimized(form))return true;
            // Windows can relocate offscreen restore rectangles. Never use
            // this path for the offscreen WebView acceptance run.
            if(Program.NativeTest || !form.IsHandleCreated || form.InvokeRequired || form.IsDisposed ||
               target.Width<=0 || target.Height<=0 || !Screen.FromRectangle(target).WorkingArea.Contains(target) ||
               (GetWindowLongW(form.Handle,-20)&0x40088)!=0x80)return false;
            var p=new Placement {Size=Marshal.SizeOf(typeof(Placement))};
            if(!GetWindowPlacement(form.Handle,ref p))return false;
            p.Flags=0;p.Show=4; // SW_SHOWNOACTIVATE, WS_EX_TOOLWINDOW uses screen coordinates.
            p.Left=target.Left;p.Top=target.Top;p.Right=target.Right;p.Bottom=target.Bottom;
            // WinForms keeps a second restore rectangle while iconic. A
            // minimize followed by Hide may replay that stale location when
            // WM_SIZE arrives. Keep it non-rendering and non-interactive until
            // both WinForms and User32 agree on the validated destination.
            Region original=form.Region==null ? null : form.Region.Clone();
            bool placed=false;
            try {
                form.Region=new Region(Rectangle.Empty);
                form.Bounds=target;
                if(!SetWindowPlacement(form.Handle,ref p) || Minimized(form))return false;
                if(form.Bounds!=target)form.Bounds=target;
                placed=form.Bounds==target && form.ClientSize==target.Size;
                return placed;
            } finally {
                if(!placed)form.Hide();
                form.Region=original;
            }
        }
    }

    // This is the folded foldedEntry. The edit control takes focus only on
    // explicit activation. Its expanded card shares the same bottom edge.
    internal sealed class DesktopComposer : Form
    {
        readonly Action expand;
        readonly DesktopGlass.Pane pane=new DesktopGlass.Pane();
        bool pressed,hot;
        Point down;
        string label="";
        internal DesktopComposer(Action action) {
            expand=action;
            AutoScaleMode=AutoScaleMode.None; StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; TopMost=false;
            BackColor=Color.FromArgb(237,244,252);
            DoubleBuffered=true;
            Cursor=DesktopChrome.Pointer; AccessibleName="展开桌面对话";
            AccessibleRole=AccessibleRole.PushButton;
            MouseEnter+=(s,e)=>{hot=true;Invalidate();};
            MouseLeave+=(s,e)=>{hot=false;pressed=false;Invalidate();};
        }
        protected override bool ShowWithoutActivation { get {return true;} }
        protected override CreateParams CreateParams {
            get {var p=base.CreateParams;p.ExStyle=(p.ExStyle&~0x40000)|0x08000080;return p;}
        }
        internal void Place(Rectangle box,string text) {
            if(box.IsEmpty){if(Visible)Hide();pressed=false;return;}
            bool restoring=DesktopChrome.Minimized(this);
            if(restoring && !DesktopChrome.RestoreTool(this,box)){if(Visible)Hide();return;}
            bool changed=restoring || Bounds!=box;
            if(changed) {
                Bounds=box;
                int d=box.Height;
                using(var path=new GraphicsPath()) {
                    path.AddArc(0,0,d,d,90,180);path.AddArc(box.Width-d,0,d,d,270,180);
                    path.CloseFigure();Region=new Region(path);
                }
            }
            if(label!=text){label=text;Invalidate();}
            if(!Visible){Show();changed=true;}
            if(changed)Refresh();
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float r=Height/44f;
            var sheet=pane.Get(Bounds,r,22);
            sheet.Paint(g,ClientRectangle);
            var run=new Rectangle(Height,0,Width-2*Height,Height);
            var ink=sheet.ReadInk(g,Point.Empty,Rectangle.Inflate(run,0,-(int)(r*10)),false);
            bool reverse=ink.GetBrightness()>.5f;
            if(hot)using(var tint=new SolidBrush(Color.FromArgb(pressed?38:19,reverse?Color.Black:Color.White)))
                g.FillRectangle(tint,ClientRectangle);
            g.ScaleTransform(r,r);
            using(var p=new Pen(Color.FromArgb(41,100,158),2.1f))
            using(var brush=new SolidBrush(reverse?Color.FromArgb(235,246,255):Color.FromArgb(26,75,123))) {
                p.StartCap=p.EndCap=LineCap.Round;
                using(var line=new Pen(ink,1.5f)) {
                    line.LineJoin=LineJoin.Round;
                    g.DrawArc(line,13,14,19,15,125,318);
                    g.DrawLines(line,new[]{new PointF(14,26),new PointF(14,31),new PointF(20,28)});
                    for(int i=0;i<3;i++)using(var dot=new SolidBrush(ink))g.FillEllipse(dot,17+i*4.5f,20.5f,2,2);
                }
                float cx=Width/r-22;
                g.FillEllipse(brush,cx-15,7,30,30);
                p.Color=reverse?Color.FromArgb(23,49,75):Color.White; g.DrawLine(p,cx,28,cx,16);
                g.DrawLines(p,new[]{new PointF(cx-5,21),new PointF(cx,16),new PointF(cx+5,21)});
            }
            g.ResetTransform();
            using(var f=new Font("Microsoft YaHei UI",13*r,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,label,f,run,ink,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
                    TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }
        protected override void Dispose(bool disposing) {
            if(disposing)pane.Dispose();
            base.Dispose(disposing);
        }
        protected override void WndProc(ref Message m) {
            if(m.Msg==0x21){m.Result=(IntPtr)3;return;}
            if(m.Msg==0x201){pressed=true;down=Cursor.Position;Invalidate();return;}
            if(m.Msg==0x202){
                Point p=Cursor.Position;
                bool open=pressed && Visible && !Program.NativeTest && Bounds.Contains(p) &&
                    Math.Abs(p.X-down.X)<SystemInformation.DragSize.Width &&
                    Math.Abs(p.Y-down.Y)<SystemInformation.DragSize.Height;
                pressed=false;Invalidate();if(open)expand();return;
            }
            if(pressed && (m.Msg==0x2a3 || m.Msg==0x1f || (m.Msg==0x200 && ((int)m.WParam&1)==0))) {
                pressed=false;Invalidate();
            }
            base.WndProc(ref m);
        }
    }

    internal sealed partial class ControlWindow
    {
        bool chromeEnabled,chromeVisible,desktopTick,overDesktopIcon;
        bool historicalFixture;
        long nextLayerCheck;
        bool TryPreserveLayer() {
            if(!raised || Program.NativeTest || !Program.Native || closed || !started || switching ||
                failed || RingRaised || selected==null || surface==null || surfaceId==IntPtr.Zero ||
                clock.ElapsedMilliseconds<nextLayerCheck || !Shell.BackgroundInserted(surfaceId))return false;
            if(screensChanged && (!SameScreen(selected,fingerprint) ||
                (requireInternal && !PanelIdentity.IsInternal(selected))))return false;
            bool ok=Shell.RestoreBackground(surfaceId,selected.Bounds);
            // A second WorkerW may arrive immediately after a successful swap.
            // Only throttle failed probes on the fast UI timer.
            nextLayerCheck=ok ? 0 : clock.ElapsedMilliseconds+200;
            NativeReport.Write("monoMs="+clock.ElapsedMilliseconds+" backgroundSwap preserve="+ok+" layer="+surfaceId);
            return ok;
        }
        float chromeScale=1;
        Rectangle chromeWork,composerCard;
        DesktopVisibility desktopVisibility;
        bool actorOnly;
        DesktopShortcuts shortcuts;
        DesktopBar menuBar,dockBar;
        DesktopComposer foldedEntry;
        ContextMenuStrip desktopMenu;
        Timer chromeTimer;
        Point lastIcon;
        Rectangle avoid;
        void CaptionRoom() {
            if(closed || Player==null || Player.Paused || !Player.Ready || !Player.Animated2D)return;
            Rectangle r=nativeChat!=null&&nativeChat.Visible ? nativeChat.Bounds :
                foldedEntry!=null&&foldedEntry.Visible?foldedEntry.Bounds:Rectangle.Empty;
            if(!r.IsEmpty){
                Rectangle b=Program.Experience ? new Rectangle(layoutWork.Location,Player.View.ClientSize) : selected.Bounds;
                if(!b.Contains(r))r=Rectangle.Empty;
                else r.Offset(-b.Left,-b.Top);
            }
            if(avoid==r)return;
            avoid=r;
            try {
                if(Player.Core.Source==Player.Url)Player.Core.PostWebMessageAsJson(
                    new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new {
                        type="desktop-card",left=r.Left,top=r.Top,right=r.Right,bottom=r.Bottom}));
            }catch(InvalidOperationException){}catch(COMException){}
        }

        void StartChrome() {
            if(!Program.Native || closed || chromeTimer!=null)return;
            NativeReport.Write("desktop controls revision="+DesktopSettings.Release+" theme=companion requested="+chromeEnabled);
            chromeScale=Math.Max(1f,GetDpiForWindow(Player.View.Handle)/96f);
            presentation.Hidden(chromeEnabled);
            chromeWork=layoutWork.IsEmpty ? selected.WorkingArea : layoutWork;
            desktopVisibility=new DesktopVisibility();
            // Historical canvas fixtures stay off-screen. The live companion
            // creates only its actor target and conversation, never a shell surface.
            if(Program.NativeTest && historicalFixture) {
                OrbitV2.WallpaperLease.EmergencyDetach+=OrbitLayerFailed;
                desktopRing=new OrbitV3.DriftTheme(CanUseRing,RingLook,text=>{});
                desktopRing.Configure(68,132);
                RefreshDriftPolicy(true);
                shortcuts=new DesktopShortcuts(DesktopLook,text=>{});
                menuBar=new DesktopBar(false,DesktopCommand,DesktopLook);
                dockBar=new DesktopBar(true,DesktopCommand,DesktopLook);
                foldedEntry=new DesktopComposer(()=>DesktopCommand("chat"));
            }
            chromeTimer=new Timer{Interval=100};
            chromeTimer.Tick+=(s,e)=>PollChrome();
            if(!Program.NativeTest)chromeTimer.Start();
        }

        void StopChrome() {
            DropTheme();
            ClosePreferences();
            if(chromeTimer!=null){chromeTimer.Stop();chromeTimer.Dispose();chromeTimer=null;}
            if(desktopMenu!=null){desktopMenu.Close();desktopMenu.Dispose();desktopMenu=null;}
            if(shortcuts!=null){shortcuts.Dispose();shortcuts=null;}
            if(foldedEntry!=null){foldedEntry.Dispose();foldedEntry=null;}
            if(menuBar!=null){menuBar.Dispose();menuBar=null;}
            if(dockBar!=null){dockBar.Dispose();dockBar=null;}
            if(desktopVisibility!=null){desktopVisibility.Dispose();desktopVisibility=null;}
            actorOnly=chromeVisible=overDesktopIcon=false;
            presentation.Reset();
            repairAfter=requestedLayoutRetry=retryCardAt=0;
            lastControlTrace=lastLayerTrace=null;coverAt=desktopAt=-1;
            frozenFrames=-1;++transitionId;
            composerCard=Rectangle.Empty;
            avoid=Rectangle.Empty;
            priorCard=Rectangle.Empty;
        }
        void DesktopLook(double x,double y) {
            if(closed || Player==null || !chromeVisible)return;
            if(!Double.IsNaN(x) && current.state!="idle")return;
            var b=Program.Experience?new Rectangle(chromeWork.Location,Player.View.ClientSize):selected.Bounds;
            ShelfHover((chromeWork.Left-b.Left+x*chromeWork.Width)/Math.Max(1,b.Width),
                       (chromeWork.Top-b.Top+y*chromeWork.Height)/Math.Max(1,b.Height));
        }
        IntPtr[] LocalHandles() {
            var handles=new List<IntPtr>();
            if(shortcuts!=null)handles.AddRange(shortcuts.Handles);
            if(access!=null)handles.Add(access.MenuHandle);
            if(RingRaised)handles.AddRange(desktopRing.Handles);
            foreach(Control c in new Control[]{menuBar,dockBar,foldedEntry,nativeChat,desktopMenu,preferences})
                if(c!=null && !c.IsDisposed && c.IsHandleCreated)handles.Add(c.Handle);
            if(invite!=null)handles.Add(invite.VisibleBodyHandle);
            return handles.ToArray();
        }
        void PollChrome(bool summon=false) {
            if(desktopTick || closed || Program.NativeTest || chromeTimer==null)return;
            desktopTick=true;
            try {
                RetireInvalidDisplay();
                if(rejectedOrbitLayer!=null){DrainOrbitFailure();return;}
                TryPreserveLayer();
                // The expanded card has its own lifetime. Turning off the bars
                // must not stop parking and restoring a draft on app changes.
                bool watch=allowInvite || ambientEnabled || summon ||
                    preferences!=null || (nativeChat!=null && nativeChat.Expanded);
                bool active=watch && started && !switching &&
                    surface!=null && Player!=null && Player.Ready && !failed &&
                    (shelf==null || !shelf.Visible) && (manual || !Player.Paused || Player.FrameHeld);
                var speechMenu=nativeChat==null?null:nativeChat.Voice.ContextMenuStrip;
                if(active && (trayExpanded || (shortcuts!=null && shortcuts.Asking) || (desktopMenu!=null && desktopMenu.Visible) ||
                    (speechMenu!=null && speechMenu.Visible))){
                    SuspendTheme();return;
                }
                if(active && !layoutWork.IsEmpty)chromeWork=layoutWork;
                bool show=ObserveScreen(active);
                if(rejectedOrbitLayer!=null){DrainOrbitFailure();return;}
                if(active && ((covered && (show || desktopVisibility.Reason=="icons-pending")) ||
                    (!covered && chromeVisible && !show && desktopVisibility.Reason=="covered"))) {
                    bool previous=covered;
                    CheckCoverage();
                    if(previous!=covered)RefreshState();
                }
                if(covered){show=false;SuspendTheme();}
                bool exposed=show && desktopVisibility.BodyOnly;
                if(exposed)show=false;
                chromeTimer.Interval=!watch?450:desktopVisibility.Reason=="icons-pending"?36:100;
                if(!show && !exposed && !actorOnly && !chromeVisible && preferences==null && (nativeChat==null || !nativeChat.Visible)) {
                    CheckPresentation(false);
                    ResumeRequests(false);
                    ReflowBars();
                    TraceControls(desktopVisibility.Reason);return;
                }
                PlaceChrome(show,desktopVisibility.Free,exposed);
                ResumeRequests(show);

                CheckPresentation(show);
                ReflowBars();
                TraceControls(desktopVisibility.Reason);
                Point icon;
                if(show && chromeEnabled && !manual && !busy && !layoutPending && desktopVisibility.OverIcon(out icon)){
                    if(!overDesktopIcon || icon!=lastIcon){
                        lastIcon=icon;
                        DesktopLook((icon.X-chromeWork.X)/(double)chromeWork.Width,(icon.Y-chromeWork.Y)/(double)chromeWork.Height);
                    }
                    overDesktopIcon=true;
                }else if(overDesktopIcon){overDesktopIcon=false;ShelfHover(Double.NaN,Double.NaN);}
            } catch(Exception ex) {
                NativeReport.Write("desktop controls stopped safely "+ex.GetType().Name);
                if(nativeChat!=null && !DirectChatOpen)nativeChat.Park();
                StopChrome();
                if(!closed && access!=null)access.Notice("桌面控件已收起，可从托盘重试。");
            }
            finally {desktopTick=false;}
        }

        // If the preferred anchors are occupied, a free rectangle can be
        // slid to an edge of the work area or of a blocker. Search those
        // projections only. Never sample pixels or label text.
        static Rectangle Gap(Rectangle area,Rectangle actor,Size size,Point preferred,
            Rectangle[] obstacles,Func<Rectangle,bool> free) {
            if(obstacles==null || size.Width>area.Width || size.Height>area.Height)return Rectangle.Empty;
            var ys=new HashSet<int>{area.Top,area.Bottom-size.Height,preferred.Y};
            var blocks=new List<Rectangle>{actor};
            foreach(var b in obstacles)if(area.IntersectsWith(b))blocks.Add(b);
            blocks.Sort((a,b)=>a.Left.CompareTo(b.Left));
            foreach(var b in blocks) {
                if(b.Top-size.Height>=area.Top)ys.Add(b.Top-size.Height);
                if(b.Bottom+size.Height<=area.Bottom)ys.Add(b.Bottom);
            }
            long best=Int64.MaxValue;
            Rectangle pick=Rectangle.Empty;
            foreach(int y in ys) {
                if(y<area.Top || y+size.Height>area.Bottom)continue;
                int left=area.Left;
                for(int i=0;i<=blocks.Count;i++) {
                    bool end=i==blocks.Count;
                    Rectangle b=end?Rectangle.Empty:blocks[i];
                    if(!end && (b.Bottom<=y || b.Top>=y+size.Height))continue;
                    int right=end?area.Right:Math.Min(area.Right,b.Left);
                    if(right-left>=size.Width) {
                        int x=Math.Max(left,Math.Min(right-size.Width,preferred.X));
                        var candidate=new Rectangle(x,y,size.Width,size.Height);
                        long score=Math.Abs((long)x-preferred.X)+Math.Abs((long)y-preferred.Y)+
                            (x<actor.Left?area.Width:0);
                        if(score<best && free(candidate)) { pick=candidate;best=score; }
                    }
                    if(end)break;
                    left=Math.Max(left,b.Right);
                    if(left+size.Width>area.Right)break;
                }
            }
            return pick;
        }
        // NativeLayout.js reserves up to 12.5% of the work area for subtitles
        // with a 1.1% bottom margin. Move the card, never the text's center.
        internal static Rectangle AboveSubtitles(Rectangle work,float ratio,bool inset=false) {
            var area=DesktopChrome.Interior(work,ratio);
            int bottom=Math.Min(area.Bottom,work.Bottom-(int)Math.Ceiling(work.Height*.144));
            if(inset)
                bottom=Math.Min(bottom,area.Bottom-(int)Math.Ceiling(area.Height*.144));
            return Rectangle.FromLTRB(area.Left,area.Top,area.Right,bottom);
        }
        internal static Rectangle ChatSpace(Rectangle work,Rectangle actor,float ratio,Func<Rectangle,bool> free,bool ring=false,
            Rectangle[] obstacles=null,bool inset=false) {
            var area=AboveSubtitles(work,ratio,inset);
            int w=(int)Math.Round(438*ratio),pad=(int)Math.Round(20*ratio);
            // Anchor the visible input at the lower right of the working area.
            // Keep the transcript clear of the actor, shortcuts and taskbar.
            int near=area.Right-w-pad;
            foreach(int x in new[]{near,actor.Right+pad*2,actor.Right+pad,actor.Left-pad-w,area.Left+pad})
              foreach(int height in new[]{412,352,304}) {
                int h=(int)Math.Round(height*ratio),mid=area.Top+(area.Height-h)/2;
                int bottom=area.Bottom-h-pad;
                foreach(int y in new[]{bottom,bottom-pad*3,mid+pad*3,mid,mid-pad*3,area.Top+pad}){
                    var r=new Rectangle(x,y,w,h);
                    if(area.Contains(r)&&!actor.IntersectsWith(r)&&free(r))return r;
                }
              }
            foreach(var units in new[]{new Size(438,412),new Size(438,304),new Size(382,270)}) {
                var size=new Size((int)Math.Round(units.Width*ratio),(int)Math.Round(units.Height*ratio));
                var found=Gap(area,actor,size,new Point(area.Right-size.Width-pad,area.Bottom-size.Height-pad),obstacles,free);
                if(!found.IsEmpty)return found;
            }
            return Rectangle.Empty;
        }
        Rectangle priorCard,priorActor;
        bool priorRing;
        float priorDpi;
        long retryCardAt;
        bool ShowCardAt(Rectangle work,Rectangle actor,float scale,Rectangle slot,bool explain,bool deliberate) {
            try {
                if(!deliberate)nativeChat.ExplicitSession=false;
                nativeChat.Reveal(work,actor,scale,explain,slot,deliberate);
                if(nativeChat.Visible){
                    if(!Program.NativeTest && deliberate && !explain && !nativeChat.Draft.Focused)
                        NativeReport.Write("chat focus=click-required");
                    retryCardAt=0;return true;
                }
            } catch(Exception ex) {
                if(Program.NativeTest || (!(ex is ArgumentException) && !(ex is ExternalException) &&
                    !(ex is InvalidOperationException)))throw;
                // A transient size/paint failure must not tear down the bars
                // or stop monitoring application switches for the whole session.
                nativeChat.Park();
                NativeReport.Write("desktop card deferred="+ex.GetType().Name);
            }
            retryCardAt=clock.ElapsedMilliseconds+700;
            return false;
        }
        void PlaceChrome(bool show,Func<Rectangle,bool> free,bool exposed=false) {
            actorOnly=exposed;
            bool folderOnly=show && desktopVisibility!=null && desktopVisibility.FolderReserved;
            bool bars=show && chromeEnabled && !folderOnly;
            if(!show && chromeVisible)ShelfHover(Double.NaN,Double.NaN);
            chromeVisible=show;
            var work=chromeWork;float scale=chromeScale;
            var actor=CurrentActor;
            if(Program.NativeTest && show && work.IntersectsWith(SystemInformation.VirtualScreen))
                throw new InvalidOperationException("Test bars must stay offscreen.");
            if(preferences!=null && !explicitPreferences && (!show || !free(preferences.Bounds))) ClosePreferences();
            var obstacles=show && desktopVisibility!=null ? desktopVisibility.Obstacles():null;
            composerCard=Rectangle.Empty;
            if(show && !manual && preferences==null) {
                bool roomForRing=OrbitEnabled || (Program.Experience && filmSpace);
                if(!priorCard.IsEmpty && priorActor==actor && priorDpi==scale && priorRing==roomForRing &&
                    AboveSubtitles(work,scale,layoutUsesBars).Contains(priorCard) && free(priorCard))composerCard=priorCard;
                else {
                    composerCard=ChatSpace(work,actor,scale,free,roomForRing,obstacles,layoutUsesBars);
                    priorCard=composerCard;priorActor=actor;priorDpi=scale;priorRing=roomForRing;
                }
            }
            if(!DirectChatOpen && nativeChat!=null && nativeChat.Expanded) {
                // While composing, IME/TSF and temporary host windows can
                // interrupt a single visibility poll. Keep the live editor
                // intact, but never move, raise, or reactivate it on a miss.
                if(!Program.NativeTest && desktopVisibility!=null && started && !switching &&
                    !covered && !manual && !failed && preferences==null && !nativeChat.IsDisposed &&
                    nativeChat.Visible && !DesktopChrome.Minimized(nativeChat) &&
                    (nativeChat.EditingOrComposing || nativeChat.InputGrace) &&
                    DesktopChrome.Interior(work,scale).Contains(nativeChat.Bounds) &&
                    desktopVisibility.RetainInput(nativeChat.Bounds,show))
                    composerCard=nativeChat.Bounds;
                if(composerCard.IsEmpty)nativeChat.Park();
                else if(clock.ElapsedMilliseconds>=retryCardAt &&
                    (!nativeChat.Visible || nativeChat.Bounds!=composerCard || DesktopChrome.Minimized(nativeChat))) {
                    bool restoring=!nativeChat.Visible || DesktopChrome.Minimized(nativeChat);
                    bool ready=ShowCardAt(work,actor,scale,composerCard,false,false);
                    if(restoring && ready && parkedVersion>=0) {
                        LogTiming("restore",transitionId," sameDraft="+(parkedVersion==nativeChat.DraftVersion)+
                            " activated="+nativeChat.ContainsFocus);
                        parkedVersion=-1;
                    }
                }
            }
            bool showingChat=nativeChat!=null && nativeChat.Visible;
            if(menuBar!=null)menuBar.Place(work,scale,bars,free,LiveMode,manual,!soundEnabled,showingChat,obstacles);
            if(dockBar!=null)dockBar.Place(work,scale,bars,free,LiveMode,manual,!soundEnabled,showingChat,obstacles);
            if(foldedEntry!=null && (!bars || manual || showingChat || preferences!=null))foldedEntry.Place(Rectangle.Empty,"");
            else if(foldedEntry!=null) {
                var r=composerCard;
                if(!r.IsEmpty) {
                    r.Height=(int)Math.Round(44*scale);
                    r.Width=(int)Math.Round(268*scale);
                    r.X=composerCard.Left;r.Y=composerCard.Top+(composerCard.Height-r.Height)/2;
                } else {
                    var pill=new Size((int)Math.Round(268*scale),(int)Math.Round(44*scale));
                    r=Gap(DesktopChrome.Interior(work,scale),nativeActor,pill,
                        new Point(nativeActor.Right+(int)(20*scale),nativeActor.Top+nativeActor.Height/2),
                        obstacles,free);
                }
                foldedEntry.Place(r,chatBook.Pending?"正在思考…":"和红莉栖聊聊…");
            }
            var inner=DesktopChrome.Interior(work,scale);
            CaptionRoom();
            bool actorEnabled=!OrbitEnabled && (show || exposed) && !manual && !layoutPending && access!=null &&
                (access.Portrait=="full" || access.Portrait=="front" || access.Portrait=="folded") && preferences==null;
            bool enabled=show && actorEnabled && access.Portrait=="full" && !showingChat && !folderOnly;
            Func<Rectangle,bool> space=r=>free(r)&&(foldedEntry==null||!foldedEntry.Visible||!foldedEntry.Bounds.IntersectsWith(r))&&
                (!showingChat||!nativeChat.Bounds.IntersectsWith(r));
            if(invite!=null) {
                bool localBody=show && sampledRaised && RingRaised && !showingChat && CanUseRing();
                bool available=!busy && !chatBook.Pending && !interrupting && !actionOpen &&
                    (current.state=="idle" || ambientSchedule.Owns(current) || LocalPerformance) &&
                    (speech==null || !speech.Busy) && audioSource==null && preparingVoice==null &&
                    (!showingChat || (!nativeChat.Draft.UsingIme && !nativeChat.InputGrace));
                var inputActor=actor;
                if(Player!=null && actor==nativeActor && Player.RestOffset!=0) {
                    inputActor.Offset(Player.RestOffset,0);
                    if(!work.Contains(inputActor))available=false;
                }
                invite.Update(inputActor,work,(actorEnabled||localBody)&&allowInvite&&available&&
                    Player!=null&&!Player.InStride,
                    space,scale,localBody?(Func<IntPtr,bool>)RingActorBackdrop:null,VisibleChatHandle);
            }
            if(shortcuts!=null)shortcuts.Update(inner,nativeActor,scale,enabled && chromeEnabled,space);
            PresentRing(inner,show);
        }
        // Distinguish permission, form visibility and actual Win32 hits. A
        // normal switch to another application holds the last composition.
        internal sealed class Presentation {
            internal string Top,Dock,Card,Entry;
            internal bool Reserve;
            internal bool Enabled {get{return Top!="off";}}
            long since=-1;
            internal bool Both {get{return Top=="hit" && Dock=="hit";}}
            internal void Reset(){Hidden(false);}
            internal void Hidden(bool enabled) {
                Top=Dock=Entry=enabled?"parked":"off";
                Card="parked";since=-1;
                if(!enabled)Reserve=false;
            }
            internal void Missing(bool enabled,bool hold,long now) {
                if(!enabled || hold)Hidden(enabled);
                else Observe(true,"parked","parked","parked","parked",now);
            }
            internal void Observe(bool enabled,string top,string dock,string card,string entry,long now) {
                Top=top;Dock=dock;Card=card;Entry=entry;
                if(!enabled){Reserve=false;since=-1;return;}
                if(Both==Reserve){since=-1;return;}
                if(since<0)since=now;
                if(now-since>=(Both?160:600)){Reserve=Both;since=-1;}
            }
        }
        readonly Presentation presentation=new Presentation();
        long repairAfter,requestedLayoutRetry;
        bool layoutUsesBars;
        string Presented(Form form,Rectangle box,bool repair) {
            if(form==null || form.IsDisposed || !form.Visible || !form.IsHandleCreated)return "hidden";
            var bar=form as DesktopBar;
            if(bar!=null)return desktopVisibility.Panel(form.Handle,bar.Planned,bar.Targets,repair);
            var chat=form as NativeChat;
            if(chat!=null)return desktopVisibility.Panel(chat.Handle,box,chat.Targets,repair);
            var targets=new[]{new Point(box.Left+box.Width/4,box.Top+box.Height/8),
                new Point(box.Left+box.Width/2,box.Top+box.Height/2),
                new Point(box.Left+box.Width*3/4,box.Top+box.Height*7/8)};
            return desktopVisibility.Panel(form.Handle,box,targets,repair);
        }
        void CheckPresentation(bool show) {
            long now=clock.ElapsedMilliseconds;
            // A fullscreen app holds the last frame. A small obstruction may
            // hide the controls while most of the wallpaper is still exposed.
            if(!show){presentation.Missing(chromeEnabled,covered || manual || switching,now);return;}
            bool repair=now>=repairAfter;
            int before=desktopVisibility.Repairs;
            string top=chromeEnabled?Presented(menuBar,Rectangle.Empty,repair):"off";
            string dock=chromeEnabled?Presented(dockBar,Rectangle.Empty,repair):"off";
            string card=DirectSession?"direct":Presented(nativeChat,composerCard,repair);
            string entry=foldedEntry==null?"off":Presented(foldedEntry,foldedEntry.Bounds,repair);
            if(desktopVisibility.Repairs!=before) {
                repairAfter=now+400;
                NativeReport.Write("monoMs="+now+" desktop stackRepair attempts="+(desktopVisibility.Repairs-before)+
                    " top="+top+" dock="+dock+" card="+card+" entry="+entry);
            }
            bool prior=presentation.Both;
            presentation.Observe(chromeEnabled,top,dock,card,entry,now);
            if(prior!=presentation.Both && preferences!=null && preferences.Page==3)
                preferences.Invalidate();
        }
        async void ReflowBars() {
            if(closed || Program.NativeTest || switching || !started || layoutPending || busy ||
               selected==null || Player==null || !Player.Animated2D || Player.Paused ||
               manual || covered || layoutUsesBars==presentation.Reserve ||
               (chromeEnabled && presentation.Both!=presentation.Reserve) ||
               clock.ElapsedMilliseconds<requestedLayoutRetry)return;
            layoutPending=true;
            try {
                SuspendTheme();
                SyncInteraction();
                await ApplyLayout(selected.Bounds,selected.WorkingArea);
            } catch(Exception ex) {
                requestedLayoutRetry=clock.ElapsedMilliseconds+3000;
                NativeReport.Write("desktop layout deferred="+ex.GetType().Name);
            } finally {
                layoutPending=false;
                if(!closed)SyncInteraction();
            }
        }
        string lastControlTrace,lastLayerTrace;
        long coverAt=-1,desktopAt=-1;
        int parkedVersion=-1, transitionId, frozenFrames=-1;
        void LogTiming(string step,int seq,string detail) {
            NativeReport.Write("monoMs="+clock.ElapsedMilliseconds+" qa event="+step+" seq="+seq+
                " layer="+surfaceId+detail);
        }
        async void CountFrame(Stage page,int seq,bool stop) {
            try {
                for(int i=0;i<15;i++) {
                    if(closed || page!=Player || seq!=transitionId || page.Paused!=stop)return;
                    string value=await page.Core.ExecuteScriptAsync("+document.body.dataset.frames");
                    int frames;
                    if(closed || page!=Player || seq!=transitionId || page.Paused!=stop || !Int32.TryParse(value,out frames))return;
                    if(stop){frozenFrames=frames;return;}
                    if(frames>frozenFrames) {
                        LogTiming("frame",seq," frames="+frames);return;
                    }
                    await System.Threading.Tasks.Task.Delay(20);
                }
            } catch(Exception){} // Diagnostics never control playback or trigger a restart.
        }
        void TraceBackground() {
            string next=Player.FrameHeld?"held":Player.LayerHidden?"hidden":"render";
            if(next==lastLayerTrace)return;
            long time=clock.ElapsedMilliseconds;
            if(Player.FrameHeld)coverAt=time;
            var age=next=="render" && coverAt>=0?" heldMs="+(time-coverAt):"";
            if(next=="render")coverAt=-1;
            bool held=lastLayerTrace=="held";
            lastLayerTrace=next;
            if(!Program.NativeTest && selected!=null)
                NativeReport.Write("companion layer="+surfaceId+" taskbarVisible="+ShellTaskbar.WindowsBarVisible()+
                    " work="+selected.WorkingArea+" reserved="+layoutUsesBars);
            NativeReport.Write("monoMs="+time+" layer="+next+" rate="+Player.Rate+" webVisible="+Player.View.Visible+age);
            ++transitionId;
            if(Player.FrameHeld) {
                frozenFrames=-1;
                LogTiming("cover",transitionId,"");
                CountFrame(Player,transitionId,true);
            } else if(next=="render" && held && frozenFrames>=0) {
                LogTiming("expose",transitionId," frames="+frozenFrames);
                CountFrame(Player,transitionId,false);
            }
        }
        void TraceControls(string reason) {
            if(desktopVisibility==null)return;
            long time=clock.ElapsedMilliseconds;
            if(nativeChat!=null && nativeChat.Expanded && !nativeChat.Visible && parkedVersion<0)
                parkedVersion=nativeChat.DraftVersion;
            if(nativeChat==null||!nativeChat.Expanded)parkedVersion=-1;
            string probes=Program.NativeTest?" scope=offscreen hits=unmeasured":
                " top="+presentation.Top+" dock="+presentation.Dock+" entry="+presentation.Entry;
            string next="reason="+reason+(desktopVisibility!=null && desktopVisibility.Blocker!=null?
                " blocker="+desktopVisibility.Blocker:"")+(desktopVisibility!=null && desktopVisibility.Evidence!=null?
                " "+desktopVisibility.Evidence:"")+" barsRequested="+chromeEnabled+probes+
                " inset="+layoutUsesBars+" card="+(nativeChat==null||!nativeChat.Expanded?"closed":
                    !nativeChat.Visible?"parked":Program.NativeTest?"offscreen":DirectSession?"direct":
                    presentation.Card=="hit"?(nativeChat.ContainsFocus?"editing-hit":"hit"):presentation.Card)+
                " forms="+(menuBar!=null&&menuBar.Visible?"T":"-")+(dockBar!=null&&dockBar.Visible?"D":"-")+
                    (nativeChat!=null && nativeChat.Visible?"C":"-")+
                " settings="+(preferences!=null && preferences.Visible)+
                " body="+(invite!=null&&invite.VisibleBodyHandle!=IntPtr.Zero)+
                " orbit="+(RingRaised?"active":OrbitEnabled?"waiting":"off");
            if(next==lastControlTrace)return;
            lastControlTrace=next;
            if(reason=="icons-pending" && desktopAt<0)desktopAt=time;
            var age=desktopAt>=0&&chromeVisible?" permitMs="+(time-desktopAt):"";
            if(chromeVisible||reason=="covered")desktopAt=-1;
            NativeReport.Write("monoMs="+time+" desktop "+next+age);
        }
    }
}
