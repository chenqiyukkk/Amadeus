using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        async Task MoveWithinPage(string expression, bool click=false)
        {
            if (!Program.WallCheck || !previewWall || !Program.Verify || SystemInformation.VirtualScreen.IntersectsWith(Bounds))
                throw new InvalidOperationException();
            var core=Player.Core;
            string p=await core.ExecuteScriptAsync("JSON.stringify("+expression+")");
            string args=new JavaScriptSerializer().Deserialize<string>(p);
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent","{\"type\":\"mouseMoved\","+args.Substring(1));
            if(!click) return;
            foreach (string kind in new[]{"mousePressed","mouseReleased"})
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent","{\"type\":\""+kind+
                    "\",\"button\":\"left\",\"clickCount\":1,"+args.Substring(1));
        }

        async Task VerifyOrbit(Size size)
        {
            int replies=conversation.Responses;
            var core=Player.Core;
            const string items="document.querySelector('#amadeus-orbit').shadowRoot.querySelectorAll('button.item')";
            const string point="(()=>{const r="+items+"[0].querySelector('img').getBoundingClientRect();return {x:r.x+r.width/2,y:r.y+r.height/2}})()";
            const string empty="({x:innerWidth*.02,y:innerHeight*.02})";
            Check.Require(!ringShown && testOpens==0,"No requests when virtual icons are off");
            await MoveWithinPage("({x:innerWidth*.50,y:innerHeight*.35})");
            await WaitForMotion("s.pointerTarget==='actor' && s.hover==='true' && +s.pointerSamples>0","Local cursor over figure enters 2D gaze");
            Check.Require(await core.ExecuteScriptAsync("getComputedStyle(document.querySelector('main')).cursor.includes('data:image/svg+xml')")=="true",
                "Application-only SVG cursor over actor");
            await MoveWithinPage(empty);
            await WaitForMotion("s.pointerTarget==='none' && s.hover==='false'","Avatar leaves hover when pointer leaves");
            ToggleOrbit();
            await WaitForMotion("window.AmadeusOrbit?.status()?.visible>=4","Synthetic orbit visible on both sides");
            var staleSession=testSession;
            ToggleScenePause();
            Check.Require(!ringShown && testSession==null && Player.Paused, "Pause revokes visible icon session");
            await Task.Delay(340);
            ToggleScenePause();
            await WaitForMotion("window.AmadeusOrbit?.status()?.visible>=4","Orbit reappears on resume");
            Check.Require(ringShown && testSession!=null && testSession!=staleSession, "New session after resume");
            OnOrbitRequest(Player,Player.Url,"orbit."+staleSession+"."+ringItems[0].id);
            Check.Require(testOpens==0, "Stale icon message cannot request an open after resume");
            await Task.Delay(350);
            Check.Write("Orbit " + await WallpaperScaler.Verify(Player,size,Path.Combine(Program.Output,"orbit-4k.png")));
            await core.ExecuteScriptAsync(items+"[0].click()");
            await Task.Delay(120);
            Check.Require(testOpens==0,"Untrusted click rejected");
            // Only WebView's internal focus flag changes, never the OS foreground window.
            await core.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled","{\"enabled\":true}");
            {
                await MoveWithinPage(point);
                await WaitForMotion("s.hover==='true'&&document.querySelector('#amadeus-orbit').dataset.looking==='true'",
                    "Icon dwell sends normalized gaze only");
                Check.Require(testOpens==0 && !prompt.Visible && !actionOpen && conversation.Responses==replies,
                    "Hover did not request an open, prompt, service or file action");
                await Task.Delay(250);
                Check.Write("Gaze " + await WallpaperScaler.Verify(Player,size,Path.Combine(Program.Output,"orbit-gaze-4k.png")));
                await MoveWithinPage(point,true);
                await Until(()=>testOpens>0,2700);
                Check.Require(testOpens==1 && testIcon==ringItems[0].id && !prompt.Visible && orbitCatalog==null,
                    "Only the exact selected synthetic id reached the inert test sink");
                await MoveWithinPage(empty);
            }
            await core.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled","{\"enabled\":false}");
            ToggleOrbit();
            await WaitForMotion("!window.AmadeusOrbit.status()&&!document.querySelector('#amadeus-orbit')&&s.hover==='false'",
                "Original click area and pointer restored after disabling orbit");
            Check.Require(testOpens==1 && !actionOpen && !prompt.Visible && conversation.Responses==replies,
                "No launch or real desktop access in verification mode");
        }
    }
}
