using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Amadeus.Actions
{
    // Exact commands for a dedicated native panel. There is no matching of
    // substrings in model prose, document text or ordinary chat messages.
    internal static class NativeText
    {
        static readonly Dictionary<string, string> Direct = new Dictionary<string, string> {
            {"帮助", "help"}, {"应用清单", "app.list"}, {"文件夹清单", "folder.list"}, {"窗口清单", "window.list"},
            {"查看桌面快捷方式", "icon.list"}, {"查看桌面图标", "icon.list"},
            {"查看音量", "audio.status"}, {"查看亮度", "brightness.status"}, {"媒体状态", "media.status"},
            {"专注模式", "mode.focus"}, {"休息模式", "mode.rest"}, {"便签清单", "note.list"},
            {"提醒清单", "reminder.list"}, {"倒计时清单", "timer.list"}, {"演示样本", "file.sample"},
            {"还原样本", "file.restore"}, {"关机", "system.shutdown"}, {"重启", "system.restart"}
        };
        static readonly Dictionary<string, string> Select = new Dictionary<string, string> {
            {"切换窗口", "window.focus"}, {"最小化", "window.minimize"}, {"最大化", "window.maximize"},
            {"恢复窗口", "window.restore"}, {"靠左", "window.left"}, {"靠右", "window.right"},
            {"还原布局", "window.undo"}, {"关闭窗口", "window.close"}, {"移除便签", "note.remove"},
            {"取消提醒", "reminder.cancel"}, {"取消倒计时", "timer.cancel"}
        };

        internal static string Encode(string raw)
        {
            if (!Request.ValidText(raw, 320)) return null;
            var serializer = new JavaScriptSerializer();
            string action;
            if (Direct.TryGetValue(raw, out action)) return serializer.Serialize(new { action });
            if (raw == "静音" || raw == "解除静音")
                return serializer.Serialize(new { action = "audio.mute", muted = raw == "静音" });
            if (raw == "播放" || raw == "暂停播放" || raw == "上一首" || raw == "下一首")
                return serializer.Serialize(new { action = "media.control", command = raw == "播放" ? "play" :
                    raw == "暂停播放" ? "pause" : raw == "上一首" ? "previous" : "next" });
            var device = Regex.Match(raw, @"\A(音量|亮度) ?(0|[1-9][0-9]{0,2})%?\z");
            if (device.Success)
                return serializer.Serialize(new { action = device.Groups[1].Value == "音量" ? "audio.volume" : "brightness.set",
                    percent = Int32.Parse(device.Groups[2].Value) });
            var search = Regex.Match(raw, @"\A查找文件 ([^|]+) \| ([^|]+)\z");
            if (search.Success)
            {
                string dir = search.Groups[1].Value, value = search.Groups[2].Value;
                if (value.StartsWith(".", StringComparison.Ordinal))
                    return serializer.Serialize(new { action = "file.search", dir, ext = value });
                return serializer.Serialize(new { action = "file.search", dir, name = value });
            }
            var pair = raw.Split(new[] { ' ' }, 2);
            if (pair.Length == 2 && Select.TryGetValue(pair[0], out action))
                return serializer.Serialize(new { action, id = pair[1] });
            var m = Regex.Match(raw, @"\A(打开文件夹|打开应用|打开) ?(.{1,80})\z");
            if (m.Success)
            {
                string target = m.Groups[2].Value;
                string app = m.Groups[1].Value == "打开文件夹" ? null : Catalog.Exact(target, false);
                string dir = m.Groups[1].Value == "打开应用" ? null : Catalog.Exact(target, true);
                if (app == null && dir == null)
                    return serializer.Serialize(new { action = m.Groups[1].Value == "打开文件夹" ? "folder.open" : "app.open" });
                return serializer.Serialize(new { action = app != null ? "app.open" : "folder.open", id = app ?? dir });
            }
            m = Regex.Match(raw, @"\A(倒计时|专注|休息) ?([1-9][0-9]{0,4})(秒|分钟)\z");
            if (m.Success)
            {
                int n = Int32.Parse(m.Groups[2].Value);
                if (m.Groups[1].Value == "倒计时")
                    return serializer.Serialize(new { action = "timer.start", seconds = m.Groups[3].Value == "秒" ? n : n * 60 });
                if (m.Groups[3].Value == "分钟")
                    return serializer.Serialize(new { action = m.Groups[1].Value == "专注" ? "mode.focus" : "mode.rest", minutes = n });
            }
            m = Regex.Match(raw, @"\A提醒 ([0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}) (.+)\z");
            if (m.Success) return serializer.Serialize(new { action = "reminder.add", at = m.Groups[1].Value, text = m.Groups[2].Value });
            if (pair.Length == 2)
            {
                switch (pair[0])
                {
                    case "便签": return serializer.Serialize(new { action = "note.add", text = pair[1] });
                    case "查找图标": return serializer.Serialize(new { action = "icon.find", name = pair[1] });
                    case "相关程序": return serializer.Serialize(new { action = "app.related", ext = pair[1] });
                    case "卸载": return serializer.Serialize(new { action = "app.uninstall", name = pair[1] });
                    case "整理": return serializer.Serialize(new { action = "file.batch", dir = pair[1] });
                }
            }
            return null;
        }
    }
}
