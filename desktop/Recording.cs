using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal static class Recording
    {
        const int Duration = 10000;

        sealed class Turn
        {
            internal readonly int Start;
            internal readonly string Text, Action;
            internal int Typed, Waiting, Reply;
            internal bool Sent, Confirmed;

            internal Turn(int start, string text, string action)
            {
                Start = start;
                Text = text;
                Action = action;
            }

            internal void Advance(ControlWindow ui, long elapsed)
            {
                long age = elapsed - Start;
                if (Sent || age < 0) return;
                Require(!ui.busy, "Previous request did not finish");
                int count = age < 155 ? 1 : age < 310 ? 2 : Text.Length;
                string next = Text.Substring(0, count);
                if (ui.Input.Text != next) ui.Input.Text = next;
                if (age < 685 || Typed == 0) return;
                Require(ui.Send.Enabled, "Send button disabled");
                ui.Send.PerformClick();
                Require(ui.busy && ui.current.state == "thinking", "Expected an asynchronous chat request");
                Sent = true;
            }

            // Count only frames whose controls stayed in one state throughout Capture.
            internal async Task Observe(ControlWindow ui, State before)
            {
                if (before != ui.current) return;
                if (!Sent)
                {
                    if (ui.Input.Text == Text && before.state == "listening") Typed++;
                    return;
                }
                if (ui.busy)
                {
                    if (before.state == "thinking" && !String.IsNullOrEmpty(ui.Caption.Text)) Waiting++;
                    return;
                }
                Require(before.state == "speaking" && before.action == Action &&
                    !String.IsNullOrWhiteSpace(before.text) && ui.Caption.Text == before.text,
                    "Unexpected service reply, caption or fallback for " + Action);
                Reply++;
                if (!Confirmed)
                {
                    // Read the page's own state. Never inject a gesture or replace its clock.
                    string check = "document.body.dataset.ready==='true' && document.body.dataset.state==='speaking'" +
                        " && document.body.dataset.action==='" + Action + "'";
                    Confirmed = await ui.Player.Core.ExecuteScriptAsync(check) == "true";
                }
            }

            internal void Verify(Action<string> log)
            {
                log(String.Format(CultureInfo.InvariantCulture,
                    "Recording {0} input={1} thinking={2} speaking={3} page={4}",
                    Action, Typed, Waiting, Reply, Confirmed));
                Require(Confirmed && Typed >= 1 && Waiting >= 1 && Reply >= 8,
                    "Missing input, wait, gesture or response frames for " + Action);
            }
        }

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        internal static async Task Run(ControlWindow ui, string directory, Action<string> log)
        {
            var turns = new[] {
                new Turn(320, "请挥手", "wave"),
                new Turn(3610, "请举手", "raise_hand"),
                new Turn(7100, "请点头", "nod")
            };
            int index = -1;
            await Capture(ui, directory, log, now => {
                if (index + 1 < turns.Length && now >= turns[index + 1].Start)
                {
                    if (index >= 0) turns[index].Verify(log);
                    index++;
                }
                if (index >= 0) turns[index].Advance(ui, now);
            }, async before => { if (index >= 0) await turns[index].Observe(ui, before); });
            Require(index == turns.Length - 1, "Incomplete recording");
            turns[index].Verify(log);
        }

        internal static async Task Capture(ControlWindow ui, string directory, Action<string> log,
            Action<long> advance, Func<State, Task> observe)
        {
            Require(Program.Verify && !ui.ShowInTaskbar && !ui.busy && ui.Input.TextLength == 0 &&
                !Screen.AllScreens.Any(screen => screen.Bounds.IntersectsWith(ui.Bounds)),
                "Recording requires an isolated offscreen test window");
            Require(ui.Player.Ready && !ui.Player.Paused && !ui.Player.Placeholder, "Avatar is not ready");
            Require(!Directory.EnumerateFileSystemEntries(directory).Any(), "Frame directory is not empty");

            var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
            int frames = 0;
            long previous = 0, maxGap = 0;
            using (var quality = new EncoderParameters(1))
            {
                quality.Param[0] = new EncoderParameter(Encoder.Quality, 93L);
                var timer = Stopwatch.StartNew();
                while (timer.ElapsedMilliseconds < Duration)
                {
                    long now = timer.ElapsedMilliseconds;
                    advance(now);
                    State before = ui.current;
                    long stamp = frames == 0 ? 0 : timer.ElapsedMilliseconds;
                    if (stamp >= Duration) break;
                    string path = Path.Combine(directory, "frame-" + stamp.ToString("D6", CultureInfo.InvariantCulture) + ".jpg");
                    if (ui.CanCaptureSceneDirectly)
                    {
                        // WebView already produces a complete JPEG. Avoid decoding, drawing
                        // and re-encoding it when there are no native prompt controls.
                        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                            await ui.Player.Core.CapturePreviewAsync(
                                Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Jpeg, stream);
                    }
                    else
                    {
                        using (Bitmap bitmap = await Check.Capture(ui, "record"))
                        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                            bitmap.Save(stream, codec, quality);
                    }
                    await observe(before);
                    maxGap = Math.Max(maxGap, stamp - previous);
                    previous = stamp;
                    frames++;
                    // Schedule against real time. A slow capture drops a sample, never a turn.
                    long next = Math.Min(Duration, (stamp * 30 / 1000 + 1) * 1000 / 30 + 1);
                    int wait = (int)(next - timer.ElapsedMilliseconds);
                    if (wait > 0) await Task.Delay(wait);
                }
            }
            maxGap = Math.Max(maxGap, Duration - previous);
            log("Recording frames=" + frames + " lastMs=" + previous + " maxGapMs=" + maxGap);
            Require(frames >= 80 && maxGap <= 450, "Too few frames or a long capture stall");
        }
    }

    internal sealed partial class ControlWindow
    {
        internal bool CanCaptureSceneDirectly
        {
            get { return Program.Verify && Program.WallCheck && previewWall &&
                (prompt==null || !prompt.Visible) && Player.View.ClientSize==ClientSize; }
        }
    }
}
