using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        static void NativeAssert(bool ok,string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            NativeReport.Write("PASS " + name);
        }

        async Task NativeFrames(string phase)
        {
            const string expression = "+document.body.dataset.frames";
            int first = Int32.Parse(await Player.Core.ExecuteScriptAsync(expression));
            await Task.Delay(520);
            int second = Int32.Parse(await Player.Core.ExecuteScriptAsync(expression));
            NativeAssert(second > first && !Player.Paused && !Player.Core.IsSuspended &&
                await Player.Core.ExecuteScriptAsync("document.hidden") == "false",
                phase + " WebView2 frames " + first + " -> " + second + " rate=" + Player.Rate);
        }

        async Task VerifyNative(string before, IntPtr foreground)
        {
            if (!Program.NativeTest || !Shell.TestSafe() || !PanelIdentity.IsInternal(selected))
                throw new InvalidOperationException("Native test guard");
            Rectangle area = selected.Bounds;
            var layer = surfaceId;
            var child = Player.View.Handle;
            var path = Path.Combine(Program.Output,"native-attached.png");
            NativeReport.Write("MOUNTED\n" + NativeWitness.Snapshot(layer));
            NativeReport.Write(NativeWitness.Inspect(Handle,layer,child,area,raised,false));
            NativeAssert(!previewWall && Player.Animated2D && !Player.OrbitAvailable && !Player.MacAvailable,
                "passive desktop, no preview UI");
            bool ignored;
            string reason;
            NativeAssert(!Shell.Ready(area,out ignored,out reason),"occupied slot refuses second mount");
            NativeReport.Write("observed screen coverage=" + ScreenCoverage.Blocked(selected,IntPtr.Zero) +
                " (automatic pause suppressed during bounded probe)");
            await NativeFrames("attached");
            NativeReport.Write(await WallpaperScaler.Verify(Player,area.Size,path));
            NativeAssert(Shell.Healthy(layer,area),"same live parent and Z order after capture");
            NativeReport.Write(NativeWitness.Exposed(area,path));
            // Use our own popup offscreen, with activation disabled. No keyboard events
            // injected, no microphone, no click on the Explorer icon list.
            access.InvokeForTest();
            NativeAssert(nativeChat != null && nativeChat.Visible && !SystemInformation.VirtualScreen.IntersectsWith(nativeChat.Bounds)
                && !nativeChat.ContainsFocus,"on-demand inactive prompt outside all screens");
            nativeChat.Draft.Text = "仅供验收";
            nativeChat.TestDismiss(false);
            NativeAssert(nativeChat.Visible && nativeChat.Draft.Text=="仅供验收" && current.state=="idle",
                "Deactivate handler keeps the card and draft without requesting focus");
            nativeChat.TestDismiss(true);
            NativeAssert(!nativeChat.Visible && nativeChat.Draft.TextLength==0,"explicit collapse discards draft");
            access.InvokeForTest();
            nativeChat.Draft.Text="你好";
            nativeChat.SendButton.PerformClick();
            NativeAssert(busy && chatBook.Pending && nativeChat.Visible && nativeChat.SendButton.Text=="取消",
                "attached input immediately shows thinking and cancel");
            await Until(()=>!busy&&!chatBook.Pending);
            await Task.Delay(380);
            var layout=LayoutData(await NativeLayout.Measure(Player));
            NativeAssert(service && LocalAlive && conversation.Responses==1 && liveProvider=="mock" &&
                !String.IsNullOrWhiteSpace(current.Japanese) && layout.safe && layout.caption!=null &&
                layout.feetY<layout.caption.top && nativeChat.Body.Text.Contains(current.text),
                "live loopback answer and bilingual captions clear of feet");
            NativeReport.Write(await WallpaperScaler.Verify(Player,area.Size,Path.Combine(Program.Output,"native-attached-subtitles.png")));
            nativeChat.TestDismiss(true);
            NativeAssert(!nativeChat.Visible,"Esc handler hides prompt (direct handler)");
            await InterruptTurn();
            access.InvokeForTest();
            NativeAssert(nativeChat.Body.Text.Contains(chatBook.Items[0].Answer),"reopen after subtitle cleared");
            nativeChat.TestDismiss(true);
            await CheckNativeSound();
            await CheckNativeShelf(selected.WorkingArea);
            NativeAssert(Shell.Healthy(layer,area),"same live background after offscreen shelf and silent A");
            CheckStartupFocus("after-shelf");
            NativeAssert(foreground==OrbitForeground(),"same foreground after offscreen shelf and silent A");
            await Player.Core.ExecuteScriptAsync(@"window.nativePauseLog=[];
                addEventListener('amadeus:fps',e=>nativePauseLog.push([e.detail.fps,+document.body.dataset.frames]))");
            ToggleScenePause();
            NativeReport.Write("pause requested manual=" + manual + " stage=" + Player.Paused + " visible=" + Player.View.Visible);
            await Until(()=>Player.Core.IsSuspended,3500);
            NativeAssert(Player.Paused && Player.Rate == 0 && !Player.View.Visible,"pause suspended WebView2 and hid layer");
            NativeReport.Write(NativeWitness.Inspect(Handle,layer,child,area,raised,true));
            await Task.Delay(640);
            ToggleScenePause();
            await NativeFrames("resumed");
            NativeReport.Write("rate/frame at pause and resume " + await Player.Core.ExecuteScriptAsync("nativePauseLog"));
            NativeAssert(await Player.Core.ExecuteScriptAsync("nativePauseLog.length==2&&nativePauseLog[0][0]==0&&nativePauseLog[1][0]==12&&nativePauseLog[0][1]==nativePauseLog[1][1]")=="true",
                "zero new render ticks between rate 0 and 12");
            NativeReport.Write(NativeWitness.Inspect(Handle,layer,child,area,raised,false));
            NativeAssert(!failed && foreground == OrbitForeground(),"foreground unchanged at end of probe");
            // Exercise a real release/reacquire without destroying or mutating any
            // Explorer window. A true Explorer restart is deliberately not induced.
            string screen = fingerprint;
            await RecoverNative("test-recreate-owned-layer");
            NativeAssert(!failed && surface != null && Player != null && screen == fingerprint &&
                NativeWitness.Gone(layer) && NativeWitness.Gone(child),"same-screen reacquire after releasing own layer");
            layer = surfaceId;
            child = Player.View.Handle;
            NativeReport.Write(NativeWitness.Inspect(Handle,layer,child,area,raised,false));
            await NativeFrames("recovered");
            // Use the production shutdown sequence and observe the real HWNDs before
            // closing the invisible message pump. Never send commands to Explorer.
            Shutdown();
            string after = NativeWitness.Snapshot(IntPtr.Zero);
            NativeReport.Write("AFTER\n" + after + "\n" +
                NativeWitness.Inspect(Handle, IntPtr.Zero, IntPtr.Zero,area,raised,false));
            NativeAssert(NativeWitness.Gone(layer) && NativeWitness.Gone(child),"wallpaper + webview HWNDs destroyed");
            NativeAssert(before == after && foreground == OrbitForeground(),"same shell hierarchy, tray and foreground");
            CheckStartupFocus("after-release");
            NativeAssert(Shell.Ready(area,out ignored,out reason),"background slot vacant after exit");
            NativeReport.Write("PASS native desktop. No Win+D, task switching, pointer actions or system changes.");
            Program.NativePassed = true;
        }
    }
}
