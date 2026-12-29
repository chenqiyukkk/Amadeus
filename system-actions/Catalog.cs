using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Amadeus
{
    internal sealed partial class Organization
    {
        // Only called for constants derived from Windows directories. Reuse the
        // same local-volume, no-reparse, final-name traversal as Organization.
        internal static SafeFileHandle PinLocation(string path)
        {
            return OpenChain(path, false);
        }

        internal static SafeFileHandle HoldImage(string path)
        {
            // FILE_EXECUTE and share-read only during the final identity check
            // and CreateProcess. No bytes, executable name or arguments from a link.
            var handle = CreateFileW(path, Attributes | 0x20, 1, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
            if (handle.IsInvalid) { handle.Dispose(); throw Blocked(); }
            return handle;
        }

        internal static string LocationIdentity(string path, bool folder)
        {
            try
            {
                using (var parent = PinLocation(folder ? path : Path.GetDirectoryName(path)))
                using (var leaf = folder ? null : Child(parent, Path.GetFileName(path), false, false, false))
                {
                    var h = leaf ?? parent;
                    NativeInfo info = Info(h);
                    if ((info.Attr & (Folder | Unsafe)) != (folder ? Folder : 0u)) return null;
                    var final = new StringBuilder(512);
                    uint n = GetFinalPathNameByHandleW(h, final, final.Capacity, 0);
                    if (n == 0 || n >= final.Capacity ||
                        !String.Equals(final.ToString(), @"\\?\" + path, StringComparison.OrdinalIgnoreCase)) return null;
                    var bytes = new byte[52];
                    if (!LocationInfo(h, bytes)) return null;
                    // Exclude last access time and directory contents changing during a preview.
                    return BitConverter.ToString(bytes, 28, 4) + BitConverter.ToString(bytes, 44, 8) +
                           BitConverter.ToString(bytes, 4, 8) + (folder ? "" : BitConverter.ToString(bytes, 20, 8));
                }
            }
            catch (InvalidOperationException) { return null; }
        }

        [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandle")]
        static extern bool LocationInfo(SafeFileHandle h, [Out] byte[] info);
    }
}

namespace Amadeus.Actions
{
    internal sealed class Catalog
    {
        sealed class Item
        {
            internal readonly string Id, Name, Leaf, Extensions;
            internal readonly string[] Paths;
            internal readonly Guid Known;
            internal bool Folder { get { return Known != Guid.Empty; } }
            internal Item(string id, string name, string ext, params string[] paths)
            { Id = id; Name = name; Extensions = ext; Paths = paths; }
            internal Item(string id, string name, Guid known, string leaf)
            { Id = id; Name = name; Known = known; Leaf = leaf; }
        }

        static string[] Installed(string suffix)
        {
            return new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
                .Select(Special).Where(p => !String.IsNullOrEmpty(p)).Distinct()
                .Select(p => Path.Combine(p, suffix)).ToArray();
        }

        static string Special(Environment.SpecialFolder key)
        { return Environment.GetFolderPath(key, Environment.SpecialFolderOption.DoNotVerify); }

        static readonly Item[] Apps = {
            new Item("notepad", "记事本", ".txt .log .md .csv .json", Path.Combine(Environment.SystemDirectory,"notepad.exe")),
            new Item("calculator", "计算器", "", Path.Combine(Environment.SystemDirectory,"calc.exe")),
            new Item("paint", "画图", ".png .bmp .jpg .jpeg .gif", Path.Combine(Environment.SystemDirectory,"mspaint.exe")),
            new Item("charmap", "字符映射表", "", Path.Combine(Environment.SystemDirectory,"charmap.exe")),
            new Item("edge", "Microsoft Edge", ".pdf .html .htm", Installed(@"Microsoft\Edge\Application\msedge.exe")),
            new Item("chrome", "Google Chrome", ".pdf .html .htm", Installed(@"Google\Chrome\Application\chrome.exe")),
            new Item("firefox", "Firefox", ".pdf .html .htm", Installed(@"Mozilla Firefox\firefox.exe")),
            new Item("word", "Word", ".doc .docx .rtf", Installed(@"Microsoft Office\root\Office16\WINWORD.EXE")),
            new Item("excel", "Excel", ".xls .xlsx .csv", Installed(@"Microsoft Office\root\Office16\EXCEL.EXE")),
            new Item("powerpoint", "PowerPoint", ".ppt .pptx", Installed(@"Microsoft Office\root\Office16\POWERPNT.EXE")),
            new Item("vlc", "VLC", ".mp4 .mkv .wav .mp3 .flac", Installed(@"VideoLAN\VLC\vlc.exe"))
        };
        static readonly Item[] Folders = {
            new Item("downloads", "下载", new Guid("374DE290-123F-4565-9164-39C4925E467B"), "Downloads"),
            new Item("documents", "文档", new Guid("FDD39AD0-238F-46AF-ADB4-6C85480369C7"), "Documents"),
            new Item("pictures", "图片", new Guid("33E28130-4E1E-4676-835A-98395C3BC3BB"), "Pictures"),
            new Item("music", "音乐", new Guid("4BD8D571-6D19-48D3-BE97-422220080E43"), "Music"),
            new Item("videos", "视频", new Guid("18989B1D-99B5-455B-841C-AB7C74E4DDFC"), "Videos")
        };
        internal static bool HasApp(string id) { return Apps.Any(x => x.Id == id); }
        internal static bool HasFolder(string id) { return Folders.Any(x => x.Id == id); }
        internal static string Exact(string name, bool folder)
        {
            var result = (folder ? Folders : Apps).Where(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                || x.Id.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
            return result.Length == 1 ? result[0].Id : null;
        }

        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr user, out IntPtr path);
        static string LocalFolder(Item item)
        {
            var id = item.Known;
            IntPtr p = IntPtr.Zero;
            try
            {
                if (SHGetKnownFolderPath(ref id, 0x4000, IntPtr.Zero, out p) != 0 || p == IntPtr.Zero) return null;
                string path = Marshal.PtrToStringUni(p);
                string home = Special(Environment.SpecialFolder.UserProfile);
                if (String.IsNullOrEmpty(home) || String.IsNullOrEmpty(path) || !Request.ValidText(path, 240) ||
                    path.IndexOfAny("\",%".ToCharArray()) >= 0 ||
                    !String.Equals(path, Path.Combine(home, item.Leaf), StringComparison.OrdinalIgnoreCase)) return null;
                return path;
            }
            finally { if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p); }
        }

        static string Resolve(Item item, out string identity)
        {
            identity = null;
            foreach (var p in item.Folder ? new[] { LocalFolder(item) } : item.Paths)
            {
                if (p == null) continue;
                var stamp = Organization.LocationIdentity(p, item.Folder);
                if (stamp != null) { identity = stamp; return p; }
            }
            return null;
        }

        internal sealed class Entry
        {
            public string id { get; internal set; }
            public string name { get; internal set; }
        }
        static Reply List(bool folder, string extension)
        {
            var found = new List<Entry>();
            foreach (var item in folder ? Folders : Apps)
            {
                string stamp;
                if (extension != null && !item.Extensions.Split(' ').Contains(extension, StringComparer.OrdinalIgnoreCase)) continue;
                if (Resolve(item, out stamp) != null) found.Add(new Entry { id = item.Id, name = item.Name });
            }
            return Reply.Read(found.Count == 0 ? "没有匹配的可用白名单项。" :
                folder ? "可打开的本机标准文件夹。未列举里面的文件。" :
                extension != null ? "按扩展名建议的程序。只启动程序，不传入文件。" :
                "在固定位置核验到的白名单程序。请按唯一 id 选择。", found);
        }

        static Reply Icons(string name)
        {
            if (name != null && (!SystemRequest.SafeName(name) || !ShellItems.ValidName(
                    name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? name : name + ".lnk")))
                return Reply.Refuse("请指定一个确切的个人桌面快捷方式名称。");
            string warning;
            var links = ShellItems.Enumerate(name ?? "", out warning);
            try
            {
                if (links.Count == 0 && !String.IsNullOrEmpty(warning)) return Reply.Fail(warning);
                if (name != null && links.Count > 1) return Reply.Clarify("同名项无法区分，请在桌面核对。");
                if (name != null && links.Count == 0) return Reply.Noop("没有匹配的个人桌面快捷方式。");
                var rows = links.Select(x => new {
                    name = x.Name,
                    x = x.Position.HasValue ? (int?)x.Position.Value.X : null,
                    y = x.Position.HasValue ? (int?)x.Position.Value.Y : null,
                    // A name suggests an app. It never establishes the .lnk target.
                    suggestedApp = Exact(Path.GetFileNameWithoutExtension(x.Name), false)
                }).ToArray();
                return Reply.Read(rows.Length == 0 ? "未找到合格的个人桌面快捷方式。" :
                    warning + "同名程序仅作提示，需另行选择。", rows);
            }
            finally { foreach (var x in links) x.Dispose(); }
        }

        readonly Func<string, string, bool> start;
        internal Catalog() : this(Start) { }
        internal Catalog(Func<string, string, bool> invoke) { start = invoke; }

        static bool Start(string exe, string folder)
        {
            var psi = new ProcessStartInfo {
                FileName = exe, UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe),
                Arguments = folder == null ? "" : "\"" + folder + "\""
            };
            using (var process = Process.Start(psi)) return process != null;
        }

        internal Reply Plan(Request r)
        {
            switch (r.Action)
            {
                case "app.list": return List(false, null);
                case "app.related": return List(false, r.Text("ext"));
                case "folder.list": return List(true, null);
                case "icon.list": case "icon.find": return Icons(r.Text("name"));
                case "app.open": case "folder.open": break;
                default: return Reply.Refuse("不支持此操作。");
            }
            var item = (r.Action == "app.open" ? Apps : Folders).Single(x => x.Id == r.Text("id"));
            string identity;
            var path = Resolve(item, out identity);
            if (path == null) return Reply.Fail("未安装、目录已重定向，或无法核实本机位置。");
            string exe = item.Folder ? Path.Combine(Special(Environment.SpecialFolder.Windows), "explorer.exe") : path;
            string image = Organization.LocationIdentity(exe, false);
            if (image == null) return Reply.Fail("无法核实启动程序。");
            return Reply.Ask("请求打开「" + item.Name + "」？可能切换前台。", () => {
                string now;
                if (Resolve(item, out now) != path || now != identity || Organization.LocationIdentity(exe, false) != image)
                    return Reply.Fail("位置或对象已变化，请重新选择。");
                using (Organization.HoldImage(exe))
                {
                    if (Organization.LocationIdentity(exe, false) != image)
                        return Reply.Fail("启动程序在确认时发生变化。");
                    return start(exe, item.Folder ? path : null) ?
                        Reply.Pending("已发出启动请求，尚未核实窗口是否打开。") : Reply.Fail("未能创建进程。");
                }
            }, new { id = item.Id, name = item.Name, path });
        }
    }
}
