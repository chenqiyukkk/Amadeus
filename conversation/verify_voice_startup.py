"""Run the desktop startup policy and real private pipe with a synthetic loader."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
import venv

ROOT = Path(__file__).resolve().parents[1]
ENGINE = r"""
import os, time
from pathlib import Path

class GsvEngine:
    def __init__(self):
        with open("loads", "a") as stream:
            print(os.getpid(), file=stream)
        index = str(len(Path("loads").read_text().splitlines()))
        Path("loader" + index).touch()
        while not Path("ready" + str(os.getpid())).exists():
            if Path("fail" + index).exists():
                Path("failed" + index).touch()
                raise RuntimeError("simulated low GPU memory")
            if Path("allow" + index).exists():
                return
            time.sleep(.02)

    def synthesize(self, line, locale):
        assert (line, locale) == ("你好。", "zh-CN")
        return b"\x01\x00" * 4800
"""
CACHE = r"""
def read_fixed(line, locale):
    with open("requests", "a") as stream:
        print(locale, file=stream)
    if (line, locale) == ("こんにちは。", "ja-JP"):
        return b"\x01\x00" * 4800
"""
HARNESS = r"""
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Amadeus {
    static class Program {
        internal static string Root=Directory.GetCurrentDirectory(), Data=Path.Combine(Root,".local");
        internal static bool Native=true, Local=true, NativeTest, Verify=false, WallCheck=false;
    }
    sealed partial class ControlWindow {
        sealed class Session {
            public string ApprovedProvider="minimax", mode="offline", activity="active";
            public bool CloudApproved, SpeechApproved;
        }
        readonly GsvPipe gsv=new GsvPipe();
        readonly Session conversation=new Session(), configuration=new Session();
        object configOwner, backend=new object();
        bool service, LocalAlive=true, closed=false, switching, manual;
        bool soundEnabled, silentVoiceTest, useGsv, useMiniVoice;
        string voiceLocale="ja-JP", lastVoiceStatus;
        void CancelForModeChange(){}
        void PreferenceNotice(string note) {throw new Exception(note);}
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        static void Stopped(int pid) {
            try { using(var child=Process.GetProcessById(pid))
                Check(child.WaitForExit(3000),"loader still alive"); }
            catch(ArgumentException){}
        }
        void Start(bool grant) {
            switching=true;
            RestoreVoiceChoice();
            configOwner=backend;
            conversation.CloudApproved=conversation.SpeechApproved=grant;
            if(grant)configuration.mode="verified";
            ApplyVoiceStatus(false,true);
            service=true;
            switching=false;
            WarmLocalVoice();
        }
        static int Main() {
            try {Run();return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
        }
        static void PreheatFailure(int attempt,bool retryWorks) {
            using(var pipe=new GsvPipe()) {
                pipe.Warm(true);
                Check(SpinWait.SpinUntil(()=>File.Exists("loader"+attempt),5000),"preload not started");
                // Keep the first probe in the loading state until the private
                // worker has served a fixed line, then let startup fail.
                var first=pipe.Next("こんにちは。","ja-JP",CancellationToken.None);
                Check(first.Wait(3000) && first.Result.DurationMs==100,"cache during preload");
                File.WriteAllText("fail"+attempt,"");
                Check(SpinWait.SpinUntil(()=>File.Exists("failed"+attempt),3000),"no failure marker");
                var cached=pipe.Next("こんにちは。","ja-JP",CancellationToken.None);
                Check(cached.Wait(3000) && cached.Result.DurationMs==100,"cache after failed preload");
                Check(File.ReadAllLines("loads").Length==attempt,"cached reply retried the loader");
                int requests=File.ReadAllLines("requests").Length;
                File.WriteAllText((retryWorks?"allow":"fail")+(attempt+1),"");
                pipe.Warm(true);
                var reply=pipe.Next("你好。","zh-CN",CancellationToken.None,true);
                try {
                    var clip=reply.GetAwaiter().GetResult();
                    Check(retryWorks && clip.DurationMs==100,"unexpected retry result");
                } catch(InvalidDataException) {Check(!retryWorks,"failed to recover preload");}
                var loads=File.ReadAllLines("loads");
                Check(loads.Length==attempt+1,"restart count");
                Stopped(Int32.Parse(loads[attempt-1]));
                Check(File.ReadAllLines("requests").Length==requests+(retryWorks?1:0),"text dispatched twice");
            }
        }
        static void Run() {
            var a=new ControlWindow();
            a.Start(false);
            Check(!a.soundEnabled && !File.Exists("loads"),"fresh startup");
            a.manual=true;
            a.SelectVoice("ja-JP",true);
            Check(a.voicePreferenceSaved && File.ReadAllText(Path.Combine(Program.Data,"voice-v1.txt"))=="ja-JP","locale");
            // Status restoration happens during switching. Never launch a
            // worker from a test, paused desktop or untrusted service.
            Program.NativeTest=true;
            var test=new ControlWindow();
            test.Start(false);test.SelectVoice("");
            Check(!test.soundEnabled,"test profile");
            Program.NativeTest=false;
            var b=new ControlWindow();
            b.configuration.activity="privacy";
            b.Start(false);
            b.configuration.activity="active";
            b.switching=true;b.WarmLocalVoice();b.switching=false;
            b.manual=true;b.WarmLocalVoice();b.manual=false;
            b.configOwner=null;b.WarmLocalVoice();b.configOwner=b.backend;
            Thread.Sleep(300);
            Check(b.useGsv && b.voiceLocale=="ja-JP" && !File.Exists("loads"),"startup guards");
            // An authorized cloud voice cannot override a later local selection.
            var c=new ControlWindow();
            c.Start(true);
            Check(c.useGsv && !c.useMiniVoice && c.voiceLocale=="ja-JP","local restore");
            for(int i=0;i<20;i++)c.WarmLocalVoice();
            Check(SpinWait.SpinUntil(()=>File.Exists("loader1"),5000),"no startup preheat");
            Check(!File.Exists("requests"),"startup spoke");
            var cached=c.gsv.Next("こんにちは。","ja-JP",CancellationToken.None);
            Check(cached.Wait(3000) && cached.Result.DurationMs==100,"fixed reply blocked");
            c.SelectVoice("zh-CN",true);
            var first=c.gsv.Next("你好。","zh-CN",CancellationToken.None,true);
            Check(SpinWait.SpinUntil(()=>c.gsv.WaitingForModel,3000),"dynamic reply did not wait");
            Check(File.ReadAllLines("requests").Length==1,"dynamic text sent too early");
            File.WriteAllText("ready"+File.ReadAllLines("loads")[0],"");
            Check(first.Wait(3000) && first.Result.DurationMs==100,"first dynamic reply");
            var loads=File.ReadAllLines("loads");
            Check(loads.Length==1 && File.ReadAllLines("requests").Length==2,"duplicate loader");
            c.SelectVoice("");
            Stopped(Int32.Parse(loads[0]));
            var d=new ControlWindow();
            d.Start(true);
            Check(!d.soundEnabled,"mute overridden by grant");
            d.SelectVoice("zh-CN",true,true);
            var e=new ControlWindow();
            e.Start(true);
            Check(e.useMiniVoice && e.soundEnabled && e.lastVoiceStatus!=null,"authorized voice");
            var f=new ControlWindow();
            f.Start(false);
            Check(!f.soundEnabled,"voice without a grant");
            f.SelectVoice("ja-JP");
            var g=new ControlWindow();g.Start(false);
            Check(!g.soundEnabled,"debug voice persisted");
            File.WriteAllText(Path.Combine(Program.Data,"voice-v1.txt"),"invalid");
            var h=new ControlWindow();h.Start(true);
            Check(!h.soundEnabled,"invalid preference");
            Thread.Sleep(300);
            Check(File.ReadAllLines("loads").Length==1,"unexpected worker");
            // A local selection can preheat offline. Privacy mode must stop
            // that same worker even if the engine has not finished loading.
            a.SelectVoice("zh-CN",true);
            var offline=new ControlWindow();offline.Start(false);
            Check(offline.soundEnabled && !offline.useMiniVoice && offline.voiceLocale=="zh-CN","offline selection");
            Check(SpinWait.SpinUntil(()=>File.Exists("loader2"),5000),"offline preheat");
            int pid=Int32.Parse(File.ReadAllLines("loads")[1]);
            offline.configuration.activity="privacy";
            offline.ApplyVoiceStatus(false,false);
            Stopped(pid);
            PreheatFailure(3,true);
            PreheatFailure(5,false);
            // An earlier pre-load failed while the user was away. Opening the
            // editor and starting to type must notice and restart it, before
            // any message exists and without relying on the tray status UI.
            using (var editor=new GsvPipe()) {
                int count=File.ReadAllLines("requests").Length;
                File.WriteAllText("fail7","");
                File.WriteAllText("allow8","");
                editor.Warm(true);
                Check(SpinWait.SpinUntil(()=>File.Exists("failed7"),5000),"no cold failure on startup");
                Thread.Sleep(150);
                editor.Warm(true);
                Thread.Sleep(850);
                editor.Warm(true);
                Check(SpinWait.SpinUntil(()=>File.Exists("loader8"),4000),"editor did not restart failed loader");
                Check(File.ReadAllLines("requests").Length==count,"typing sent text");
                Check(SpinWait.SpinUntil(()=>editor.ModelLabel=="模型就绪",5000),"editor readiness");
                Check(editor.Next("你好。","zh-CN",CancellationToken.None,true).GetAwaiter().GetResult().DurationMs==100,
                    "speech after editor recovery");
                Check(File.ReadAllLines("loads").Length==8 && File.ReadAllLines("requests").Length==count+1,
                    "extra editor load or speech");
            }
            Console.WriteLine("PASS silent startup, permissions, single loader, cache, dynamic reuse, exit");
        }
    }
}
"""


@unittest.skipUnless(os.name == "nt", "Desktop requires Windows")
class Startup(unittest.TestCase):
    def test_voice_choice_and_worker(self):
        with tempfile.TemporaryDirectory() as tmp:
            fixture = Path(tmp)
            venv.EnvBuilder(with_pip=False).create(fixture / "vibevoice_env")
            child = fixture / "conversation"
            child.mkdir()
            shutil.copyfile(ROOT / "conversation/gsv_worker.py", child / "gsv_worker.py")
            (child / "gsv_engine.py").write_text(ENGINE, encoding="utf-8")
            (child / "gsv_cache.py").write_text(CACHE, encoding="utf-8")
            (fixture / "Check.cs").write_text(HARNESS, encoding="utf-8-sig")
            compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
            subprocess.run([compiler, "/nologo", "/langversion:5", "/platform:x64", "/codepage:65001",
                            "/r:System.Web.Extensions.dll", "/out:Check.exe", "Check.cs",
                            ROOT / "desktop/VoiceStartup.cs", ROOT / "desktop/JapaneseSource.cs",
                            ROOT / "desktop/GsvPipe.cs"], check=True, cwd=fixture, timeout=20)
            subprocess.run([fixture / "Check.exe"], check=True, cwd=fixture, timeout=25,
                           creationflags=subprocess.CREATE_NO_WINDOW,
                           env={**os.environ, "USERPROFILE": tmp})


if __name__ == "__main__":
    unittest.main()
