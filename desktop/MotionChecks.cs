using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        async Task VerifyMotionRun()
        {
            Check.Require(Program.MotionCheck && Program.Verify && previewWall && Player.Animated2D &&
                !ShowInTaskbar && LocalAlive && !backend.Memory && !access.HotKeyAvailable &&
                !SystemInformation.VirtualScreen.IntersectsWith(Bounds),"Offscreen 2D WebView2 "+Browser.BrowserVersionString);
            if (ringShown) ToggleOrbit();
            MaximumSize = new Size(5920,3600);
            Location = new Point(SystemInformation.VirtualScreen.Left-6800,0);
            ClientSize = new Size(3840,2160);
            await Task.Delay(550);
            Arrange();
            var core=Player.Core;
            var bundle = new FileInfo(Path.Combine(Program.Root,@"avatar\kurisu2d\bundle.js"));
            Check.Write("Loaded avatar bundle candidate bytes="+bundle.Length+" modified="+bundle.LastWriteTime.ToString("s"));
            // build.cjs concatenates the motion source verbatim. Reject a stale
            // walking build before issuing even the first animation command.
            var motion=File.ReadAllText(Path.Combine(bundle.DirectoryName,"motion.js"));
            Check.Require(!String.IsNullOrWhiteSpace(motion) && !motion.Contains("'approach'") &&
                !motion.Contains("'returning'") && File.ReadAllText(bundle.FullName).Contains(motion),
                "Current centered motion source in bundle, no legacy walking sequence");
            Check.Require(!SystemInformation.VirtualScreen.IntersectsWith(Bounds),"No onscreen display capture");
            Check.Write("4K "+await WallpaperScaler.Verify(Player,ClientSize));
            var script=File.ReadAllText(Path.Combine(Program.Home,@"wallpaper\motion-check.js"));
            Check.Require(await core.ExecuteScriptAsync(script)=="true","Observe completed 2D frames");
            await Check.Measure(this,"4k-idle",2500);
            foreach(bool recording in new[]{false,true}) {
                string title=recording?"captured":"unrecorded";
                Check.Require(await core.ExecuteScriptAsync("measure4k("+(recording?"true":"false")+")")=="true","Start "+title);
                // Start the hardware/software encoder while the scene is idle.
                // The extra lead-in is excluded from the exported clip only.
                await Task.Delay(recording?3120:120);
                idleAt=0;
                // The real idle gesture requests the 30 Hz moving rate from
                // bridge.js without invoking speech, captions or mouth shapes.
                current=new State("idle","raise_hand","");
                RefreshState();
                // Process figures include the short idle gap. Per-action rates
                // use the renderer's actual consecutive completed draw times.
                var resources=Check.Measure(this,"4k-"+title,4700);
                await Task.Delay(2800);
                current=new State("idle");
                RefreshState();
                await Task.Delay(400);
                Check.Require(Player.Motion("collect"),"Native stationary pickup");
                await WaitForMotion("window.trace4k.collected","Reached, stowed and settled in place",6000);
                await Task.Delay(1870);
                current=new State("idle","wave","");
                RefreshState();
                await Task.Delay(2440);
                current=new State("idle");
                RefreshState();
                await resources;
                await WaitForMotion("window.trace4k.done","Complete "+title,18000);
                var result=await core.ExecuteScriptAsync("trace4k.result||trace4k.error");
                Check.Write("4k-"+title+" "+result);
                File.WriteAllText(Path.Combine(Program.Output,"motion-4k-"+title+".json"),
                    await core.ExecuteScriptAsync("({result:trace4k.result,frames:trace4k.samples})"));
                Check.Require(await core.ExecuteScriptAsync(@"((r)=>!!(r && !trace4k.error && !window.__amadeusStageFault &&
                    r.centered && r.frontOnly && r.noWalking && r.continuous && r.finished &&
                    r.tookItem && r.stowed && r.sequence.join(',')==='raise_hand,reach,store,wave' &&
                    ['raise_hand','collect','reach','store','wave'].every(k=>{
                        const group=r.metrics[k];
                        return group.frames>=3 && group.intervals===group.frames-1 &&
                            group.fps>0 && group.p95Ms>0 && group.maxMs>=group.p95Ms;
                    })))(trace4k.result)")=="true",
                    "All draws centered and front-facing, raise, stationary pickup, stow, wave and idle");
                if(recording) {
                    int n=int.Parse(await core.ExecuteScriptAsync("trace4k.bytes.length"));
                    Check.Require(n>0 && n<67108864 && n%4==0,"Silent local canvas movie");
                    Directory.CreateDirectory(Program.Data);
                    using(var file=new FileStream(Path.Combine(Program.Data,"motion.webm"),FileMode.CreateNew,FileAccess.Write)) {
                        for(int from=0;from<n;from+=262144) {
                            var part=await core.ExecuteScriptAsync("trace4k.bytes.slice("+from+","+(from+262144)+")");
                            byte[] bytes=Convert.FromBase64String(new JavaScriptSerializer().Deserialize<string>(part));
                            file.Write(bytes,0,bytes.Length);
                        }
                    }
                }
                await core.ExecuteScriptAsync("delete window.trace4k");
            }
            ToggleScenePause();
            await Check.Measure(this,"4k-paused",1500);
            ToggleScenePause();
            await Task.Delay(300);
            Check.Require(!Player.Paused && !core.IsSuspended && conversation.Responses==0 && !actionOpen,
                "Resume, no file or conversation requests");
            Check.Write("PASS all");
            Check.Passed=true;
        }
    }
}
