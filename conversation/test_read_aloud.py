"""Loopback HTTP checks using synthetic PCM in memory. No model or playback."""

import asyncio
import base64
import io
import json
import subprocess
import sys
import unittest
import wave
from unittest.mock import patch

from aiohttp import ClientTimeout
from aiohttp.test_utils import TestClient, TestServer

if __package__:
    from . import read_aloud
else:
    import read_aloud


SPEECH = "/v1/audio/speech"


class Renderer:
    def __init__(self):
        self.calls = []
        self.pause_at = None
        self.paused = asyncio.Event()
        self.release = asyncio.Event()
        self.cancelled = asyncio.Event()
        self.closed = 0
        self.warms = 0
        self.state = "cold"

    def warm(self):
        self.warms += 1
        self.state = "loading"

    @staticmethod
    def pcm(index):
        return (index + 1).to_bytes(2, "little") * 480

    async def render(self, line, locale):
        index = len(self.calls)
        self.calls.append((line, locale))
        if index == self.pause_at:
            self.paused.set()
            try:
                await asyncio.wait_for(self.release.wait(), 5)
            except asyncio.CancelledError:
                self.cancelled.set()
                raise
        return self.pcm(index)

    async def close(self):
        self.state = "cold"
        self.closed += 1


class ReadAloudTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.renderer = Renderer()
        app = read_aloud.create_app(renderer=self.renderer)
        self.reader = app[read_aloud.READER]
        server = TestServer(app, host="127.0.0.1")
        self.client = await self.enterAsyncContext(TestClient(
            server, trust_env=False, timeout=ClientTimeout(total=8)))

    async def post(self, body, **kwargs):
        return await self.client.post(SPEECH, json=body, allow_redirects=False, **kwargs)

    def pcm(self, data):
        with wave.open(io.BytesIO(data), "rb") as wav:
            self.assertEqual((wav.getframerate(), wav.getnchannels(), wav.getsampwidth()),
                             (48000, 1, 2))
            return wav.readframes(wav.getnframes())

    async def test_page_health_and_cleanup(self):
        page = await self.client.get("/", allow_redirects=False)
        self.assertEqual((page.status, page.content_type), (200, "text/html"))
        self.assertIn("<html", (await page.text()).lower())
        health = await self.client.get("/health", allow_redirects=False)
        self.assertEqual(health.status, 200)
        self.assertEqual((await health.json())["status"], "ok")
        self.assertEqual(self.renderer.calls, [])
        await self.client.close()
        self.assertEqual(self.renderer.closed, 1)

    async def test_wav_language_and_original_text(self):
        for index, (body, locale) in enumerate((
            ({"text": "你好。"}, "zh-CN"),
            ({"text": "おはよう。", "language": "auto"}, "ja-JP"),
            ({"text": "明天见！", "language": "zh-CN", "stream": False}, "zh-CN"),
            ({"text": "東京駅", "language": "ja-JP"}, "ja-JP"),
        )):
            with self.subTest(body=body):
                response = await self.post(body)
                self.assertEqual((response.status, response.content_type), (200, "audio/wav"))
                self.assertEqual(self.pcm(await response.read()), self.renderer.pcm(index))
                self.assertEqual(self.renderer.calls[index], (body["text"], locale))

    async def control(self, action):
        response = await self.client.post("/v1/audio/"+action, json={})
        self.assertEqual(response.status, 200)
        return await response.json()

    async def test_controls_and_manual_pause_win_over_heartbeat(self):
        self.assertEqual((await self.control("warm"))["model"], "loading")
        self.assertEqual((await self.control("pause"))["pause_reason"], "manual")
        self.assertEqual((await self.control("warm"))["model"], "paused")
        self.assertEqual((await self.post({"text":"你好"})).status, 409)
        self.assertEqual(self.renderer.warms, 1)
        await self.reader.game_mode(True)
        await self.reader.game_mode(False)
        self.assertEqual((await self.control("warm"))["pause_reason"], "manual")
        self.assertEqual((await self.control("resume"))["model"], "loading")
        self.assertEqual(self.renderer.warms, 2)
        self.assertEqual((await self.post({"text":"你好"})).status, 200)
        self.assertEqual((await self.client.post("/v1/audio/warm", json={"text":"你好"})).status,400)
        self.assertEqual((await self.client.post("/v1/audio/warm", json={},
                         headers={"Origin":"https://example.invalid"})).status,403)

    async def test_game_pause_cancels_active_and_blocks_prewarm(self):
        self.renderer.pause_at = 0
        task = asyncio.create_task(self.post({"text":"等我一下。"}))
        await asyncio.wait_for(self.renderer.paused.wait(), 2)
        await self.reader.game_mode(True)
        self.assertEqual((await task).status, 409)
        self.assertEqual((await self.control("resume"))["pause_reason"],"game")
        self.assertEqual(self.renderer.warms, 0)
        self.assertEqual(self.renderer.closed, 1)
        await self.reader.game_mode(False)
        self.assertEqual((await self.control("warm"))["model"], "loading")

    def test_early_first_clause_without_short_fragments(self):
        first = "我们去散步吧，今天外面的天气很好。"
        self.assertEqual(read_aloud.segments(first,"zh-CN"), [first])
        text = "我们先去公园散步吧，今天天气很好。"
        self.assertEqual(read_aloud.segments(text,"zh-CN"), ["我们先去公园散步吧，","今天天气很好。"])

    def test_fast_gain_is_identical_including_negative_peak(self):
        for locale in ("zh-CN","ja-JP"):
            for data in [bytes(range(256))*128, bytes([0,128,255,127]), bytes([1,0,2,0])]:
                fast = read_aloud.audition_level(data, locale)
                with patch.object(read_aloud, "np", None):
                    self.assertEqual(fast, read_aloud.audition_level(data, locale))

    async def test_wav_joins_every_chunk_in_order(self):
        text = "今天的天气很好，我们去公园散步吧。走累了就坐一会儿，看看湖里的小鱼！再走一圈吗？" * 6
        self.assertEqual(len(text), 240)
        response = await self.post({"text": text})
        self.assertEqual((response.status, response.content_type), (200, "audio/wav"))
        pcm = self.pcm(await response.read())
        self.assertGreater(len(self.renderer.calls), 1)
        self.assertEqual("".join(line for line, _ in self.renderer.calls), text)
        offset = 0
        for index, (line, locale) in enumerate(self.renderer.calls):
            self.assertTrue(line)
            self.assertEqual(locale, "zh-CN")
            marker = self.renderer.pcm(index)
            offset = pcm.index(marker, offset) + len(marker)

    async def test_stream_first_chunk_precedes_completion(self):
        text = "今日は晴れですね。少し休んで、散歩に行きませんか？" * 6
        self.renderer.pause_at = 1
        try:
            response = await asyncio.wait_for(self.post({"text": text, "stream": True}), 3)
            self.assertEqual((response.status, response.content_type),
                             (200, "application/x-ndjson"))
            first = await asyncio.wait_for(response.content.readline(), 3)
            self.assertEqual(json.loads(first)["type"], "audio")
        finally:
            self.renderer.release.set()
        events = [json.loads(first)] + [json.loads(line) async for line in response.content]
        self.assertEqual(events.pop(), {"type": "done"})
        self.assertGreater(len(events), 1)
        self.assertEqual(len(events), len(self.renderer.calls))
        self.assertEqual("".join(line for line, _ in self.renderer.calls), text)
        for index, event in enumerate(events):
            self.assertEqual((event["type"], event["index"], event["language"]),
                             ("audio", index, "ja-JP"))
            self.assertEqual(self.renderer.calls[index][1], "ja-JP")
            wav = base64.b64decode(event["audio"], validate=True)
            self.assertEqual(self.pcm(wav), self.renderer.pcm(index))

    async def test_invalid_requests_never_render(self):
        for body in (
            [], {}, {"text": None}, {"text": 1}, {"text": ""}, {"text": "   "},
            {"text": "字" * 241}, {"text": "Hello world"}, {"text": r"C:\资料\笔记.txt"},
            {"text": 'print("你好")'}, {"text": "<speak>你好</speak>"},
            {"text": "こんにちは", "language": "zh-CN"}, {"text": "你好", "language": "en-US"},
            {"text": "你好", "language": []}, {"text": "你好", "stream": 1},
            {"text": "你好", "stream": "false"}, {"text": "你好", "extra": "无效"},
        ):
            with self.subTest(body=body):
                response = await self.post(body)
                self.assertIn(response.status, (400, 413, 422))
        for data, kind in ((b"{", "application/json"), ('{"text":"你好"}'.encode(), "text/plain")):
            response = await self.client.post(SPEECH, data=data, headers={"Content-Type": kind},
                                              allow_redirects=False)
            self.assertIn(response.status, (400, 415))
        self.assertEqual(self.renderer.calls, [])

    async def test_reject_cross_origin(self):
        response = await self.post({"text": "你好"}, headers={"Origin": "https://untrusted.invalid"})
        self.assertEqual(response.status, 403)
        self.assertNotIn("Access-Control-Allow-Origin", response.headers)
        self.assertEqual(self.renderer.calls, [])
        headers = {"Sec-Fetch-Site":"cross-site", "Sec-Fetch-Mode":"navigate",
                   "Sec-Fetch-Dest":"document"}
        self.assertEqual((await self.client.get("/", headers=headers)).status, 200)
        self.assertEqual((await self.post({"text":"你好"}, headers=headers)).status, 403)

    async def test_stop_drops_pending_chunks_and_frees_slot(self):
        self.renderer.pause_at = 1
        response = await self.post({"text":"这样就可以测试第二段的取消了。" * 6, "stream":True})
        try:
            self.assertEqual(json.loads(await response.content.readline())["index"], 0)
            await asyncio.wait_for(self.renderer.paused.wait(), 2)
            response.close()
            await asyncio.wait_for(self.renderer.cancelled.wait(), 2)
            self.assertEqual(len(self.renderer.calls), 2)
            self.assertEqual((await self.post({"text":"下一句。"})).status, 200)
        finally:
            self.renderer.release.set()

    async def test_failure_is_not_replaced_by_a_system_voice(self):
        for reason, status, code in [(TimeoutError(), 504, "timeout"),
                                     (RuntimeError("private"), 503, "unavailable")]:
            with patch.object(self.renderer, "render", side_effect=reason):
                result = await self.post({"text":"请读我输入的内容。"})
                self.assertEqual(result.status, status)
                self.assertEqual(await result.json(), {"error":code})
        response = await self.post({"text":"再试一次。"})
        self.assertEqual(response.status, 200)

    async def test_busy_and_recovery(self):
        self.renderer.pause_at = 0
        first = asyncio.create_task(self.post({"text": "第一句。"}))
        try:
            await asyncio.wait_for(self.renderer.paused.wait(), 3)
            busy = await asyncio.wait_for(self.post({"text": "第二句。", "stream": True}), 3)
            self.assertEqual(busy.status, 429)
            self.assertEqual(self.renderer.calls, [("第一句。", "zh-CN")])
        finally:
            self.renderer.release.set()
            finished = await first
        self.assertEqual(finished.status, 200)
        await finished.read()
        again = await self.post({"text": "第三句。"})
        self.assertEqual(again.status, 200)
        self.assertEqual(self.renderer.calls[-1], ("第三句。", "zh-CN"))


class WorkerLifecycleTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.children = []
        self.ready = asyncio.Event()
        self.voice = read_aloud.Voice(launcher=self.launch, idle=0.05)
        self.addAsyncCleanup(self.voice.close)

    async def launch(self):
        # Simulate the local worker's binary protocol without loading a model.
        frame = read_aloud.wav(Renderer.pcm(0))
        data = len(frame).to_bytes(4, "little") + frame
        script = ("import sys,time\n"
                  "sys.stdout.buffer.write(bytes([0,0,0,128]))\n"
                  "sys.stdout.buffer.flush()\n"
                  "for line in sys.stdin.buffer:\n"
                  "    if b'WAIT' in line: time.sleep(.15)\n"
                  f"    sys.stdout.buffer.write({data!r})\n"
                  "    sys.stdout.buffer.flush()\n")
        process = await asyncio.create_subprocess_exec(
            sys.executable, "-I", "-B", "-c", script,
            stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE,
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        self.children.append(process)
        self.ready.set()
        return process

    async def test_idle_worker_released(self):
        await self.voice.render("测试闲置。", "zh-CN")
        await asyncio.wait_for(self.children[0].wait(), 3)
        self.assertIsNone(self.voice.process)

    async def test_cancel_drains_one_segment_without_restarting_model(self):
        self.voice.idle = 5
        self.voice.warm()
        await asyncio.wait_for(asyncio.shield(self.voice.job), 4)
        for _ in range(3):
            self.voice.warm()
        self.assertEqual(self.voice.state, "ready")
        task = asyncio.create_task(self.voice.render("等待WAIT。", "zh-CN"))
        await asyncio.sleep(.03)
        task.cancel()
        with self.assertRaises(asyncio.CancelledError):
            await task
        self.assertTrue(await self.voice.render("下一次合成。", "zh-CN"))
        self.assertEqual(len(self.children), 1)
        self.assertEqual(len(self.voice.cache), 1)

    async def test_cache_is_bounded_locale_specific_and_cleared(self):
        self.voice.idle = 5
        self.voice.max_bytes = 1920
        with patch.object(self.voice, "_exchange", wraps=self.voice._exchange) as send:
            for language in ("zh-CN","ja-JP","zh-CN"):
                await self.voice.render("東京駅",language)
            self.assertEqual(send.call_count, 2)
            await self.voice.render("另一个测试", "zh-CN")
            await self.voice.render("東京駅","ja-JP")
            self.assertEqual(send.call_count, 4)
            self.assertEqual(self.voice.cache_bytes, 1920)
        await self.voice.close()
        self.assertEqual(self.voice.cache_bytes, 0)
        self.assertEqual(self.voice.state, "cold")

    async def test_startup_failure_does_not_break_cached_speech(self):
        async def broken():
            raise OSError()
        self.voice.launcher = broken
        self.voice.warm()
        with self.assertRaises(OSError):
            await asyncio.shield(self.voice.job)
        self.assertEqual(self.voice.state, "failed")
        with patch.object(read_aloud, "read_fixed", return_value=Renderer.pcm(0)):
            self.assertTrue(await self.voice.render("问候","zh-CN"))


if __name__ == "__main__":
    unittest.main()
