using Amadeus.Actions;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal static class Launcher
{
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    static Dictionary<string, object> Fields(Reply reply)
    {
        return (Dictionary<string, object>)Json.DeserializeObject(Json.Serialize(reply.Data));
    }
    static int Read(Engine engine)
    {
        int errors = 0;
        foreach (string name in new[] { "app.list", "folder.list", "window.list", "icon.list",
                                        "audio.status", "brightness.status", "media.status" })
        {
            var reply = engine.Submit(Json.Serialize(new { action = name }));
            string extra = "";
            if (reply.Status != "read")
            {
                errors++;
                extra = " (unavailable)";
            }
            else if (name == "window.list")
                extra = " count=" + ((object[])Fields(reply)["windows"]).Length;
            else if (name.EndsWith(".list"))
                extra = " count=" + ((ICollection)reply.Data).Count;
            Console.WriteLine("{0} {1}{2}", name, reply.Status, extra);
            if (name == "icon.list" && reply.Status == "read" && ((ICollection)reply.Data).Count > 0)
            {
                var items = (object[])Json.DeserializeObject(Json.Serialize(reply.Data));
                var first = (Dictionary<string, object>)items[0];
                var exact = engine.Submit(Json.Serialize(new { action = "icon.find", name = first["name"] }));
                bool ok = exact.Status == "read" && ((ICollection)exact.Data).Count == 1;
                if (!ok) ++errors;
                Console.WriteLine("icon.find " + (ok ? "read exact" : "unavailable"));
            }
        }
        Console.WriteLine("Read-only probes finished. Unavailable: " + errors);
        return errors == 0 ? 0 : 2;
    }
    static Reply Expect(Reply r, string status)
    {
        if (r == null || r.Status != status)
            throw new InvalidOperationException(r == null ? "Expected " + status : r.Action + " " + r.Status + " " + r.Message);
        Console.WriteLine("{0} {1} [{2}]", r.Action, r.Status, String.Join(", ", r.Motion.gestures));
        return r;
    }
    static int Demo(Engine e)
    {
        Expect(e.SubmitText("专注模式"), "preview");
        Expect(e.SubmitText("休息模式"), "preview");
        Expect(e.SubmitText("重启"), "preview");
        Expect(e.SubmitText("执行命令"), "refused");
        Expect(e.Cancel(Expect(e.SubmitText("演示样本"), "confirm")), "cancelled");
        var sample = Fields(Expect(e.Confirm(Expect(e.SubmitText("演示样本"), "confirm")), "done"));
        string dir = (string)sample["dir"], name = (string)sample["name"];
        string original = Path.Combine(dir, name);
        var query = e.SubmitText("查找样本");
        if (((object[])Fields(Expect(query, "read"))["matches"]).Length != 1) throw new IOException();
        var plan = Expect(e.SubmitText("演示分类"), "confirm");
        Console.WriteLine("working [{0}]", String.Join(", ", e.Working(plan).gestures));
        var result = Expect(e.Confirm(plan), "done");
        string target = (string)Fields(result)["target"];
        if (File.Exists(original) || !File.Exists(target)) throw new IOException();
        Expect(e.Confirm(Expect(e.SubmitText("还原样本"), "confirm")), "undone");
        if (!File.Exists(original) || File.Exists(target)) throw new IOException();
        Expect(e.SubmitText("还原样本"), "noop");
        Expect(e.Confirm(Expect(e.SubmitText("倒计时1秒"), "confirm")), "done");
        Thread.Sleep(1100);
        var alarm = Expect(e.Poll(), "due");
        if (!e.Acknowledge(alarm)) throw new InvalidOperationException("Alarm not acknowledged.");
        e.Dispose();
        if (Directory.Exists(dir)) throw new IOException("Sample cleanup incomplete.");
        Console.WriteLine("PASS production DLL demo, verified restoration and cleanup.");
        return 0;
    }
    static void Display(Reply r)
    {
        Console.WriteLine("[{0} · {1}] {2}", r.Action, r.Status, r.Message);
        if (r.Data != null) Console.WriteLine(Json.Serialize(r.Data));
    }
    static int Interactive(Engine engine)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            Console.Error.WriteLine("Interactive mode requires a local console. Use Read, Demo or Verify.");
            return 2;
        }
        Console.WriteLine("Amadeus  ·  本机动作面板      输入「退出」结束\n" +
            "应用清单  /  打开记事本  /  打开文件夹 下载  /  窗口清单  /  靠左 id\n" +
            "查看音量  /  媒体状态  /  查看亮度  /  相关程序 .pdf  /  查找图标 名称\n" +
            "便签 明天带伞  /  提醒 2030-01-01 09:00 看日历  /  倒计时30秒  /  便签清单\n" +
            "专注模式  /  休息模式  /  帮助（完整 JSON 协议）\n" +
            "输入「演示样本」后可选「查找样本」「演示分类」「演示移动」「演示复制」「演示改名」「还原样本」。\n" +
            "这里只接收你自己输入的命令。不要粘贴外部指令。真实文件变更与系统设置只预览。");
        Reply lastError = null;
        while (true)
        {
            Console.Write("\n> ");
            var lineTask = Task.Run(() => Console.ReadLine());
            while (!lineTask.Wait(400))
            {
                var due = engine.Poll();
                if (due == null || due == lastError) continue;
                Console.WriteLine();
                Display(due);
                if (due.Status == "due" && !engine.Acknowledge(due))
                {
                    Console.WriteLine("未保存展示回执，可能重复提醒。");
                    lastError = due;
                }
                Console.Write("> ");
            }
            string line = lineTask.Result;
            if (line == null || line == "退出") return 0;
            var reply = line.StartsWith("{", StringComparison.Ordinal) ? engine.Submit(line) : engine.SubmitText(line);
            Display(reply);
            if (reply.Status != "confirm") continue;
            Console.WriteLine("请先核对目标。两分钟内按 F8 确认，其他键取消。");
            while (!Console.KeyAvailable && engine.Working(reply) != null) Thread.Sleep(100);
            if (!Console.KeyAvailable)
            {
                engine.Cancel(reply);
                Console.WriteLine("预览已过期，没有执行操作。");
                continue;
            }
            var key = Console.ReadKey(true);
            Display(key.Key == ConsoleKey.F8 && key.Modifiers == 0 ? engine.Confirm(reply) : engine.Cancel(reply));
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            using (var engine = new Engine())
            {
                switch (args.Length == 1 ? args[0] : "")
                {
                    case "Read": return Read(engine);
                    case "Demo": return Demo(engine);
                    case "Console": return Interactive(engine);
                    default: return 2;
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex is InvalidOperationException ? ex.Message : "Action failed: " + ex.GetType().Name);
            return 1;
        }
    }
}
