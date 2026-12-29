// Compiled with private copies of the four production files. The fixture is
// the only selected /main. No wallpaper, IPC, user profile, or service starts.
using System;
using System.IO;

namespace Amadeus.Entry
{
    internal static class RecoveryFixture
    {
        [STAThread]
        static int Main(string[] args)
        {
            Guid id;
            if (args.Length != 2 || !Guid.TryParseExact(args[1], "N", out id)) return 90;
            var home = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            if (home.Parent == null || !home.Parent.Name.StartsWith("recovery-test-") ||
                home.Parent.Parent == null || home.Parent.Parent.Name != "launcher-v1" ||
                !Locks.Preview.StartsWith(@"Local\RecoveryTest.") ||
                !Locks.Check.StartsWith(@"Local\RecoveryTest.") ||
                !Locks.Launcher.StartsWith(@"Local\RecoveryTest.")) return 91;
            try {
                string guard = Path.Combine(home.FullName, "recovery-test-id.txt");
                if (File.ReadAllText(guard) != id.ToString("N")) return 92;
                using (Locks.Take(Locks.Launcher)) {
                    var app = new Project();
                    return app.ExerciseTransaction(args[0], id);
                }
            }
            catch (Problem err) {
                Console.WriteLine("Problem " + err.Code);
                return err.Code;
            }
            catch (IOException err) {
                Console.WriteLine(err.GetType().Name + " " + err.HResult);
                return 70;
            }
            catch (Exception err) {
                Console.WriteLine(err.GetType().Name);
                return 99;
            }
        }
    }

    internal sealed partial class Project
    {
        private FileStream DenySharing()
        {
            return File.Open(At(Bin + "\\" + Host), FileMode.Open, FileAccess.Read, FileShare.None);
        }

        internal int ExerciseTransaction(string operation, Guid id)
        {
            if (root.TrimEnd('\\') != AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')) return 93;
            if (operation == "recover" || operation == "recover-locked") {
                // No in-memory paths or flags survive the restart.
                try {
                    using (var held = operation == "recover-locked" ? DenySharing() : null)
                        Console.WriteLine(Recover() ? "RECOVERED" : "NONE");
                }
                finally { Cleanup(); }
                return 0;
            }

            stage = @"desktop\.amadeus-" + id.ToString("N");
            output = stage + @"\new";
            previous = stage + @"\previous";
            VerifyBin(Bin, false);
            VerifyBin(output, false);
            using (Locks.Take(Locks.Preview))
            using (Locks.Take(Locks.Check)) {
                if (operation == "install-locked") {
                    using (DenySharing()) Swap();
                    return 94;
                }
                Swap();
                if (operation == "restore") {
                    Restore();
                    Cleanup();
                    return 0;
                }
            }

            // Omit cleanup at both interruption points. The next probe process
            // must use only durable state, as after a process exit or reboot.
            if (operation == "swap") return 0;
            if (operation != "commit-missing")
                canCommit = () => operation != "commit-detached";
            if (operation == "commit-raced" || operation == "commit-missing" || operation == "commit-detached") {
                if (operation == "commit-raced") File.WriteAllText(At(Pending), "another update");
                try { Commit(); }
                finally { Cleanup(); }
                return 98;
            }
            if (operation == "commit" || operation == "commit-clean") {
                Commit();
                if (operation == "commit-clean") Cleanup();
                return 0;
            }
            try {
                if (operation == "rollback-busy") {
                    using (Locks.Take(Locks.Preview)) RollBackAfterExit();
                    return 95;
                }
                if (operation == "rollback-locked") {
                    using (DenySharing()) RollBackAfterExit();
                    return 96;
                }
                if (operation == "rollback") {
                    RollBackAfterExit();
                    return 0;
                }
                return 97;
            }
            finally { Cleanup(); }
        }
    }
}
