"""Offline bilingual voice acceptance. No system synthesis, microphone or real files."""
import asyncio
import json
import tempfile
import time
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import AsyncMock, patch

from aiohttp.test_utils import TestClient, TestServer

if __package__:
    from . import brain, fixed_lines as lines, phrase_cache as cache, server, voice_session as voice
else:
    import brain
    import fixed_lines as lines
    import phrase_cache as cache
    import server
    import voice_session as voice


def turn(key="greeting", language="zh-CN", **kwargs):
    return {**lines.describe(key, language), "turn_id": "1" * 32, **kwargs}


AUDIO = voice.Audio(b"\x00\x10\x00\xf0" * 8000, 16000, "synthetic")


class LocalTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        brain_engine = brain.OpenAIBrain()
        self.service = server.create_app(brain_engine, send_memory=True, speech_language="zh-CN")
        self.control = self.service[server.SERVICE]
        self.client = await self.enterAsyncContext(TestClient(TestServer(self.service, host="127.0.0.1")))
        with patch.object(brain, "getenv", return_value="fake-on-local-only"):
            self.control.set_cloud(True, credits_confirmed=True)
        self.net = self.enterContext(patch.object(brain.aiohttp, "ClientSession", side_effect=AssertionError))
        self.recall = self.enterContext(patch.object(self.control.memory, "recall", new_callable=AsyncMock))

    async def test_fixed_commands_skip_network_budget_and_recall(self):
        for prompt, key in (("你好！", "greeting"), ("こんにちは", "greeting"),
                            ("请举手", "raise_hand"), ("手を振って", "wave"),
                            ("うなずいて", "nod"), ("点点头", "nod"), ("我回来了", "welcome"),
                            ("请预览声音设置", "desktop.review"), ("桌面助手", "desktop.help"),
                            ("サウンド設定をプレビューして", "desktop.review"),
                            ("查看音量", "desktop.local"), ("请把音量调到40%", "desktop.local"),
                            ("把桌面图标删除", "desktop.local"), ("音量を下げて", "desktop.local")):
            r = await self.client.post("/v1/turn", json={"text": prompt, "session_id": "test"})
            self.assertEqual(r.status, 200, prompt)
            result = await r.json()
            self.assertEqual(result["cache_id"], key)
            self.assertEqual(result["speech_language"], "zh-CN")
            self.assertEqual(result["subtitles"], lines.PHRASES[key].subtitles)
            self.assertEqual(result["playback_allowed"], result["proposal"] is None)
        self.net.assert_not_called()
        self.recall.assert_not_called()
        self.assertEqual(float(self.control.brain.status()["spent_usd"]), 0)

    async def test_reject_english_and_user_supplied_playback_controls(self):
        for extra in ({"speech_language": "en-US"}, {"speech_language": None}, {"speech_language": ["zh-CN"]},
                      {"cache_id": "desktop.done"}, {"subtitles": {}}, {"playback_allowed": True},
                      {"activity": "active"}):
            r = await self.client.post("/v1/turn", json={"text": "你好", "session_id": "s", **extra})
            self.assertEqual(r.status, 400)
        self.net.assert_not_called()

    async def test_cache_stream_pair_and_request_id(self):
        body = {"text": "早上好", "session_id": "s", "speech_language": "ja-JP",
                "request_id": "hello", "expires_at_ms": int(time.time()*1000) + 20000}
        r = await self.client.post("/v1/chat/stream", json=body)
        events = [json.loads(line[6:]) for line in (await r.text()).splitlines() if line.startswith("data: ")]
        self.assertEqual(events[-1]["speech_language"], "ja-JP")
        self.assertEqual(events[-1]["subtitles"], lines.PHRASES["morning"].subtitles)
        self.assertTrue(all(ev["turn_id"] == events[-1]["turn_id"] for ev in events))
        self.assertEqual((await self.client.post("/v1/turn", json=body)).status, 409)
        self.net.assert_not_called()

    async def test_pause_blocks_new_work_and_disarms_cloud_in_privacy(self):
        for mode in ("game", "privacy"):
            self.control.set_activity(mode)
            with self.assertRaises(ValueError):
                self.control.set_cloud(True, credits_confirmed=True)
            for path in ("/v1/turn", "/v1/chat", "/v1/chat/stream"):
                r = await self.client.post(path, json={"text": "聊聊超弦理论", "session_id": "test"})
                self.assertEqual((r.status, await r.json()), (409, {"error": "paused"}))
        self.control.set_activity("active")
        self.assertEqual(self.control.brain.name, "mock")
        self.net.assert_not_called()
        self.recall.assert_not_called()

    async def test_pause_cancels_pending_generation(self):
        started = asyncio.Event()

        async def wait(*args, **kwargs):
            started.set()
            await asyncio.Future()
        with patch.object(self.control.brain, "reply", side_effect=wait):
            task = asyncio.create_task(self.client.post("/v1/turn", json={"text": "请解释", "session_id": "s"}))
            await asyncio.wait_for(started.wait(), 1)
            self.control.set_activity("privacy")
            self.assertEqual((await asyncio.wait_for(task, 2)).status, 409)
            self.assertFalse(self.control.active)


