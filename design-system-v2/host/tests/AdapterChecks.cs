using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
#if ADAPTER_SAMPLES
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using Amadeus.ClearUI;
#endif

namespace Amadeus
{
    // This is the only executable entry point in verify.ps1. Never create a
    // ControlWindow, use the desktop renderer or contact a language service.
    internal static class AdapterChecks
    {
        static int count;
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wp, IntPtr lp);

        static void Check(bool valid, string label)
        {
            if (!valid) throw new InvalidOperationException(label);
            ++count;
        }

        static void Pump(int duration)
        {
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < duration) { Application.DoEvents(); Thread.Sleep(5); }
        }

        [STAThread]
        static int Main()
        {
            try {
                // NativeTest enforces the offscreen guard. Verify + WallCheck
                // selects ManualSpeech.Synthetic; it cannot open a microphone.
                Program.NativeTest = Program.Native = Program.Local = Program.Verify = Program.WallCheck = true;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Run();
#if ADAPTER_SAMPLES
                CaptureSamples();
#endif
                Console.WriteLine("PASS {0} adapter checks, synthetic speech and messages only.", count);
                return 0;
            } catch (Exception ex) {
                Console.Error.WriteLine("FAIL " + ex);
                return 1;
            }
        }

#if ADAPTER_SAMPLES
        static string Digest(byte[] bytes)
        {
            using (var hash = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "");
        }

        static void CaptureSamples()
        {
            string root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", ".."));
            string proof = Path.Combine(root, "proof");
            string manifest = File.ReadAllText(Path.Combine(root, "backdrop", "samples.txt"));
            string scriptHash = Digest(Encoding.UTF8.GetBytes(DesktopGlass.CheckCaptureScript));
            if (!manifest.Contains("capture verbatim JS SHA256 " + scriptHash))
                throw new InvalidDataException("Sampler changed. Regenerate the samples with backdrop/render.ps1 -SamplesOnly.");
            var report = new StringBuilder();
            report.AppendLine("AdapterChecks / actual NativeChat Form.DrawToBitmap / full production source set, test entry point");
            report.AppendLine("Compiled DesktopGlass.capture matches WebView2 JS SHA256 " + scriptHash);
            report.AppendLine("Test-only input at DesktopGlass PNG decode / physical client 3200x2000 / card 1992,430 876x824 / scale 2");
            report.AppendLine("Only host uses the current desktop background. Light and busy are isolated field comparisons.");
            var screen = new Rectangle(SystemInformation.VirtualScreen.Left - 4100, -380, 3200, 2000);
            var actor = new Rectangle(screen.Left + 1366, screen.Top + 137, 468, 1381);
            var anchor = new Rectangle(screen.Left + 1992, screen.Top + 430, 876, 824);
            var book = new ChatBook();
            for (int i = 0; i < Samples.Questions.Length; ++i) {
                book.Ask(Samples.Questions[i], "本机规则");
                book.Finish(Samples.Answers[i], "本机规则", Samples.Japanese[i]);
            }
            using (var card = new NativeChat(book, text => {}, () => {}, () => {}, () => {}, () => {})) {
                card.Reveal(screen, actor, 2, false, anchor, false);
                card.State("离线规则", "云端未启用", "静音", false, false, "");
                card.Back.PerformClick();
                card.Back.PerformClick();
                card.Draft.Text = "好，回来再聊。";
                var view = (ClearChat)card.Body.Parent;
                var original = card.Handle;
                Check(card.Index == 0 && card.Body.Text.Contains(Samples.Answers[0]) &&
                      card.Body.Text.Contains(Samples.Japanese[0]), "same bilingual sample");
                Check(!view.Surface.HasSource && card.Voice.Text == "中文录音5秒", "texture-free start / ManualSpeech");
                report.AppendLine("Voice: real ManualSpeech button / default Mandarin 5s / no capture in sample renders");
                foreach (string id in new[] { "host", "light", "busy" }) {
                    string name = id + "-sample.png";
                    byte[] bytes = File.ReadAllBytes(Path.Combine(root, ".work", name));
                    string hash = Digest(bytes);
                    Check(Array.Exists(manifest.Split('\n'), line => line.StartsWith(name + " | ", StringComparison.Ordinal)
                        && line.TrimEnd().EndsWith(hash, StringComparison.Ordinal)), "sample hash " + id);
                    int previous = view.SceneBuilds;
                    DesktopGlass.InjectCheckSample(bytes, screen);
                    // This is the same notification used after ApplyLayout's sample.
                    card.Invalidate();
                    card.Refresh();
                    Check(DesktopGlass.Ready && DesktopGlass.ClearScene.Key == screen &&
                        DesktopGlass.ClearScene.Value.Size == new Size(640, 400), "decoded sample " + id);
                    Check(card.Visible && !card.ContainsFocus && !card.TopMost && card.Handle == original &&
                        card.Bounds == anchor && !SystemInformation.VirtualScreen.IntersectsWith(card.Bounds),
                        "offscreen card " + id);
                    Check(view.SceneBuilds == previous + 1 && view.Surface.HasSource && view.Surface.Card == anchor,
                          "revision update " + id);
                    card.Refresh();
                    Check(view.SceneBuilds == previous + 1, "cached repaint " + id);
                    string file = "adapter-" + id + ".png";
                    using (var image = new Bitmap(card.Width, card.Height, PixelFormat.Format32bppArgb)) {
                        card.DrawToBitmap(image, card.ClientRectangle);
                        Check(image.Size == anchor.Size && view.Surface.SampleCount > 0,
                              "real adapter paint " + id);
                        image.Save(Path.Combine(proof, file), ImageFormat.Png);
                    }
                    report.AppendLine(name + " SHA256 " + hash);
                    report.AppendLine(file + " / scene builds " + view.SceneBuilds + " / material " +
                        view.Surface.Style + " / sampled contrast floor " + view.LowestRatio.ToString("F2") +
                        " / SHA256 " + Digest(File.ReadAllBytes(Path.Combine(proof, file))));
                }
                DesktopGlass.Clear();
                card.Invalidate();
                card.Refresh();
                Check(!view.Surface.HasSource && card.Draft.Text == "好，回来再聊。", "fallback and draft preserved");
                card.Conceal();
            }
            report.AppendLine("PASS " + count + " adapter checks / no live desktop, microphone or service");
            File.WriteAllText(Path.Combine(proof, "adapter.txt"), report.ToString(), new UTF8Encoding(false));
            Console.Write(report);
        }
