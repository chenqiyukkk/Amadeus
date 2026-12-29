using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        // Hide chrome only for separate artwork/silhouette checks. Every mac-*.png
        // uses the normal layer, including the native-size viewport and orbit.
        async Task ArtOnly(bool hide)
        {
            if (!Program.Verify || !Program.WallCheck || !Player.MacAvailable) return;
            await Player.Core.ExecuteScriptAsync("document.querySelector('#amadeus-mac').style."+
                (hide?"setProperty('display','none','important')":"removeProperty('display')"));
            await Task.Delay(135);
        }

        const string MacRoot="document.getElementById('amadeus-mac')";
        const string MacShadow=MacRoot+".shadowRoot";
        static string MacPoint(string selector)
        {
            return "(()=>{const r="+MacShadow+".querySelector('"+selector+"').getBoundingClientRect();"+
                "return {x:r.left+r.width/2,y:r.top+r.height/2}})()";
        }

        async Task MenuImage(string state, string name)
        {
            await WaitForMotion(MacRoot+".dataset.state==='"+state+"'","Menu "+state);
            await Task.Delay(320);
            Check.Write(name+" "+await WallpaperScaler.Verify(Player,ClientSize,Path.Combine(Program.Output,name+".png")));
        }

        async Task VerifyMenu()
        {
            if (!Program.WallCheck || !previewWall || !Program.Verify || surface!=null ||
                SystemInformation.VirtualScreen.IntersectsWith(Bounds)) throw new InvalidOperationException();
            Check.Require(Player.MacAvailable && !ringShown && !actionOpen,"Local Mac controls loaded only in isolated preview");
            var core=Player.Core;
            int previousReplies=conversation.Responses;
            ToggleOrbit();
            await WaitForMotion("window.AmadeusOrbit?.status()?.visible>=4","Synthetic orbit with menu");
            Check.Require(await core.ExecuteScriptAsync(MacShadow+".querySelector('time').textContent.includes(':')")=="true",
                "Local right-hand clock");
            await MenuImage("close","mac-home-4k");
            await core.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled","{\"enabled\":true}");
            {
                await MoveWithinPage("({x:innerWidth*.5,y:innerHeight-3})");
                await MenuImage("dock","mac-dock-4k");
                await MoveWithinPage("({x:innerWidth*.08,y:innerHeight*.55})");
                await WaitForMotion(MacRoot+".dataset.state==='close'","Dock conceals on pointer leave");
                await MoveWithinPage(MacPoint("header [data-ui=finder]"),true);
                await MenuImage("finder","mac-finder-4k");
                await MoveWithinPage(MacPoint(".finder-panel [data-ui=search]"),true);
                await MenuImage("search","mac-search-4k");
                await core.ExecuteScriptAsync(MacShadow+".querySelector('.search-panel [data-post]').click()");
                await Task.Delay(160);
                Check.Require((prompt==null || !prompt.Visible) && current.state=="idle" &&
                    await core.ExecuteScriptAsync(MacRoot+".dataset.state==='search'")=="true",
                    "Scripted click cannot summon input");
                await MoveWithinPage(MacPoint(".search-panel [data-post]"),true);
                await Until(()=>prompt!=null && prompt.Visible);
                Check.Require(!prompt.ContainsFocus && !SystemInformation.VirtualScreen.IntersectsWith(prompt.Bounds) &&
                    await core.ExecuteScriptAsync(MacRoot+".dataset.state==='close'")=="true","Search opens existing native prompt only");
                prompt.Message.Text="临时草稿";
                Check.Require(prompt.SimulateEscape() && !prompt.Visible && current.state=="idle","Native Escape returns to preview");
                await MoveWithinPage(MacPoint("header [data-tab=views]"),true);
                await WaitForMotion(MacRoot+".dataset.state==='finder'","Open pose choices");
                await Task.Delay(300);
                await MoveWithinPage(MacPoint(".content [data-post=\"mac.folded\"]"),true);
                await WaitForMotion("s.art==='folded'","Native menu switches to folded");
                await MenuImage("close","mac-folded-4k");
                access.SelectPortrait("full");
                await WaitForMotion("s.art==='full'","Full body restored after menu");
                await MoveWithinPage(MacPoint("header [data-ui=finder]"),true);
                await WaitForMotion(MacRoot+".dataset.state==='finder'","Reopen panel");
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent",
                    "{\"type\":\"keyDown\",\"key\":\"Escape\",\"code\":\"Escape\",\"windowsVirtualKeyCode\":27}");
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent",
                    "{\"type\":\"keyUp\",\"key\":\"Escape\",\"code\":\"Escape\",\"windowsVirtualKeyCode\":27}");
                await WaitForMotion(MacRoot+".dataset.state==='close'","Escape retracts Finder in renderer");
            }
            await core.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled","{\"enabled\":false}");
            ToggleOrbit();
            Check.Require(previewWall && !ringShown && testOpens==0 && conversation.Responses==previousReplies &&
                !actionOpen && journal==null && !busy,"Menu tests issued no file, launch or chat requests");
        }

        async Task RecordMenu()
        {
            if (!Program.WallCheck || !Program.Record || !Player.MacAvailable || !previewWall ||
                surface!=null || SystemInformation.VirtualScreen.IntersectsWith(Bounds)) throw new InvalidOperationException();
            ClientSize = new Size(1600,900);
            Arrange();
            access.SelectPortrait("full");
            if (!ringShown) ToggleOrbit();
            await WaitForMotion("s.art==='full' && s.motion==='home' && window.AmadeusOrbit?.status()?.visible>=4",
                "Centered preview and synthetic orbit before menu capture");
            var frames=Directory.CreateDirectory(Path.Combine(Program.Data,"menu")).FullName;
            int step=0, replies=conversation.Responses, opens=testOpens;
            long ms=0;
            var core=Player.Core;
            await core.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled","{\"enabled\":true}");
            await Recording.Capture(this,frames,Check.Write,now=>ms=now,async before=>{
                if (step==0 && ms>800) {
                    await MoveWithinPage("({x:innerWidth*.5,y:innerHeight-3})"); step++;
                } else if (step==1 && ms>2120) {
                    await MoveWithinPage(MacPoint("nav [data-ui=finder]"),true); step++;
                } else if (step==2 && ms>3840) {
                    await MoveWithinPage(MacPoint(".finder-panel [data-ui=search]"),true); step++;
                } else if (step==3 && ms>5250) {
                    await MoveWithinPage(MacPoint(".search-panel [data-post]"),true); step++;
                } else if (step==4 && ms>5760 && prompt!=null && prompt.Visible) {
                    prompt.Message.Text="请举手";step++;
                } else if (step==5 && ms>6730) {
                    prompt.SubmitButton.PerformClick(); step++;
                } else if (step==6 && !busy && current.action=="raise_hand") {
                    await WaitForMotion("s.action==='raise_hand' && s.art==='full' && s.walk==='false'",
                        "Native prompt reached local chat and stationary raised-hand animation");
                    step++;
                }
            });
            await core.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled","{\"enabled\":false}");
            Check.Require(step==7 && conversation.Responses==replies+1 && !actionOpen && testOpens==opens,
                "Recorded Dock, Finder, quick question and loopback reply without an additional icon click");
            if (ringShown) ToggleOrbit();
            await InterruptTurn();
        }
    }
}
