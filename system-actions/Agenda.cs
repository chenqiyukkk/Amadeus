using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Amadeus
{
    internal sealed partial class Organization
    {
        // A single fixed private store. Existing bytes are never replaced before
        // their DPAPI envelope and version have been checked. No request path here.
        internal static FileStream OpenAgenda(string file, bool create, bool temporary)
        {
            using (var dir = PinLocation(Program.Root))
            {
                var name = new UnicodeName { Length = (ushort)(file.Length * 2),
                    Maximum = (ushort)(file.Length * 2 + 2), Buffer = Marshal.StringToHGlobalUni(file) };
                var attr = new ObjectAttributes { Length = Marshal.SizeOf(typeof(ObjectAttributes)),
                    Parent = dir.DangerousGetHandle(), Flags = 0x40 };
                SafeFileHandle h = null;
                try
                {
                    attr.Name = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(UnicodeName)));
                    Marshal.StructureToPtr(name, attr.Name, false);
                    IoStatus io;
                    uint status = NtCreateFile(out h, Attributes | Sync | 3u | (temporary ? Delete : 0),
                        ref attr, out io, IntPtr.Zero, 0, 0, create ? 2u : 1u,
                        0x00200060u | (temporary ? 0x1000u : 0), IntPtr.Zero, 0);
                    if (status == Missing && !create) return null;
                    if (status != 0 || h == null || h.IsInvalid) throw Blocked();
                    CheckOwned(h, false);
                    var stream = new FileStream(h, FileAccess.ReadWrite, 4096, false);
                    h = null;
                    return stream;
                }
                finally
                {
                    if (h != null) h.Dispose();
                    Marshal.FreeHGlobal(attr.Name);
                    Marshal.FreeHGlobal(name.Buffer);
                }
            }
        }
    }
}

namespace Amadeus.Actions
{
    internal sealed partial class Agenda : IDisposable
    {
        sealed class Entry
        {
            internal string Id = Guid.NewGuid().ToString("N"), Text, Kind;
            internal DateTime Utc;
            internal long End;
            internal object Row(long now)
            {
                return new { id = Id, text = Text,
                    at = Kind == "reminder" ? Utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : null,
                    seconds = Kind == "timer" ? (int?)Math.Max(0, (End - now + 999) / 1000) : null };
            }
        }

        const int Limit = 64;
        readonly List<Entry> timers = new List<Entry>();
        readonly List<Entry> saved = new List<Entry>();
        readonly Func<DateTime> utc;
        readonly Func<long> ticks;
        readonly bool temporary;
        readonly string file;
        readonly byte[] context = Encoding.UTF8.GetBytes("Amadeus.Actions.Agenda.1");
        FileStream stream;
        bool loaded, failed;

        internal Agenda(Func<DateTime> clock, Func<long> elapsed, bool sample)
        {
            utc = clock; ticks = elapsed; temporary = sample;
            file = temporary ? "Amadeus-test-" + Guid.NewGuid().ToString("N") + ".dat" : "Amadeus-agenda.dat";
        }

        const int Slot = 65536;
        int active = -1;
        long version;

        long Decode(byte[] data, List<Entry> result)
        {
            byte[] raw = ProtectedData.Unprotect(data, context, DataProtectionScope.CurrentUser);
            using (var reader = new BinaryReader(new MemoryStream(raw), new UTF8Encoding(false, true)))
            {
                if (reader.ReadString() != "agenda-1") throw new InvalidDataException();
                long serial = reader.ReadInt64();
                if (serial < 1) throw new InvalidDataException();
                int count = reader.ReadInt32();
                if (count < 0 || count > Limit) throw new InvalidDataException();
                for (int i = 0; i < count; ++i)
                {
                    var v = new Entry { Id = reader.ReadString(), Kind = reader.ReadString(),
                        Text = reader.ReadString(), Utc = new DateTime(reader.ReadInt64(), DateTimeKind.Utc) };
                    if ((v.Kind != "note" && v.Kind != "reminder") || !Request.ValidText(v.Text, 240) ||
                        !System.Text.RegularExpressions.Regex.IsMatch(v.Id, @"\A[a-f0-9]{32}\z") ||
                        result.Any(x => x.Id == v.Id)) throw new InvalidDataException();
                    result.Add(v);
                }
                if (reader.BaseStream.Position != raw.Length) throw new InvalidDataException();
                return serial;
            }
        }

        byte[] ReadSlot(int index)
        {
            stream.Position = index * Slot;
            var header = new byte[4];
            if (stream.Read(header, 0, 4) != 4) return null;
            int length = BitConverter.ToInt32(header, 0);
            if (length <= 0 || length > Slot - 4 || length > stream.Length - stream.Position) return null;
            var buf = new byte[length];
            int n = 0;
            while (n < buf.Length)
            {
                int got = stream.Read(buf, n, buf.Length - n);
                if (got == 0) throw new EndOfStreamException();
                n += got;
            }
            return buf;
        }

        // A torn write in the inactive slot must not erase the last complete
        // snapshot. A damaged file without any valid snapshot is never reset.
        void ReadLatest()
        {
            if (stream.Length > 2 * Slot) throw new InvalidDataException();
            for (int i = 0; i < 2; ++i)
            {
                var data = ReadSlot(i);
                if (data == null) continue;
                var entries = new List<Entry>();
                long serial;
                try { serial = Decode(data, entries); }
                catch (CryptographicException) { continue; }
                catch (InvalidDataException) { continue; }
                catch (EndOfStreamException) { continue; }
                if (serial <= version) continue;
                active = i;
                version = serial;
                saved.Clear();
                saved.AddRange(entries);
            }
            if (active < 0) throw new InvalidDataException();
        }

