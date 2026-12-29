using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Amadeus.Actions;

namespace Amadeus.Actions
{
    internal sealed class FileActions : IDisposable
    {
        readonly Organization.FileSession files = new Organization.FileSession();
        internal Reply Plan(Request request) { return files.Prepare(request); }
        internal string SampleCommand(string text) { return files.SampleCommand(text); }
        public void Dispose() { files.Dispose(); }
    }
}

namespace Amadeus
{
    // Build links the host source as a partial class. Keep its path policy,
    // pinned directory traversal, single-object rename and handle-only cleanup.
    internal sealed partial class Organization
    {
        internal sealed class FileSession : IDisposable
        {
            const string Original = "旅途清单.txt";
            const string Archive = "归档";
            static readonly byte[] Content = Encoding.UTF8.GetBytes("合成清单：地图、车票、水壶。\r\n");
            static readonly Regex Sensitive = new Regex(
                @"(?:wechat|weixin|tencent files|telegram desktop|chats?|聊天|口令|助记词|私钥|密保|密码|\.env(?:\.|$)|\.(?:pfx|p12|pem|key|kdbx?|db|sqlite3?)\z)", Ignore);
            readonly object gate = new object();
            Organization owner;
            SafeFileHandle source, archive, category;
            string home;
            bool closed, locked;
            ChangePlan undo;

            internal string SampleCommand(string text)
            {
                if (owner == null || closed) return null;
                var json = new System.Web.Script.Serialization.JavaScriptSerializer();
                if (text == "演示移动" || text == "演示复制")
                    return json.Serialize(new { action = text == "演示移动" ? "file.move" : "file.copy",
                        dir = home, name = Original, to = Path.Combine(home, Archive) });
                if (text == "演示分类") return json.Serialize(new { action = "file.classify", dir = home, name = Original });
                if (text == "演示改名") return json.Serialize(new { action = "file.rename", dir = home, name = Original, newName = "旅行计划.txt" });
                if (text == "查找样本") return json.Serialize(new { action = "file.search", dir = home, ext = ".txt" });
                return null;
            }

            sealed class ChangePlan
            {
                internal string Path, Name;
                internal SafeFileHandle Parent, Copy;
                internal bool IsCopy;
            }

            static string DirectoryName(string path)
            {
                string dir = Validate(path);
                if (dir.Substring(3).Split('\\').Any(s => Sensitive.IsMatch(s) || !SystemRequest.SafeName(s)))
                    throw Blocked();
                return dir;
            }

            static bool Plain(string name)
            {
                return SystemRequest.SafeName(name) && SafeName(name, true) && !Sensitive.IsMatch(name);
            }

            internal Reply Prepare(Request r)
            {
                lock (gate)
                {
                    if (closed) return Reply.Refuse("文件会话已结束。");
                    try
                    {
                        switch (r.Action)
                        {
                            case "file.search": return Search(r);
                            case "file.batch":
                                var plan = Preview(DirectoryName(r.Text("dir")));
                                var rows = plan.Items.Where(i => i.Target.Length != 0 && Plain(i.Name))
                                    .Select(i => new { source = i.Name, target = i.Target, blocked = i.Conflict, reason = i.Status })
                                    .ToArray();
                                return Reply.Preview("批量分类仅预览。列出 " + rows.Length + " 项，不执行移动。" +
                                    (plan.Truncated ? "已达检查上限。" : ""),
                                    new { dir = plan.Directory, rows, scanned = plan.Scanned, truncated = plan.Truncated });
                            case "file.sample":
                                if (owner != null) return Reply.Noop(locked ? "样本已锁定，请结束本次会话。" : "本次会话已有样本。");
                                return Reply.Ask("在项目内新建临时样本和两个空目标目录。关闭时只清理本次创建的对象。", CreateSession);
                            case "file.restore":
                                if (locked) return Reply.Refuse("样本状态无法确认，请检查演示目录。");
                                var saved = undo;
                                if (saved == null) return Reply.Noop("本次会话没有待还原的样本。");
                                return Reply.Ask(saved.IsCopy ? "仅移除本次创建的副本 " + saved.Path :
                                    "还原样本 " + saved.Path + " → " + Path.Combine(home, Original),
                                    () => Restore(saved), new { source = saved.Path,
                                        target = saved.IsCopy ? null : Path.Combine(home, Original), removeCopy = saved.IsCopy });
                            case "file.copy": case "file.move": case "file.rename": case "file.classify":
                                return PreviewOne(r);
                            default: return Reply.Refuse("不支持这个文件操作。");
                        }
                    }
                    catch (InvalidOperationException) { return Reply.Refuse("目录或文件无法安全核验。只接受 D 盘下的普通本地子目录。"); }
                }
            }

