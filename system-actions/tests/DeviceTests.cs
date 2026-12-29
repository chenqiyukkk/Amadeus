using System;

namespace Amadeus.Actions
{
    internal static class DeviceTests
    {
        internal static void Run(Action<bool, string> check)
        {
            const string volume = "{\"action\":\"audio.volume\",\"percent\":100}";
            const string mute = "{\"action\":\"audio.mute\",\"muted\":true}";
            const string panel = "{\"action\":\"brightness.set\",\"percent\":0}";
            const string play = "{\"action\":\"media.control\",\"command\":\"play\"}";
            const string pause = "{\"action\":\"media.control\",\"command\":\"pause\"}";
            const string next = "{\"action\":\"media.control\",\"command\":\"next\"}";
            const string previous = "{\"action\":\"media.control\",\"command\":\"previous\"}";
            var s = new DeviceActions.Snapshot
            {
                Volume = 45, Muted = false, Panels = new[] { 80 }, Levels = new byte[] { 0, 40, 80, 100 },
                Playback = "paused", Controls = new[] { "play", "pause", "next", "previous" }
            };

            using (var e = new Engine(new DeviceActions(s, false)))
            {
                foreach (string name in new[] { "audio", "brightness", "media" })
                {
                    var status = e.Submit("{\"action\":\"" + name + ".status\"}");
                    check(status.Status == "read" && status.ToJson().Contains("\"simulated\":true"),
                        "Fixture status marked simulated for " + name);
                }
                foreach (string action in new[] { volume, mute, panel, play, next, previous })
                {
                    var preview = e.Submit(action);
                    check(preview.Status == "preview" && preview.Commit == null &&
                          e.Confirm(preview).Status != "done", "Device preview cannot commit " + preview.Action);
                }
                check(s.Volume == 45 && !s.Muted && s.Panels[0] == 80 && s.Playback == "paused" && s.SampleIndex == 0,
                    "Preview preserves all device fixtures");
            }
            using (var e = new Engine(new DeviceActions(s, true)))
            {
                foreach (string invalid in new[] { volume.Replace("100", "-1"), volume.Replace("100", "101"),
                    volume.Replace("100", "\"50\""), panel.Replace(":0", ":0.1"), mute.Replace("true", "1"),
                    next.Replace("next", "toggle"), next.Replace("next", "next;shutdown"),
                    play.Replace("}", ",\"confirm\":true}") })
                    check(e.Submit(invalid).Status == "refused", "Device schema rejects malformed control");
                check(e.Submit(pause).Status == "noop", "Pause already satisfied");
                var change = e.Submit(volume);
                check(change.Status == "confirm" && s.Volume == 45, "Fixture volume waits for confirmation");
                s.Volume = 46;
                check(e.Confirm(change).Status == "failed" && s.Volume == 46, "Stale audio plan rejected");
                check(e.Confirm(e.Submit(mute)).Status == "done" && s.Muted && s.Volume == 46, "Mute fixture only");
                check(e.Confirm(e.Submit(volume)).Status == "done" && s.Volume == 100 && s.Muted,
                    "Fixture volume preserves mute");
                check(e.Submit(volume).Status == "noop" && e.Submit(mute).Status == "noop", "Audio no-op");
                check(e.Confirm(e.Submit(mute.Replace("true", "false"))).Status == "done" && !s.Muted, "Unmute fixture");
                check(e.Submit(panel.Replace(":0", ":23")).Status == "clarify", "Unsupported brightness step");
                var dim = e.Submit(panel);
                s.Panels = new[] { 80, 40 };
                check(e.Confirm(dim).Status == "failed" && e.Submit(panel).Status == "clarify", "Ambiguous screens");
                s.Panels = new int[0];
                check(e.Submit(panel).Status == "failed", "No WMI brightness");
                s.Panels = new[] { 80 };
                check(e.Confirm(e.Submit(panel)).Status == "done" && s.Panels[0] == 0 &&
                      e.Submit(panel).Status == "noop", "Fixture brightness zero");
                check(e.Confirm(e.Submit(play)).Status == "done" && s.Playback == "playing", "Play fixture");
                check(e.Confirm(e.Submit(pause)).Status == "done" && s.Playback == "paused", "Pause fixture");
                var skip = e.Submit(next);
                check(e.Confirm(skip).Status == "done" && e.Confirm(skip).Status != "done" &&
                      s.SampleIndex == 1, "Next once on fixture");
                check(e.Confirm(e.Submit(previous)).Status == "done" && s.SampleIndex == 0, "Previous on fixture");
                var stale = e.Submit(next);
                s.Controls = new string[0];
                check(e.Confirm(stale).Status == "failed" && e.Submit(next).Status == "failed" &&
                      s.SampleIndex == 0, "Media control revoked");
                s.Playback = "none";
                check(e.Submit("{\"action\":\"media.status\"}").Status == "read" &&
                      e.Submit(play).Status == "failed", "No media session");
            }
        }
    }
}
