// Only built into the disposable console probe. Never linked into Amadeus.exe.
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Amadeus.Entry
{
    internal static class ProductProbe
    {
        static int Main()
        {
            var folder=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            if(folder.Name!="entry-fixture" || !folder.Parent.Name.StartsWith("check-") ||
               folder.Parent.Parent.Name!="launcher-next" || !Locks.Launcher.StartsWith(@"Local\RecoveryTest."))
                return 92;
            try {
                Directory.CreateDirectory(Path.Combine(folder.FullName,@"desktop\.cache"));
                new Project().ExerciseEntry();
                return 0;
            }
            catch(Exception ex) {Console.WriteLine("FAIL "+ex.GetType().Name+" "+ex.Message);return 1;}
        }
    }

    internal sealed partial class Project
    {
        static void Test(bool ok,string name)
        {
            if(!ok)throw new InvalidOperationException(name);
            Console.WriteLine("PASS "+name);
        }

        internal void ExerciseEntry()
        {
            Test(DiagnosticCommand(new[]{"--verify-experience"})=="--local --desktop --verify --experience" &&
                 DiagnosticCommand(new[]{"--record-experience"})=="--local --desktop --verify --experience --record" &&
                 DiagnosticCommand(new[]{"--verify-native"})=="--local --desktop --verify-native","three exact diagnostic commands");
            Test(DiagnosticCommand(new string[0])==null &&
                 RunIntegrated(new[]{"--verify-native","--login"})==2 &&
                 RunIntegrated(new[]{"--verify-native & whoami"})==2 &&
                 RunIntegrated(new[]{"--record-experience","extra"})==2 &&
                 RunIntegrated(new[]{"--verify-experience "})==2 &&
                 RunIntegrated(new[]{"--VERIFY-NATIVE"})==2,"invalid flags rejected before launching a child");
            Test(MatchingPair("1BD8F55E3020054E3FF3BE82B81BFE1BC00E296E3096619CD788210D45150F40",
                "AE8AD25BF8CE1E24FF55D34FC1DA610AB7D05E4534030CF83BB837F0C75F0998") &&
                !MatchingPair(BakedStamp,BakedStamp) && !MatchingPair(OriginalStamp,OriginalStamp),"only approved avatar pair selected");

            string sample=At(@"desktop\synthetic.bin");
            File.WriteAllBytes(sample,new byte[]{1,2,3,4});
            string art;
            using(var original=File.OpenRead(sample)) {
                Test(LockBaked(original)==null,"missing optional file falls back");
                File.WriteAllText(At(BakedPath),"unapproved");
                Test(LockBaked(original)==null,"unapproved avatar falls back");
                art=ExpectedBundle(original);
                Test(art=="served avatar/kurisu2d/bundle.js bytes=4 sha256="+Digest(sample),"virtual URL byte length and digest");
            }
            string host=new string('A',64),actions=new string('B',64);
            string scripts="injected bridge="+new string('C',64)+" layout="+new string('D',64);
            DateTime minimum=DateTime.UtcNow.AddSeconds(-10);
            string stamp=DateTimeOffset.Now.ToString("o",CultureInfo.InvariantCulture)+" ";
            string report=String.Join("",new[]{
                "mode=native verify=False displays=1 process=913 manager=11",
                "host=desktop-local build=sample sha256="+host+" chat=NativeChat voice=muted",
                "actions-file sha256="+actions+" ui=companion",
                "tray=created hotkey=False managerVisible=False",
                "attached raised=True managedVisible=True target=fixture alpha=0",
                scripts,"actor pack=original snapshot="+Digest(sample),art,
                "revealed alpha=255 covered=True service=False animated2D=True preview=False layer=21 servicePid=0 foregroundUnchanged=False"
            }.Select(line=>stamp+line+"\r\n"));
            Func<string,bool> ready=delegate(string value){
                File.WriteAllText(At(Report),value,new UTF8Encoding(false));
                return ReadyLayer(913,host,actions,scripts,art,minimum)!=null;
            };
            Test(ready(report),"companion complete reveal accepted");
            Test(!ready(report.Replace("ui=companion","ui=desktop-glass orbit=v3")) &&
                 !ready(report.Replace("ui=companion","ui=desktop-glass orbit=v2")) &&
                 !ready(report.Replace("process=913","process=914")) &&
                 !ready(report.Replace("verify=False","verify=True")) &&
                 !ready(report.Replace(host,new string('1',64))) &&
                 !ready(report.Replace(actions,new string('2',64))) &&
                 !ready(report.Replace(scripts,scripts+"x")) &&
                 !ready(report.Replace("bytes=4","bytes=5")) &&
                 !ready(report.Replace(art,art+"x")),"v2 wrong pid test-mode and wrong digests rejected");
            Test(!ready(report.TrimEnd()) && !ready(report+stamp+"detached fixture\n") &&
                 !ready(report+stamp+"attached target=fixture alpha=0\n") &&
                 !ready(report+report) && !ready(report+new string('x',65536)+"\n"),
                 "incomplete detached repeated and oversized sessions rejected");

            string stageName=@"desktop\.amadeus-"+Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(At(stageName+@"\previous"));
            string pending=At(stageName+@"\upgrade.pending"),old=At(stageName+@"\previous\Amadeus.build");
            File.WriteAllText(pending,"pending"); File.WriteAllText(old,"backup");
            File.WriteAllText(At(Pending),"update");
            // This isolated copy replaces process discovery and every mutex name.
            // Inspect rejects this journal before looking for package inputs.
            Test(RunIntegrated(new[]{"--verify-experience"})==6 &&
                 RunIntegrated(new[]{"--record-experience"})==6 &&
                 RunIntegrated(new[]{"--verify-native"})==6 &&
                 File.ReadAllText(pending)=="pending" && File.ReadAllText(old)=="backup" &&
                 File.ReadAllText(At(Pending))=="update","all diagnostics preserve prior journal backup and update marker");
        }
    }
}
