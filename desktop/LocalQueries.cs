extern alias LocalActions;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Amadeus
{
    // Only native submissions reach this adapter. Never pass arbitrary text,
    // the console's general command grammar, or a model's JSON to the engine.
    internal static class LocalQueries
    {
        internal const string Invalid = "请只输入一个扩展名，例如「相关程序 .pdf」。";
        internal const string Unsupported = "此入口只提供本机查询，未执行操作。";
        const string Unavailable = "暂时无法核实本机状态，请以普通用户身份稍后重试。";
        static readonly Regex Related = new Regex(@"\A相关程序 +(\.[a-zA-Z0-9]{1,11})\z");

        // Dedicated console actions that could otherwise fall through to chat.
        // Leave the host's existing desktop, undo and approval flows intact.
        static readonly Regex PanelOnly = new Regex(
            @"\A(?:应用清单|文件夹清单|查看音量|查看亮度|媒体状态|窗口清单|演示样本|演示分类|演示移动|演示复制|演示改名|还原样本|查找样本" +
            @"|打开应用|打开文件夹|查找文件|查找图标|切换窗口|关闭窗口|还原布局|恢复窗口|移除便签|取消提醒|取消倒计时" +
            @"|(?:便签|提醒|倒计时)(?:清单|\s|[0-9]|\z)|(?:靠左|靠右|最小化|最大化)(?:\s|\z)|(?:音量|亮度) *[0-9]" +
            @"|(?:静音|解除静音|播放|暂停播放|上一首|下一首|关机|重启|专注模式|休息模式)\z|(?:专注|休息) *[0-9]+分钟\z" +
            @"|打开 *(?:记事本|画图|计算器|字符映射表|Microsoft Edge|Google Chrome|notepad|calculator|paint|charmap|edge|chrome|firefox|word|excel|powerpoint|vlc)\z)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static string Match(string text, out string extension)
        {
            extension = null;
            string s = (text ?? "").Trim(' ', '\u3000');
            switch (s)
            {
                case "应用清单": return "app.list";
                case "文件夹清单": return "folder.list";
                case "查看音量": return "audio.status";
                case "演示收纳": case "演示放回": return "motion";
            }
            if (s.StartsWith("相关程序", StringComparison.Ordinal))
            {
                var m = Related.Match(s);
                if (!m.Success) return "invalid";
                extension = m.Groups[1].Value.ToLowerInvariant();
                return "app.related";
            }
            return PanelOnly.IsMatch(s) ? "unsupported" : null;
        }

        internal sealed class Result
        {
            internal readonly string Summary, Detail;
            internal readonly bool Verified;
            internal Result(string summary, bool verified = false, string detail = null)
            { Summary = summary; Detail = detail ?? summary; Verified = verified; }
        }

        internal static Result Read(string action, string extension)
        {
            string json;
            switch (action)
            {
                case "app.list": json = "{\"action\":\"app.list\"}"; break;
                case "app.related":
                    json = new JavaScriptSerializer().Serialize(new { action = "app.related", ext = extension });
                    break;
                case "folder.list": json = "{\"action\":\"folder.list\"}"; break;
                case "audio.status": json = "{\"action\":\"audio.status\"}"; break;
                default: return new Result(Unsupported);
            }
            using (var engine = new LocalActions::Amadeus.Actions.Engine())
            {
                var reply = engine.Submit(json);
                if (reply.Action != action || reply.Status != "read") return new Result(Unavailable);
                if (action == "audio.status")
                {
                    // The real default output only. Never show a simulated or arbitrary device message.
                    if (!Regex.IsMatch(reply.Message, @"\A默认多媒体输出音量 (?:100|[1-9]?[0-9])%，[已未]静音。\z"))
                        return new Result(Unavailable);
                    return new Result(reply.Message, true);
                }
                // Catalog.Entry is internal to the DLL. Only the fixed display
                // names are needed, never raw JSON, ids, paths or a confirmation.
                var serializer = new JavaScriptSerializer();
                var rows = serializer.Deserialize<Dictionary<string,string>[]>(serializer.Serialize(reply.Data));
                if (rows == null || rows.Any(row => !row.ContainsKey("name") || String.IsNullOrWhiteSpace(row["name"])))
                    return new Result(Unavailable);
                string label = action == "app.list" ? "本机白名单程序" :
                    action == "app.related" ? "匹配的白名单程序" : "可用的标准文件夹";
                string count = label + "共 " + rows.Length + " 项。";
                if (rows.Length == 0) return new Result(count, true);
                return new Result(count + "在调试窗口重查可看名称。", true,
                    count + "\r\n" + String.Join("、", rows.Select(row => row["name"])));
            }
        }
    }

    internal sealed partial class ControlWindow
    {
        bool readingLocal;

        internal bool TryLocalQuery(string text)
        {
            string ext;
            var action = LocalQueries.Match(text, out ext);
            if (action == null || (action == "motion" && Scene)) return false;
            if (closed || switching || manual || (covered && !DirectSession) || busy || actionOpen || actionRunning) return true;
            Input.Clear();
            if (action == "invalid") ShowLocalResult(new LocalQueries.Result(LocalQueries.Invalid));
            else if (!Program.Local || action == "unsupported" || action == "motion" ||
                (Program.Verify && action != "app.list" && action != "app.related"))
                ShowLocalResult(new LocalQueries.Result(LocalQueries.Unsupported));
            else if (readingLocal) ShowLocalResult(new LocalQueries.Result("上一次本机查询仍在进行，请稍后重试。"));
            else BeginLocalRead(action, ext);
            return true;
        }

        // A local read must not set chat's busy flag. InterruptTurn would then
        // contact the conversation service to cancel a nonexistent request.
        async void BeginLocalRead(string action, string extension)
        {
            readingLocal = true;
            var waiting = current = new State("thinking");
            idleAt = 0;
            Caption.Text = "正在本机核验…";
            RefreshState();
            LocalQueries.Result result;
            try { result = await Task.Run(() => LocalQueries.Read(action, extension)); }
            catch (Exception) { result = new LocalQueries.Result("本机查询不可用，未转交聊天服务。"); }
            finally { readingLocal = false; }
            // A new input, another action, or a view change supersedes this read.
            if (closed || current != waiting) return;
            if (switching || manual || actionOpen || Player == null || ((covered || Player.Paused) && !DirectSession))
            {
                current = new State("idle");
                Caption.Text = "已收起本机查询。";
                RefreshState();
                return;
            }
            ShowLocalResult(result);
        }

        void ShowLocalResult(LocalQueries.Result result)
        {
            current = new State("speaking", result.Verified ? "nod" : "none", result.Summary);
            FinishNative(result.Summary,"本机查询");
            Caption.Text = Scene ? result.Summary : result.Detail;
            idleAt = clock.ElapsedMilliseconds + Math.Min(15000, Math.Max(3200, 200 * current.text.Length));
            RefreshState();
        }

        internal async Task VerifyLocalQueries()
        {
            if (!Program.WallCheck || !Program.Verify || !previewWall || !LocalAlive || backend.Memory)
                throw new InvalidOperationException();
            int replies = conversation.Responses, initialGeneration = generation;
            foreach (string query in new[] { "应用清单", "相关程序 .TXT", "相关程序 .txt .pdf", "演示移动" })
            {
                TestPrompt(query);
                await Until(() => !readingLocal && !busy && current.state == "speaking", 6500);
                string label = query == "应用清单" ? "本机白名单程序" : "匹配的白名单程序";
                bool valid = query == "应用清单" || query == "相关程序 .TXT";
                Check.Require(valid ?
                    current.action == "nod" && Regex.IsMatch(current.text, @"\A" + label + @"共 [0-9]+ 项。(?:在调试窗口重查可看名称。)?\z") :
                    current.action == "none" && current.text == (query == "演示移动" ? LocalQueries.Unsupported : LocalQueries.Invalid),
                    valid ? "Verified local catalog count without names" : "Unsupported local input rejected before chat");
                Check.Require(!prompt.Visible && prompt.Message.TextLength == 0 && Input.TextLength == 0 &&
                    Caption.Text == current.text && conversation.Responses == replies && generation == initialGeneration &&
                    !actionOpen && !actionRunning && plan == null && journal == null,
                    "Native prompt retracted without a conversation, approval or file operation");
                await WaitForMotion("s.state==='speaking' && !document.getElementById('caption').hidden && " +
                    "document.getElementById('caption').textContent===" + new JavaScriptSerializer().Serialize(current.text),
                    "Wallpaper shows the local-only result");
            }
            await InterruptTurn();
            Check.Require(current.state == "idle" && conversation.Responses == replies, "Dismissed local result");
        }
    }
}