            static bool Date(string text, ref DateTime value)
            {
                return text == null || DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out value);
            }

            static Reply Search(Request r)
            {
                string dir = DirectoryName(r.Text("dir")), name = r.Text("name"), ext = r.Text("ext");
                string since = r.Text("since"), until = r.Text("until");
                if (name == null && ext == null && since == null && until == null)
                    return Reply.Clarify("请指定文件名片段、扩展名或修改日期。");
                if ((name != null && !Plain(name)) || (ext != null && !Regex.IsMatch(ext, @"\A\.[a-zA-Z0-9]{1,11}\z")))
                    return Reply.Refuse("请输入普通文件名片段或带点的扩展名，不支持路径和通配符。");
                DateTime start = DateTime.MinValue, end = DateTime.MaxValue;
                if (!Date(since, ref start) || !Date(until, ref end) || start > end)
                    return Reply.Refuse("请使用 yyyy-MM-dd 格式，开始日不能晚于结束日。");

                // Unlike a classification preview, a search never probes inside
                // a category. Pull just one FILE_DIRECTORY_INFORMATION at a time.
                int scanned = 0, skipped = 0;
                var matches = new List<object>();
                using (var parent = OpenChain(dir, true))
                {
                    byte restart = 1;
                    var buffer = new byte[4096];
                    while (scanned < Limit)
                    {
                        IoStatus io;
                        uint status = NtQueryDirectoryFile(parent, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                            out io, buffer, buffer.Length, 1, 1, IntPtr.Zero, restart);
                        restart = 0;
                        if (status == NoMore) break;
                        if (status != 0 || io.Bytes.ToInt64() < 64) throw Blocked();
                        int length = BitConverter.ToInt32(buffer, 60);
                        if (length < 2 || length > 510 || (length & 1) != 0 || 64 + length > io.Bytes.ToInt64())
                            throw Blocked();
                        string file = Encoding.Unicode.GetString(buffer, 64, length);
                        if (file == "." || file == "..") continue;
                        ++scanned;
                        if ((BitConverter.ToUInt32(buffer, 56) & (Unsafe | Folder)) != 0 || !Plain(file))
                        { ++skipped; continue; }
                        if (name != null && file.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        if (ext != null && !String.Equals(Path.GetExtension(file), ext, StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            using (var found = Child(parent, file, false, false, false))
                            {
                                CheckOwned(found, false);
                                FileFacts facts;
                                if (!ReadFacts(found, out facts)) throw Blocked();
                                var stamp = DateTime.FromFileTimeUtc(facts.Written);
                                var day = stamp.ToLocalTime().Date;
                                if (day < start || day > end) continue;
                                matches.Add(new { name = file, bytes = ((long)facts.High << 32) | facts.Low,
                                    modifiedUtc = stamp.ToString("o", CultureInfo.InvariantCulture) });
                            }
                        }
                        catch (InvalidOperationException) { ++skipped; }
                        catch (ArgumentOutOfRangeException) { ++skipped; }
                    }
                }
                return Reply.Read("第一层匹配 " + matches.Count + " 项。" +
                    (scanned == Limit ? "已达检查上限，结果可能不完整。" : ""),
                    new { matches, scanned, skipped, truncated = scanned == Limit });
            }

            Reply PreviewOne(Request r)
            {
                string dir = DirectoryName(r.Text("dir")), name = r.Text("name");
                if (!Plain(name) || Category(name) == "") return Reply.Refuse("请指定一个受支持的文档、表格、媒体或压缩文件。");
                string to, leaf = name;
                bool copy = r.Action == "file.copy", classify = r.Action == "file.classify";
                if (r.Action == "file.rename")
                {
                    leaf = r.Text("newName");
                    if (!Plain(leaf) || !String.Equals(Path.GetExtension(name), Path.GetExtension(leaf), StringComparison.OrdinalIgnoreCase))
                        return Reply.Refuse("新名称必须保留原扩展名，且不能包含路径。");
                    to = dir;
                }
                else to = DirectoryName(classify ? Path.Combine(dir, Category(name)) : r.Text("to"));
                string from = Path.Combine(dir, name), target = Path.Combine(to, leaf);
                bool needsFolder = false;
                using (var parent = OpenChain(dir, false))
                using (var original = Child(parent, name, false, false, true))
                {
                    if (original == null) return Reply.Clarify("没有找到这个文件，请先查找并核对确切名称。");
                    CheckOwned(original, false);
                    if (String.Equals(from, target, StringComparison.OrdinalIgnoreCase))
                        return Reply.Noop("源和目标相同，不处理仅大小写不同的名称。");
                    if (classify)
                    {
                        using (var group = Child(parent, Category(name), false, false, true))
                            needsFolder = group == null;
                    }
                    if (!needsFolder)
                    {
                        using (var destination = OpenChain(to, false))
                        using (var conflict = Child(destination, leaf, false, false, true))
                            if (conflict != null) return Reply.Refuse("目标已存在，不会覆盖。");
                    }
                }
                var details = new { source = from, target, needsFolder };
                string description = (copy ? "复制" : classify ? "归类" : r.Action == "file.rename" ? "改名" : "移动") +
                    " " + from + " → " + target;

                // A path can select a preview, never confer write authority.
                // Both the source and target parent must already be held by us.
                SafeFileHandle destinationHandle = null;
                if (owner != null && dir == home && name == Original)
                {
                    if (to == home) destinationHandle = owner.root;
                    if (to == Path.Combine(home, Archive)) destinationHandle = archive;
                    if (to == Path.Combine(home, Category(Original))) destinationHandle = category;
                }
                if (destinationHandle == null || needsFolder)
                    return Reply.Preview("只读计划，未改动文件。" + description + (needsFolder ? "（需新建分类目录）" : ""), details);
                if (locked || undo != null) return Reply.Refuse("请先还原上次操作，已锁定时请结束会话。");
                var change = new ChangePlan { Path = target, Name = leaf, Parent = destinationHandle, IsCopy = copy };
                return Reply.Ask("仅操作本会话的合成样本。" + description, () => Commit(change), details);
            }

            Reply CreateSession()
            {
                lock (gate)
                {
                    if (closed || owner != null) return Reply.Refuse("样本会话已变更。");
                    var created = new Organization();
                    try
                    {
                        string parent = DirectoryName(Program.Root);
                        if (Path.GetFileName(parent) != "system-actions") throw Blocked();
                        string folder = "file-sample-" + Guid.NewGuid().ToString("N");
                        home = DirectoryName(Path.Combine(parent, folder));
                        using (var project = OpenChain(parent, false)) created.root = created.Create(project, folder, true);
                        archive = created.Create(created.root, Archive, true);
                        category = created.Create(created.root, Category(Original), true);
                        source = CreateData(created, created.root, Content);
                        Verify(source, Path.Combine(home, Original), false);
                        owner = created;
                        return Reply.Done("已新建合成样本，操作后可在本次会话中还原。", new {
                            dir = home, to = Path.Combine(home, Archive), name = Original });
                    }
                    catch
                    {
                        created.Dispose();
                        return Reply.Fail("未能创建或核验样本，已尝试清理本次创建的对象。");
                    }
                }
            }

            static void Verify(SafeFileHandle handle, string path, bool folder)
            {
                CheckOwned(handle, folder);
                var actual = new StringBuilder(1024);
                uint count = GetFinalPathNameByHandleW(handle, actual, actual.Capacity, 0);
                if (count == 0 || count >= actual.Capacity ||
                    !String.Equals(@"\\?\" + path, actual.ToString(), StringComparison.Ordinal)) throw Blocked();
            }

            Reply Commit(ChangePlan change)
            {
                lock (gate)
                {
                    if (closed || locked || owner == null || undo != null) return Reply.Refuse("样本已变更，请重新预览。");
                    bool started = false;
                    try
                    {
                        Verify(owner.root, home, true);
                        Verify(source, Path.Combine(home, Original), false);
                        Verify(change.Parent, Path.GetDirectoryName(change.Path), true);
                        using (var clash = Child(change.Parent, change.Name, false, false, true))
                            if (clash != null) return Reply.Fail("确认期间目标出现同名项目，未覆盖。");
                        started = true;
                        if (change.IsCopy)
                        {
                            change.Copy = CreateData(owner, change.Parent, ReadData(source));
                            Verify(change.Copy, change.Path, false);
                        }
                        else
                        {
                            owner.Move(new Sample { Source = source, Name = change.Name, Destination = change.Parent }, true);
                            Verify(source, change.Path, false);
                        }
                        undo = change;
                        return Reply.Done("已核验合成样本的目标位置，可还原。", new { target = change.Path });
                    }
                    catch
                    {
                        locked = started;
                        return Reply.Fail(started ? "未能完成或核验变更，已锁定演示。请检查样本目录。" : "确认时样本无法核验，未执行。");
                    }
                }
            }

            Reply Restore(ChangePlan change)
            {
                lock (gate)
                {
                    if (closed || locked || undo != change) return Reply.Refuse("这份还原计划已失效。");
                    bool started = false;
                    try
                    {
                        Verify(owner.root, home, true);
                        Verify(change.Parent, Path.GetDirectoryName(change.Path), true);
                        Verify(change.IsCopy ? change.Copy : source, change.Path, false);
                        if (change.IsCopy)
                        {
                            Verify(source, Path.Combine(home, Original), false);
                            IoStatus io;
                            if (NtSetInformationFile(change.Copy, out io, new byte[] { 1 }, 1, 13) != 0) throw Blocked();
                            started = true;
                            owner.owned.Remove(change.Copy);
                            change.Copy.Dispose();
                            using (var remaining = Child(change.Parent, change.Name, false, false, true))
                                if (remaining != null) throw Blocked();
                        }
                        else
                        {
                            using (var conflict = Child(owner.root, Original, false, false, true))
                                if (conflict != null) return Reply.Fail("原位置已有同名项目，未覆盖。保留还原记录。");
                            owner.Move(new Sample { Source = source, Destination = change.Parent, Name = Original, Moved = true }, false);
                            started = true;
                            Verify(source, Path.Combine(home, Original), false);
                        }
                        undo = null;
                        return Reply.Undone(change.IsCopy ? "已移除本次副本，保留原样本。" : "已核验样本恢复原名和原位置。");
                    }
                    catch
                    {
                        locked = started;
                        return Reply.Fail(started ? "未能核验还原结果，已锁定演示。请检查样本目录。" : "无法还原，保留还原记录。");
                    }
                }
            }

            // The host creates empty files with attribute access only. A real
            // byte copy needs data access, granted only on exclusive FILE_CREATE
            // of one fixed leaf relative to the already-owned directory handle.
            static SafeFileHandle CreateData(Organization session, SafeFileHandle parent, byte[] data)
            {
                var text = new UnicodeName { Length = (ushort)(Original.Length * 2),
                    Maximum = (ushort)(Original.Length * 2 + 2), Buffer = Marshal.StringToHGlobalUni(Original) };
                var attr = new ObjectAttributes { Length = Marshal.SizeOf(typeof(ObjectAttributes)),
                    Parent = parent.DangerousGetHandle(), Flags = 0x40 };
                try
                {
                    attr.Name = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(UnicodeName)));
                    Marshal.StructureToPtr(text, attr.Name, false);
                    SafeFileHandle file;
                    IoStatus io;
                    uint status = NtCreateFile(out file, Attributes | Sync | Delete | 3, ref attr, out io,
                        IntPtr.Zero, 0, 0, 2, 0x00200060, IntPtr.Zero, 0);
                    if (status != 0 || file.IsInvalid)
                    {
                        if (file != null) file.Dispose();
                        throw Blocked();
                    }
                    session.owned.Add(file);
                    CheckOwned(file, false);
                    int written;
                    if (!WriteFile(file, data, data.Length, out written, IntPtr.Zero) || written != data.Length ||
                        !ReadData(file).SequenceEqual(data)) throw Blocked();
                    return file;
                }
                finally
                {
                    GC.KeepAlive(parent);
                    Marshal.FreeHGlobal(text.Buffer);
                    Marshal.FreeHGlobal(attr.Name);
                }
            }

            static byte[] ReadData(SafeFileHandle file)
            {
                int read;
                var buffer = new byte[Content.Length + 1];
                if (!SetFilePointerEx(file, 0, IntPtr.Zero, 0) ||
                    !ReadFile(file, buffer, buffer.Length, out read, IntPtr.Zero) || read != Content.Length)
                    throw Blocked();
                return buffer.Take(read).ToArray();
            }

            public void Dispose()
            {
                lock (gate)
                {
                    closed = true;
                    if (owner != null) owner.Dispose();
                }
            }

            [StructLayout(LayoutKind.Explicit, Size = 52)] struct FileFacts
            {
                [FieldOffset(20)] internal long Written;
                [FieldOffset(32)] internal uint High;
                [FieldOffset(36)] internal uint Low;
            }
            [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandle")]
            static extern bool ReadFacts(SafeFileHandle file, out FileFacts facts);
            [DllImport("kernel32.dll")]
            static extern bool ReadFile(SafeFileHandle file, [Out] byte[] buffer, int count, out int read, IntPtr overlapped);
            [DllImport("kernel32.dll")]
            static extern bool WriteFile(SafeFileHandle file, byte[] buffer, int count, out int written, IntPtr overlapped);
            [DllImport("kernel32.dll")]
            static extern bool SetFilePointerEx(SafeFileHandle file, long distance, IntPtr position, int origin);
        }
    }
}
