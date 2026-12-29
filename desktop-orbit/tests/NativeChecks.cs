using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Amadeus.Orbit
{
    internal static class NativeChecks
    {
        static readonly string Out = AppDomain.CurrentDomain.BaseDirectory;
        static int passed;
        static void Check(bool result, string label)
        {
            if (!result) throw new InvalidOperationException(label);
            ++passed;
        }
        static void Export()
        {
            var icons = new List<OrbitItem>();
            // Synthetic, inert IDs for local screenshot fixtures only.
            int[] ids = { 94, 31, 3, 72, 71, 73, 8, 77, 105, 100, 16, 22, 23, 106, 40, 99, 96, 82, 47, 81, 95 };
            string[] labels = { "此电脑", "回收站", "文件夹", "图片", "音乐", "视频", "本地磁盘", "安全中心",
                "压缩文件", "相机", "打印机", "搜索", "帮助", "控制面板", "音频光盘", "手机", "用户", "软件", "锁定", "密钥", "笔记本" };
            for (int i = 0; i < ids.Length && icons.Count < 12; ++i)
            {
                string png;
                try { png = OrbitArt.Stock(ids[i]); }
                catch (InvalidOperationException) { continue; }
                if (icons.Any(x => x.icon == png)) continue;
                icons.Add(new OrbitItem(ids[i].ToString("x32", CultureInfo.InvariantCulture), labels[i],
                    i < 2 || ids[i] == 106 ? "system" : "shortcut", png));
            }
            Check(icons.Count == 12, "Need twelve unique stock icons, got " + icons.Count);
            string path = Path.Combine(Out, "icons.json");
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Refusing redirected output");
            File.WriteAllText(path, new JavaScriptSerializer().Serialize(icons), new UTF8Encoding(false));
            Console.WriteLine("PASS 12 distinct synthetic icon fixtures exported");
        }

        static void Verify()
        {
            var target = Path.Combine(Environment.SystemDirectory, "notepad.exe");
            using (var application = new HeldPath(target, Access.Image))
            {
                Check(OrbitArt.Extract(target, 0).StartsWith("data:image/png;base64,"), "Seed icon");
                VerifyReference(target);
            }
        }
        static void VerifyReference(string target)
        {
            var bytes = ReferenceLink.Build(target);
            Check(bytes.SequenceEqual(ReferenceLink.Build(target)), "OS reference is not deterministic");
            Check(ReferenceLink.Matches(bytes, bytes, target, "记事本"), "Reference structure");
            foreach (int offset in new[] { 0, 4, 20, 21, 22, 23, 24, 52, 60, 64, 78, bytes.Length - 1 })
            {
                var invalid = (byte[])bytes.Clone();
                invalid[offset] ^= 1;
                Check(!ReferenceLink.Matches(invalid, bytes, target, "记事本"), "Altered semantics accepted");
            }
            foreach (uint bit in new uint[] { 8, 32, 64, 0x200, 0x2000, 0x4000, 0x2000000 })
            {
                var invalid = (byte[])bytes.Clone();
                Buffer.BlockCopy(BitConverter.GetBytes(BitConverter.ToUInt32(bytes, 20) | bit), 0, invalid, 20, 4);
                Check(!ReferenceLink.Matches(invalid, bytes, target, "记事本"), "Unexpected link flag accepted");
            }
            int info = 78 + BitConverter.ToUInt16(bytes, 76);
            var network = (byte[])bytes.Clone();
            network[info + 8] = 2;
            Check(!ReferenceLink.Matches(network, bytes, target, "记事本") &&
                !ReferenceLink.Matches(bytes.Concat(new byte[4]).ToArray(), bytes, target, "记事本"),
                "Network or trailing extension accepted");

            string root = Path.Combine(Out, Guid.NewGuid().ToString("N"));
            if (Directory.Exists(root)) throw new InvalidOperationException("Test location occupied");
            Directory.CreateDirectory(root);
            var own = new Dictionary<string, string>();
            Action<string, byte[]> create = (leaf, contents) =>
            {
                string path = Path.Combine(root, leaf);
                using (var s = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    s.Write(contents, 0, contents.Length);
                using (var h = new HeldPath(path, Access.Metadata)) own.Add(path, h.Identity);
            };
            long time = 0;
            var sent = new List<string>();
            bool receipt = true;
            Func<string, bool> sink = route => { sent.Add(route); return receipt; };
            try
            {
                var previous = (byte[])bytes.Clone();
                previous[36] ^= 1; // Last access time only. No change to target.
                create("Notepad.lnk", previous);
                create("计算器.lnk", network); // Label and reference disagree.
                create("任意别名.lnk", bytes);
                using (var c = new OrbitCatalog(root, sink, () => time))
                using (var second = new OrbitCatalog(root, sink, () => time))
                {
                    // Extraction may update the application's last access time.
                    // Select one fixture first, then create a fresh exact link.
                    var warm = c.Enumerate().Single(x => x.name == "Notepad");
                    Check(c.Load(new[] { warm.id }).Length == 1, "Initial authorized app icon");
                    bytes = ReferenceLink.Build(target);
                    create("记事本.lnk", bytes);
                    var all = c.Enumerate();
                    Check(all.Length == 7 && all.All(x => x.icon == null && x.id.Length == 32) &&
                        all.Select(x => x.id).Distinct().Count() == all.Length, "Metadata list " + c.Warning);
                    string key = all.Single(x => x.name == "记事本").id;
                    string fallback = all.Single(x => x.name == "Notepad").id;
                    string computer = all.Single(x => x.name == "此电脑").id;
                    Check(second.Enumerate().Single(x => x.name == "记事本").id == key &&
                        c.Prepare(key).Status == "refused", "Stable opaque ID or default denial");
                    var icons = c.Load(new[] { key, key, fallback, computer, "arbitrary path" });
                    Check(icons.Length == 3 && icons.All(x => x.icon.StartsWith("data:image/png;base64,")) &&
                        !new JavaScriptSerializer().Serialize(icons).Contains("notepad.exe"), "Selected local art " + icons.Length + " " + c.Warning);
                    Check(c.Prepare("unknown").Status == "refused" && sent.Count == 0, "Unselected target");
                    var plan = c.Prepare(key);
                    Check(plan.Status == "confirm" && plan.Message.Contains("原快捷方式") &&
                        second.Confirm(plan).Status == "refused" && c.Cancel(plan).Status == "cancelled" &&
                        c.Confirm(plan).Status == "refused" && sent.Count == 0, "Cancellation or foreign plan " + plan.Status + " " + plan.Message);
                    plan = c.Prepare(key);
                    time += 120000;
                    Check(c.Confirm(plan).Status == "refused" && sent.Count == 0, "Expiration");
                    plan = c.Prepare(key);
                    Check(c.Confirm(plan).Status == "requested" && sent.Single() == "original" &&
                        c.Confirm(plan).Status == "refused", "Single original link request");
                    plan = c.Prepare(fallback);
                    Check(plan.Message.Contains("仅无参数") && c.Confirm(plan).Status == "requested" &&
                        sent.Last() == "target", "Disclosed constant-application fallback");
                    receipt = false;
                    Check(c.Confirm(c.Prepare(computer)).Status == "failed" && sent.Last() == "system",
                        "No simulated OS receipt must not mean success");
                    receipt = true;
                    plan = c.Prepare(key);
                    Check(c.Load(new string[0]).Length == 0 && c.Confirm(plan).Status == "refused" &&
                        c.Prepare(computer).Status == "refused", "Replacing grants invalidates pending plan");
                    var chosen = c.Load(all.Select(x => x.id).ToArray());
                    Check(chosen.Any(x => x.id == key) && !chosen.Any(x => x.name == "计算器" || x.name == "任意别名"),
                        "Alias or nonlocal link accepted");
                    plan = c.Prepare(key);
                    string source = Path.Combine(root, "记事本.lnk");
                    using (var stream = new FileStream(source, FileMode.Open, FileAccess.Write, FileShare.None))
                    { stream.Position = 20; stream.WriteByte((byte)(bytes[20] | 32)); }
                    using (var h = new HeldPath(source, Access.Metadata)) own[source] = h.Identity;
                    Check(c.Confirm(plan).Status == "failed" && sent.Count == 3 && c.Prepare(key).Status == "refused",
                        "Changed link must fail before launch and revoke selection");
                    var refreshed = c.Enumerate().Single(x => x.name == "记事本");
                    Check(c.Load(new[] { refreshed.id }).Length == 0 && sent.Count == 3,
                        "Argument-bearing link must not load");
                }
            }
            finally
            {
                foreach (var entry in own)
                {
                    using (var h = new HeldPath(entry.Key, Access.Metadata))
                        if (entry.Value != h.Identity) continue;
                    File.Delete(entry.Key);
                }
                if (!Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root, false);
            }
            Console.WriteLine("PASS synthetic shortcuts, original / target / system routes are stubs only");
        }

        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                if (args.Length > 1 || args.Length == 1 && args[0] != "--icons") return 2;
                Export();
                if (args.Length == 0) Verify();
                Console.WriteLine("PASS " + passed + " native checks");
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.GetType().Name + " " + e.Message);
                return 1;
            }
        }
    }
}
