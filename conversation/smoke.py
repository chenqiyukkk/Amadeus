"""Run with python conversation/smoke.py. Only contact our private mock child."""

import json
import os
import queue
import re
import subprocess
import sys
import threading
import unittest
from contextlib import closing
from http.client import HTTPConnection
from pathlib import Path


class OfflineSmoke(unittest.TestCase):
    def test_server(self):
        # Inherit no provider settings, keys, database paths or proxy settings.
        keep = ("SYSTEMROOT", "WINDIR", "PATH")
        env = {k: os.environ[k] for k in keep if k in os.environ}
        env.update(PYTHONIOENCODING="utf-8", PYTHONUNBUFFERED="1")
        server = Path(__file__).resolve().with_name("server.py")
        startup = queue.Queue()
        logs = []
        session = "smoke-session"
        private = [session]

        def read_output(stream):
            startup.put(stream.readline())
            logs.extend(stream)

        with subprocess.Popen(
            [sys.executable, "-B", str(server), "--port", "0"],
            stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
            env=env, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
            text=True, encoding="utf-8", errors="replace",
        ) as child:
            reader = threading.Thread(target=read_output, args=(child.stdout,), daemon=True)
            reader.start()
            try:
                first = startup.get(timeout=10).strip()
                match = re.fullmatch(r"http://127\.0\.0\.1:([1-9][0-9]{0,4})", first)
                self.assertIsNotNone(match, "Server did not announce its loopback port")
                port = int(match[1])

                def request(path, payload=None, status=200):
                    self.assertIsNone(child.poll(), "Mock server exited early")
                    body = None
                    if payload is not None:
                        body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
                    headers = {"Content-Type": "application/json; charset=utf-8"}
                    with closing(HTTPConnection("127.0.0.1", port, timeout=5)) as conn:
                        conn.request("GET" if body is None else "POST", path, body, headers)
                        response = conn.getresponse()
                        self.assertEqual(response.status, status)
                        self.assertEqual(response.headers.get_content_type(), "application/json")
                        return json.loads(response.read().decode("utf-8"))

                health = request("/health")
                for key, value in {"status": "ok", "provider": "mock", "memory": "off"}.items():
                    self.assertEqual(health[key], value)

                cases = (
                    ("你好", "wave"), ("请举手", "raise_hand"),
                    ("点点头", "nod"), ("今天天气如何", "none"),
                )
                for prompt, action in cases:
                    reply = request("/v1/chat", {"session_id": session, "text": prompt})
                    self.assertEqual(set(reply), {"text", "action", "state"})
                    self.assertRegex(reply["text"], r"[\u4e00-\u9fff]")
                    self.assertEqual(reply["action"], action)
                    self.assertEqual(reply["state"], "speaking")
                    private.extend((prompt, reply["text"]))
                request("/v1/chat", {"session_id": session, "text": 42}, status=400)
                request("/missing", status=404)
                cost = request("/v1/cost")
                self.assertEqual(cost["model"], "gpt-6-luna")
                self.assertEqual(float(cost["spent_usd"]), 0)
                ja = request("/v1/turn", {"session_id": session, "text": "お昼は？"})
                self.assertEqual((ja["language"], ja["speech_language"], ja["subtitle_position"]),
                                 ("zh", "ja-JP", "bottom"))
                self.assertEqual((ja["text"], ja["speech_ja"]), ("已经中午了？等我把这一行写完就一起去。",
                                 "もうお昼？ この一行を書き終えたら、一緒に行くわ。"))
                private.extend((ja["speech_ja"], ja["text"], ja["turn_id"]))
                zh = request("/v1/turn", {"session_id": session, "text": "こんにちは",
                                          "speech_language": "zh-CN"})
                self.assertEqual(zh["speech_language"], "zh-CN")
                self.assertEqual(zh["subtitles"], {"zh": zh["speech_zh"], "ja": zh["speech_ja"]})
                self.assertEqual(zh["cache_id"], "greeting")
                request("/v1/turn", {"session_id": session, "text": "你好", "speech_language": "en-US"}, 400)
                turn = request("/v1/turn", {"session_id": session, "text": "请预览声音设置"})
                self.assertEqual(turn["source"], "mock")
                self.assertEqual(turn["proposal"]["intent"], {"kind": "settings.preview", "page": "sound"})
                self.assertTrue(turn["proposal"]["requires_confirmation"])
                self.assertTrue(request("/v1/cancel", {"session_id": session})["cancelled"])
            finally:
                if child.poll() is None:
                    child.terminate()
                try:
                    child.wait(timeout=3)
                except subprocess.TimeoutExpired:
                    child.kill()
                    child.wait()
                reader.join(timeout=2)

        self.assertFalse(reader.is_alive(), "Log capture did not finish")
        output = "".join(logs)
        for value in private:
            escaped = json.dumps(value, ensure_ascii=True)[1:-1]
            self.assertFalse(value in output or escaped in output, "Private content in server logs")


if __name__ == "__main__":
    unittest.main(verbosity=2)
