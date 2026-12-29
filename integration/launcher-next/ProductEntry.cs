using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace Amadeus.Entry
{
    internal static class Integrated
    {
        [STAThread]
        static int Main(string[] args) { return Project.RunIntegrated(args); }
    }

    internal sealed partial class Project
    {
        const string OriginalStamp = "1BD8F55E3020054E3FF3BE82B81BFE1BC00E296E3096619CD788210D45150F40";
        const string BakedStamp = "AE8AD25BF8CE1E24FF55D34FC1DA610AB7D05E4534030CF83BB837F0C75F0998";
        const string BakedPath = @"desktop\actor-baked.js";

        // Called from StartDesktop while the original file remains read-locked.
        // Never evaluate the JS, load an assembly, or resolve a file from a log.
        internal static bool MatchingPair(string original,string candidate)
        {
            return original==OriginalStamp && candidate==BakedStamp;
        }

        FileStream LockBaked(FileStream original)
        {
            if (!Exists(BakedPath)) return null;
            string basis=Digest(original.Name);
            if (basis!=OriginalStamp) return null;
            var alternate=File.OpenRead(At(BakedPath));
            try {
                if (MatchingPair(basis,Digest(alternate.Name))) return alternate;
            }
            catch { alternate.Dispose();throw; }
            alternate.Dispose();
            return null;
        }

        static string ExpectedBundle(FileStream locked)
        {
            return "served avatar/kurisu2d/bundle.js bytes="+locked.Length.ToString(CultureInfo.InvariantCulture)+
                " sha256="+Digest(locked.Name);
        }

        static string DiagnosticCommand(string[] args)
        {
            if (args.Length!=1) return null;
            switch(args[0]) {
                case "--verify-experience": return "--local --desktop --verify --experience";
                case "--record-experience": return "--local --desktop --verify --experience --record";
                case "--verify-native": return "--local --desktop --verify-native";
                default: return null;
            }
        }

        internal static int RunIntegrated(string[] args)
        {
            string fixedArgs=DiagnosticCommand(args);
            if(fixedArgs==null)return Main(args);
            bool native=args[0]=="--verify-native";
            try {
                using(Locks.Take(Locks.Launcher)) {
                    if(native?Locks.Busy():Locks.Exists(Locks.Check))throw Problem.Busy();
                    var app=new Project();
                    try {
                        // Inspect rejects an unfinished journal before a new stage exists.
                        // No Recover, Update, Install, StartDesktop or Commit on diagnostics.
                        app.Inspect();
                        if(native && (SystemInformation.TerminalServerSession || Screen.AllScreens.Length!=1))return 4;
                        app.CheckInputs();
                        app.Build((progress,text)=>{});
                        string path=app.Target(Host);
                        using(File.OpenRead(path))
                        using(File.OpenRead(app.Target(Actions))) {
                            app.VerifyBin(app.output,false);
                            if(app.Unfinished()!=null)return 6;
                            if(native?Locks.Busy():Locks.Exists(Locks.Check))throw Problem.Busy();
                            // The staged host independently rechecks PanelIdentity, Shell.TestSafe,
                            // foreground and monitor count before any bounded native test mount.
                            var command=app.Child(path,fixedArgs);
                            command.WindowStyle=ProcessWindowStyle.Hidden;
                            using(var child=Process.Start(command)) {
                                child.WaitForExit();
                                return child.ExitCode;
                            }
                        }
                    }
                    finally {
                        // Only our private, non-transactional build may be cleaned.
                        if(app.stage!=null && !app.installed && !app.saved && !app.recorded &&
                           !app.committed && !app.KeepBackup && app.journal==null)app.Cleanup();
                    }
                }
            }
            catch(Exception ex) {return Problem.Explain(ex).Code;}
        }
    }
}