        void Load()
        {
            if (failed) throw new IOException();
            if (loaded) return;
            try
            {
                if (!temporary) stream = Organization.OpenAgenda(file, false, false);
                if (stream != null) ReadLatest();
                loaded = true;
            }
            catch { failed = true; throw; }
        }

        // Verify the new snapshot before clearing the older one on the same
        // exclusive handle. A crash between flushes can leave two valid slots.
        void Write(byte[] data)
        {
            if (data.Length > Slot - 4) throw new IOException();
            int index = active == 0 ? 1 : 0;
            stream.Position = index * Slot;
            stream.Write(BitConverter.GetBytes(data.Length), 0, 4);
            stream.Write(data, 0, data.Length);
            stream.Flush(true);
            byte[] persisted = ReadSlot(index);
            if (persisted == null || !persisted.SequenceEqual(data) ||
                Decode(persisted, new List<Entry>()) != version + 1) throw new IOException();
            if (active >= 0)
            {
                stream.Position = active * Slot;
                stream.Write(new byte[Slot], 0, Slot);
                stream.Flush(true);
            }
            active = index;
            ++version;
        }

        void Save(List<Entry> next)
        {
            if (failed) throw new IOException();
            byte[] data;
            using (var b = new MemoryStream())
            using (var writer = new BinaryWriter(b, Encoding.UTF8))
            {
                writer.Write("agenda-1"); writer.Write(checked(version + 1)); writer.Write(next.Count);
                foreach (var v in next)
                {
                    writer.Write(v.Id); writer.Write(v.Kind); writer.Write(v.Text); writer.Write(v.Utc.Ticks);
                }
                writer.Flush();
                data = ProtectedData.Protect(b.ToArray(), context, DataProtectionScope.CurrentUser);
            }
            if (stream == null) stream = Organization.OpenAgenda(file, true, temporary);
            try { Write(data); }
            catch
            {
                failed = true;
                throw;
            }
            saved.Clear(); saved.AddRange(next);
        }

        internal Reply Plan(Request r)
        {
            string kind = r.Action.Split('.')[0], command = r.Action.Split('.')[1];
            bool timer = kind == "timer";
            string title = timer ? "倒计时" : kind == "note" ? "便签" : "定时提醒";
            if (!timer) Load();
            var rows = timer ? timers : saved;
            var now = ticks();
            if (command == "list")
                return Reply.Read(title + "清单", rows.Where(x => x.Kind == kind).Select(x => x.Row(now)).ToArray());
            if (command == "remove" || command == "cancel")
            {
                var v = rows.SingleOrDefault(x => x.Kind == kind && x.Id == r.Text("id"));
                if (v == null) return Reply.Noop("没有对应的" + title + "，无需操作。");
                return Reply.Ask((kind == "note" ? "移除此便签？" : "取消这项" + title + "？"), () => {
                    if (!rows.Contains(v)) return Reply.Noop("此项已不在清单中。");
                    if (timer) timers.Remove(v);
                    else Save(saved.Where(x => x != v).ToList());
                    return Reply.Done(kind == "note" ? "已移除此便签。" : "已取消该项" + title + "。");
                }, v.Row(now));
            }
            if (rows.Count >= Limit) return Reply.Refuse("清单已满，请先处理已有项目。");
            var entry = new Entry { Kind = kind, Text = r.Text("text") ?? "时间到了" };
            string label = "将便签保存在本机当前账户下？";
            if (kind == "reminder")
            {
                var local = DateTime.ParseExact(r.Text("at"), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                if (TimeZoneInfo.Local.IsInvalidTime(local) || TimeZoneInfo.Local.IsAmbiguousTime(local))
                    return Reply.Clarify("这个本地时间不存在或重复，请换一个时间。");
                entry.Utc = local.ToUniversalTime();
                if (entry.Utc <= utc()) return Reply.Clarify("请指定将来的本地日期和时间。");
                label = "添加本地提醒？退出后暂停，重新运行时补报过期项。";
            }
            if (timer)
            {
                entry.End = now + 1000L * r.Number("seconds");
                label = "确认后开始倒计时？退出时结束。";
            }
            return Reply.Ask(label, () => {
                if (timer)
                {
                    entry.End = ticks() + 1000L * r.Number("seconds");
                    timers.Add(entry);
                }
                else
                {
                    if (kind == "reminder" && entry.Utc <= utc()) return Reply.Fail("指定时间已过，请重新设置。");
                    Save(saved.Concat(new[] { entry }).ToList());
                }
                return Reply.Done(title + (timer ? "已开始。" : "已保存在本机。"), entry.Row(ticks()));
            }, entry.Row(now));
        }

        Entry offered;
        Reply delivery;
        internal Reply Poll()
        {
            if (offered != null && (timers.Contains(offered) || saved.Contains(offered))) return delivery;
            offered = null;
            delivery = null;
            var timer = timers.Where(v => v.End <= ticks()).OrderBy(v => v.End).FirstOrDefault();
            if (timer != null)
            {
                offered = timer;
                return delivery = Reply.Due("倒计时结束。", timer.Row(ticks())).Tag("timer.start");
            }
            Load();
            var due = saved.Where(e => e.Kind == "reminder" && e.Utc <= utc()).OrderBy(e => e.Utc).FirstOrDefault();
            if (due == null) return null;
            offered = due;
            return delivery = Reply.Due("提醒时间到了。", due.Row(ticks())).Tag("reminder.add");
        }
        internal bool Acknowledge(Reply shown)
        {
            if (shown == null || shown != delivery || offered == null) return false;
            if (saved.Contains(offered)) Save(saved.Where(x => x != offered).ToList());
            else if (!timers.Remove(offered)) return false;
            offered = null;
            delivery = null;
            return true;
        }
        public void Dispose() { if (stream != null) stream.Dispose(); }
    }
}
