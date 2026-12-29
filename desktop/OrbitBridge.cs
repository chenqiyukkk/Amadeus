using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Amadeus.Orbit;

namespace Amadeus
{
    internal sealed partial class Stage
    {
        internal event Action<Stage, string, string> OrbitRequest;
        static string OrbitScript()
        {
            string dir=Path.Combine(Program.Root,"desktop-orbit");
            string[] names={"pointers.js","layout.js","orbit.css","orbit.js"};
            if (names.Any(n=>!File.Exists(Path.Combine(dir,n)))) return "";
            // Keep the page selector away from the actor's feet and the Dock.
            string css=new JavaScriptSerializer().Serialize(File.ReadAllText(Path.Combine(dir,names[2]))+
                "\n@media(min-width:620px){.pager{left:auto;right:18px;bottom:14px;transform:scale(var(--pager-scale,1));transform-origin:bottom right}}");
            return "window.OrbitStyles="+css+";\n"+String.Join("\n;\n",new[]{0,1,3}.Select(i=>
                File.ReadAllText(Path.Combine(dir,names[i]))))+"\n;\n";
        }

        internal bool PostOrbit(string json)
        {
            if (!Ready || disposed || !Wallpaper || Paused || Core.Source != Url ||
                !Url.EndsWith("preview=1", StringComparison.Ordinal)) return false;
            Core.PostWebMessageAsJson(json);
            return true;
        }

        // Stage.WebMessageReceived has already required e.Source == Url and
        // Core.Source == Url. OrbitHost receives that exact sender and the full
        // unquoted message, never an ID reconstructed into a fresh session.
        void ReceiveOrbit(string message)
        {
            if (OrbitRequest == null || String.IsNullOrEmpty(message) || message.Length > 90 ||
                !message.StartsWith("\"orbit.", StringComparison.Ordinal) ||
                !message.EndsWith("\"", StringComparison.Ordinal)) return;
            OrbitRequest(this, Url, message.Substring(1, message.Length - 2));
        }
    }

    internal sealed partial class ControlWindow
    {
        Stage orbitPage;
        OrbitHost orbitCatalog;
        string[] orbitIds;
        bool ringShown, orbitWanted, orbitSuspended;
        long orbitRevision;

        // Verification never constructs an OrbitHost. Its offscreen viewport
        // and synthetic IDs have no relationship to the current user's desktop.
        OrbitItem[] ringItems;
        string testIcon, testSession;
        int testOpens;

        static OrbitItem[] DemoIcons()
        {
            if (!Program.WallCheck || !Program.Verify) throw new InvalidOperationException();
            var path = Path.Combine(Program.Root, @"desktop-orbit\native\out\icons.json");
            var items = new JavaScriptSerializer().Deserialize<Dictionary<string,string>[]>(File.ReadAllText(path));
            return items.Select(i => new OrbitItem(i["id"], i["name"], i["kind"], i["icon"])).ToArray();
        }

        bool ShowTestOrbit()
        {
            if (!Program.Verify || !Program.WallCheck || orbitCatalog != null || ringItems == null) return false;
            testSession = Guid.NewGuid().ToString("N");
            var wire = new JavaScriptSerializer { MaxJsonLength = 14000000, RecursionLimit = 6 };
            return orbitPage.PostOrbit(wire.Serialize(new {
                type = "orbit", enabled = true, session = testSession, items = ringItems,
                mode = "arcs", insets = new { bottom = 18 }
            }));
        }

        void StartOrbit()
        {
            if (!Program.Local || closed || !previewWall || Player == null || !Player.Ready || !Player.OrbitAvailable ||
                !Player.Wallpaper || surface != null || (Program.Verify && !Program.WallCheck)) return;
            if (orbitPage != null) StopOrbit();
            orbitPage = Player;
            orbitPage.OrbitRequest += OnOrbitRequest;
            try
            {
                if (Program.Verify) ringItems = DemoIcons();
                else
                {
                    orbitCatalog = new OrbitHost(orbitPage.Url);
                    orbitIds = orbitCatalog.Choose(false).Where(i => i.kind == "system").Select(i => i.id).ToArray();
                }
                orbitWanted = true;
                ShowOrbit();
            }
            catch (Exception) { StopOrbit(); }
        }