class CacheAndEngine(unittest.IsolatedAsyncioTestCase):
    def setUp(self):
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory(dir=Path(__file__).parent)))
        self.system = self.enterContext(patch.object(voice, "synthesize", return_value=AUDIO))

    async def test_fixed_pair_build_once_play_from_cache_and_reset(self):
        make = AsyncMock(return_value=AUDIO)
        result = await cache.build(self.root, keys=["greeting"], engine=make)
        self.assertEqual(result, {"generated": 2, "failed": 0, "reused": 0})
        self.assertEqual((await cache.build(self.root, keys=["greeting"], engine=make))["reused"], 2)
        self.assertEqual(make.await_count, 2)
        ch = voice.VoiceSession(system_voice=True, cache_root=self.root)
        for locale, field in (("zh-CN", "speech_zh"), ("ja-JP", "speech_ja")):
            ticket = ch.reserve()
            line = turn(language=locale)
            self.assertEqual(cache.cached_line({field: line[field]}, self.root), AUDIO)
            self.assertEqual(await ch.prepare(ticket, line), AUDIO)
            frame = ch.frame(line["turn_id"], 320)
            self.assertEqual(frame["speech_language"], locale)
            self.assertEqual(ch.display_fields(frame)["subtitles"], line["subtitles"])
            reset = await ch.set_activity("game")
            self.assertEqual(reset["subtitles"], {"zh": "", "ja": ""})
            self.assertIsNone(ch.display_fields(frame))
            self.assertIsNone(ch.reserve())
            await ch.set_activity("active")
        self.system.assert_not_called()

    async def test_missing_changed_corrupt_and_unapproved_remain_silent(self):
        ch = voice.VoiceSession(system_voice=True, cache_root=self.root)
        self.assertIsNone(await ch.prepare(ch.reserve(), turn()))
        self.assertIsNone(cache.lookup("../other", "ja-JP", self.root))
        await cache.build(self.root, keys=["greeting"], engine=AsyncMock(return_value=AUDIO))
        for suffix in (".json", ".wav"):
            path = next(self.root.glob("*zh-CN*" + suffix))
            prev = path.read_bytes()
            path.write_bytes(b"invalid")
            self.assertIsNone(await ch.prepare(ch.reserve(), turn()))
            path.write_bytes(prev)
        self.assertIsNone(await ch.prepare(ch.reserve(), turn(playback_allowed=False)))
        for bad in (turn(cache_id="desktop.done"), turn(subtitles={"zh": "你好"}),
                    turn(cache_id="none"), turn(speech_zh="另一句"), turn(source="openai")):
            with self.assertRaises(ValueError):
                await ch.prepare(ch.reserve(), bad)
        self.system.assert_not_called()

    async def test_selected_dynamic_channel_only(self):
        ch = voice.VoiceSession(system_voice=True)
        line = turn(cache_id=None)
        self.assertEqual(await ch.prepare(ch.reserve(), line), AUDIO)
        self.system.assert_awaited_once_with({"speech_zh": line["text"]}, language="zh-CN")

    async def test_mock_lines_have_stable_voice_keys_but_recall_is_text_only(self):
        mock = brain.MockBrain()
        ch = voice.VoiceSession(system_voice=True)
        found = set()
        for query in ("还记得吗", "你是谁", "时间机器", "实验", "午饭", "克里斯蒂娜",
                      "听得到吗", "累", "天气", "随便聊聊", "网络延迟怎么解释", "网络延迟",
                      "复习累了", "今天怎么样", "陪我聊聊", "解释这个问题"):
            reply = await mock.reply(query, [])
            key = reply.cache_id
            found.add(key)
            item = lines.OFFLINE_PHRASES[key]
            self.assertEqual((reply.text, reply.speech_ja), (item.zh, item.ja))
            line = turn(cache_id=key, text=reply.text, speech_ja=reply.speech_ja,
                        speech_zh=reply.text, action=reply.action, emotion=reply.emotion,
                        subtitles=item.subtitles)
            self.assertEqual(await ch.prepare(ch.reserve(), line), AUDIO)
            with self.assertRaises(ValueError):
                await ch.prepare(ch.reserve(), turn(cache_id=key))
        self.assertEqual(found, set(lines.OFFLINE_PHRASES))
        recalled = await mock.reply("还记得吗", ["仅测试用的合成文字"])
        self.assertFalse(recalled.playback_allowed)
        self.assertIsNone(recalled.cache_id)
        await ch.aclose()

    async def test_single_loader_is_lazy_reused_and_released_at_idle(self):
        closed = asyncio.Event()
        engine = SimpleNamespace(synthesize=AsyncMock(return_value=AUDIO), aclose=AsyncMock(side_effect=closed.set))
        loader = AsyncMock(return_value=engine)
        with self.assertRaises(ValueError):
            voice.VoiceSession(loader=loader, system_voice=True)
        ch = voice.VoiceSession(loader=loader, idle_seconds=.10)
        self.assertIsNone(await ch.prepare(ch.reserve(), turn()))
        loader.assert_not_called()
        for lang in ("ja-JP", "zh-CN"):
            line = turn(language=lang, cache_id=None)
            await ch.prepare(ch.reserve(), line)
            field = "speech_zh" if lang == "zh-CN" else "speech_ja"
            engine.synthesize.assert_awaited_with({field: line[field]}, language=lang)
            ch.frame(line["turn_id"], 16000)
        loader.assert_awaited_once()
        await asyncio.wait_for(closed.wait(), 2)
        engine.aclose.assert_awaited_once()
        await ch.prepare(ch.reserve(), turn(cache_id=None))
        self.assertEqual(loader.await_count, 2)
        await ch.aclose()
        self.assertEqual(engine.aclose.await_count, 2)
        self.system.assert_not_called()

    async def test_privacy_mode_discards_stubborn_late_audio(self):
        started = asyncio.Event()

        async def synthesize(*args, **kwargs):
            started.set()
            try:
                await asyncio.Future()
            except asyncio.CancelledError:
                return AUDIO
        engine = SimpleNamespace(synthesize=synthesize, aclose=AsyncMock())
        ch = voice.VoiceSession(loader=AsyncMock(return_value=engine))
        task = asyncio.create_task(ch.prepare(ch.reserve(), turn(cache_id=None)))
        await asyncio.wait_for(started.wait(), 1)
        await ch.set_activity("privacy")
        self.assertIsNone(await task)
        self.assertIsNone(ch.reserve())
        engine.aclose.assert_awaited_once()
        self.system.assert_not_called()
