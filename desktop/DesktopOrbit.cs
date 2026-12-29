using System;
using System.Drawing;
using System.Windows.Forms;
using Amadeus.OrbitV2;

namespace Amadeus
{
    // No web command, saved setting or startup flag enters this mode. The
    // consent page is a native control and lives only on the selected screen.
    internal sealed partial class ControlWindow
    {
        OrbitV3.DriftTheme desktopRing;
        bool systemStill, driftStill;
        long nextDriftPolicy;
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]
        static extern bool ReadClientMotion(uint action,uint unused,out int animate,uint flags);
        void RefreshDriftPolicy(bool force=false) {
            if(!force && clock.ElapsedMilliseconds<nextDriftPolicy)return;
            nextDriftPolicy=clock.ElapsedMilliseconds+1500;
            int enabled;
            systemStill=!ReadClientMotion(0x1042,0,out enabled,0) || enabled==0;
            bool still=systemStill;
            if(desktopRing!=null && (force || still!=driftStill))
                desktopRing.ConfigureMotion(OrbitV3.CurrentStyle.Tide,still);
            driftStill=still;
        }
        Surface rejectedOrbitLayer;
        bool orbitDisplayInvalidated;
        // Lease disposal can run inside a window callback or while the chrome
        // is being dismantled. Withdraw permission immediately. Dispose only
        // after that stack unwinds and only for the original managed surface.
        void OrbitLayerFailed(IntPtr hwnd) {
            var target=surface;
            if(closed || hwnd==IntPtr.Zero || hwnd!=surfaceId || target==null ||
                target.IsDisposed || !target.IsHandleCreated || target.Handle!=hwnd ||
                !Shell.OwnLayer(hwnd) || rejectedOrbitLayer==target)return;
            rejectedOrbitLayer=target;
            panelChecked=chromeVisible=sampledRaised=false;
            settingsUntil=0;
            NativeReport.Write("orbit fault=withdraw layer="+hwnd+" permission=False");
            try {
                BeginInvoke((Action)(()=> {
                    if(rejectedOrbitLayer==target && surface==target && surfaceId==hwnd)
                        DrainOrbitFailure();
                }));
            } catch(InvalidOperationException){} // Main tick also drains; shutdown disposes its own surface.
        }
        void DrainOrbitFailure() {
            var target=rejectedOrbitLayer;
            if(target==null || closed || switching)return;
            if(target!=surface){rejectedOrbitLayer=null;return;}
            var old=surfaceId;
            NativeDetach("图标层失效，已停止环绕并撤下壁纸。请从托盘重新选择屏幕。");
            NativeReport.Write("orbit fault=detached layerGone="+NativeWitness.Gone(old));
        }
        void RetireInvalidDisplay() {
            if(!orbitDisplayInvalidated)return;
            orbitDisplayInvalidated=false;
            ReturnToExplorer();
        }
        bool panelChecked, trayExpanded, sampledRaised, pendingWelcome;
        long settingsUntil;
        bool OrbitEnabled { get { return desktopRing!=null && desktopRing.Enabled; } }
        bool RingRaised { get { return desktopRing!=null && desktopRing.Active; } }
        bool RingActorBackdrop(IntPtr h) {
            return RingRaised && sampledRaised && CanUseRing() && desktopRing.Healthy &&
                desktopRing.ContainsWindow(h) && OrbitWindow.DesktopOrHost();
        }
        bool CanUseRing() {
            return desktopRing!=null && Program.Native && !Program.NativeTest && !Program.Verify && !closed && started &&
                panelChecked && rejectedOrbitLayer==null && !orbitDisplayInvalidated &&
                !screensChanged && !switching && !manual && !covered && !failed &&
                desktopVisibility!=null && !desktopVisibility.Partial &&
                chromeVisible && !layoutPending && Player!=null && Player.Ready &&
                !Player.Paused && Player.Animated2D && surfaceId!=IntPtr.Zero && selected!=null &&
                access!=null && access.Portrait=="full" && actorPosition=="center" &&
                !trayExpanded && preferences==null && settingsUntil==0 && !shortcuts.Asking &&
                (desktopMenu==null || !desktopMenu.Visible) && (shelf==null || !shelf.Visible) &&
                current.state!="speaking" && Screen.AllScreens.Length==1;
        }
        void ReturnToExplorer() {
            if(desktopRing!=null)desktopRing.Disable();
            panelChecked=false;
        }
        void RequestRing() {
            if(OrbitEnabled){ReturnToExplorer();return;}
            if(desktopRing==null || closed || switching || Program.NativeTest || !started)return;
            if(manual)ToggleScenePause();
            OpenQuickPanel("consent");
        }
        void AcceptRing() {
            if(Program.NativeTest || Program.Verify || !Program.Native || closed || desktopRing==null ||
                orbitDisplayInvalidated || screensChanged || rejectedOrbitLayer!=null ||
                switching || manual || !started || busy ||
                access==null || Player==null || !Player.Ready)return;
            NativeReport.Write("orbit request visible="+chromeVisible+" covered="+covered+" ready="+Player.Ready);
            if(actorPosition!="center" || access.Portrait!="full" || !Player.Animated2D) {
                access.Notice("请先选择居中全身，再开启环绕。");return;
            }
            if(selected==null || Screen.AllScreens.Length!=1 || !PanelIdentity.IsInternal(selected) ||
                !Shell.Healthy(surfaceId,selected.Bounds)) {
                access.Notice("仅支持单内屏和兼容的桌面层。已保留 Windows 桌面。");return;
            }
            panelChecked=true;
            orbitLast=null;
            shortcuts.Clear();
            desktopRing.EnableFromMenu();
            NativeReport.Write("monoMs="+clock.ElapsedMilliseconds+" orbit=consented scope=session");
        }
        void SuspendTheme() {
            if(RingRaised) {
                if(invite!=null)invite.Hide();
                desktopRing.Suspend();
            }
        }
        bool AwaitNativeIcons(bool welcome) {
            if(Program.NativeTest || !sampledRaised)return false;
            pendingWelcome=welcome;
            settingsUntil=clock.ElapsedMilliseconds+1600;
            return true;
        }
        void ResumeRequests(bool show) {
            long now=clock.ElapsedMilliseconds;
            if(switching || covered || !started || settingsUntil<now)settingsUntil=0;
            if(!show || !chromeVisible || sampledRaised || closed)return;
            if(settingsUntil!=0) {
                settingsUntil=0;
                ShowPreferences(pendingWelcome);
            }
        }
        bool ObserveScreen(bool active) {
            if(!active || !CanUseRing())SuspendTheme();
            if(RingRaised && !desktopRing.Healthy)ReturnToExplorer();
            sampledRaised=RingRaised;
            bool shown=sampledRaised
                ? desktopVisibility.ObserveOrbit(selected.Bounds,LocalHandles(),desktopRing.ContainsWindow)
                : desktopVisibility.Observe(selected.Bounds,LocalHandles(),active,
                    !Program.NativeTest && !OrbitEnabled && allowInvite && !manual ? CurrentActor : System.Drawing.Rectangle.Empty);
            if(!shown)SuspendTheme();
            return shown;
        }
        string orbitLast;
        void RingState(string state){
            if(orbitLast==state)return;
            orbitLast=state;
            NativeReport.Write("orbit state="+state);
        }
        void PresentRing(Rectangle work,bool show) {
            if(!OrbitEnabled)return;
            if(!show || !CanUseRing()) {
                RingState(!show?"desktop-covered":desktopVisibility.Partial?"partial":preferences!=null?"settings":
                    current.state=="speaking"?"speaking":"paused");
                SuspendTheme();return;
            }
            bool battery=SystemInformation.PowerStatus.PowerLineStatus==PowerLineStatus.Offline;
            RefreshDriftPolicy();
            var reserve=composerCard;
            if(reserve.IsEmpty && foldedEntry!=null && foldedEntry.Visible)reserve=foldedEntry.Bounds;
            desktopRing.Update(surfaceId,selected.Bounds,work,nativeActor,reserve,chromeScale,true,battery);
            RingState(RingRaised?"active":!OrbitEnabled?"released":!OrbitWindow.DesktopOrHost()?"foreground":"loading");
        }
        void DropTheme() {
            try {if(desktopRing!=null)desktopRing.Dispose();}
            finally {
                WallpaperLease.EmergencyDetach-=OrbitLayerFailed;
                desktopRing=null;
            }
            settingsUntil=0;
            sampledRaised=panelChecked=orbitDisplayInvalidated=false;
        }
    }
}