#endif

        static void Run()
        {
            var book = new ChatBook();
            int sends = 0, stops = 0, retries = 0, settings = 0, dismisses = 0;
            NativeChat card = null;
            using (card = new NativeChat(book, text => {
                ++sends;
                book.Ask(text, "离线规则");
                card.Latest();
                card.State("离线规则", "云端未启用", "静音", true, false, "");
            }, () => {
                ++stops;
                book.Finish("已取消本次等待。", "已取消");
                card.Latest();
                card.State("离线规则", "云端未启用", "静音", false, false, "");
            }, () => ++retries, () => ++settings, () => ++dismisses)) {
                var work = new Rectangle(SystemInformation.VirtualScreen.Left - 4200, -400, 3840, 2160);
                var actor = new Rectangle(work.Left + 1510, work.Top + 320, 710, 1400);
                var anchor = new Rectangle(work.Left + 2400, work.Top + 500, 876, 824);
                card.Reveal(work, actor, 2, false, anchor, false);
                card.State("离线规则", "云端未启用", "静音", false, false, "");
                IntPtr handle = card.Handle;
                Check(card.Bounds == anchor && !card.ContainsFocus && card.Expanded && card.Visible, "inactive reveal");
                Check(card.Opacity == 1 && !card.ShowInTaskbar && !card.TopMost, "local form");
                Check(card.Draft.MaxLength == 1000 && card.AcceptButton == card.SendButton, "draft and Enter");
                Check(card.Voice.ContextMenuStrip != null && card.Voice.ContextMenuStrip.Items.Count == 2, "speech menu");
                Check(card.Voice.Text.Contains("5秒"), "speech consent");
                card.Shelf.PerformClick();
                Check(settings == 1, "settings");
                card.Source.PerformClick();
                Check(card.ShowingInfo && card.Body.Text.Contains("云端未启用") && card.Retry.Visible, "connection detail");
                card.Retry.PerformClick();
                Check(retries == 1 && sends == 0, "no resend");
                card.TestDismiss(true);
                Check(card.Visible && !card.ShowingInfo, "escape returns to chat");
                card.Draft.Text = "你好";
                var draftHandle = card.Draft.Handle;
                SendMessage(draftHandle, 0x010D, IntPtr.Zero, IntPtr.Zero);
                Check(card.Draft.Composing, "IME start");
                card.SendButton.PerformClick();
                card.TestDismiss(true);
                Check(sends == 0 && card.Visible && card.Draft.Text == "你好", "IME takes priority");
                SendMessage(draftHandle, 0x010E, IntPtr.Zero, IntPtr.Zero);
                Check(!card.Draft.Composing, "IME end");
                card.TestDismiss(false);
                Check(dismisses == 1 && card.Visible && card.Draft.Text == "你好", "deactivation");
                card.SendButton.PerformClick();
                Check(book.Pending && sends == 1 && card.SendButton.Text == "取消" &&
                      card.Status.Text.Contains("思考") && card.SendButton.Enabled && !card.Clear.Enabled,
                      "interruptible waiting");
                book.Finish("你好，实验开始。", "本机", "こんにちは。");
                card.Latest();
                card.State("离线规则", "云端未启用", "静音", false, false, "");
                Check(card.Body.Text.Contains("实验开始") && card.Body.Text.Contains("こんにちは"), "bilingual turn");
                card.Draft.Text = "第二轮";
                card.SendButton.PerformClick();
                card.SendButton.PerformClick();
                Check(stops == 1 && !book.Pending && book.Items[1].Source == "已取消", "cancel");
                card.Back.PerformClick();
                Check(card.Index == 0 && card.Body.Text.Contains("实验开始"), "back");
                card.Draft.Text = "未发草稿";
                int version = card.DraftVersion;
                card.Park();
                Check(card.Expanded && !card.Visible, "park");
                card.Reveal(work, actor, 2, false, anchor, false);
                Check(card.Visible && !card.ContainsFocus && card.Handle == handle && card.DraftVersion == version &&
                      card.Draft.Text == "未发草稿" && card.Index == 0, "same HWND restoration");
                card.Forward.PerformClick();
                Check(card.Index == 1 && card.Body.Text.Contains("已取消"), "forward");
                card.Clear.PerformClick();
                Check(book.Items.Count == 0 && card.Index == -1, "clear volatile history");
                card.State("离线规则", "", "静音", false, true, "");
                Check(card.SendButton.Text == "打断", "interrupt speech");
                card.SendButton.PerformClick();
                Check(stops == 2 && sends == 2, "only stop callback");
                card.Draft.Text = "sk-" + new string('x', 16);
                card.SendButton.PerformClick();
                Check(card.Draft.TextLength == 0 && !card.Draft.CanUndo && sends == 2, "block key-like draft");
                card.Voice.PerformClick();
                Pump(300);
                Check(card.Draft.TextLength > 0 && sends == 2, "synthetic transcript only fills draft");
                card.Draft.Clear();
                card.Voice.PerformClick();
                card.Park();
                Pump(220);
                Check(card.Draft.TextLength == 0 && sends == 2, "late transcript after park");
                card.Reveal(work, actor, 2, false, anchor, false);
                card.Draft.Text = "显式收起";
                card.TestDismiss(true);
                Check(!card.Visible && !card.Expanded && card.Draft.TextLength == 0 && !card.Draft.CanUndo, "discard");

                foreach (var scale in new[] { .75f, 1f, 1.25f, 1.5f, 2f })
                foreach (var size in new[] { new Size(438, 412), new Size(438, 352), new Size(438, 304),
                                            new Size(382, 270), new Size(370, 238) }) {
                    var box = new Rectangle(anchor.X, anchor.Y, (int)Math.Round(scale * size.Width),
                                            (int)Math.Round(scale * size.Height));
                    card.Reveal(work, actor, scale, false, box, false);
                    DesktopGlass.Clear();
                    card.Invalidate();
                    card.Refresh();
                    using (var image = new Bitmap(box.Width, box.Height))
                        card.DrawToBitmap(image, card.ClientRectangle);
                    Check(card.Bounds == box && card.Region != null &&
                          card.Region.IsVisible(box.Width / 2, box.Height / 2) && !card.Region.IsVisible(0, 0) &&
                          !card.ContainsFocus && card.Draft.Handle == draftHandle,
                          "layout/region " + size + " at " + scale);
                }
                card.Conceal();
            }
        }
    }
}
