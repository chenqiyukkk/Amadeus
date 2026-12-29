"""Silent check using the real desktop client classes. No UI, profile or speaker."""
import array
import hashlib
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from integration.test_service_host import Child


HARNESS = """
using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
namespace Amadeus {
    internal static class Program {
        internal static readonly string Root = Directory.GetCurrentDirectory();
        internal static readonly bool Experience=false, SimulatedOnline=false, Native=true, NativeTest=false;
        static void Report(string source, string locale, JapaneseSource speech) {
            using (var sha = SHA256.Create()) {
                string digest = BitConverter.ToString(sha.ComputeHash(speech.Pcm)).Replace("-","");
                Console.WriteLine("{0} {1} {2} {3} {4}",source,locale,speech.Rate,speech.Pcm.Length,digest);
            }
        }
        static int Main() {
            try {
                int port = Int32.Parse(Console.ReadLine());
                using (var voice = new GsvPipe())
                using (var c = new Conversation(null, port, Console.ReadLine())) {
                    voice.Warm(false);
                    foreach (var locale in new[] {"zh-CN", "ja-JP"}) {
                        var state = c.SendAsync(locale=="zh-CN" ? "こんにちは" : "你好",
                                                CancellationToken.None, locale).GetAwaiter().GetResult();
                        if (c.SpokenLanguage!=locale || c.Phrase!="greeting" || state.action!="wave"
                            || c.SpeechZh!=state.text || c.SpeechJa!=state.Japanese
                            || !state.text.Contains("红莉栖") || !state.Japanese.Contains("紅莉栖")) return 1;
                        var line = locale=="zh-CN" ? c.SpeechZh : c.SpeechJa;
                        var data = JapaneseSource.Synthesize(line, locale, CancellationToken.None)
                                                 .GetAwaiter().GetResult();
                        double max=0;
                        for(int i=0; i<data.DurationMs; i+=20) max=Math.Max(max,data.Opening(i));
                        if (max<=0 || data.Opening(data.DurationMs)!=0) return 2;
                        Report("Windows",locale,data);
                        Report("A",locale,voice.Next(line,locale,CancellationToken.None).GetAwaiter().GetResult());
                        state = c.SendAsync("你是谁", CancellationToken.None, locale).GetAwaiter().GetResult();
                        if (c.Phrase!="offline.intro" || c.SpeechZh!=state.text ||
                            c.SpeechJa!=state.Japanese || c.SpokenLanguage!=locale) return 4;
                        var parts=SpeechPart.Build(c.SpeechZh,c.SpeechJa,locale,c.Phrase!=null);
                        if (parts.Length!=1) return 5;
                        var speech=voice.Next(parts[0].Line,locale,CancellationToken.None).GetAwaiter().GetResult();
                        if (speech.Rate!=48000 || speech.DurationMs<400) return 6;
                        Report("A",locale,speech);
                    }
                }
                return 0;
            } catch (Exception e) { Console.Error.WriteLine(e.GetType().Name); return 3; }
        }
    }
}
"""


class CheckHost(unittest.TestCase):
    def test_private_client_and_local_voice(self):
        from conversation.phrase_cache import load
        from conversation.gsv_cache import read_fixed, PHRASES
        expected = []
        for language in ("zh-CN", "ja-JP"):
            sample = load("greeting", language)
            windows = hashlib.sha256(sample.pcm).hexdigest().upper()
            expected.append(f"Windows {language} {sample.sample_rate} {len(sample.pcm)} {windows}")
            for key in ("greeting", "offline.intro"):
                cached = read_fixed(PHRASES[key].line(language), language)
                self.assertIsNotNone(cached, "build A offline cache first")
                samples = array.array("h", cached)
                gain = min(10**((7.6 if language == "zh-CN" else 6.7)/20), 23170/max(map(abs, samples)))
                matched = array.array("h", (round(value * gain) for value in samples)).tobytes()
                digest = hashlib.sha256(matched).hexdigest().upper()
                self.assertNotEqual(windows, digest)
                expected.append(f"A {language} 48000 {len(cached)} {digest}")
        folder = Path(self.enterContext(tempfile.TemporaryDirectory(dir=ROOT / "conversation")))
        source, exe = folder / "HostCheck.cs", folder / "HostCheck.exe"
        source.write_text(HARNESS, encoding="utf-8-sig")
        compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        env = {k: os.environ[k] for k in ("SYSTEMROOT", "WINDIR", "TEMP", "TMP", "SYSTEMDRIVE",
                                         "PATH", "USERPROFILE", "LOCALAPPDATA") if k in os.environ}
        options = dict(cwd=ROOT, creationflags=subprocess.CREATE_NO_WINDOW, env=env,
                       stdin=subprocess.DEVNULL, capture_output=True, timeout=35)
        result = subprocess.run([compiler, "/nologo", "/platform:x64", "/codepage:65001",
                                 "/r:System.Web.Extensions.dll", "/r:System.Net.Http.dll",
                                 f"/out:{exe}", source, ROOT / "desktop/Conversation.cs",
                                 ROOT / "desktop/JapaneseSource.cs", ROOT / "desktop/GsvPipe.cs",
                                 ROOT / "desktop/GsvSequence.cs"],
                                **options)
        self.assertEqual(result.returncode, 0, result.stdout.decode(errors="replace"))
        child = Child(self, offline=True)
        del options["stdin"]
        result = subprocess.run([exe], input=f"{child.port}\n{child.token}\n".encode(), **options)
        self.assertTrue(child.command("stop")["ok"])
        child.exited(self)
        self.assertEqual(result.returncode, 0, result.stderr.decode(errors="replace")[:80])
        self.assertEqual(result.stdout.decode("ascii").splitlines(), expected)
        print(*expected, sep="\n")


if __name__ == "__main__":
    unittest.main()
