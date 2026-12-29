// Test-only console entry point. Compile with the four launcher sources in a
// disposable fixture. No host is started. Do not include in the product.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Amadeus.Entry
{
    internal sealed partial class Project
    {
        static void RequireCold(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException(message);
        }

        static string CopyState(Project copy)
        {
            return String.Join("\n",Directory.GetFiles(copy.At(Bin)).OrderBy(p=>p)
                .Select(p=>Path.GetFileName(p)+"="+Digest(p)));
        }

        // Use the actual product launcher's silent preflight, never a regular
        // launch. A second copy with the wrong release pins must be rejected.
        void Preflight(int expected)
        {
            var command=Child(At("Amadeus.exe"),"--check");
            command.WindowStyle=ProcessWindowStyle.Hidden;
            using(var process=Process.Start(command)){
                RequireCold(process.WaitForExit(30000) && process.ExitCode==expected,
                    "Unexpected launcher result. Expected "+expected);
            }
        }

        static int MainFixture()
        {
            var here=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            RequireCold(Regex.IsMatch(here.Name,"^cold-[a-f0-9]{32}$") &&
                here.Parent.Name=="test-output" && here.Parent.Parent.Name=="integration" &&
                File.Exists(Path.Combine(here.FullName,"fixture-only.txt")),"Not a disposable fixture.");
            var app=new Project();
            RequireCold(Path.GetFullPath(app.root)==here.FullName && !app.Exists(Report),"Unexpected project root.");
            app.Inspect();
            RequireCold(app.UpdateNeeded && app.Exists(Pending) && app.Warning.Length==0,
                "Need a complete local project with a pending update.");
            string old=CopyState(app);
            string marker=Digest(app.At(Pending));
            app.Preflight(10);
            Console.WriteLine("PASS copied GUI --check=10; all dependencies available, pending fixture");
            try{
                app.CompileCheck=true;
                app.Build((n,text)=>{});
                string host=Digest(app.Target(Host)), actions=Digest(app.Target(Actions));
                RequireCold(host!=Digest(app.At(Bin+"\\"+Host)), "No new build");
                Console.WriteLine("PASS staged WinExe="+host+" actions="+actions);
                // Simulate an unexpected file, then a locked component in this
                // private copy. Neither test may touch or terminate a process.
                string foreign=app.At(Bin+@"\fixture-only.txt");
                using(File.Open(foreign,FileMode.CreateNew)){}
                bool denied=false;
                try{app.Swap();}catch(Problem){denied=true;}
                RequireCold(denied && !app.saved && !app.installed && File.Exists(foreign),"Unexpected file accepted");
                File.Delete(foreign);
                denied=false;
                using(File.OpenRead(app.At(Bin+"\\"+Host))){
                    try{app.Swap();}catch(IOException){denied=true;}
                }
                RequireCold(denied && !app.saved && !app.installed && old==CopyState(app),
                    "Locked copy must remain untouched");
                Console.WriteLine("PASS unexpected file and locked binary both block swap, unchanged original hashes");

                app.Swap();
                RequireCold(!app.Exists(Pending) && app.installed && app.saved && app.tookMarker &&
                    File.ReadAllText(app.At(Bin+"\\"+Receipt))==host+"\n"+actions,"Missing component receipt");
                app.Preflight(0);
                Console.WriteLine("PASS installed pair matches Amadeus.build; copied GUI --check=0");
                app.Restore();
                RequireCold(old==CopyState(app) && app.Exists(Pending) && marker==Digest(app.At(Pending)),
                    "Rollback did not restore previous files and marker");
                app.Preflight(10);
                Console.WriteLine("PASS restored all prior files and marker byte-for-byte; copied GUI --check=10");
                app.Swap();
                app.Preflight(0);
                Console.WriteLine("PASS retry installed the same verified build; copied GUI --check=0");
            }finally{app.Cleanup();}
            RequireCold(!app.Exists(app.stage,true) && !app.Exists(Report),"Unexpected leftover or host launch");
            return 0;
        }

        internal static int CheckCold()
        {
            try{return MainFixture();}
            catch(Exception ex){Console.Error.WriteLine(ex.GetType().Name+" "+ex.Message);return 1;}
        }
    }

    internal static class ColdFixture
    {
        static int Main(){return Project.CheckCold();}
    }
}
