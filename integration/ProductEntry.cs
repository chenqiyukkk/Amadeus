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

        FileStream LockEnsemble()
        {
            string host=Path.GetDirectoryName(At(BakedPath));
            if(!Amadeus.Media.FrameVault.Selected(Path.Combine(host,".local")))return null;
            using(var vault=Amadeus.Media.FrameVault.Open(Directory.GetParent(host).FullName))
                return vault==null?null:vault.DetachScript();
        }

        FileStream LockBaked(FileStream original)
        {
            if (!Exists(BakedPath)) return null;
            string basis=Digest(original.Name);
            if (basis!=OriginalStamp) return null;
            var alternate=File.OpenRead(At(BakedPath));
            try {
                if (MatchingPair(basis,Digest(alternate.Name))) {
                    var study=LockEnsemble();
                    if(study==null)return alternate;
                    alternate.Dispose();
                    return study;
                }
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
#if AMADEUS_PORTABLE
                case "--verify-experience": return "--local --desktop --verify --experience --ensemble-experience";
#else
                case "--verify-experience": return "--local --desktop --verify --experience";
#endif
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
            // Evidence for the film and the mount must refer to the pinned
            // daily binary. Only the pre-install experience compiles in isolation.
            bool installedEvidence=native || args[0]=="--record-experience";
            bool useBin=installedEvidence;
#if AMADEUS_PORTABLE
            // Off-screen diagnostics run against the same pinned pair as a regular launch.
            useBin=true;
#endif
            try {
                using(Locks.Take(Locks.Launcher)) {
                    if(installedEvidence?Locks.Busy():Locks.Exists(Locks.Check))throw Problem.Busy();
                    var app=new Project();
                    try {
                        // Inspect rejects an unfinished journal before a new stage exists.
                        // No Recover, Update, Install, StartDesktop or Commit on diagnostics.
                        app.Inspect();
#if AMADEUS_PORTABLE
                        if(!String.IsNullOrEmpty(app.Warning))return 11;
#endif
                        if(native && (SystemInformation.TerminalServerSession || Screen.AllScreens.Length!=1))return 4;
                        if(useBin && (app.UpdateNeeded || app.Exists(Pending)))return 10;
                        if(!useBin) {
                            app.CheckInputs();
                            app.Build((progress,text)=>{});
                        }
                        string dir=useBin?Bin:app.output;
                        string path=app.At(dir+"\\"+Host);
                        string actions=app.At(dir+"\\"+Actions);
                        using(File.OpenRead(path))
                        using(File.OpenRead(actions)) {
                            string hash=app.VerifyBin(dir,false);
                            if(useBin && (app.Exists(Pending) || hash!=app.release[0] || Digest(actions)!=app.release[1]))return 10;
                            if(app.Unfinished()!=null)return 6;
                            if(installedEvidence?Locks.Busy():Locks.Exists(Locks.Check))throw Problem.Busy();
                            // The installed host independently rechecks PanelIdentity, Shell.TestSafe,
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
