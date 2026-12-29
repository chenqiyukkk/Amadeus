"""Offline integration check. No desktop window, audio, profile, keys or paid traffic."""
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from integration.test_service_host import Child

HARNESS = """
using System;
using System.IO;
using System.Threading;
namespace Amadeus {
    internal static class Program {
        internal static readonly bool Experience=false, SimulatedOnline=false, Native=true, NativeTest=false;
        static int Main() {
            try {
                int port = Int32.Parse(Console.ReadLine());
                using(var c = new Conversation(null, port, Console.ReadLine())) {
                    if (c.Mode().GetAwaiter().GetResult()!="mock") return 1;
                    string[] prompts = { "你好，今天过得怎么样？我想和你聊聊",
                                        "能用生活中的例子解释网络延迟吗", "复习得有点累，你能陪我聊聊吗" };
                    string[] subjects = { "今天", "延迟", "复习" };
                    string[] japanese = { "今日", "遅延", "復習" };
                    foreach(var locale in new[]{"zh-CN","ja-JP"}) {
                        for(int i=0;i<prompts.Length;i++){
                            var state=c.SendAsync(prompts[i],CancellationToken.None,locale).GetAwaiter().GetResult();
                            if(c.LastSource!="mock" || c.Phrase!=null || c.ProposalTurnId!=null ||
                               c.SpokenLanguage!=locale || state.text!=c.SpeechZh || state.Japanese!=c.SpeechJa ||
                               !state.text.Contains("离线") || !state.text.Contains(subjects[i]) ||
                               !state.Japanese.Contains(japanese[i]) || !state.Japanese.Contains("オフライン")) return 2;
                            var chunks=SpeechPart.Build(state.text,state.Japanese,locale,false);
                            if (chunks.Length<1) return 3;
                            Console.WriteLine("{0} case {1} {2} {3} segments={4}",locale,i+1,state.action,c.LastEmotion,chunks.Length);
                        }
                    }
                    var fixedLine=c.SendAsync("你好",CancellationToken.None,"ja-JP").GetAwaiter().GetResult();
                    if (c.Phrase!="greeting" || fixedLine.action!="wave") return 4;
                }
                return 0;
            } catch(Exception e) { Console.Error.WriteLine(e.GetType().Name); return 5; }
        }
    }
}
"""


class DesktopDialogue(unittest.TestCase):
    def test_desktop_client_and_owned_child(self):
        folder = Path(self.enterContext(tempfile.TemporaryDirectory(dir=ROOT/"conversation")))
        source, exe = folder/"Host.cs", folder/"Host.exe"
        source.write_text(HARNESS, encoding="utf-8-sig")
        compiler = Path(os.environ["WINDIR"])/"Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        env = {k: os.environ[k] for k in ("SYSTEMROOT", "WINDIR", "TEMP", "TMP", "SYSTEMDRIVE",
                                         "PATH", "USERPROFILE", "LOCALAPPDATA") if k in os.environ}
        options = dict(cwd=ROOT, creationflags=subprocess.CREATE_NO_WINDOW, env=env,
                       capture_output=True, timeout=35)
        result = subprocess.run([compiler, "/nologo", "/platform:x64", "/codepage:65001",
                                 "/r:System.Web.Extensions.dll", "/r:System.Net.Http.dll",
                                 f"/out:{exe}", source, ROOT/"desktop/Conversation.cs",
                                 ROOT/"desktop/GsvSequence.cs"], stdin=subprocess.DEVNULL, **options)
        self.assertEqual(result.returncode, 0, result.stdout.decode(errors="replace"))
        with patch.dict(os.environ, env, clear=True):
            child = Child(self, "--test-delay-ms", "0", offline=True)
        self.assertEqual(child.http("/v1/status", auth=False)[0], 403)
        status, view = child.http("/v1/status")
        self.assertEqual((status, view["mode"], view["reason"], view["memory"]), (200, "offline", "offline_only", "off"))
        result = subprocess.run([exe], input=f"{child.port}\n{child.token}\n".encode(), **options)
        self.assertEqual(child.http("/v1/cost")[1]["spent_usd"], "0")
        self.assertTrue(child.command("stop")["ok"])
        child.exited(self)
        self.assertEqual(result.returncode, 0, result.stderr.decode(errors="replace")[:80])
        print(result.stdout.decode("ascii").strip())


if __name__ == "__main__":
    unittest.main()
