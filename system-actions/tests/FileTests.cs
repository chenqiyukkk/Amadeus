using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

namespace Amadeus
{
    // Test target only. Use the same pinned path traversal and FILE_CREATE as
    // the host. Disposal marks only the exact newly created handle for deletion.
    internal sealed partial class Organization
    {
        internal static IDisposable OccupySamplePath(string dir, bool archive)
        {
            if (!Program.ActionCheck || Path.GetDirectoryName(dir) != Program.Root ||
                !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(dir), @"\Afile-sample-[a-f0-9]{32}\z"))
                throw new InvalidOperationException("Unexpected collision fixture root");
            var fixture = new Organization();
            try
            {
                using (var folder = OpenChain(Validate(archive ? Path.Combine(dir, "归档") : dir), false))
                    fixture.Create(folder, "旅途清单.txt", false);
                return fixture;
            }
            catch { fixture.Dispose(); throw; }
        }
    }
}

namespace Amadeus.Actions
{
    internal static class FileTests
    {
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        static Dictionary<string, object> Data(Reply reply)
        {
            return (Dictionary<string, object>)Json.DeserializeObject(Json.Serialize(reply.Data));
        }

        static object[] Matches(Reply reply)
        {
            if (reply.Status != "read") throw new InvalidOperationException("File search returned " + reply.Status);
            return (object[])Data(reply)["matches"];
        }

