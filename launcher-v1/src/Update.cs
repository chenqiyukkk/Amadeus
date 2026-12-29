using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Amadeus.Entry
{
    internal sealed partial class Project
    {
        // Mirrors the two x64 C# 5 targets of desktop/build.ps1. We never run
        // PowerShell, fetch an SDK, or execute the contents of a marker/cache.
        static readonly string[] ActionSources = {
            "Engine", "Protocol", "NativeText", "Catalog", "Agenda", "Devices", "Files", "Motion", "Windows"
        };
        static readonly string[] OrbitSources = { "OrbitCatalog", "OrbitHost", "OrbitPicker" };
        static readonly string[] SdkEntries = {
            "lib/net462/" + Core, "lib/net462/" + Forms, "runtimes/win-x64/native/" + Loader,
            "LICENSE.txt", "NOTICE.txt"
        };
        static readonly string[] Files = Components.Concat(new[] {
            "WebView2-LICENSE.txt", "WebView2-NOTICE.txt", Receipt
        }).ToArray();
        static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        static readonly string Csc = Path.Combine(Windows, @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
        static string Quote(string path) { return "\"" + path + "\""; }
        static string ActionFile(string name) { return @"system-actions\" + name + ".cs"; }
        static string OrbitFile(string name) { return @"desktop-orbit\native\" + name + ".cs"; }
        string stage, output, previous;
        bool installed, saved, recorded, committed;
        string oldId, newId, markerId, journal, builtId, requestAtBuild;
        Func<bool> canCommit;
        internal bool KeepBackup;
        internal bool CompileCheck;

        void CheckInputs()
        {
            if (release.Length == 2) throw new Problem(4, "请将新版便携包完整解压到新目录。");
            if (!File.Exists(Csc)) throw new Problem(6, "缺少 .NET Framework 4.8 的本机构建工具。请使用已编译的完整便携版。");
            if (!Present(Sdk) || Digest(At(Sdk)) != SdkHash)
                throw new Problem(6, "本地 WebView2 构建包缺失或校验失败。请使用完整的新版文件。未联网下载，现有程序已保留。");
            Require(@"desktop\app.manifest");
            foreach (var file in release.Skip(2)) Require(@"desktop\" + file);
            foreach (var file in ActionSources.Select(ActionFile).Concat(OrbitSources.Select(OrbitFile))) Require(file);
            if (Directory.GetFiles(At("desktop"), "*.cs").Any(p => !release.Skip(2).Contains(Path.GetFileName(p))))
                throw new Problem(6, "桌面源码清单已改变。请使用配套的新版本启动器。");
        }

        string Target(string file) { return At(output + "\\" + file); }

        void Unpack()
        {
            using (var input = File.OpenRead(At(Sdk))) {
                if (Digest(At(Sdk)) != SdkHash) throw Mismatch();
                using (var zip = new ZipArchive(input, ZipArchiveMode.Read)) {
                    foreach (string entry in SdkEntries) {
                        string name = entry.EndsWith(".txt") ? "WebView2-" + entry : Path.GetFileName(entry);
                        zip.GetEntry(entry).ExtractToFile(Target(name));
                    }
                }
            }
        }

        void Compile(string options, string[] sources)
        {
            string args = "/nologo /utf8output /platform:x64 /optimize+ /codepage:65001 /langversion:5 " +
                "/r:System.Drawing.dll /r:System.Web.Extensions.dll " + options + " " +
                String.Join(" ", sources.Select(s => Quote(At(s))));
            var info = Child(Csc, args);
            info.WorkingDirectory = At(stage);
            info.RedirectStandardOutput = info.RedirectStandardError = true;
            info.StandardOutputEncoding = info.StandardErrorEncoding = Encoding.UTF8;
            using (var compiler = Process.Start(info)) {
                if (CompileCheck) {
                    compiler.OutputDataReceived += (s,e) => { if (!String.IsNullOrEmpty(e.Data)) Console.Error.WriteLine(e.Data); };
                    compiler.ErrorDataReceived += (s,e) => { if (!String.IsNullOrEmpty(e.Data)) Console.Error.WriteLine(e.Data); };
                }
                compiler.BeginOutputReadLine();
                compiler.BeginErrorReadLine();
                if (!compiler.WaitForExit(90000)) {
                    // Only this child handle, never the desktop or a PID/name lookup.
                    if (!compiler.HasExited) compiler.Kill();
                    compiler.WaitForExit(3000);
                    throw new Problem(6, "本机编译超时。现有程序未替换，请稍后重试。");
                }
                compiler.WaitForExit();
                if (compiler.ExitCode != 0) throw new Problem(6, "本机构建未完成。请确认桌面源码和系统组件齐全，或使用已编译的新版便携包。");
            }
        }

        void Build(Action<int,string> status)
        {
            status(8, "核对本地构建包");
            requestAtBuild = RequestId();
            stage = @"desktop\.amadeus-" + Guid.NewGuid().ToString("N");
            output = stage + @"\new";
            previous = stage + @"\previous";
            if (Exists(stage, true)) { KeepBackup = true; throw UnsafePath(); }
            Directory.CreateDirectory(At(output));
            if (!Exists(output, true)) throw UnsafePath();
            Unpack();
            status(28, "正在编译本机操作组件");
            string src = File.ReadAllText(At(@"desktop\Organization.cs"));
            const string key = "internal sealed class Organization : IDisposable";
            if (src.IndexOf(key, StringComparison.Ordinal) < 0 ||
                src.IndexOf(key, StringComparison.Ordinal) != src.LastIndexOf(key, StringComparison.Ordinal))
                throw new Problem(6, "本机操作组件已变更，请使用配套的启动器。");
            var generated = stage + @"\Organization.g.cs";
            using (var writer = new StreamWriter(File.Open(At(generated), FileMode.CreateNew), Encoding.UTF8))
                writer.Write(src.Replace(key, "internal sealed partial class Organization : IDisposable"));
            Compile("/target:library /out:" + Quote(Target(Actions)) +
                " /r:System.Management.dll /r:System.Runtime.dll /r:System.Security.dll /r:" +
                Quote(Path.Combine(Environment.SystemDirectory, @"WinMetadata\Windows.Foundation.winmd")) +
                " /r:" + Quote(Path.Combine(Environment.SystemDirectory, @"WinMetadata\Windows.Media.winmd")),
                new[] { generated, @"desktop\SystemRequests.cs", @"desktop\ShellItems.cs" }
                    .Concat(ActionSources.Select(ActionFile)).ToArray());
            status(55, "正在编译桌面程序");
            Compile("/target:winexe /win32manifest:" + Quote(At(@"desktop\app.manifest")) +
                " /out:" + Quote(Target(Host)) + " /r:Accessibility.dll /r:System.Windows.Forms.dll" +
                " /r:System.Net.Http.dll /r:LocalActions=" + Quote(Target(Actions)) +
                " /r:" + Quote(Target(Core)) + " /r:" + Quote(Target(Forms)),
                release.Skip(2).Select(name => @"desktop\" + name).Concat(OrbitSources.Select(OrbitFile)).ToArray());
            status(82, "核对程序和运行时版本");
            VerifyBin(output, true);
            builtId = Identity(output);
        }

        // Only the known release files may be swapped or removed. No recursive
        // deletes, no command-line cleanup, and no following directory junctions.
        void CheckDirectory(string dir)
        {
            if (!Exists(dir, true)) return;
            foreach (var path in Directory.GetFileSystemEntries(At(dir))) {
                string name = Path.GetFileName(path);
                if (!Files.Contains(name) || !Exists(dir + "\\" + name)) throw new Problem(6,
                    "程序目录含有无法确认的文件，已保留原目录。请将新版完整解压到新目录。");
                using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            }
        }

        // The only durable decision is a same-directory rename of this record.
        // It contains identities, never paths supplied by an update or a caller.
        const string PendingTx = @"\upgrade.pending", DoneTx = @"\upgrade.committed",
                     BackTx = @"\upgrade.restored", TxMarker = @"\marker";

        static string TextDigest(string text)
        {
            using (var hash = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "");
        }

        string Identity(string dir)
        {
            if (!Exists(dir, true)) return "-";
            foreach (string path in Directory.GetFileSystemEntries(At(dir)))
                if (!Files.Contains(Path.GetFileName(path))) throw Mismatch();
            // Include missing slots, both notices, SDK and exact receipt bytes.
            return TextDigest(String.Join("\n", Files.Select(f => {
                string path = dir + "\\" + f;
                return f + "=" + (Exists(path) ? Digest(At(path)) : "-");
            })));
        }

        string Unfinished()
        {
            string found = null;
            if (!Exists("desktop", true)) throw UnsafePath();
            foreach (var path in Directory.GetDirectories(At("desktop"), ".amadeus-*")) {
                var name = Path.GetFileName(path);
                Guid id;
                if (!name.StartsWith(".amadeus-",StringComparison.Ordinal) ||
                    !Guid.TryParseExact(name.Substring(9), "N", out id)) continue;
                string dir = @"desktop\" + name;
                if (!Exists(dir, true)) throw UnsafePath();
                bool pending = Exists(dir + PendingTx), done = Exists(dir + DoneTx), back = Exists(dir + BackTx);
                if ((pending && (done || back || found != null)) || (done && back) ||
                    (!pending && !done && !back && (Exists(dir + @"\previous", true) || Exists(dir + TxMarker))))
                    throw new Problem(6, "发现无法唯一确认的升级备份。为防止混用版本，已保留全部文件，未切换程序。");
                if (pending) found = dir;
            }
            return found;
        }

        string RequestId()
        {
            if (!Exists(Pending)) return "-";
            return File.GetLastWriteTimeUtc(At(Pending)).Ticks + ":" + Digest(At(Pending));
        }

        void BeginRecord()
        {
            if (Unfinished() != null || Exists(previous, true) || Exists(stage + TxMarker)) throw BackupNotice();
            oldId = Identity(Bin);
            newId = Identity(output);
            markerId = Exists(Pending) ? Digest(At(Pending)) : "-";
            if (newId == "-" || !Exists(output + "\\" + Receipt) || (builtId != null && builtId != newId))
                throw Mismatch();
            if (requestAtBuild != null && requestAtBuild != RequestId())
                throw new Problem(6, "构建期间出现了新更新。已保留原版本，请重新双击。");
            string data = String.Join("\n", "amadeus-1", stage, oldId, newId, markerId);
            journal = data + "\n" + TextDigest(data);
            byte[] bytes = Encoding.ASCII.GetBytes(journal);
            string temp = stage + @"\upgrade.tmp";
            using (var file = new FileStream(At(temp), FileMode.CreateNew, FileAccess.Write,
                                           FileShare.None, 4096, FileOptions.WriteThrough)) {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
            File.Move(At(temp), At(stage + PendingTx));
            recorded = KeepBackup = true;
        }

        void ReadRecord()
        {
            var path = stage + PendingTx;
            if (Unfinished() != stage || !Exists(path) || new FileInfo(At(path)).Length > 512) throw BackupNotice();
            string data = File.ReadAllText(At(path), Encoding.ASCII);
            string[] fields = data.Split('\n');
            if (fields.Length != 6 || fields[0] != "amadeus-1" || fields[1] != stage ||
                fields[3] == "-" || fields[5] != TextDigest(String.Join("\n", fields.Take(5))) ||
                (journal != null && journal != data) ||
                fields.Skip(2).Take(3).Any(v => v != "-" &&
                    (v.Length != 64 || v.Any(c => !"0123456789ABCDEF".Contains(c))))) throw BackupNotice();
            journal = data;
            oldId = fields[2]; newId = fields[3]; markerId = fields[4];
        }

        void RetryMarker()
        {
            if (!recorded) return;
            ReadRecord();
            if (Exists(stage + TxMarker)) {
                if (Digest(At(stage + TxMarker)) != markerId) throw BackupNotice();
                // Never replace a newer request, even if rollback is interrupted.
                if (!Exists(Pending)) File.Move(At(stage + TxMarker), At(Pending));
            } else if (markerId != "-" && !Exists(Pending)) throw BackupNotice();
        }

        void Swap()
        {
            CheckDirectory(Bin);
            CheckDirectory(output);
            BeginRecord();
            if (oldId != "-") {
                Directory.Move(At(Bin), At(previous));
                saved = true;
            }
            Directory.Move(At(output), At(Bin));
            installed = true;
            VerifyBin(Bin, false);
            if (Identity(Bin) != newId || Identity(previous) != oldId) throw BackupNotice();
            if (markerId != "-") {
                if (!Exists(Pending) || Digest(At(Pending)) != markerId ||
                    (requestAtBuild != null && requestAtBuild != RequestId())) throw BackupNotice();
                File.Move(At(Pending), At(stage + TxMarker));
            }
        }

        void Restore()
        {
            if (!recorded) return;
            ReadRecord();
            CheckDirectory(Bin);
            CheckDirectory(previous);
            CheckDirectory(output);
            string current = Identity(Bin), backup = Identity(previous), next = Identity(output);
            // Accept only the three cuts of this exact pair of directory moves.
            bool before = current == oldId && next == newId && backup == "-";
            bool between = current == "-" && next == newId && backup == oldId;
            bool after = current == newId && next == "-" && backup == oldId;
            if (!before && !between && !after) throw BackupNotice();
            RetryMarker();
            if (after) Directory.Move(At(Bin), At(output));
            if (!before && oldId != "-") Directory.Move(At(previous), At(Bin));
            if (Identity(Bin) != oldId || Identity(output) != newId) throw BackupNotice();
            File.Move(At(stage + PendingTx), At(stage + BackTx));
            recorded = installed = saved = KeepBackup = false;
        }

        // Called only by normal launch, inside the launcher gate and before
        // Inspect() could treat a missing marker or incomplete bin as success.
        bool Recover()
        {
            string dir = Unfinished();
            if (dir == null) return false;
            if (release.Length == 2) throw Mismatch();
            stage = dir; output = dir + @"\new"; previous = dir + @"\previous";
            recorded = KeepBackup = true;
            try {
                using (Locks.Take(Locks.Preview))
                using (Locks.Take(Locks.Check)) {
                    if (Locks.OlderHost()) throw Problem.Busy();
                    Restore();
                    Cleanup();
                    stage = null;
                }
            }
            catch { KeepBackup = true; throw BackupNotice(); }
            return true;
        }

        void Commit()
        {
            if (!installed) return;
            ReadRecord();
            if (Exists(Pending) || Identity(Bin) != newId || Identity(previous) != oldId ||
                Exists(output, true) || (Exists(stage + TxMarker) ? Digest(At(stage + TxMarker)) : "-") != markerId)
                throw BackupNotice();
            if (canCommit == null || !canCommit()) throw BackupNotice();
            File.Move(At(stage + PendingTx), At(stage + DoneTx));
            committed = true;
            recorded = KeepBackup = false;
        }

        internal void Update(Action<int, string> status)
        {
            Build(status);
            status(93, "正在切换版本，保留旧版以便恢复");
            using (Locks.Take(Locks.Preview))
            using (Locks.Take(Locks.Check)) {
                if (Locks.OlderHost()) throw Problem.Busy();
                try { Swap(); }
                catch {
                    try { Restore(); }
                    catch { KeepBackup = true; throw BackupNotice(); }
                    throw;
                }
            }
        }

        Problem BackupNotice()
        {
            return new Problem(6, "无法安全确认升级。更新文件已保留在 " + stage +
                "。请从托盘正常退出 Amadeus，关闭占用文件的窗口，再双击图标恢复。请勿删除备份。");
        }

        internal void RollBackAfterExit()
        {
            if (!recorded) return;
            try {
                RetryMarker();
                using (Locks.Take(Locks.Preview))
                using (Locks.Take(Locks.Check)) {
                    if (Locks.OlderHost()) throw Problem.Busy();
                    Restore();
                }
            }
            catch { KeepBackup = true; throw BackupNotice(); }
        }

        internal void Cleanup()
        {
            if (stage == null || KeepBackup || recorded) return;
            try {
                if (!Exists(stage, true)) return;
                if (Exists(stage + PendingTx)) return;
                if (committed && (!Exists(stage + DoneTx) || Identity(previous) != oldId ||
                    Identity(Bin) != newId || Exists(output, true))) return;
                if (!committed && Exists(previous, true)) return;
                if (journal != null && !committed && (!Exists(stage + BackTx) || Identity(output) != newId)) return;
                foreach (string dir in new[] { output, previous }) {
                    if (!Exists(dir, true)) continue;
                    CheckDirectory(dir);
                    foreach (var file in Files) {
                        string name = dir + "\\" + file;
                        if (Exists(name)) File.Delete(At(name));
                    }
                    Directory.Delete(At(dir));
                }
                foreach (string file in new[] { stage + @"\Organization.g.cs", stage + TxMarker,
                        stage + @"\upgrade.tmp", stage + BackTx, stage + DoneTx })
                    if (Exists(file)) File.Delete(At(file));
                Directory.Delete(At(stage));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (Problem) { }
        }
    }
}
