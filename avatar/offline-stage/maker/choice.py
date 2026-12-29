"""Exercise launcher/host scene selection in a fresh temporary directory only."""
import tempfile,os,subprocess,shutil,sys
from pathlib import Path
source=Path(sys.argv[1]) if len(sys.argv)>1 else Path(__file__).resolve().parents[3]
csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
with tempfile.TemporaryDirectory() as d:
    root=Path(d)
    for asset in ('avatar/offline-stage/maker/trial.js','desktop/actor-baked.js','avatar/kurisu2d/bundle.js'):
        dst=root/asset
        dst.parent.mkdir(exist_ok=True,parents=True)
        shutil.copyfile(source/asset,dst)
    launcher=(source/'integration/ProductEntry.cs').read_text(encoding='utf-8-sig')
    entry=launcher[launcher.index('    internal sealed partial class Project'):launcher.index('        static string DiagnosticCommand')]
    (root/'Choice.cs').write_text(r'''
using System;
using System.IO;
using System.Globalization;
using System.Windows.Forms;
namespace Amadeus {
    static class Program {
        internal static string Root=Environment.CurrentDirectory;
        internal static string Data=Path.Combine(Root,@"desktop\.local");
        internal static bool Native=true,Verify=false,NativeTest=false;
    }
    static class NativeReport {
        internal static string Digest(Stream s) {
            using(var h=System.Security.Cryptography.SHA256.Create()) {
                string val=BitConverter.ToString(h.ComputeHash(s)).Replace("-","");
                s.Position=0;return val;
            }
        }
    }
}
namespace Amadeus.Entry {
''' + entry + r'''
        string At(string s){return Path.Combine(Program.Root,s);}
        bool Exists(string s){return File.Exists(At(s));}
        static string Digest(string path){using(var f=File.OpenRead(path))return NativeReport.Digest(f);}
        void Test(bool enabled){
            using(var original=File.OpenRead(At(@"avatar\kurisu2d\bundle.js")))
            using(var launcher=LockBaked(original))
            using(var session=OfflineMotion.Open()){
                if(launcher==null||(session!=null)!=enabled)throw new Exception("missing pack");
                string target=enabled?OfflineMotion.Digest:BakedStamp;
                if(!ExpectedBundle(launcher).EndsWith(target) || (enabled && (launcher.Length!=session.Length||
                   session.Position!=0||NativeReport.Digest(session)!=target)))throw new Exception("launch disagreement");
            }
        }
        [STAThread] static void Main() {
            Project app=new Project();
            app.Test(false);
            OfflineMotion.Save(true);app.Test(true);
            Program.NativeTest=true;if(OfflineMotion.Open()!=null)throw new Exception("test must use baseline");
            Program.NativeTest=false;
            OfflineMotion.Save(false);app.Test(false);
            OfflineMotion.Save(true);app.Test(true);
            string file=app.At(@"avatar\offline-stage\maker\trial.js");
            using(var f=File.OpenWrite(file)){f.Position=901;f.WriteByte(0);}
            app.Test(false);
            File.WriteAllText(file,"partial");app.Test(false);
            Console.WriteLine("PASS default, enable, pause for verification, disable, re-enable, changed and truncated pack, launcher/host digest agreement");
        }
    }
}
''',encoding='utf8')
    env=dict(os.environ,TEMP=d,TMP=d)
    subprocess.run([csc,'/nologo','/langversion:5','/platform:x64','/codepage:65001','/target:exe','/out:Choice.exe','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','Choice.cs',source/'desktop/OfflineMotion.cs'],cwd=root,env=env,check=True)
    subprocess.run([root/'Choice.exe'],cwd=root,env=env,timeout=35,check=True)
