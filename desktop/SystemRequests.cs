using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Amadeus
{
    internal enum RequestKind { Help, Refuse, InspectFolder, Shortcuts, RecycleShortcut, AppSettings, Practice, Conflict, Restore, History }

    // Only native user input selects an operation. No execution, shell expansion or model output here.
    internal sealed class SystemRequest
    {
        internal readonly RequestKind Kind;
        internal readonly string Value;
        internal const string SettingsUri = "ms-settings:appsfeatures";
        internal const string ScopeHint = @"请写明 D 盘的一个子目录，例如「整理 D:\待分类」。只看目录第一层并列计划，不扫描整盘。";
        const string OneLink = "仅支持一个确切的桌面快捷方式名，例如「删除桌面图标 计算器」。不接受路径、通配符或程序文件。";
        const string Ambiguous = "请一次只指定一个明确的目标。没有执行任何操作。";

        static readonly Regex Polite = Limit(@"^(?:(?:请你?|帮我|麻烦你?|能不能|可以|给我|我想要?|想要)\s*){1,4}");
        // Broad detection keeps unsupported system requests local. A verb like 整理 alone
        // is not enough to classify a sentence about study plans or notes as a command.
        static readonly Regex Command = Limit(
            @"^(?:删|移除|卸载|清空|运行命令|打开设置|撤销整理|撤销上次整理|撤销演示|查看操作记录|演示整理|演示拾取|演示冲突|演示失败|" +
            @"(?:查看|列出|列一下)(?:我的?)?桌面|cmd(?:\.exe)?\b|powershell\b|pwsh\b|(?:del|rd|rm|start|remove-item)\s|ms-settings:|/|\\|[a-z]:)" +
            @"|[a-z]:[\\/]|\\\\|\.lnk\b|永久删除|卸载软件|桌面.*(?:删|移除|移入回收站|回收(?!站)|卸载|移动)|(?:删|移除|回收|卸载).*桌面" +
            @"|^(?:把|将|整理|归类|清理|清除|清扫|扫描|执行|移动|移到|回收|格式化|打开|列出|查看|运行).*(?:[a-z]\s*盘|磁盘|硬盘|盘符|文件|目录|桌面|快捷方式|回收站|注册表|命令|图标|程序|应用设置|分区|系统盘|电脑|垃圾)" +
            @"|^(?:把|将).*(?:删除|删掉|卸载|回收|移除|清空)|^(?:执行|运行)\s+" +
            @"|^(?:整理|归类|清理|清除|清扫|扫描|执行|移动|移到|回收|格式化)(?:一下)?$");
        static readonly Regex Folder = Limit(@"^(?:整理|归类|扫描)(?:一下)?\s*(?:文件夹|目录)?\s*[：:]?\s*(.+)$");
        static readonly Regex ListLinks = Limit(@"^(?:查看|列出|列一下)\s*(?:我的?)?桌面(?:上)?(?:的)?\s*(?:快捷方式|图标)$");
        static readonly Regex TrailingVerb = Limit(@"^(?:把|将)\s*((?:我的?)?桌面.+?)(?:移入回收站|移到回收站|放进回收站|删掉|删除|删了|移除)$");
        static readonly Regex Desktop = Limit(@"^(?:删除|删掉|删去|回收|移除|删)\s*(?:我的?\s*)?桌面(?:上)?(?:的)?\s*");
        static readonly Regex Label = Limit(@"^(?:快捷方式|图标)\s*[：:]?\s*");
        static readonly Regex Suffix = Limit(@"\s*的?\s*(?:快捷方式|图标)$");
        static readonly Regex App = Limit(@"^(?:卸载(?:一下)?\s*(?:软件|应用程序|应用|程序)?|(?:删除|移除|删掉|删)\s*(?:桌面(?:上)?(?:的)?\s*)?(?:软件|应用程序|应用|程序))\s*[：:]?\s*(.*?)$");
        static readonly Regex MemoryControl = Limit(@"^(?:移除|删|清空|清除).*(?:记忆|对话记录|聊天记录)[。！]?$");
        static readonly Regex MissingTarget = Limit(@"^(?:上|的|了|上的|这个|那个|一个|这些|那些|桌面|图标|快捷方式|软件|应用|程序|名称|目标)$|^上的\s");
        static readonly Regex Multiple = Limit(@".(?:和|或|与|及|还有|＋|➕)|\s等|\s(?:and|or|\+)\s");
        static readonly Regex Unclear = Limit(
            @"[？?!！。，,、；：]|不要|不用|不许|勿执行|别删|别动|别执行|不删|不想|禁止|取消|不执行|不需要|但保留|只试试|" +
            @"永久|强制|跳过确认|全部|所有|多个|一切|然后|并且|顺便|除了|同时删除|接着删除|" +
            @"(?:再|并|且|和|或)\s*(?:帮我)?(?:删|移除|回收|执行|运行|卸载|打开|整理)|" +
            @"如何|怎么|怎样|什么|有何|能否|是否|会不会|(?:吗|么|区别|步骤|的意思|教程|行不行)$");
        static readonly Regex Device = Limit(@"^(?:CON|NUL|PRN|AUX|COM[0-9¹²³]|LPT[0-9¹²³])(?:[ .]|$)");
        static readonly Regex OtherFile = Limit(@"\.(?:lnk|exe|url|com|cmd|bat|ps1|msi|dll|vbs|scr)(?:\.|$)");

        SystemRequest(RequestKind kind, string value = "") { Kind = kind; Value = value; }

        static Regex Limit(string pattern)
        {
            return new Regex(pattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(120));
        }

        static bool UnsafeText(string s)
        {
            return s.Any(c => Char.IsControl(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format ||
                Char.IsSurrogate(c) || c == '\u2028' || c == '\u2029');
        }

        internal static bool SafeName(string value)
        {
            return !String.IsNullOrEmpty(value) && value.Length <= 120 && !UnsafeText(value) && value == value.Trim() &&
                !value.EndsWith(".", StringComparison.Ordinal) && !value.StartsWith(".", StringComparison.Ordinal) && !value.Contains("..") &&
                value.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                value.IndexOfAny(";&|$%!'\u0060^#=「」“”".ToCharArray()) < 0 &&
                !Device.IsMatch(value) && !Unclear.IsMatch(value);
        }

        static string Unquote(string s)
        {
            s = s.Trim();
            if (s.Length >= 2 && ((s[0] == '"' && s[s.Length - 1] == '"') ||
                (s[0] == '「' && s[s.Length - 1] == '」') || (s[0] == '“' && s[s.Length - 1] == '”')))
                return s.Substring(1, s.Length - 2);
            return s;
        }

        static SystemRequest Refuse(string reason) { return new SystemRequest(RequestKind.Refuse, reason); }

        internal static SystemRequest Parse(string raw)
        {
            try { return ParseCore(raw ?? ""); }
            catch (RegexMatchTimeoutException) { return Refuse("请求过于复杂，请一次输入一个操作。"); }
        }

        static SystemRequest Simple(string s)
        {
            if (s == "桌面助手" || s == "桌面操作" || s == "系统操作") return new SystemRequest(RequestKind.Help);
            if (s == "演示整理" || s == "演示拾取" || s == "整理测试目录") return new SystemRequest(RequestKind.Practice);
            if (s == "演示冲突" || s == "演示失败") return new SystemRequest(RequestKind.Conflict);
            if (s == "撤销整理" || s == "撤销上次整理" || s == "撤销演示") return new SystemRequest(RequestKind.Restore);
            if (s == "操作记录" || s == "操作日志" || s == "查看操作记录") return new SystemRequest(RequestKind.History);
            if (ListLinks.IsMatch(s)) return new SystemRequest(RequestKind.Shortcuts);
            return null;
        }

        static SystemRequest ParseCore(string raw)
        {
            string s = Polite.Replace(raw.Trim(), "");
            var simple = Simple(s);
            if (simple == null && !Command.IsMatch(s) && !MemoryControl.IsMatch(s)) return null;
            if (raw.Length > 320 || UnsafeText(raw) || s.IndexOfAny(";&|$%\u0060^<>\r\n".ToCharArray()) >= 0)
                return Refuse("操作包含不支持的字符或长度超限。没有执行任何指令。");
            if (simple != null) return simple;
            if (MemoryControl.IsMatch(s))
                return Refuse("请打开「记忆」菜单，选择「检查、更正和删除本机记录」。没有更改记忆。");

            s = TrailingVerb.Replace(s, "删除$1").TrimEnd();
            if (s.StartsWith("整理") || s.StartsWith("扫描") || s.StartsWith("归类"))
            {
                var m = Folder.Match(s);
                var path = m.Success ? Unquote(m.Groups[1].Value) : "";
                if (path.EndsWith(@"\", StringComparison.Ordinal)) path = path.Substring(0, path.Length - 1);
                if (path.Length <= 3 || path.Length > 240 || !path.StartsWith(@"D:\", StringComparison.OrdinalIgnoreCase) ||
                    path.Substring(3).Split('\\').Any(part => !SafeName(part)))
                    return Refuse(ScopeHint);
                return new SystemRequest(RequestKind.InspectFolder, path);
            }

            // Consume the location and label independently. Backtracking in a single
            // regexp could reinterpret the 的 in 桌面上的图标 as a real filename.
            var location = Desktop.Match(s);
            if (location.Success)
            {
                var target = s.Substring(location.Length);
                var label = Label.Match(target);
                var suffix = Suffix.Match(target);
                if (label.Success || suffix.Success || target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    // Without a separator, 桌面上海图标 could refer to 海 or 上海.
                    if ((label.Success && suffix.Success) ||
                        (!label.Success && location.Value.EndsWith("桌面上", StringComparison.Ordinal) &&
                        target.Length > 0 && target[0] >= '\u4e00' && target[0] <= '\u9fff'))
                        return Refuse(OneLink);
                    string name = label.Success ? target.Substring(label.Length) :
                        suffix.Success ? target.Substring(0, suffix.Index) : target;
                    if (MultipleTargets(name)) return Refuse(Ambiguous);
                    name = Unquote(name);
                    if (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
                    if (!SafeName(name) || !name.Any(Char.IsLetterOrDigit) || OtherFile.IsMatch(name) || MissingTarget.IsMatch(name))
                        return Refuse(OneLink);
                    return new SystemRequest(RequestKind.RecycleShortcut, name + ".lnk");
                }
            }
            var app = App.Match(s);
            if (app.Success)
            {
                var target = app.Groups[1].Value;
                var name = Unquote(target);
                if (MultipleTargets(target) || (target.Length != 0 && !SafeName(name))) return Refuse(Ambiguous);
                return new SystemRequest(RequestKind.AppSettings, name);
            }
            return Refuse("请区分「删除桌面图标 名称」和「卸载 应用名」。前者只预览单个 .lnk，后者只提供设置入口。其他命令不会执行。");
        }

        static bool MultipleTargets(string text)
        {
            string value = text.Trim();
            return value == Unquote(value) && Multiple.IsMatch(value);
        }
    }
}
