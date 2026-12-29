using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Amadeus
{
    // Preview produces immutable display data. No method accepts a plan, source
    // pathname or destination as authority to move an object.
    internal sealed class Organization : IDisposable
    {
        internal sealed class Item
        {
            internal readonly string Name, Target, Status;
            internal readonly bool Conflict, Eligible;
            internal Item(string name, string target, string status, bool conflict = false)
            {
                Name = name; Target = target; Status = status; Conflict = conflict;
                Eligible = target.Length > 0 && !conflict;
            }
        }

        internal sealed class Plan
        {
            internal readonly string Directory;
            internal readonly bool Sandbox, Truncated;
            internal readonly int Scanned, Movable, Conflicts;
            internal readonly IReadOnlyList<Item> Items;
            internal Plan(string directory, bool sandbox, List<Item> rows)
            {
                Directory = directory; Sandbox = sandbox; Items = rows.AsReadOnly();
                Scanned = rows.Count; Truncated = Scanned == Limit;
                Movable = rows.Count(r => r.Eligible);
                Conflicts = rows.Count(r => r.Conflict);
            }
        }

        const int Limit = 150;
        const uint Folder = 0x10, Reparse = 0x400;
        // Hidden, system, reparse, offline, encrypted, virtualized and recall-on-access.
        const uint Unsafe = 2 | 4 | Reparse | 0x1000 | 0x4000 | 0x10000 | 0x40000 | 0x400000;
        const uint Attributes = 0x80, Sync = 0x100000, Delete = 0x10000;
        const uint Missing = 0xc0000034, NoMore = 0x80000006;
        const RegexOptions Ignore = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        static readonly Regex Device = new Regex(
            @"\A(?:CON|PRN|AUX|NUL|CLOCK\$|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³]) *(?:\.|\z)", Ignore);
        static readonly Regex Personal = new Regex(
            @"(?:password|passwd|secret|credential|private|wallet|keychain|token|onedrive|dropbox|icloud|appdata|desktop|微信|桌面|隐私|私密|密码|密钥|证件|身份证|银行卡|病历|财务|备份|个人资料|聊天记录)" +
            @"|\A(?:windows(?:\.old)?|windowsapps|system32|system volume information|program files(?: \(x86\))?|programdata|users?|documents and settings|recovery|boot|efi|perflogs|config\.msi|msocache|wusystem|wpsystem|system|documents|pictures|favorites|联系人|用户|文档资料|我的文档|我的电脑|ssh|gnupg|aws|keys?|vault|cache|profiles?|cookies|backup|ntuser)(?:\.|\z)", Ignore);

        static bool SafeName(string name, bool checkPrivacy)
        {
            return !String.IsNullOrWhiteSpace(name) && name.Length <= 255 &&
                name.Trim() == name && name[0] != '.' && name[0] != '$' &&
                !name.EndsWith(".", StringComparison.Ordinal) &&
                name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                !Regex.IsMatch(name, @"[\p{Cc}\p{Cf}]|~[0-9]") &&
                !Device.IsMatch(name) && (!checkPrivacy || !Personal.IsMatch(name));
        }

        internal static string Validate(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || path.Length < 4 ||
                !path.StartsWith(@"D:\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(@"请明确指定 D:\ 下的一个子目录，不能选择整个驱动器。");
            if (path.EndsWith(@"\", StringComparison.Ordinal)) path = path.Substring(0, path.Length - 1);
            if (path.Length > 240 || path.Substring(3).Split('\\').Any(n => !SafeName(n, true)))
                throw new InvalidOperationException("路径含系统、隐私或不安全的名称。请选择普通本地子目录。");
            return path;
        }

        static string Category(string name)
        {
            switch (Path.GetExtension(name).ToLowerInvariant())
            {
                case ".txt": case ".md": case ".doc": case ".docx": case ".pdf":
                case ".ppt": case ".pptx": case ".rtf": return "文档";
                case ".csv": case ".xls": case ".xlsx": case ".ods": return "表格";
                case ".jpg": case ".jpeg": case ".png": case ".webp": case ".bmp":
                case ".gif": case ".svg": case ".heic": return "图片";
                case ".wav": case ".mp3": case ".flac": case ".m4a": return "音频";
                case ".mp4": case ".avi": case ".mov": case ".mkv": return "视频";
                case ".zip": case ".7z": case ".rar": case ".tar": case ".gz": return "压缩包";
                default: return "";
            }
        }

        internal static Plan Preview(string absoluteDirectory)
        {
            string path = Validate(absoluteDirectory);
            using (var dir = OpenChain(path, true))
                return Scan(dir, path);
        }

        // Single-entry reads put a hard ceiling on enumeration. We do not request
        // record 151 even to distinguish "exactly 150" from "more than 150".
        static Plan Scan(SafeFileHandle dir, string path)
        {
            var rows = new List<Item>();
            var buffer = new byte[4096];
            byte restart = 1;
            while (rows.Count < Limit)
            {
                IoStatus io;
                uint status = NtQueryDirectoryFile(dir, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                    out io, buffer, buffer.Length, 1, 1, IntPtr.Zero, restart);
                restart = 0;
                if (status == NoMore) break;
                if (status != 0 || io.Bytes.ToInt64() < 64) throw Blocked();
                int length = BitConverter.ToInt32(buffer, 60);
                if (length < 2 || length > 510 || (length & 1) != 0 || 64 + length > io.Bytes.ToInt64())
                    throw Blocked();
                string name = Encoding.Unicode.GetString(buffer, 64, length);
                if (name == "." || name == "..") continue;
                uint attr = BitConverter.ToUInt32(buffer, 56);
                if ((attr & Unsafe) != 0 || !SafeName(name, true))
                    rows.Add(new Item("受保护项目", "", "已跳过"));
                else if ((attr & Folder) != 0) rows.Add(new Item(name, "", "跳过子目录"));
                else if (Category(name) == "") rows.Add(new Item(name, "", "不支持此类型"));
                else rows.Add(Inspect(dir, name));
            }
            var duplicates = new HashSet<string>(rows.Where(r => r.Eligible)
                .GroupBy(r => r.Target, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1).Select(g => g.Key), StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rows.Count; ++i)
                if (duplicates.Contains(rows[i].Target))
                    rows[i] = new Item(rows[i].Name, rows[i].Target, "计划内同名", true);
            return new Plan(path, false, rows);
        }

        static Item Inspect(SafeFileHandle dir, string name)
        {
            string category = Category(name), target = category + "\\" + name;
            try
            {
                // Exact metadata probes only. Never enumerate a destination folder.
                using (var parent = Child(dir, category, false, false, true))
                {
                    if (parent == null) return new Item(name, target, "需新建分类目录");
                    if ((Info(parent).Attr & (Folder | Unsafe)) != Folder)
                        return new Item(name, target, "分类目录冲突", true);
                    using (var existing = Child(parent, name, false, false, true))
                        return existing == null ? new Item(name, target, "可归类") :
                            new Item(name, target, "目标已同名", true);
                }
            }
            catch (InvalidOperationException) { return new Item(name, target, "无法确认目标安全", true); }
        }

        sealed class Sample
        {
            internal SafeFileHandle Source, Destination;
            internal string Name;
            internal bool Moved;
        }

        readonly List<SafeFileHandle> owned = new List<SafeFileHandle>();
        readonly List<Sample> samples = new List<Sample>();
        SafeFileHandle root;
        bool disposed, ready, applied;
        internal bool CanApply { get { return !disposed && ready && !applied; } }
        internal bool CanUndo { get { return !disposed && ready && applied; } }

        SafeFileHandle Create(SafeFileHandle parent, string name, bool folder)
        {
            var h = Child(parent, name, folder, true, false, folder);
            owned.Add(h);
            CheckOwned(h, folder);
            return h;
        }

        static void CheckOwned(SafeFileHandle h, bool folder)
        {
            var info = Info(h);
            if ((info.Attr & (Folder | Unsafe)) != (folder ? Folder : 0) || (!folder && info.Links != 1))
                throw Blocked();
        }

        internal Plan CreateSandbox(bool simulateConflict = false)
        {
            lock (owned)
            {
                if (disposed) throw new InvalidOperationException("本次演示已经结束。");
                Cleanup();
                try
                {
                    string name = "Amadeus-demo-" + Guid.NewGuid().ToString("N");
                    using (var home = OpenChain(Program.Root, false)) root = Create(home, name, true);
                    var rows = new List<Item>();
                    foreach (string file in new[] { "星图笔记.txt", "观测样本.csv", "轨道草图.svg" })
                    {
                        string group = Category(file);
                        var sample = new Sample { Name = file, Destination = Create(root, group, true),
                            Source = Create(root, file, false) };
                        samples.Add(sample);
                        rows.Add(new Item(file, group + "\\" + file, "演示样本"));
                    }
                    var plan = new Plan(Path.Combine(Program.Root, name), true, rows);
                    if (simulateConflict) Create(samples[1].Destination, samples[1].Name, false);
                    ready = true;
                    return plan;
                }
                catch { Cleanup(); throw; }
            }
        }

        internal void Apply(bool confirmed) { Change(confirmed, true); }
        internal void Undo(bool confirmed) { Change(confirmed, false); }

        // Exercise the read-only enumerator on generated samples only.
        internal void FillForLimitCheck()
        {
            lock (owned)
            {
                if (!Program.ActionCheck || root == null || !CanApply) throw Blocked();
                for (int i = 0; i < 146; i++) Create(root, "sample-" + i + ".txt", false);
                ready = false;
            }
        }

        internal Plan InspectSandbox()
        {
            lock (owned)
            {
                if (root == null) throw Blocked();
                return Scan(root, "");
            }
        }

        void Change(bool confirmed, bool forward)
        {
            lock (owned)
            {
                if (!confirmed || !(forward ? CanApply : CanUndo))
                    throw new InvalidOperationException("需要当前演示会话的有效计划和明确确认。");
                var completed = new List<Sample>(samples.Count);
                try
                {
                    foreach (var s in forward ? samples : samples.AsEnumerable().Reverse())
                    {
                        Move(s, forward);
                        completed.Add(s);
                    }
                    applied = forward;
                }
                catch (InvalidOperationException)
                {
                    bool restored = true;
                    for (int i = completed.Count - 1; i >= 0; --i)
                    {
                        try { Move(completed[i], !forward); }
                        catch (InvalidOperationException) { restored = false; }
                    }
                    if (!restored || forward) ready = false;
                    if (!restored)
                        throw new InvalidOperationException("演示遇到冲突，部分回滚失败。已锁定本次演示，请重新创建。");
                    throw new InvalidOperationException("目标同名或状态异常，已回滚 " + completed.Count + " 项，未覆盖文件。");
                }
            }
        }

        void Move(Sample s, bool forward)
        {
            if (s.Moved == forward) throw Blocked();
            CheckOwned(root, true);
            CheckOwned(s.Destination, true);
            CheckOwned(s.Source, false);
            // All three handles are still the exclusive creations from this
            // session. No path-based reopening, overwrite, copy or move fallback.
            var parent = forward ? s.Destination : root;
            var name = Encoding.Unicode.GetBytes(s.Name);
            var data = new byte[24 + name.Length]; // x64 FILE_RENAME_INFORMATION, ReplaceIfExists = FALSE
            Buffer.BlockCopy(BitConverter.GetBytes(parent.DangerousGetHandle().ToInt64()), 0, data, 8, 8);
            Buffer.BlockCopy(BitConverter.GetBytes(name.Length), 0, data, 16, 4);
            Buffer.BlockCopy(name, 0, data, 20, name.Length);
            IoStatus io;
            uint status = NtSetInformationFile(s.Source, out io, data, data.Length, 10);
            GC.KeepAlive(parent);
            if (status != 0) throw Blocked();
            s.Moved = forward;
        }

        void Cleanup()
        {
            ready = applied = false;
            for (int i = owned.Count - 1; i >= 0; --i)
            {
                var h = owned[i];
                // Mark this precise object only. A directory containing foreign
                // items stays behind. Never delete by name or recurse.
                IoStatus io;
                NtSetInformationFile(h, out io, new byte[] { 1 }, 1, 13);
                h.Dispose();
            }
            owned.Clear();
            samples.Clear();
            root = null;
        }

        public void Dispose()
        {
            lock (owned) { disposed = true; Cleanup(); }
        }

        static InvalidOperationException Blocked()
        {
            return new InvalidOperationException("无法安全访问目录或样本。请检查本地磁盘、目录权限及链接。");
        }

        static NativeInfo Info(SafeFileHandle file)
        {
            NativeInfo info;
            if (!GetFileInformationByHandle(file, out info)) throw Blocked();
            return info;
        }

        static SafeFileHandle OpenChain(string path, bool preview)
        {
            if (IntPtr.Size != 8 || !Regex.IsMatch(path, @"\A[A-Za-z]:\\.+")) throw Blocked();
            string drive = path.Substring(0, 3);
            if (GetDriveTypeW(drive) != 3) throw Blocked();
            // Resolve the drive letter once. Reject redirected and SUBST paths.
            var h = CreateFileW(drive, Attributes | Sync, 7,
                IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            try
            {
                if (h.IsInvalid || (Info(h).Attr & (Reparse | Folder)) != Folder) throw Blocked();
                var device = new StringBuilder(1024);
                if (GetFinalPathNameByHandleW(h, device, device.Capacity, 2) == 0 ||
                    !Regex.IsMatch(device.ToString(), @"\A\\Device\\HarddiskVolume[0-9]+\\\z", Ignore)) throw Blocked();
                string expected = device.ToString().TrimEnd('\\');
                string[] parts = path.Substring(3).Split('\\');
                for (int i = 0; i < parts.Length; ++i)
                {
                    if (!SafeName(parts[i], preview)) throw Blocked();
                    var next = Child(h, parts[i], true, false, false, preview && i == parts.Length - 1);
                    h.Dispose();
                    h = next;
                    if ((Info(h).Attr & (Unsafe | Folder)) != Folder) throw Blocked();
                    expected += "\\" + parts[i];
                    var final = new StringBuilder(1024);
                    uint count = GetFinalPathNameByHandleW(h, final, final.Capacity, 2);
                    if (count == 0 || count >= final.Capacity ||
                        !String.Equals(expected, final.ToString(), StringComparison.OrdinalIgnoreCase)) throw Blocked();
                }
                return h;
            }
            catch { h.Dispose(); throw; }
        }

        // Resolve a *single* component against a pinned parent. Never follow a
        // reparse point. Only directory enumeration requests data access.
        static SafeFileHandle Child(SafeFileHandle parent, string name, bool folder,
            bool create, bool missingAllowed, bool enumerate = false)
        {
            if (!SafeName(name, false)) throw Blocked();
            var text = new UnicodeName { Length = (ushort)(name.Length * 2),
                Maximum = (ushort)(name.Length * 2 + 2), Buffer = Marshal.StringToHGlobalUni(name) };
            var attr = new ObjectAttributes { Length = Marshal.SizeOf(typeof(ObjectAttributes)),
                Parent = parent.DangerousGetHandle(), Flags = 0x40 };
            try
            {
                attr.Name = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(UnicodeName)));
                Marshal.StructureToPtr(text, attr.Name, false);
                uint access = Attributes | Sync | (folder ? 0x20u : 0u) | (create ? Delete : 0) | (enumerate ? 1u : 0u);
                uint options = 0x00200020u | (folder ? 1u : create ? 0x40u : 0u);
                uint share = !create ? 7u : folder ? 3u : 0u;
                SafeFileHandle handle;
                IoStatus io;
                uint status = NtCreateFile(out handle, access, ref attr, out io, IntPtr.Zero, 0,
                    share, create ? 2u : 1u, options, IntPtr.Zero, 0);
                if (status == 0 && !handle.IsInvalid) return handle;
                if (handle != null) handle.Dispose();
                if (missingAllowed && status == Missing) return null;
                throw Blocked();
            }
            finally
            {
                GC.KeepAlive(parent);
                Marshal.FreeHGlobal(text.Buffer);
                Marshal.FreeHGlobal(attr.Name);
            }
        }

        [StructLayout(LayoutKind.Sequential)] struct UnicodeName { internal ushort Length, Maximum; internal IntPtr Buffer; }
        [StructLayout(LayoutKind.Sequential)] struct ObjectAttributes
        {
            internal int Length;
            internal IntPtr Parent, Name;
            internal uint Flags;
            internal IntPtr Security, Quality;
        }
        [StructLayout(LayoutKind.Sequential)] struct IoStatus { internal IntPtr Status, Bytes; }
        [StructLayout(LayoutKind.Explicit, Size = 52)] struct NativeInfo
        {
            [FieldOffset(0)] internal uint Attr;
            [FieldOffset(40)] internal uint Links;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint GetDriveTypeW(string root);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security,
            int mode, int flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint GetFinalPathNameByHandleW(SafeFileHandle h, StringBuilder result, int capacity, int flags);
        [DllImport("kernel32.dll")] static extern bool GetFileInformationByHandle(SafeFileHandle h, out NativeInfo info);
        [DllImport("ntdll.dll")] static extern uint NtCreateFile(out SafeFileHandle h, uint access,
            ref ObjectAttributes attr, out IoStatus status, IntPtr allocation, uint attrs,
            uint share, uint mode, uint options, IntPtr ea, int eaLength);
        [DllImport("ntdll.dll")] static extern uint NtQueryDirectoryFile(SafeFileHandle h,
            IntPtr signal, IntPtr routine, IntPtr context, out IoStatus status, [Out] byte[] data,
            int size, int kind, byte single, IntPtr filter, byte restart);
        [DllImport("ntdll.dll")] static extern uint NtSetInformationFile(SafeFileHandle h,
            out IoStatus status, byte[] data, int size, int kind);
    }
}
