using System;

namespace Amadeus
{
    // Pure parser tests. All inputs are synthetic strings, never resolved as files or shell items.
    internal static class RequestChecks
    {
        static void Expect(string text, RequestKind kind, string value = "")
        {
            var result = SystemRequest.Parse(text);
            if (result == null || result.Kind != kind || result.Value != value)
                throw new InvalidOperationException("Unexpected request or target for " + text);
        }

        static void Reject(params string[] samples)
        {
            foreach (var text in samples)
            {
                var result = SystemRequest.Parse(text);
                if (result == null || result.Kind != RequestKind.Refuse || String.IsNullOrWhiteSpace(result.Value))
                    throw new InvalidOperationException("Expected a local refusal for " + text);
            }
        }

        internal static void Run(Action<string> pass)
        {
            foreach (var text in new[] {
                null, "", "请挥手", "请举手", "请点头", "你好", "今天天气如何", "你是谁", "晚安",
                "周一学习3h", "还记得我周一学了多久吗？", "更正周一学习3h为4h",
                "每天晚上八点提醒我学日语", "明天别提醒我学习日语", "还记得明天的日语提醒吗？",
                "还记得后天的日语提醒吗？", "我喜欢蓝色积木", "请不要记录这句话",
                "偏好[饮品]：乌龙茶", "规则[早读]：每天读两页", "例外[早读]：明天休息",
                "请帮我整理学习计划", "整理一下今天的笔记", "把今天的重点整理一下", "清理思路", "扫描二维码是什么意思？",
                "执行计划之前先喝水", "移动电源怎么选", "格式化字符串怎么写", "还记得我之前说的话吗？"
            })
                if (SystemRequest.Parse(text) != null)
                    throw new InvalidOperationException("Chat or memory input intercepted: " + text);
            Reject("删除记忆", "清空所有记忆", "删除聊天记录");
            if (!SystemRequest.Parse("删除记忆").Value.Contains("记忆"))
                throw new InvalidOperationException("Expected directions to the memory menu");
            pass("Chat, study corrections, reminders and recall pass through. Memory management stays local");

            Expect("桌面助手", RequestKind.Help);
            Expect("演示整理", RequestKind.Practice);
            Expect("演示拾取", RequestKind.Practice);
            Expect("演示冲突", RequestKind.Conflict);
            Expect("撤销整理", RequestKind.Restore);
            Expect("请撤销上次整理", RequestKind.Restore);
            Expect("操作记录", RequestKind.History);
            Expect("麻烦你列出桌面快捷方式", RequestKind.Shortcuts);
            Expect("查看桌面上的图标", RequestKind.Shortcuts);
            Expect("卸载软件 测试", RequestKind.AppSettings, "测试");
            Expect("帮我卸载一下 Visual Studio Code", RequestKind.AppSettings, "Visual Studio Code");
            Expect("删除桌面上的应用 测试", RequestKind.AppSettings, "测试");
            Reject("卸载软件会保留数据吗？", "卸载后数据还在吗", "卸载 A 和 B", "卸载软件 *");
            pass("Help, samples, undo, history, shortcut list and app settings are separate requests");

            Expect(@"整理 D:\待分类", RequestKind.InspectFolder, @"D:\待分类");
            Expect(@"请帮我整理一下 D:\待分类\", RequestKind.InspectFolder, @"D:\待分类");
            Expect(@"归类文件夹 “D:\练习 1\周一”", RequestKind.InspectFolder, @"D:\练习 1\周一");
            Expect(@"扫描目录：d:\测试", RequestKind.InspectFolder, @"d:\测试");
            Reject("整理D盘", "清理电脑垃圾", @"扫描 D:\", @"整理 C:\测试", @"整理 \\server\demo",
                @"整理 D:\..\演示", @"整理 D:\演示\\另一个", @"整理 D:\测试\CON", @"整理 D:\测试:隐藏",
                @"整理 D:\测试 & echo", @"整理 D:\测试。", @"整理 D:\测试\*");
            pass("Folder previews require one explicit D-drive child path with safe components");

            Expect("删除桌面图标 计算器", RequestKind.RecycleShortcut, "计算器.lnk");
            Expect("删掉我的桌面上的测试图标", RequestKind.RecycleShortcut, "测试.lnk");
            Expect("删除桌面快捷方式：“Google Chrome”", RequestKind.RecycleShortcut, "Google Chrome.lnk");
            Expect("请将桌面上的「测试」的快捷方式删掉", RequestKind.RecycleShortcut, "测试.lnk");
            Expect("帮我把桌面上的测试图标移到回收站", RequestKind.RecycleShortcut, "测试.lnk");
            Expect("回收桌面 Sample.LNK", RequestKind.RecycleShortcut, "Sample.lnk");
            Expect("删除桌面图标 “甲和乙”", RequestKind.RecycleShortcut, "甲和乙.lnk");
            Expect("删除桌面图标 上海", RequestKind.RecycleShortcut, "上海.lnk");
            Reject("删除桌面图标", "删除桌面图标：", "删除桌面上图标", "删除桌面上的图标",
                "删除桌面的快捷方式", "把桌面上的快捷方式删除", "删除桌面快捷方式 “ ”", "删除桌面图标 A 和 B",
                "删除桌面图标 A、B", "删除桌面图标 A 并删除 B", "删除桌面图标 A 或 B", "删除桌面图标 A 与 B",
                "删除桌面上海图标", "不要删除桌面图标 A", "删除桌面图标 A 请勿执行", "删除桌面图标 A 和图标 B",
                "删除桌面图标 A（不要执行）", "删除桌面图标 A 的步骤是什么", "删除桌面图标 A 是什么意思？",
                "如果我说「删除桌面图标 A」会怎么样？", "删除桌面全部快捷方式", "清空回收站");
            pass("One exact shortcut only. No missing, plural, quoted command, negative or ambiguous target");

            Reject("删除桌面图标 *", "删除桌面图标 A.exe", "删除桌面图标 A.exe.lnk", "删除桌面图标 A.url",
                "删除桌面图标 A.lnk.lnk", "删除桌面图标 A.lnk.bak", "删除桌面图标 COM1", "删除桌面图标 PRN.lnk",
                @"删除桌面图标 ..\A", @"删除桌面图标 C:\A", "删除桌面图标 A\n", "演示整理\n", "\t撤销整理",
                "操作日志\u2028", "删除桌面图标 A\u202eB", "删除桌面图标 A;B", "cmd.exe /c echo test",
                "powershell -Command test", "ms-settings:appsfeatures", "执行 echo", "删除桌面图标 " + new string('a', 321));
            pass("Unsafe names, command syntax, invalid length and controls rejected without filesystem access");
        }
    }
}
