// No System.IO, System.Threading or System.Diagnostics imports. The production
// methods inserted below resolve every data and process operation to local fakes.
using System;
using System.Collections.Generic;

namespace TransactionTests
{
    sealed class IOException : Exception { }
    sealed class Problem : Exception {
        internal int Code;
        internal Problem(int code, string unused) { Code=code; }
        internal static Problem Busy() { return new Problem(3,""); }
    }

    sealed class Token : IDisposable {
        internal int Id = 42, ExitCode = 7;
        internal bool WaitForExit(int ms) {
            return Project.scenario == "early-exit" ||
                (Project.scenario == "rollback-busy" && ms == 65);
        }
        public void Dispose() {}
    }

    static class Locks {
        internal const string Preview = "sim-A", Check = "sim-B";
        internal static Token Take(string token) { return new Token(); }
        internal static bool Busy() { return false; }
        internal static bool OlderHost() {
            return Project.scenario == "rollback-busy" && Project.attempted;
        }
        internal static bool Exists(string token) { return true; }
    }

    static class Process {
        internal static Token Start(string token) {
            Project.attempted = true;
            if (Project.scenario == "start-failure") throw new Problem(7,"");
            return new Token();
        }
    }

    sealed class Stopwatch {
        internal static Stopwatch StartNew() { return new Stopwatch(); }
        internal int ElapsedMilliseconds { get { return Project.scenario == "timeout" ? 9001 : 0; } }
    }

    static class Directory {
        internal static void Move(string from, string to) { Project.Move(from, to); }
        internal static void Delete(string entry) { Project.store.Remove(entry); }
    }
    static class File {
        internal static Token OpenRead(string unused) { return new Token(); }
        internal static void Move(string from, string to) { Project.Move(from, to); }
        internal static void Delete(string entry) { Project.store.Remove(entry); }
    }

    sealed class Project {
        const string Bin="bin", Host="host", Actions="lib", Pending="pending";
        const string stage="sandbox", output="new", previous="old";
        static string[] Files = new string[0];
        bool installed, saved, tookMarker, KeepBackup;
        internal static bool attempted;
        internal static string scenario;
        internal static Dictionary<string,string> store = new Dictionary<string,string>();

        internal static void Move(string from, string to) {
            if ((scenario=="install-failure" && from==output) ||
                (scenario=="restore-failure" && from==previous) ||
                (scenario=="marker-failure" && from==Pending))
                throw new Problem(6,"");
            store.Add(to, store[from]);
            store.Remove(from);
        }
        bool Exists(string x, bool directory=false) { return store.ContainsKey(x); }
        string At(string x) { return x; }
        void CheckDirectory(string x) {
            if (scenario=="foreign-file" && x==Bin) throw new Problem(6,"");
        }
        void Build(Action<int,string> noop) {
            store[stage]="scratch";
            store[output]="v2";
            if (scenario=="compile-failure") throw new Problem(6,"");
        }
        string VerifyBin(string x, bool unused) {
            if (scenario=="verify-failure" || scenario=="restore-failure") throw new Problem(5,"");
            return "synthetic";
        }
        string Child(string x,string flags) { return "stub"; }
        bool TrayCreated(int pid,string digest,DateTime earliest) { return true; }
        Problem BackupNotice() { return new Problem(6,""); }

        // INSERT_REVIEWED_METHODS

        static bool Has(string key,string value) {
            string found;
            return store.TryGetValue(key,out found) ? found==value : value==null;
        }
        static bool Run(string step, int code, string active, string backup, string marker) {
            scenario=step; attempted=false;
            store.Clear(); store[Bin]="v1"; store[Pending]="request";
            var p=new Project();
            int actual=0;
            try {
                p.Update((n,s)=>{});
                if(step=="new-request") store[Pending]="next";
                p.StartDesktop();
            }
            catch(Problem e) { actual=e.Code; }
            finally { p.Cleanup(); }
            if (actual!=code || !Has(Bin,active) || !Has(previous,backup) || !Has(Pending,marker)
                || p.KeepBackup!=(backup!=null) || store.ContainsKey(stage)!=(backup!=null))
                return false;
            if (step=="rollback-busy" && !Has(stage+@"\marker","request")) return false;
            return true;
        }
        static int Main() {
            if(!Run("compile-failure",6,"v1",null,"request")) return 11;
            if(!Run("foreign-file",6,"v1",null,"request")) return 12;
            if(!Run("install-failure",6,"v1",null,"request")) return 13;
            if(!Run("verify-failure",5,"v1",null,"request")) return 14;
            if(!Run("marker-failure",6,"v1",null,"request")) return 15;
            if(!Run("start-failure",7,"v1",null,"request")) return 16;
            if(!Run("early-exit",7,"v1",null,"request")) return 17;
            if(!Run("new-request",6,"v1",null,"next")) return 18;
            if(!Run("timeout",8,"v2","v1","request")) return 19;
            if(!Run("restore-failure",6,null,"v1","request")) return 20;
            if(!Run("rollback-busy",6,"v2","v1",null)) return 21;
            if(!Run("tray-without-reveal",0,"v2",null,null)) return 22;
            Console.WriteLine("PASS 12 isolated in-memory installation and rollback branch checks");
            Console.WriteLine("OBSERVED rollback-busy retains backup and staged marker; no live marker");
            Console.WriteLine("OBSERVED tray alone commits v2 and removes previous v1");
            return 0;
        }
    }
}
