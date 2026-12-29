using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        static readonly Rectangle GameScreen = new Rectangle(-3840,0,3840,2160);
        static readonly Rectangle GameWork = new Rectangle(-3840,0,3840,2072);
        static readonly Rectangle OtherScreen = new Rectangle(0,0,3200,2000);
        static readonly Rectangle OtherWork = new Rectangle(0,0,3200,1904);

        void SimulateScreen(bool game, bool focusOther=false, bool maximized=false)
        {
            if(!Program.PauseCheck || !Program.Verify || !previewWall || surface!=null)
                throw new InvalidOperationException();
            var a = new ScreenCoverage.Sample(game ? (maximized?GameWork:GameScreen) : Rectangle.Empty,maximized);
            var b = new ScreenCoverage.Sample(OtherWork,true);
            var sample = focusOther ? new[]{b,a} : new[]{a,b};
            covered=ScreenCoverage.Evaluate(GameScreen,GameWork,Rectangle.Empty,sample);
            if (!ScreenCoverage.Evaluate(OtherScreen,OtherWork,Rectangle.Empty,sample))
                throw new InvalidOperationException("Other maximized screen resumed");
            RefreshState();
        }

        async Task VerifyPauseRun()
        {
            Check.Require(Program.PauseCheck && Program.Verify && previewWall && Player.Animated2D &&
                !ShowInTaskbar && LocalAlive && !backend.Memory && !access.HotKeyAvailable &&
                !SystemInformation.VirtualScreen.IntersectsWith(Bounds),"Hidden preview, no global controls, desktop or sound device");
            ScreenCoverage.SelfTest();
            var bundle = new FileInfo(Path.Combine(Program.Root,@"avatar\kurisu2d\bundle.js"));
            Check.Write("Bundle="+bundle.Length+" modified="+bundle.LastWriteTime.ToString("s")+
                " WebView="+Browser.BrowserVersionString+" buffered="+DoubleBuffered+" baseline="+Program.Baseline);
            if (ringShown) ToggleOrbit();
            MaximumSize = new Size(5920,3600);
            Location = new Point(SystemInformation.VirtualScreen.Left-6800,0);
            ClientSize = new Size(3840,2160);
            await Task.Delay(550);
            Arrange();
            var core=Player.Core;
            Check.Require(!SystemInformation.VirtualScreen.IntersectsWith(Bounds),"4K offscreen only");
            Check.Write("4K "+await WallpaperScaler.Verify(Player,ClientSize));
            // Record frame counters at transitions, without executing JS or
            // capturing the view while WebView2 is actually suspended.
            await core.ExecuteScriptAsync(@"Object.defineProperty(window,'checkFrames',{get:()=>+document.body.dataset.frames});
                window.pauses=[];window.voices=0;
                addEventListener('amadeus:fps',e=>pauses.push([e.detail.fps,checkFrames,Math.round(performance.now())]));
                addEventListener('amadeus:state',e=>{if(e.detail.state==='speaking')voices++});");
            await Check.Measure(this,"idle-early",3500);
            await Check.Measure(this,"idle-warm",6200);
            var idle=await Check.Measure(this,"idle-steady",4100);
            Check.Require(idle>8 && idle<14,"4K idle target");
            SimulateScreen(true);
            await Until(()=>core.IsSuspended,3500);
            int generationAtPause=generation;
            for(int i=0;i<6;i++){
                SimulateScreen(true,i%2==0,i>2);
                access.InvokeForTest();
                if(!covered||!Player.Paused||Player.Rate!=0||Player.View.Visible||!core.IsSuspended||
                    generationAtPause!=generation||prompt!=null&&prompt.Visible)
                    throw new InvalidOperationException("Focus incorrectly resumed a covered monitor");
                await Task.Delay(240);
            }
            Check.Require(true,"Game then maximized on A, repeated focus swap with B keeps A suspended and summon blocked");
            await Check.Measure(this,"occluded",2200);
            ToggleScenePause();
            SimulateScreen(false,true);
            Check.Require(!covered && manual && Player.Paused && core.IsSuspended,"Manual pause survives uncover on A");
            ToggleScenePause();
            await WaitForMotion("pauses.length>=2 && checkFrames>pauses[1][1]+2","Real frame counter advances after uncover");
            Check.Write("Rates, completed frames, page ms "+await core.ExecuteScriptAsync("pauses"));
            Check.Require(await core.ExecuteScriptAsync("pauses.length===2&&pauses[0][0]===0&&pauses[1][0]===12&&pauses[0][1]===pauses[1][1]")=="true",
                "Zero completed renders between pause and resume");
            var resumed=await Check.Measure(this,"resumed",4100);
            Check.Require(resumed>8 && resumed<14 && !core.IsSuspended && Player.View.Visible,"Restored steady idle without rate burst");
            Check.Write("Restored "+await WallpaperScaler.Verify(Player,ClientSize));
            access.InvokeForTest();
            Check.Require(prompt!=null && prompt.Visible && !prompt.ContainsFocus,"Isolated native prompt");
            prompt.Message.Text="测试草稿";
            SimulateScreen(true);
            Check.Require(!prompt.Visible && prompt.Message.TextLength==0 && !prompt.Message.CanUndo &&
                !prompt.ContainsFocus && current.state=="idle","Coverage dismisses native input and clears undo");
            SimulateScreen(false);
            await Task.Delay(380);
            await VerifyPromptEscape();
            int responses=conversation.Responses;
            TestPrompt("你好");
            await Until(()=>!busy&&current.state=="speaking");
            SimulateScreen(true);
            SimulateScreen(false);
            await Task.Delay(520);
            await WaitForMotion("s.state==='idle'&&s.action==='none'&&document.getElementById('caption').hidden","Muted greeting not replayed on rapid recovery");
            Check.Require(Caption.Text=="" && current.state=="idle" && !core.IsSuspended && conversation.Responses==responses+1,
                "No queued text or late suspension");
            silentVoiceTest=true;
            try
            {
                foreach(string locale in new[]{"ja-JP","zh-CN"})
                {
                    voiceLocale=locale;
                    TestPrompt(locale=="ja-JP"?"こんにちは":"你好");
                    await Until(()=>!busy,14000);
                    Check.Require(audioSource!=null && conversation.SpokenLanguage==locale && output==null,
                        locale+" cached waveform playing on isolated test clock");
                    await WaitForMotion("s.audioClock==='true' && s.state==='speaking'","Caption and mouth active");
                    var before=await core.ExecuteScriptAsync("voices");
                    SimulateScreen(true,true);
                    await Until(()=>core.IsSuspended,3500);
                    SimulateScreen(true,false);
                    Check.Require(audioSource==null && !simulatedPlayback.IsRunning && !mouthTick.Enabled && current.state=="idle",
                        "Automatic coverage drops playback, no focus-triggered restart");
                    SimulateScreen(false,true);
                    await Task.Delay(590);
                    await WaitForMotion("s.state==='idle' && s.audioClock==='false' && !s.audioOpening && document.getElementById('caption').hidden && !document.getElementById('caption').dataset.ja",
                        "Resume clears both subtitles and mouth");
                    Check.Require(before==await core.ExecuteScriptAsync("voices") && audioSource==null && output==null,
                        locale+" no duplicate greeting on uncover");
                }
                TestPrompt("你好");
                int pending=generation;
                SimulateScreen(true);
                SimulateScreen(false);
                await Until(()=>!busy && !interrupting && turn==null);
                await Task.Delay(660);
                Check.Require(pending!=generation && audioSource==null && current.state=="idle" && !core.IsSuspended,
                    "Interrupted pending request cannot speak after uncover");
                await releasing;
                var gate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                releasing=gate.Task;
                try
                {
                    TestPrompt("こんにちは");
                    await Until(()=>preparingVoice!=null,7500);
                    await ReturnToWindow("测试切页");
                }
                finally {gate.TrySetResult(true);}
                await Until(()=>turn==null && preparingVoice==null && !busy);
                Check.Require(!Scene && audioSource==null && current.state=="idle" && Caption.Text=="测试切页",
                    "Late synthesis discarded on page replacement");
            }
            finally {silentVoiceTest=false;StopVoice(true);}
            Check.Write("PASS all");
            Check.Passed=true;
        }
    }
}
