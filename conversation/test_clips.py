"""No speaker access. A silent WAV and a fake Windows player exercise the audio path."""

import json
import tempfile
import unittest
import wave
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock

from aiohttp.test_utils import TestClient, TestServer

if __package__:
    from . import clips, server
else:
    import clips
    import server


class ClipTests(unittest.IsolatedAsyncioTestCase):
    def setUp(self):
        folder = self.enterContext(tempfile.TemporaryDirectory(dir=Path(__file__).parent))
        self.directory = Path(folder)
        self.audio = self.directory / "demo.wav"
        with wave.open(str(self.audio), "wb") as wav:
            wav.setparams((1, 2, 16000, 0, "NONE", ""))
            wav.writeframes(bytes(32000 * 5))
        self.line = {"file": "demo.wav", "trigger": "测试片段", "text": "你好呀",
                     "action": "wave", "language": "ja-JP", "transcript": "こんにちは", "emotion": "neutral"}
        self.sound = SimpleNamespace(SND_FILENAME=1, SND_ASYNC=2, SND_NODEFAULT=4, PlaySound=Mock())

    def load(self, *entries):
        (self.directory / "catalog.json").write_text(json.dumps(entries), encoding="utf-8")
        return clips.load_catalog(self.directory)

    async def start(self):
        player = clips.Player(self.load(self.line), self.sound)
        app = server.create_app(player=player)
        self.client = await self.enterAsyncContext(TestClient(TestServer(app)))

    async def send(self, text=None, sid="A"):
        data = {"session_id": sid}
        if text is not None:
            data["text"] = text
        async with self.client.post("/v1/chat" if text else "/v1/cancel", json=data) as r:
            self.assertEqual(r.status, 200)
            return await r.json()

    def test_pcm_and_catalog_validation(self):
        clip = self.load(self.line)["测试片段"]
        self.assertEqual((clip.duration, clip.peak, clip.rms), (5, 0, 0))
        for field, invalid in (("file", "../demo.wav"), ("file", "https://example.invalid"),
                               ("file", "demo.exe"), ("action", "execute"), ("text", ""),
                               ("language", "zh-CN"), ("transcript", "你好"), ("text", "こんにちは")):
            with self.assertRaises(ValueError):
                self.load({**self.line, field: invalid})
        with self.assertRaises(ValueError):
            self.load(self.line, self.line)
        self.audio.write_bytes(self.audio.read_bytes()[:-16])
        with self.assertRaises(ValueError):
            self.load(self.line)

    async def test_exact_match_and_interrupt(self):
        await self.start()
        await self.send("测试片段吗")
        self.sound.PlaySound.assert_not_called()
        self.assertEqual(await self.send("测试片段"), {"text": "你好呀", "action": "wave", "state": "speaking"})
        self.sound.PlaySound.assert_called_once_with(str(self.audio), 7)
        self.assertEqual(await self.send(sid="B"), {"cancelled": False})
        self.assertEqual(await self.send(), {"cancelled": True})
        self.sound.PlaySound.assert_called_with(None, 0)
        self.assertEqual(await self.send(), {"cancelled": False})
        await self.send("测试片段")
        await self.send("你好")
        self.sound.PlaySound.assert_called_with(None, 0)
        self.assertEqual(self.sound.PlaySound.call_count, 4)

    async def test_silent_fallback(self):
        await self.start()
        self.sound.PlaySound.side_effect = RuntimeError("fake output unavailable")
        self.assertEqual((await self.send("测试片段"))["text"], "你好呀")
        self.assertEqual(await self.send(), {"cancelled": False})
        self.audio.unlink()
        self.assertEqual((await self.send("测试片段"))["action"], "wave")
        self.sound.PlaySound.assert_called_once()

    async def test_extended_host_owns_playback(self):
        await self.start()
        r = await self.client.post("/v1/turn", json={"text": "测试片段", "session_id": "a"})
        turn = await r.json()
        self.assertEqual((turn["source"], turn["speech_ja"], turn["text"]), ("clip", "こんにちは", "你好呀"))
        self.sound.PlaySound.assert_not_called()
