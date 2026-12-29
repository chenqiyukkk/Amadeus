using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices.ComTypes;

namespace Amadeus.Orbit
{
    public sealed class OrbitPlan
    {
        public string Status { get; private set; }
        public string Message { get; private set; }
        public string Id { get; private set; }
        internal OrbitPlan(string state, string message, string key = null)
        { Status = state; Message = message; Id = key; }
    }

    public sealed class OrbitResult
    {
        public string Status { get; private set; }
        public string Message { get; private set; }
        internal OrbitResult(string state, string message) { Status = state; Message = message; }
    }

    // Native UI only. No JSON command parser or free-form path, arguments,
    // verb, PIDL, icon location, model response or web message is accepted.
    public sealed class OrbitCatalog : IDisposable
    {
        sealed class Entry
        {
            internal readonly string Id, Name, Path;
            internal readonly Guid Known;
            internal readonly int Stock;
            internal string Evidence;
            internal bool SystemItem { get { return Known != Guid.Empty; } }
            internal Entry(string name, string guid, int stock)
            { Name = name; Known = new Guid(guid); Stock = stock; Id = Key("system/" + guid); }
            internal Entry(string path, string identity)
            {
                Path = path; Name = System.IO.Path.GetFileNameWithoutExtension(path);
                Id = Key("lnk/" + identity + "/" + Name);
            }
            internal OrbitItem View(string icon)
            { return new OrbitItem(Id, Name, SystemItem ? "system" : "shortcut", icon); }
        }

        sealed class Application
        {
            internal readonly string Label, Path;
            internal readonly string[] Names;
            internal Application(string dir, string file, params string[] names)
            { Label = names[0]; Path = System.IO.Path.Combine(dir, file); Names = names; }
        }

        static IEnumerable<Application> Allowed()
        {
            string sys = Environment.SystemDirectory;
            yield return new Application(sys, "notepad.exe", "记事本", "Notepad");
            yield return new Application(sys, "calc.exe", "计算器", "Calculator");
            yield return new Application(sys, "mspaint.exe", "画图", "Paint");
            yield return new Application(sys, "charmap.exe", "字符映射表", "Character Map");
            foreach (string folder in new[] { "Program Files", "Program Files (x86)" })
            {
                string dir = Path.Combine(Path.GetPathRoot(sys), folder);
                yield return new Application(dir, @"Microsoft\Edge\Application\msedge.exe", "Microsoft Edge", "Edge");
                yield return new Application(dir, @"Google\Chrome\Application\chrome.exe", "Google Chrome", "Chrome");
                yield return new Application(dir, @"Mozilla Firefox\firefox.exe", "Mozilla Firefox", "Firefox");
                yield return new Application(dir, @"Microsoft Office\root\Office16\WINWORD.EXE", "Word", "Microsoft Word");
                yield return new Application(dir, @"Microsoft Office\root\Office16\EXCEL.EXE", "Excel", "Microsoft Excel");
                yield return new Application(dir, @"Microsoft Office\root\Office16\POWERPNT.EXE", "PowerPoint", "Microsoft PowerPoint");
                yield return new Application(dir, @"VideoLAN\VLC\vlc.exe", "VLC media player", "VLC 媒体播放器");
            }
        }

