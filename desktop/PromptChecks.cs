using System;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        internal async Task VerifyPromptEscape()
        {
            if (!Program.Verify || !Program.WallCheck || !Program.Local || !previewWall ||
                access == null || prompt == null || prompt.Visible || prompt.Message.TextLength != 0 ||
                prompt.speech.Busy || busy || SystemInformation.VirtualScreen.IntersectsWith(Bounds))
                throw new InvalidOperationException("Escape check requires an isolated preview and empty hidden prompt.");

            var original = prompt;
            int replies = conversation.Responses, turns = generation;
            bool icons = ringShown;
            try
            {
                Check.Require(QuickPrompt.CancelsDraft(Keys.Escape, false) &&
                    !QuickPrompt.CancelsDraft(Keys.Escape, true) &&
                    !QuickPrompt.CancelsDraft(Keys.ProcessKey, false) &&
                    !QuickPrompt.CancelsDraft(Keys.Control | Keys.Escape, false) &&
                    !QuickPrompt.CancelsDraft(Keys.Enter, false),
                    "Only plain Escape outside IME composition dismisses the draft");

                access.InvokeForTest();
                Check.Require(prompt == original && prompt.Visible && current.state == "listening" &&
                    !prompt.ContainsFocus && !SystemInformation.VirtualScreen.IntersectsWith(prompt.Bounds),
                    "Offscreen prompt is visible without activating the editor");
                prompt.Message.Text = "临时草稿";
                Check.Require(prompt.SubmitButton.Enabled && prompt.SimulateEscape() && !prompt.Visible &&
                    !prompt.SubmitButton.Enabled && prompt.Message.TextLength == 0 && !prompt.Message.CanUndo &&
                    current.state == "idle" && previewWall && ringShown == icons,
                    "Escape consumed by the prompt, draft and undo cleared, preview and icons unchanged");

                access.InvokeForTest();
                prompt.Message.Text = "合成语音草稿";
                var mic = prompt.speech;
                prompt.VoiceButton.PerformClick();
                var pending = mic.TestCompletion;
                Check.Require(mic.Busy && pending != null && prompt.SimulateEscape() && !mic.Busy &&
                    !prompt.Visible && prompt.Message.TextLength == 0 && prompt.VoiceStatus.Text == "",
                    "Escape cancels simulated recording and retracts the prompt immediately");

                access.InvokeForTest();
                Check.Require(prompt.Visible && prompt.Message.TextLength == 0 && !prompt.SubmitButton.Enabled,
                    "Resummoned input starts empty");
                prompt.Message.Text = "新草稿";
                await pending;
                Check.Require(prompt.Visible && prompt.Message.Text == "新草稿" && !mic.Busy,
                    "A cancelled speech result cannot fill a newer draft");
                prompt.SimulateLostFocus();
                Check.Require(prompt == original && !prompt.Visible && !prompt.ContainsFocus &&
                    prompt.Message.TextLength == 0 && !prompt.Message.CanUndo && !mic.Busy &&
                    current.state == "idle" && previewWall && !actionOpen && !busy &&
                    conversation.Responses == replies && generation == turns,
                    "Deactivation clears the popup without a chat turn, action or focus request");
            }
            finally
            {
                if (!original.IsDisposed && original.Visible) original.Conceal();
            }
        }
    }
}