        void HideOrbit()
        {
            ++orbitRevision;
            ringShown = false;
            testSession = null;
            try
            {
                // Revoke grants even when the page is already suspended or gone.
                string off = Program.Verify ? "{\"type\":\"orbit\",\"enabled\":false}" :
                    orbitCatalog == null ? null : orbitCatalog.Hide();
                if (orbitPage != null && off != null) orbitPage.PostOrbit(off);
            }
            catch (Exception) { if (!closed && orbitPage == Player) failed = true; }
        }

        void ShowOrbit()
        {
            if (!orbitWanted || orbitSuspended || closed || failed || !previewWall || surface != null ||
                orbitPage == null || orbitPage != Player || !orbitPage.Ready || orbitPage.Paused) return;
            ++orbitRevision;
            ringShown = false;
            try
            {
                if (Program.Verify) ringShown = ShowTestOrbit();
                else if (orbitCatalog != null && orbitIds != null)
                {
                    orbitBounds = MeasureOrbit(orbitPage);
                    // The old session has already been revoked. Keep the user's
                    // selection while the window has no on-screen work area.
                    if (!orbitBounds.InWorkArea) return;
                    string json = orbitBounds.Present(orbitCatalog, orbitIds);
                    ringShown = orbitPage.PostOrbit(json) && orbitCatalog.Enabled;
                    if (!String.IsNullOrEmpty(orbitCatalog.Warning)) OrbitNote(orbitPage, orbitCatalog.Warning);
                }
            }
            catch (Exception) { ringShown = false; }
            if (!ringShown)
            {
                orbitWanted = false;
                HideOrbit();
            }
        }

        void ToggleOrbit()
        {
            if (switching || closed || !previewWall || orbitPage == null || orbitPage != Player ||
                orbitSuspended || orbitReviewing || manual || covered || Player.Paused) return;
            if (ringShown) { orbitWanted = false; HideOrbit(); return; }
            if (!Program.Verify && (orbitIds == null || orbitIds.Length == 0)) { ChooseOrbitItems(); return; }
            orbitWanted = true;
            ShowOrbit();
        }

        // Call before Player.Update(...,true) and after Player.Update(...,false).
        // Repeated calls are safe; only a change of state or viewport refreshes.
        internal void SuspendOrbit(bool paused)
        {
            if (orbitPage == null || orbitPage != Player || !previewWall || closed) return;
            if (paused)
            {
                if (!orbitSuspended) { orbitSuspended = true; HideOrbit(); }
                return;
            }
            if (Player.Paused || manual || covered || switching || failed) return;
            if (orbitSuspended)
            {
                orbitSuspended = false;
                if (orbitWanted) ShowOrbit();
            }
            else if (!Program.Verify && ringShown && !orbitReviewing && !orbitBounds.Equals(MeasureOrbit(Player)))
            {
                HideOrbit();
                ShowOrbit();
            }
            else if (!Program.Verify && orbitWanted && !ringShown && !orbitReviewing &&
                !orbitBounds.InWorkArea && MeasureOrbit(Player).InWorkArea)
            {
                ShowOrbit();
            }
        }

        void StopOrbit()
        {
            if (orbitPage != null) orbitPage.OrbitRequest -= OnOrbitRequest;
            orbitWanted = false;
            HideOrbit();
            orbitPage = null;
            orbitSuspended = false;
            ringItems = null;
            orbitIds = null;
            if (orbitCatalog != null) { orbitCatalog.Dispose(); orbitCatalog = null; }
        }

        void OnOrbitRequest(Stage page, string sender, string message)
        {
            if (closed || !previewWall || !ringShown || page != Player || page != orbitPage || surface != null ||
                switching || manual || covered || orbitSuspended || page.Paused || !page.Ready) return;
            if (!Program.Verify) { ReviewOrbit(page, sender, message); return; }
            if (!Program.WallCheck || orbitCatalog != null || ringItems == null || testSession == null) return;
            string prefix = "orbit." + testSession + ".";
            if (!message.StartsWith(prefix, StringComparison.Ordinal)) return;
            string id = message.Substring(prefix.Length);
            if (id == "exit" || id == "error") { orbitWanted = false; HideOrbit(); return; }
            if (busy || actionOpen || (prompt != null && prompt.Visible) || !ringItems.Any(i => i.id == id)) return;
            testIcon = id;
            testOpens++;
        }
    }
}
