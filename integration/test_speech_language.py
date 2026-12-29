"""Exercise the desktop language router and an isolated, offline service without audio."""
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from conversation import brain
from integration.test_service_host import Child


class SpeechLanguage(unittest.IsolatedAsyncioTestCase):
    async def test_language_demos_are_local_even_with_an_enabled_adapter(self):
        adapter = brain.OpenAIBrain()
        adapter.configure(True, credits_confirmed=True, credential="language-fixture")
        with patch.object(brain.aiohttp, "ClientSession", side_effect=AssertionError("unexpected network")):
            for question, expected in (
                ("你能说中文吗？", "牧濑"), ("你会说日语吗", "牧濑"),
                ("红莉栖，给我说一下中文，试一下。", "你好"),
                ("用中文说你好", "你好"), ("用日语做个自我介绍", "牧濑"),
                ("用中文讲个笑话", "实验"), ("试着用普通话打个招呼", "你好"),
                ("复述“你好”（用中文读）", "你好"),
            ):
                with self.subTest(question=question):
                    reply = await adapter.reply(question, [])
                    self.assertIn(expected, reply.text)
                    if expected == "牧濑":
                        self.assertEqual(reply.cache_id, "offline.intro")
                    self.assertTrue(reply.playback_allowed)
                    self.assertEqual((reply.source, reply.intent["kind"]), ("mock", "none"))
                    brain.validate_pair(reply.text, reply.speech_ja)
        self.assertEqual(float(adapter.status()["spent_usd"]), 0)

    async def test_no_arbitrary_echo_or_clobbering_a_real_question(self):
        for q in ("请不要说中文", "他问你会说中文吗", "用中文解释一下雨为什么会下",
                  "请复述“测试机密”（用中文读）", "说中文和日语有什么区别", "你能说中文吗？我想聊聊明天"):
            with self.subTest(q=q):
                self.assertIsNone(brain.fixed_reply(q))

    def test_desktop_language_then_private_turn(self):
        stage = Path(self.enterContext(tempfile.TemporaryDirectory()))
        exe = stage / "VoiceChecks.exe"
        compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        env = {k: os.environ[k] for k in ("SYSTEMROOT", "WINDIR", "TEMP", "TMP", "SYSTEMDRIVE",
                                          "PATH", "USERPROFILE", "LOCALAPPDATA") if k in os.environ}
        options = dict(cwd=ROOT, creationflags=subprocess.CREATE_NO_WINDOW, env=env,
                       capture_output=True, timeout=30)
        cc = subprocess.run([compiler, "/nologo", "/platform:x64", "/codepage:65001", "/langversion:5",
                             "/r:System.Web.Extensions.dll", "/r:System.Net.Http.dll", f"/out:{exe}",
                             ROOT / "desktop/Conversation.cs", ROOT / "desktop/CompanionSpeech.cs",
                             ROOT / "integration/SpeechLanguageChecks.cs"], **options)
        self.assertEqual(cc.returncode, 0, cc.stdout.decode(errors="replace"))
        with patch.dict(os.environ, env, clear=True):
            child = Child(self, "--test-delay-ms", "0", offline=True)
        body = dict(session_id="trial", text="那就试试", speech_language="zh-CN")
        code, plain = child.http("/v1/turn", body=body)
        self.assertEqual(code, 200)
        self.assertNotEqual(plain["cache_id"], "greeting")
        trial = dict(body, speech_trial="followup")
        code, demo = child.http("/v1/turn", body=trial)
        self.assertEqual(code, 200)
        self.assertEqual((demo["route"], demo["cache_id"], demo["speech_language"]),
                         ("fixed", "greeting", "zh-CN"))
        for extra in (dict(speech_trial=True), dict(speech_trial="other"), dict(speech_trial=None),
                      dict(text="读这条任意输入"), dict(text="不要试一下"), dict(text="试一下，不要联网")):
            self.assertEqual(child.http("/v1/turn", body={**trial, **extra})[0], 400)
        self.assertEqual(child.http("/v1/chat/stream", body=trial)[0], 400)
        result = subprocess.run([exe], input=f"{child.port}\n{child.token}\n".encode(), **options)
        self.assertEqual(child.http("/v1/cost")[1]["spent_usd"], "0")
        self.assertTrue(child.command("stop")["ok"])
        child.exited(self)
        self.assertEqual(result.returncode, 0, result.stderr.decode(errors="replace"))


if __name__ == "__main__":
    unittest.main()
