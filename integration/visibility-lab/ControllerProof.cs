using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amadeus {
    // Substitute only the absent Explorer window, its icon geometry and
    // permission to sample. Run the real window-order walk and all nine probes.
    // There is no mutation of the shell or registration of shell window classes.
    internal sealed partial class DesktopVisibility {
        internal bool OwnWindows(Form host,Rectangle work,Rectangle reserved,IntPtr[] locals) {
            GlassPixels.RequirePrivate();
            if(Owner(host.Handle)!=GetCurrentProcessId() || GetShellWindow()!=IntPtr.Zero)
                throw new InvalidOperationException("Expected private host without Explorer");
            if(!host.Bounds.Contains(work))throw new InvalidOperationException("Private viewport");
            var d=new Desktop {Shell=IntPtr.Zero,Host=host.Handle,List=host.Controls[0].Handle,Pid=GetCurrentProcessId(),
                Monitor=Rectangle.FromLTRB(work.Left,work.Top,work.Right,host.Bottom),Work=work,Margin=16};
            Blocker=null;
            owned.Clear();bars.Clear();reservations.Clear();available=false;
            foreach(var h in locals)
                if(h!=IntPtr.Zero && Owner(h)==GetCurrentProcessId())owned.Add(h);
            if(!Uncovered(d)){
                GlassCheck.Note("denied category="+Blocker);
                return Reset(reason);
            }
            current=d;observed=Environment.TickCount;
            latest=new Reading{Desktop=d,Start=observed,Raw=new[]{reserved},Padded=new[]{reserved}};
            reason="visible";available=true;
            return true;
        }
        internal void VerifyReservationsAgainst(Rectangle card,Rectangle top,Rectangle dock) {
            GlassPixels.RequirePrivate();
            if(!Fresh || !ValidReservations())throw new InvalidOperationException("Stale reservation");
            foreach(var item in reservations){
                var keepout=Rectangle.Intersect(current.Work,item.Area);
                if(keepout.IsEmpty)continue;
                var center=new Point(keepout.X+keepout.Width/2,keepout.Y+keepout.Height/2);
                if(Free(new Rectangle(center,new Size(1,1))) ||
                   keepout.IntersectsWith(card) || keepout.IntersectsWith(top) || keepout.IntersectsWith(dock))
                    throw new InvalidOperationException("Protected area reused");
            }
            GlassCheck.Note("protected auxiliary frames="+reservations.Count+" overlap=False");
        }
    }
    // This partial exists only in the private test executable. No manager
    // Show/Start, shell registration, global hotkey, playback or service.
    internal sealed partial class ControlWindow {
        [DllImport("user32.dll")] static extern uint GetGuiResources(IntPtr process,uint flags);
        [DllImport("kernel32.dll",EntryPoint="GetCurrentProcess")] static extern IntPtr SelfHandle();
        [DllImport("user32.dll",EntryPoint="GetForegroundWindow")] static extern IntPtr ActiveBefore();
        [DllImport("user32.dll",EntryPoint="IsIconic")] static extern bool LabIconic(IntPtr h);
        [DllImport("user32.dll",EntryPoint="IsWindowVisible")] static extern bool LabVisible(IntPtr h);
        // Private forms share one process. Never manufacture an external PID or
        // manipulate an application. Feed the known stand-in's geometry to the
        // screen coverage policy; the window walk still sees the true HWND.
        void CheckAppMinimize(Form host,Form app,Rectangle reserved,NativeChat card,bool bars) {
            GlassPixels.RequirePrivate();
            if(chromeEnabled!=bars)ToggleChrome();
            var location=card.Bounds;
            var first=card.Handle;
            int index=card.Index;
            app.Show();
            app.WindowState=FormWindowState.Normal;
            GlassCheck.Pump();
            app.Bounds=host.Bounds;
            GlassCheck.Raise(app);
            covered=ScreenCoverage.Evaluate(host.Bounds,chromeWork,Rectangle.Empty,
                new ScreenCoverage.Sample(app.Bounds));
            GlassCheck.Note("private app covers="+covered+" visible="+LabVisible(app.Handle)+
                " iconic="+LabIconic(app.Handle)+" bars="+bars);
            if(!covered || LabIconic(app.Handle) || !LabVisible(app.Handle) ||
               CheckStack(host,reserved) || card.Visible || menuBar.Visible || dockBar.Visible)
                throw new InvalidOperationException("Visible application did not park the tools");
            app.WindowState=FormWindowState.Minimized;
            GlassCheck.Pump();
            if(!LabVisible(app.Handle) || !LabIconic(app.Handle) || !app.Visible)
                throw new InvalidOperationException("Expected visible-style iconic HWND");
            covered=false;
            var before=ActiveBefore();
            if(!CheckStack(host,reserved) || !LabIconic(app.Handle) || before!=ActiveBefore() ||
               card.Handle!=first || !card.Visible || card.Bounds!=location || card.ContainsFocus ||
               card.Index!=index || card.Draft.Text!="验证草稿" || presentation.Card!="hit" ||
               presentation.Both!=bars || presentation.Reserve!=bars || menuBar.Visible!=bars || dockBar.Visible!=bars ||
               !GlassCheck.HasContent(card,"after-app-minimize"))
                throw new InvalidOperationException("Application minimize did not restore the same chat");
            GlassCheck.Note("private app minimized=True visibleStyle=True bars="+bars+
                " card=hit focusStable=True draft=True history=True sameBounds=True");
            if(bars)GlassCheck.Receipt("after-minimize",host,card,menuBar,dockBar);
            else GlassCheck.Receipt("after-minimize-bare",host,card);
            app.Hide();GlassCheck.Pump();
        }
        static uint[] HandlesForLab() {
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            GlassCheck.Pump();
            return new[]{GetGuiResources(SelfHandle(),0),GetGuiResources(SelfHandle(),1)};
        }
        bool CheckStack(Form host,Rectangle reserved) {
            bool show=desktopVisibility.OwnWindows(host,chromeWork,reserved,LocalHandles());
            PlaceChrome(show,desktopVisibility.Free);
            CheckPresentation(show);
            GlassCheck.Note("host permission="+desktopVisibility.Reason+" top="+presentation.Top+
                " dock="+presentation.Dock+" card="+presentation.Card+" reserve="+presentation.Reserve);
            return show;
        }
        internal void ProvePlacement(Rectangle work,Form host,Form app,NativeChat card,Bitmap still) {
            GlassPixels.RequirePrivate();
            if(Visible || started || surface!=null || Player!=null || Program.NativeTest || !Program.Verify ||
               Program.Args.Length!=1 || Program.Args[0]!="--verify-glass")throw new InvalidOperationException("Not isolated");
            chromeWork=work;chromeScale=2;
            nativeActor=new Rectangle(work.Left+work.Width/2-200,work.Top+258,400,1190);
            nativeChat=card;
            card.State(LiveMode,ConnectionReason,"静音",false,false,"");
            menuBar=new DesktopBar(false,null,null);
            dockBar=new DesktopBar(true,null,null);
            foldedEntry=new DesktopComposer(()=>{});
            shortcuts=new DesktopShortcuts((x,y)=>{},text=>{});
            var corner=new Rectangle(work.Left,work.Top,202,202);
            Func<Rectangle,bool> free=r=>work.Contains(r)&&!corner.IntersectsWith(r);
            PlaceChrome(true,free);
            GlassCheck.Pump();
            var location=card.Bounds;
            var first=card.Handle;
            var index=card.Index;
            var focus=ActiveBefore();
            if(!card.Visible || card.ContainsFocus || card.Draft.Text!="验证草稿" ||
               !menuBar.Visible || !dockBar.Visible || location!=composerCard)
                throw new InvalidOperationException("Missing initial controller state");
            uint[] prior=null;
            for(int i=0;i<14;i++) {
                bool minimize=i%2==0,turnOff=i%4==2;
                if(minimize){
                    card.WindowState=FormWindowState.Minimized;
                    dockBar.WindowState=FormWindowState.Minimized;
                    menuBar.WindowState=FormWindowState.Minimized;
                    GlassCheck.Pump();
                }
                if(i%3!=0) {
                    PlaceChrome(false,r=>false);
                    if(card.Visible || menuBar.Visible || dockBar.Visible || !card.Expanded)
                        throw new InvalidOperationException("Missed controller park");
                }
                if(turnOff)ToggleChrome();
                PlaceChrome(true,free);
                GlassCheck.Pump();
                if(!card.Visible || card.Bounds!=location || card.Handle!=first || card.Draft.Text!="验证草稿" ||
                    card.Index!=index || card.ContainsFocus || !card.Expanded || ActiveBefore()!=focus ||
                    menuBar.Visible==turnOff || dockBar.Visible==turnOff || foldedEntry.Visible)
                    throw new InvalidOperationException("Controller lifecycle "+i);
                if(turnOff) {
                    PlaceChrome(false,r=>false);
                    PlaceChrome(true,free);
                    if(!card.Visible || menuBar.Visible || dockBar.Visible || card.Bounds!=location)
                        throw new InvalidOperationException("Card requires bars");
                    ToggleChrome();
                    PlaceChrome(true,free);
                    GlassCheck.Pump();
                }
                if(i==3)prior=HandlesForLab();
            }
            uint[] final=HandlesForLab();
            GlassCheck.Note("controller PlaceChrome/ToggleChrome 14 transitions stableDraft=True sameHWND=True history=True focusStable=True"+
                " GDI="+prior[0]+"->"+final[0]+" USER="+prior[1]+"->"+final[1]);
            if(GlassCheck.Probe(menuBar,host,menuBar.Targets,true,"controller-top")!="hit" ||
               GlassCheck.Probe(dockBar,host,dockBar.Targets,true,"controller-dock")!="hit" ||
               GlassCheck.Probe(card,host,new[]{new Point(card.Left+card.Width/2,card.Top+card.Height/2)},true,"controller-card")!="hit")
                throw new InvalidOperationException("Unreachable controller target");
            if(final[0]>prior[0]+8 || final[1]>prior[1]+5)throw new InvalidOperationException("Check handle growth");
            desktopVisibility=new DesktopVisibility();
            // ListExposed requires a child distinct from its top-level owner.
            host.Controls.Add(new Panel {Dock=DockStyle.Fill,BackColor=Color.FromArgb(60,85,105),
                BackgroundImage=still,BackgroundImageLayout=ImageLayout.None});
            GlassCheck.Pump();
            // Require the original complete 3200-wide workspace. Auxiliary
            // input HWNDs at the lower right must retain their entire area.
            bool whole=desktopVisibility.OwnWindows(host,chromeWork,corner,LocalHandles());
            GlassCheck.Note("private full-frame permission="+whole+" reason="+desktopVisibility.Reason+
                " width="+chromeWork.Width+" reserved="+desktopVisibility.Partial);
            if(!whole)throw new InvalidOperationException("Full-size private viewport denied");
            PlaceChrome(false,r=>false);
            GlassCheck.Pump();
            if(!CheckStack(host,corner) || !presentation.Both || presentation.Card!="hit" || presentation.Reserve)
                throw new InvalidOperationException("Initial actual panel hits");
            System.Threading.Thread.Sleep(190);
            if(!CheckStack(host,corner) || !presentation.Reserve)throw new InvalidOperationException("Missing inset");
            GlassCheck.Raise(host);
            var t=System.Diagnostics.Stopwatch.StartNew();
            if(!CheckStack(host,corner) || !presentation.Both || presentation.Card!="hit" ||
                desktopVisibility.Repairs!=3)throw new InvalidOperationException("No first-tick repair");
            GlassCheck.Note("first clean observation repairs="+desktopVisibility.Repairs+" handlerMs="+t.ElapsedMilliseconds);
            GlassCheck.Raise(host);
            if(!CheckStack(host,corner) || presentation.Both || presentation.Card!="behind" ||
                desktopVisibility.Repairs!=3)throw new InvalidOperationException("Repeated repair was not throttled");
            System.Threading.Thread.Sleep(420);
            if(!CheckStack(host,corner) || !presentation.Both || presentation.Card!="hit")
                throw new InvalidOperationException("Missed passive repair");
            app.Show();GlassCheck.Raise(app);
            if(CheckStack(host,corner) || desktopVisibility.Reason!="covered" || card.Visible ||
               menuBar.Visible || dockBar.Visible || !presentation.Reserve)
                throw new InvalidOperationException("Unknown overlay should park and hold composition");
            System.Threading.Thread.Sleep(650);
            if(CheckStack(host,corner) || presentation.Reserve)
                throw new InvalidOperationException("Exposed background kept missing bar insets");
            ToggleChrome();ToggleChrome();
            if(CheckStack(host,corner) || presentation.Reserve || presentation.Both)
                throw new InvalidOperationException("Toggle over an app must not shrink the actor");
            app.Hide();GlassCheck.Pump();
            var before=ActiveBefore();
            if(!CheckStack(host,corner) || !presentation.Both || presentation.Card!="hit" || presentation.Reserve ||
                before!=ActiveBefore() || card.ContainsFocus || card.Draft.Text!="验证草稿" || card.Handle!=first)
                throw new InvalidOperationException("Return after toggle");
            var ready=GlassCheck.HasContent(card,"immediate");
            GlassCheck.Receipt("controller-immediate",host,card,menuBar,dockBar);
            GlassCheck.Pump();
            var after=GlassCheck.HasContent(card,"pumped");
            System.Threading.Thread.Sleep(190);
            if(!CheckStack(host,corner) || !presentation.Reserve)throw new InvalidOperationException("Missing confirmed return");
            desktopVisibility.VerifyReservationsAgainst(card.Bounds,menuBar.Planned,dockBar.Planned);
            GlassCheck.Receipt("controller-return",host,card,menuBar,dockBar);
            if(!ready || !after)throw new InvalidOperationException("Chat was reachable before its first draw");
            GlassCheck.Note("controlled cover/reorder/toggle: actual host gates and hits; synthetic anchor and icon exclusion");
            CheckAppMinimize(host,app,corner,card,true);
            CheckAppMinimize(host,app,corner,card,false);
        }
    }
}