        static string Key(string text)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text)), 0, 16)
                    .Replace("-", "").ToLowerInvariant();
        }

        readonly object gate = new object();
        readonly Dictionary<string, Entry> offerings = new Dictionary<string, Entry>(StringComparer.Ordinal);
        readonly Dictionary<string, Entry> granted = new Dictionary<string, Entry>(StringComparer.Ordinal);
        // Bounded to this instance and fixed application resources. Avoid
        // repeatedly extracting the same icon (which can update last access).
        readonly Dictionary<string, string> resources = new Dictionary<string, string>();
        readonly Func<string, bool> testSink;
        readonly string fixture;
        readonly Func<long> clock;
        OrbitPlan pending;
        bool originalPending;
        long expires;
        bool busy, closed;
        public string Warning { get; private set; }

        public OrbitCatalog()
        {
            var timer = Stopwatch.StartNew();
            clock = () => timer.ElapsedMilliseconds;
            Warning = "";
        }

        // Harness only. An injected root always implies a non-native launch sink.
        internal OrbitCatalog(string root, Func<string, bool> sink, Func<long> elapsed) : this()
        {
            var output = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            Guid value;
            if (sink == null || elapsed == null || output.Name != "out" || output.Parent.Name != "native" ||
                output.Parent.Parent.Name != "desktop-orbit" || String.IsNullOrEmpty(root) ||
                Path.GetDirectoryName(root) != output.FullName.TrimEnd('\\') ||
                !Guid.TryParseExact(Path.GetFileName(root), "N", out value)) throw new ArgumentException();
            fixture = root; testSink = sink; clock = elapsed;
        }

        string Desktop()
        {
            if (fixture != null) return fixture;
            const Environment.SpecialFolderOption local = Environment.SpecialFolderOption.DoNotVerify;
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, local);
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory, local);
            if (String.IsNullOrEmpty(profile) || !String.Equals(desktop, Path.Combine(profile, "Desktop"),
                StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException();
            return desktop;
        }

        static bool NormalSession()
        {
            if (IntPtr.Size != 8 || Thread.CurrentThread.GetApartmentState() != ApartmentState.STA) return false;
            using (var id = WindowsIdentity.GetCurrent())
                return !id.IsSystem && !new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }

        public OrbitItem[] Enumerate()
        {
            return Enumerate(true);
        }

        public OrbitItem[] Enumerate(bool includePersonal)
        {
            lock (gate)
            {
                if (busy || closed) return new OrbitItem[0];
                busy = true;
                pending = null; offerings.Clear(); granted.Clear(); Warning = "";
                try
                {
                    if (!NormalSession()) { Warning = "需要普通用户的 Windows x64 STA 线程。"; return new OrbitItem[0]; }
                    foreach (var system in new[] {
                        new Entry("此电脑", "0AC0837C-BBF8-452A-850D-79D08E667CA7", 94),
                        new Entry("回收站", "B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC", 31),
                        new Entry("控制面板", "82A74AEB-AEB4-465C-A014-D097EE346D63", 106)
                    }) offerings.Add(system.Id, system);
                    if (!includePersonal) return offerings.Values.Select(x => x.View(null)).ToArray();
                    try
                    {
                        string root = Desktop();
                        using (var folder = new HeldPath(root, Access.Directory))
                        {
                            int count = 0;
                            foreach (string leaf in folder.Names())
                            {
                                if (++count > 512) { Warning = "只检查前 512 项，列表可能不完整。"; break; }
                                if (!leaf.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
                                    leaf.Length < 5 || leaf.Length > 124 || leaf.StartsWith(".", StringComparison.Ordinal) ||
                                    leaf.Contains("..") || leaf.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                                    leaf.Any(c => Char.IsControl(c) || Char.IsSurrogate(c) ||
                                        Char.GetUnicodeCategory(c) == UnicodeCategory.Format)) continue;
                                try
                                {
                                    string path = Path.Combine(root, leaf);
                                    using (var file = new HeldPath(path, Access.Metadata))
                                    {
                                        var entry = new Entry(path, file.Identity);
                                        offerings.Add(entry.Id, entry);
                                    }
                                }
                                catch (InvalidOperationException) { Warning = "已跳过无法核验的文件。"; }
                            }
                        }
                    }
                    catch { Warning = "个人桌面不可用或已重定向，仅提供可核实的项目。"; }
                    return offerings.Values.Select(x => x.View(null)).ToArray();
                }
                finally { busy = false; }
            }
        }

        // Only a native selection replaces the grant set. Items that fail
        // validation are omitted; the previous set never survives a refresh.
        public OrbitItem[] Load(string[] selectedIds)
        {
            lock (gate)
            {
                if (busy || closed) return new OrbitItem[0];
                busy = true;
                pending = null; granted.Clear(); Warning = "";
                try
                {
                    if (!NormalSession() || selectedIds == null || selectedIds.Length > 64)
                    { Warning = "请选择不超过 64 个有效项目。"; return new OrbitItem[0]; }
                    var items = new List<OrbitItem>();
                    foreach (string id in selectedIds.Distinct(StringComparer.Ordinal))
                    {
                        Entry entry;
                        if (id == null || !offerings.TryGetValue(id, out entry))
                        { Warning = "部分授权已失效，请重新勾选。"; continue; }
                        try
                        {
                            using (var check = new Target(this, entry))
                            {
                                var view = entry.View(check.Icon(resources));
                                entry.Evidence = check.Evidence;
                                granted.Add(id, entry);
                                items.Add(view);
                            }
                        }
                        catch { Warning = "已跳过名称不符、附加参数、非白名单、无法核验或没有可用本机图标的项目。"; }
                    }
                    return items.ToArray();
                }
                finally { busy = false; }
            }
        }

        public OrbitPlan Prepare(string id)
        {
            lock (gate)
            {
                if (busy || closed) return new OrbitPlan("refused", "当前会话不可用。");
                pending = null;
                Entry entry;
                if (id == null || !granted.TryGetValue(id, out entry) || !NormalSession())
                    return new OrbitPlan("refused", "请先在本机勾选此项目。");
                busy = true;
                try
                {
                    using (var check = new Target(this, entry))
                    {
                        if (entry.Evidence != check.Evidence) throw new InvalidOperationException();
                        originalPending = check.Original;
                        expires = clock() + 120000;
                        return pending = new OrbitPlan("confirm", check.Describe(), id);
                    }
                }
                catch { granted.Remove(id); return new OrbitPlan("failed", "项目已变化或无法核验，请重新授权。"); }
                finally { busy = false; }
            }
        }

        public OrbitResult Cancel(OrbitPlan plan)
        {
            lock (gate)
            {
                if (busy || closed || plan == null || pending != plan) return Refused();
                pending = null;
                return new OrbitResult("cancelled", "已取消，没有请求打开。");
            }
        }
        static OrbitResult Refused() { return new OrbitResult("refused", "计划未授权、已过期或已处理。"); }
        public OrbitResult Confirm(OrbitPlan plan)
        {
            lock (gate)
            {
                if (busy || closed || plan == null || plan != pending) return Refused();
                pending = null;
                Entry entry;
                if (clock() >= expires || !NormalSession() || !granted.TryGetValue(plan.Id, out entry)) return Refused();
                busy = true;
                try
                {
                    using (var check = new Target(this, entry))
                    {
                        if (check.Evidence != entry.Evidence || originalPending != check.Original ||
                            closed || clock() >= expires) throw new InvalidOperationException();
                        if (check.Request(testSink))
                            return new OrbitResult("requested", "系统已接受打开请求，未核实窗口是否出现。");
                        return new OrbitResult("failed", "没有收到系统接受打开请求的回执。");
                    }
                }
                catch { granted.Remove(plan.Id); return new OrbitResult("failed", "无法核验项目或打开结果，请重新授权。"); }
                finally { busy = false; }
            }
        }
        public void Dispose()
        {
            lock (gate) { closed = true; pending = null; granted.Clear(); offerings.Clear(); resources.Clear(); }
        }

        sealed class Target : IDisposable
        {
            readonly Entry entry;
            readonly Application app;
            readonly bool original;
            internal bool Original { get { return original; } }
            readonly HeldPath link;
            HeldPath image;
            internal readonly string Evidence;

            internal Target(OrbitCatalog catalog, Entry selected)
            {
                entry = selected;
                if (entry.SystemItem) { Evidence = selected.Id; return; }
                try
                {
                    if (Path.GetDirectoryName(entry.Path) != catalog.Desktop()) throw new InvalidOperationException();
                    // Before asking for any data access, recheck that a pending
                    // grant was not replaced by an offline file or a link.
                    using (var metadata = new HeldPath(entry.Path, Access.Metadata))
                    {
                        if (new Entry(entry.Path, metadata.Identity).Id != entry.Id) throw new InvalidOperationException();
                        link = new HeldPath(entry.Path, Access.Link);
                        if (metadata.Identity != link.Identity) throw new InvalidOperationException();
                    }
                    var bytes = link.Read();
                    foreach (var approved in Allowed().Where(x => x.Names.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)))
                    {
                        try { image = new HeldPath(approved.Path, Access.Image); }
                        catch (InvalidOperationException) { continue; }
                        var expected = ReferenceLink.Build(approved.Path);
                        if (!ReferenceLink.Matches(bytes, expected, approved.Path, entry.Name))
                        { image.Dispose(); image = null; continue; }
                        app = approved;
                        original = bytes.SequenceEqual(expected);
                        using (var hash = SHA256.Create())
                            Evidence = Key(entry.Id + "/" + BitConverter.ToString(hash.ComputeHash(bytes)) +
                                "/" + image.Identity + "/" + approved.Path);
                        return;
                    }
                    throw new InvalidOperationException();
                }
                catch { Dispose(); throw; }
            }
            internal string Icon(Dictionary<string, string> cache)
            {
                if (entry.SystemItem) return OrbitArt.Stock(entry.Stock);
                string id = Key(app.Path + "/" + image.Identity), icon;
                if (cache.TryGetValue(id, out icon)) return icon;
                icon = OrbitArt.Extract(app.Path, 0);
                if (cache.Count >= 20) cache.Clear();
                cache[id] = icon;
                return icon;
            }
            internal string Describe()
            {
                if (entry.SystemItem) return "打开 Windows 系统项目「" + entry.Name + "」？";
                string prompt = "个人桌面「" + entry.Name + ".lnk」对应「" + app.Label + "」。";
                return prompt + (original ? "已与新建的无参数引用逐字节核对。确定打开原快捷方式？" :
                    "仅无参数启动核实的应用，不执行快捷方式或其附加内容。确定继续？");
            }
            internal bool Request(Func<string, bool> sink)
            {
                if (sink != null) return sink(entry.SystemItem ? "system" : original ? "original" : "target");
                if (entry.SystemItem) return Shell.OpenKnown(entry.Known);
                if (original) return Shell.OpenLink(entry.Path);
                using (var process = Process.Start(new ProcessStartInfo(app.Path) {
                    UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(app.Path), Arguments = ""
                })) return process != null;
            }
            public void Dispose()
            {
                if (image != null) image.Dispose();
                if (link != null) link.Dispose();
            }
        }

        static class Shell
        {
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            struct ExecuteInfo
            {
                internal int Size, Mask;
                internal IntPtr Owner;
                internal string Verb, File, Parameters, Directory;
                internal int Show;
                internal IntPtr Instance, List, ClassName, ClassKey;
                internal uint HotKey;
                internal IntPtr Icon, Process;
            }
            [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            static extern bool ShellExecuteExW(ref ExecuteInfo info);
            [DllImport("shell32.dll")] static extern int SHGetKnownFolderIDList(ref Guid id, int flags, IntPtr user, out IntPtr list);
            [DllImport("shell32.dll")] static extern void ILFree(IntPtr list);

            static bool Open(string file, IntPtr list)
            {
                var info = new ExecuteInfo { Size = Marshal.SizeOf(typeof(ExecuteInfo)),
                    Mask = 0x400 | 0x100 | (list == IntPtr.Zero ? 0 : 4), Verb = "open", File = file,
                    Directory = Environment.SystemDirectory, Show = 1, List = list };
                return ShellExecuteExW(ref info);
            }
            internal static bool OpenLink(string checkedLink) { return Open(checkedLink, IntPtr.Zero); }
            internal static bool OpenKnown(Guid id)
            {
                IntPtr list = IntPtr.Zero;
                try
                {
                    return SHGetKnownFolderIDList(ref id, 0, IntPtr.Zero, out list) == 0 &&
                        list != IntPtr.Zero && Open(null, list);
                }
                finally { if (list != IntPtr.Zero) ILFree(list); }
            }
        }
    }

    internal enum Access { Directory, Metadata, Link, Image }

    // Traverse one component at a time from a local hard-disk root. Retain
    // every handle until the caller finishes, denying delete/rename sharing
    // on every component and write sharing on the link and executable.
    internal sealed class HeldPath : IDisposable
    {
        readonly List<SafeFileHandle> held = new List<SafeFileHandle>();
        readonly Access access;
        readonly int size;
        internal readonly string Identity;
        SafeFileHandle Last { get { return held[held.Count - 1]; } }
        internal HeldPath(string path, Access kind)
        {
            access = kind;
            if (path.Length < 4 || path.Length >= 260 || path[1] != ':' || path[2] != '\\' ||
                path.IndexOf(':', 2) >= 0 || path.Contains("/") || Path.GetFullPath(path) != path ||
                path.IndexOfAny(new [] { '%', '"' }) >= 0) throw new InvalidOperationException();
            string root = path.Substring(0, 3);
            if (GetDriveTypeW(root) != 3) throw new InvalidOperationException();
            try
            {
                held.Add(CreateFileW(root, 0x1000a0, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero));
                if (Last.IsInvalid) throw new InvalidOperationException("Volume unavailable");
                string expected = Final(Last);
                if (!System.Text.RegularExpressions.Regex.IsMatch(expected, @"\A\\Device\\HarddiskVolume[0-9]+\\\z"))
                    throw new InvalidOperationException("Local volume required");
                string[] parts = path.Substring(3).Split('\\');
                for (int i = 0; i < parts.Length; ++i)
                {
                    string name = parts[i];
                    bool last = i == parts.Length - 1, directory = !last || kind == Access.Directory;
                    if (name.Length == 0 || name.Trim() != name || name.EndsWith(".", StringComparison.Ordinal) ||
                        name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new InvalidOperationException();
                    uint extra = directory ? (last ? 0x21u : 0x20u) :
                        kind == Access.Link ? 1u : kind == Access.Image ? 0x20u : 0;
                    held.Add(Child(Last, name, directory, extra));
                    expected += (i == 0 ? "" : "\\") + name;
                    byte[] facts = new byte[52];
                    if (!GetFileInformationByHandle(Last, facts) ||
                        !String.Equals(expected, Final(Last), StringComparison.OrdinalIgnoreCase) ||
                        (BitConverter.ToUInt32(facts, 0) & (0x10 | 2 | 4 | 0x400 | 0x1000 | 0x4000 | 0x40000 | 0x400000))
                        != (directory ? 0x10 : 0)) throw new InvalidOperationException("Path check at " + i);
                    if (directory) continue;
                    size = BitConverter.ToInt32(facts, 36);
                    if (BitConverter.ToUInt64(facts, 44) == 0 || (kind != Access.Image &&
                        (BitConverter.ToUInt32(facts, 40) != 1 || BitConverter.ToUInt32(facts, 32) != 0 ||
                         size < 76 || size > 65536))) throw new InvalidOperationException("Unexpected file metadata");
                    Array.Clear(facts, 12, 8); // Last access is volatile and not an identity signal.
                    Identity = BitConverter.ToString(facts);
                }
            }
            catch { Dispose(); throw; }
        }

        internal byte[] Read()
        {
            if (access != Access.Link) throw new InvalidOperationException();
            var bytes = new byte[size];
            int count;
            if (!ReadFile(Last, bytes, size, out count, IntPtr.Zero) || count != size)
                throw new InvalidOperationException("Read failed");
            return bytes;
        }
        internal IEnumerable<string> Names()
        {
            if (access != Access.Directory) throw new InvalidOperationException();
            var data = new byte[4096];
            byte restart = 1;
            while (true)
            {
                Status io;
                uint status = NtQueryDirectoryFile(Last, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out io,
                    data, data.Length, 1, 1, IntPtr.Zero, restart);
                restart = 0;
                if (status == 0x80000006) yield break;
                int length = BitConverter.ToInt32(data, 60);
                if (status != 0 || length < 2 || length > 510 || length % 2 != 0 || io.Bytes.ToInt64() < length + 64)
                    throw new InvalidOperationException();
                string name = Encoding.Unicode.GetString(data, 64, length);
                if (name != "." && name != "..") yield return name;
            }
        }
        static string Final(SafeFileHandle handle)
        {
            var value = new StringBuilder(1024);
            uint length = GetFinalPathNameByHandleW(handle, value, value.Capacity, 2);
            if (length == 0 || length >= value.Capacity) throw new InvalidOperationException();
            return value.ToString();
        }
        static SafeFileHandle Child(SafeFileHandle parent, string name, bool directory, uint extra)
        {
            var text = new NativeString { Length = (ushort)(name.Length * 2), Capacity = (ushort)(name.Length * 2 + 2),
                Buffer = Marshal.StringToHGlobalUni(name) };
            var attrs = new Attributes { Length = Marshal.SizeOf(typeof(Attributes)), Flags = 0x40,
                Parent = parent.DangerousGetHandle() };
            try
            {
                attrs.Name = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeString)));
                Marshal.StructureToPtr(text, attrs.Name, false);
                Status io;
                SafeFileHandle next;
                uint result = NtCreateFile(out next, 0x100080u | extra, ref attrs, out io, IntPtr.Zero, 0,
                    directory ? 3u : 1u, 1, 0x00200020u | (directory ? 1u : 0x40u), IntPtr.Zero, 0);
                if (result == 0 && !next.IsInvalid) return next;
                if (next != null) next.Dispose();
                throw new InvalidOperationException("Component status " + result.ToString("x8"));
            }
            finally
            {
                GC.KeepAlive(parent);
                Marshal.FreeHGlobal(attrs.Name);
                Marshal.FreeHGlobal(text.Buffer);
            }
        }
        public void Dispose()
        {
            for (int i = held.Count - 1; i >= 0; --i) held[i].Dispose();
            held.Clear();
        }
        [StructLayout(LayoutKind.Sequential)] struct Status { internal IntPtr Code, Bytes; }
        [StructLayout(LayoutKind.Sequential)] struct NativeString { internal ushort Length, Capacity; internal IntPtr Buffer; }
        [StructLayout(LayoutKind.Sequential)] struct Attributes
        {
            internal int Length;
            internal IntPtr Parent, Name;
            internal uint Flags;
            internal IntPtr Security, Quality;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern uint GetDriveTypeW(string root);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern SafeFileHandle CreateFileW(string path, int access, int share, IntPtr attrs, int mode, int flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder result, int capacity, int flags);
        [DllImport("kernel32.dll")] static extern bool GetFileInformationByHandle(SafeFileHandle handle, [Out] byte[] facts);
        [DllImport("kernel32.dll")] static extern bool ReadFile(SafeFileHandle handle, [Out] byte[] data, int length, out int count, IntPtr async);
        [DllImport("ntdll.dll")] static extern uint NtCreateFile(out SafeFileHandle handle, uint access,
            ref Attributes attrs, out Status status, IntPtr allocation, uint attr, uint share, int mode, uint options, IntPtr ea, int eaLength);
        [DllImport("ntdll.dll")] static extern uint NtQueryDirectoryFile(SafeFileHandle signal, IntPtr evt, IntPtr apc,
            IntPtr context, out Status status, [Out] byte[] data, int size, int kind, byte single, IntPtr filter, byte restart);
    }

    // Never load an untrusted link into COM. Ask the OS to construct a fresh
    // argument-free reference for an already checked constant executable.
    internal static class ReferenceLink
    {
        // Compare opaque IDList and complete LinkInfo directly, including the
        // local volume and path fields. No link-supplied path is ever resolved.
        // A differing link can only suggest a direct launch if all differences
        // are bounded, non-executable metadata. Unknown flags/blocks fail closed.
        internal static bool Matches(byte[] source, byte[] expected, string target, string label)
        {
            if (source.Length < 80 || expected.Length < 80 || BitConverter.ToUInt32(expected, 20) != 0x83 ||
                (BitConverter.ToUInt32(source, 20) & ~0x14u) != 0x83 ||
                !Equal(source, 0, expected, 0, 20) || !Equal(source, 24, expected, 24, 4) ||
                !Equal(source, 52, expected, 52, 24)) return false;
            int info = 78 + BitConverter.ToUInt16(expected, 76);
            if (info > expected.Length - 28 || BitConverter.ToUInt32(expected, info + 8) != 1) return false;
            int length = BitConverter.ToInt32(expected, info);
            if (length < 28 || length > expected.Length - info - 4) return false;
            int end = info + length;
            if (!Equal(source, 76, expected, 76, end - 76)) return false;
            int offset = end;
            if ((source[20] & 4) != 0 && !StringField(source, ref offset, label)) return false;
            if ((source[20] & 16) != 0 && !StringField(source, ref offset, Path.GetDirectoryName(target))) return false;
            int remaining = source.Length - offset;
            return (remaining == 4 && BitConverter.ToUInt32(source, offset) == 0) ||
                (remaining == expected.Length - end && Equal(source, offset, expected, end, remaining));
        }
        static bool Equal(byte[] a, int start, byte[] b, int from, int length)
        {
            if (start + length > a.Length || from + length > b.Length) return false;
            for (int i = 0; i < length; ++i) if (a[start + i] != b[from + i]) return false;
            return true;
        }
        static bool StringField(byte[] bytes, ref int offset, string expected)
        {
            if (offset + 2 > bytes.Length) return false;
            int length = BitConverter.ToUInt16(bytes, offset) * 2;
            offset += 2;
            if (offset + length > bytes.Length || !String.Equals(Encoding.Unicode.GetString(bytes, offset, length),
                expected, StringComparison.OrdinalIgnoreCase)) return false;
            offset += length;
            return true;
        }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath(); void GetIDList(); void SetIDList(); void GetDescription(); void SetDescription();
            void GetWorkingDirectory(); void SetWorkingDirectory(); void GetArguments(); void SetArguments();
            void GetHotkey(); void SetHotkey(); void GetShowCmd(); void SetShowCmd(); void GetIconLocation();
            void SetIconLocation(); void SetRelativePath(); void Resolve();
            [PreserveSig] int SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("00000109-0000-0000-C000-000000000046")]
        interface IPersistStream
        {
            void GetClassID(); void IsDirty(); void Load();
            [PreserveSig] int Save(IStream stream, [MarshalAs(UnmanagedType.Bool)] bool clearDirty);
            void GetSizeMax();
        }
        [DllImport("ole32.dll")] static extern int CreateStreamOnHGlobal(IntPtr data, bool release, out IStream stream);
        internal static byte[] Build(string target)
        {
            object link = null;
            IStream stream = null;
            IntPtr count = Marshal.AllocHGlobal(4);
            try
            {
                link = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
                if (((IShellLinkW)link).SetPath(target) != 0 ||
                    CreateStreamOnHGlobal(IntPtr.Zero, true, out stream) != 0 ||
                    ((IPersistStream)link).Save(stream, false) != 0) throw new InvalidOperationException();
                System.Runtime.InteropServices.ComTypes.STATSTG stat;
                stream.Stat(out stat, 1);
                if (stat.cbSize < 76 || stat.cbSize > 65536) throw new InvalidOperationException();
                var data = new byte[(int)stat.cbSize];
                stream.Seek(0, 0, IntPtr.Zero);
                stream.Read(data, data.Length, count);
                if (Marshal.ReadInt32(count) != data.Length) throw new InvalidOperationException();
                return data;
            }
            finally
            {
                if (stream != null) Marshal.ReleaseComObject(stream);
                if (link != null) Marshal.ReleaseComObject(link);
                Marshal.FreeHGlobal(count);
            }
        }
    }

    public sealed class OrbitItem
    {
        public string id { get; private set; }
        public string name { get; private set; }
        public string kind { get; private set; }
        public string icon { get; private set; }
        internal OrbitItem(string key, string label, string type, string png)
        { id = key; name = label; kind = type; icon = png; }
    }

    internal static class OrbitArt
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct StockInfo
        {
            internal int Size;
            internal IntPtr Icon;
            internal int ImageIndex, IconIndex;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] internal string Path;
        }

        [DllImport("shell32.dll")] static extern int SHGetStockIconInfo(int id, int flags, ref StockInfo info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint PrivateExtractIconsW(string path, int index, int width, int height,
            out IntPtr handle, IntPtr ids, uint count, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

        internal static string Stock(int index)
        {
            // Ask for a location only. Never pass a path supplied by a .lnk.
            var info = new StockInfo { Size = Marshal.SizeOf(typeof(StockInfo)) };
            if (SHGetStockIconInfo(index, 0, ref info) != 0 || String.IsNullOrEmpty(info.Path))
                throw new InvalidOperationException();
            string leaf = Path.GetFileName(info.Path);
            if (!new[] { "imageres.dll", "shell32.dll", "ddores.dll", "networkexplorer.dll", "netshell.dll" }
                .Contains(leaf, StringComparer.OrdinalIgnoreCase) ||
                !String.Equals(Path.Combine(Environment.SystemDirectory, leaf), info.Path, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException();
            try { return Extract(info.Path, info.IconIndex); }
            catch (InvalidOperationException)
            {
                // SIID_SETTINGS can have a valid stock location but all-transparent
                // pixels at every size. Use Control Panel's built-in icon, retaining
                // the same alpha check. No file from a shortcut is read or run.
                if (index != 106) throw;
                return Extract(Path.Combine(Environment.SystemDirectory, "control.exe"), 0);
            }
        }

        internal static string Extract(string path, int index)
        {
            foreach (var size in new[] { 128, 64, 48, 32 })
            {
                var result = TrySize(path, index, size);
                if (result != null) return result;
            }
            throw new InvalidOperationException();
        }
        static string TrySize(string path, int index, int size)
        {
            IntPtr icon = IntPtr.Zero;
            try
            {
                if (PrivateExtractIconsW(path, index, size, size, out icon, IntPtr.Zero, 1, 0) != 1 ||
                    icon == IntPtr.Zero) return null;
                using (var image = Icon.FromHandle(icon))
                using (var bitmap = image.ToBitmap())
                using (var stream = new MemoryStream())
                {
                    int visible = 0;
                    for (int y = 0; y < bitmap.Height; ++y)
                        for (int x = 0; x < bitmap.Width; ++x)
                            if (bitmap.GetPixel(x, y).A > 64) ++visible;
                    if (visible < Math.Max(64, bitmap.Height * bitmap.Width / 25)) return null;
                    bitmap.Save(stream, ImageFormat.Png);
                    return "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());
                }
            }
            finally { if (icon != IntPtr.Zero) DestroyIcon(icon); }
        }
    }
}