        internal static void Run(Engine e, Action<bool, string> check)
        {
            Func<object, Reply> submit = value => e.Submit(Json.Serialize(value));
            Func<object, Reply> apply = value =>
            {
                var preview = submit(value);
                if (preview.Status != "confirm") throw new InvalidOperationException("Expected confirmation for " +
                    preview.Action + ", got " + preview.Status + " " + preview.Message);
                return e.Confirm(preview);
            };
            var restore = new { action = "file.restore" };
            check(submit(restore).Status == "noop", "No restore without an owned edit");
            foreach (var path in new[] { @"D:\", @"D:\a\..", @"D:\a:stream", @"C:\test",
                @"\\server\share", @"D:\Windows\Temp", @"D:\微信", @"D:\chat", @"D:\a\COM2", @"D:\a\foo." })
                if (submit(new { action = "file.search", dir = path, ext = ".pdf" }).Status != "refused")
                    throw new InvalidOperationException("File path boundary accepted a protected target");
            check(true, "Root, traversal, ADS, network, private, reserved and non-D targets refused");
            var sample = apply(new { action = "file.sample" });
            check(sample.Status == "done", "Created dedicated synthetic sample through confirmation");
            var info = Data(sample);
            string dir = (string)info["dir"], to = (string)info["to"], name = (string)info["name"];
            string original = Path.Combine(dir, name), copy = Path.Combine(to, name);
            long size = new FileInfo(original).Length;
            check(size > 0 && !File.Exists(copy), "Nonempty seed exists at source only");
            var query = new { action = "file.search", dir, name = "清单", ext = ".TXT" };
            var row = (Dictionary<string, object>)Matches(submit(query))[0];
            string today = DateTime.Parse((string)row["modifiedUtc"], CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind).ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            check((string)row["name"] == name && Convert.ToInt64(row["bytes"]) == size && row.Count == 3 &&
                Matches(submit(new { query.action, dir, query.name, query.ext, since = today, until = today })).Length == 1 &&
                Matches(submit(new { query.action, dir, until = "2000-01-01" })).Length == 0 &&
                Matches(submit(new { query.action, dir, ext = ".pdf" })).Length == 0,
                "Search returns name, bytes and UTC timestamp only, local calendar dates inclusive");
            check(submit(new { query.action, dir }).Status == "clarify" &&
                submit(new { query.action, dir, since = "2024-02-30" }).Status == "refused" &&
                submit(new { query.action, dir, since = "2025-01-01", until = "2024-01-01" }).Status == "refused" &&
                submit(new { query.action, dir, ext = "*.txt" }).Status == "refused",
                "Unfiltered, invalid or inverted dates and wildcard queries blocked");
            check(submit(new { action = "file.rename", dir, name, newName = "../escape.txt" }).Status == "refused" &&
                submit(new { action = "file.rename", dir, name, newName = "cmd.exe" }).Status == "refused" &&
                submit(new { action = "file.rename", dir, name, newName = "NUL.txt" }).Status == "refused" &&
                submit(new { action = "file.move", dir, name, to = dir }).Status == "noop" &&
                submit(new { action = "file.copy", dir, name = "missing.txt", to }).Status == "clarify",
                "One exact ordinary file, unchanged extension and an explicit different destination");

            // A different host session owns these items. A plausible path or
            // a valid host preview still cannot authorize writing to them.
            using (var other = new Organization())
            {
                string foreign = other.CreateSandbox(true).Directory;
                var batch = submit(new { action = "file.batch", dir = foreign });
                check(batch.Status == "preview" && ((object[])Data(batch)["rows"]).Length == 3 &&
                    submit(new { action = "file.classify", dir = foreign, name = "观测样本.csv" }).Status == "refused" &&
                    submit(new { action = "file.classify", dir = foreign, name = "星图笔记.txt" }).Status == "preview" &&
                    submit(new { action = "file.move", dir = foreign, name = "星图笔记.txt", to }).Status == "preview" &&
                    submit(new { action = "file.copy", dir, name, to = foreign }).Status == "preview" &&
                    submit(new { action = "file.rename", dir = foreign, name = "星图笔记.txt", newName = "other.txt" }).Status == "preview" &&
                    other.InspectSandbox().Conflicts == 1 && File.Exists(original) && !File.Exists(copy),
                    "Batch, external source or external target remain previews, existing target refused");
                if (Program.ActionCheck)
                {
                    other.FillForLimitCheck();
                    var limited = Data(submit(new { query.action, dir = foreign, ext = ".txt" }));
                    check((bool)limited["truncated"] && (int)limited["scanned"] == 150, "Read limit enforced at 150 entries");
                }
            }

            check(apply(new { action = "file.copy", dir, name, to }).Status == "done" &&
                File.Exists(original) && new FileInfo(copy).Length == size &&
                submit(new { action = "file.copy", dir, name, to }).Status == "refused" &&
                submit(new { action = "file.rename", dir, name, newName = "other.txt" }).Status == "refused",
                "Byte copy verified, no overwrite or stacked edit");
            check(apply(restore).Status == "undone" && !File.Exists(copy) && File.Exists(original),
                "Undid copy and retained original");
            var move = new { action = "file.move", dir, name, to };
            var pending = submit(move);
            var cancelled = e.Cancel(pending);
            check(pending.Status == "confirm" && cancelled.Status == "cancelled" &&
                Json.Serialize(cancelled.Motion.pickup).Contains("\"phase\":\"return\"") &&
                e.Confirm(pending).Status == "refused" && File.Exists(original) && !File.Exists(copy) &&
                submit(restore).Status == "noop", "Cancelled transfer does not move, persist undo or replay");
            pending = submit(move);
            using (Organization.OccupySamplePath(dir, true))
            {
                var failed = e.Confirm(pending);
                check(pending.Status == "confirm" && failed.Status == "failed" &&
                    Json.Serialize(failed.Motion.pickup).Contains("\"phase\":\"return\"") &&
                    new FileInfo(original).Length == size && new FileInfo(copy).Length == 0 &&
                    e.Confirm(pending).Status == "refused" && submit(restore).Status == "noop",
                    "Post-preview collision preserves both files and returns failed transfer");
            }
            check(!File.Exists(copy) && apply(move).Status == "done" &&
                !File.Exists(original) && File.Exists(copy) && Matches(submit(query)).Length == 0 &&
                Matches(submit(new { query.action, dir = to, query.ext })).Length == 1,
                "Moved after collision cleared, no recursive search");
            pending = submit(restore);
            using (Organization.OccupySamplePath(dir, false))
            {
                var failed = e.Confirm(pending);
                check(pending.Status == "confirm" && failed.Status == "failed" &&
                    Json.Serialize(failed.Motion.pickup).Contains("\"phase\":\"clear\"") &&
                    new FileInfo(original).Length == 0 && new FileInfo(copy).Length == size &&
                    e.Confirm(pending).Status == "refused",
                    "Blocked restore does not overwrite, replay or report undo success");
            }
            var restored = apply(restore);
            check(restored.Status == "undone" && Json.Serialize(restored.Motion.pickup).Contains("\"phase\":\"restore\"") &&
                !File.Exists(copy) && new FileInfo(original).Length == size && submit(restore).Status == "noop",
                "After collision clears a fresh plan restores the retained sample once");
            string next = "新清单.txt", renamed = Path.Combine(dir, next);
            check(apply(new { action = "file.rename", dir, name, newName = next }).Status == "done" &&
                !File.Exists(original) && File.Exists(renamed) && apply(restore).Status == "undone" &&
                !File.Exists(renamed) && File.Exists(original), "Renamed and restored original name");
            string classified = Path.Combine(dir, "文档", name);
            check(apply(new { action = "file.classify", dir, name }).Status == "done" &&
                File.Exists(classified) && !File.Exists(original) && apply(restore).Status == "undone" &&
                File.Exists(original) && !File.Exists(classified) && submit(restore).Status == "noop",
                "Host category move and restore, second undo has no effect");
        }
    }
}
