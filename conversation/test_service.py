"""HTTP policy, interruption, and memory integration tests with synthetic data."""

import asyncio
import json
import tempfile
import threading
import time
import unittest
from pathlib import Path
from unittest.mock import patch

from aiohttp.test_utils import TestClient, TestServer

if __package__:
    from . import brain, memory_bridge, server
else:
    import brain
    import memory_bridge
    import server


class FakeStore:
    def __init__(self, path):
        self.path = path
        self.owner = threading.get_ident()
        self.events = []
        self.queries = []

    def retrieve(self, query, limit=5):
        assert threading.get_ident() == self.owner
        self.queries.append((query, limit))
        if query == "忙":
            raise TimeoutError
        return [{"text": "模拟资料", "private_metadata": "never send"}, {"text": "本地资料"}]

    def retrieve_for_cloud(self, query, *, limit, max_chars):
        assert threading.get_ident() == self.owner
        assert limit == 2 and max_chars == 193
        return ["已授权摘要", "长" * 97, "超量"]

    def add_event(self, session_id, role, text, occurred_at=None):
        assert threading.get_ident() == self.owner
        if text == "模拟筛除":
            return None
        self.events.append((session_id, role, text, occurred_at))
        return len(self.events)


class DelayedBrain(brain.MockBrain):
    def __init__(self):
        self.started = asyncio.Event()
        self.interrupted = asyncio.Event()

    async def reply(self, text, memories):
        if text == "旧请求":
            self.started.set()
            try:
                await asyncio.Future()
            except asyncio.CancelledError:
                # A poorly behaved adapter returns a late result after cancellation.
                self.interrupted.set()
                return brain.Reply("过期", "wave")
        return await super().reply(text, memories)


class ServiceTests(unittest.IsolatedAsyncioTestCase):
    async def start(self, **options):
        app = server.create_app(**options)
        self.client = await self.enterAsyncContext(TestClient(TestServer(app)))

    async def post(self, text, sid="sample"):
        async with self.client.post("/v1/chat", json={"text": text, "session_id": sid}) as r:
            return r.status, await r.json()

    async def health(self):
        async with self.client.get("/health") as r:
            return await r.json()

    async def fake_memory(self, **options):
        self.enterContext(patch.object(memory_bridge, "open_store", self.make_store))
        await self.start(memory_db="test", **options)

    def make_store(self, path):
        self.store = FakeStore(path)
        return self.store

    async def test_invalid_bodies(self):
        await self.start()
        bad = [None, 1, [], {}, {"text": "你好"}, {"session_id": 2, "text": "你好"},
               {"session_id": "", "text": "你好"}, {"session_id": "a" * 129, "text": "x"},
               {"session_id": "s", "text": "a", "action": "wave"}]
        bad.extend({"session_id": "s", "text": item}
                   for item in (False, [], None, " ", "a\0b", "\ud800", "字" * 2001))
        raw = [json.dumps(obj).encode() for obj in bad]
        raw.extend([b'{"text":"a","text":"b","session_id":"x"}', b"{", b"\xff"])
        for body in raw:
            with self.subTest(size=len(body)):
                r = await self.client.post("/v1/chat", data=body, headers={"Content-Type": "application/json"})
                self.assertEqual((r.status, await r.json()), (400, {"error": "bad_request"}))
        r = await self.client.post("/v1/chat", json={"text": "a" * 40000, "session_id": "x"})
        self.assertEqual(r.status, 413)
        self.assertEqual((await self.client.post("/v1/chat", data="{}")).status, 415)

    async def test_deny_cross_origin_and_unknown_host(self):
        await self.start()
        for headers in ({"Host": "example.invalid"}, {"Origin": "null"},
                        {"Origin": "https://example.invalid"}, {"Sec-Fetch-Site": "cross-site"}):
            r = await self.client.get("/health", headers=headers)
            self.assertEqual(r.status, 403)
            self.assertNotIn("Access-Control-Allow-Origin", r.headers)
        self.assertEqual((await self.client.get("/v1/chat")).status, 405)
        self.assertEqual((await self.client.post("/v1/execute", json={})).status, 404)

    async def test_request_lifetime_and_cancellation(self):
        await self.start()
        data = {"text": "请预览显示设置", "session_id": "s", "request_id": "turn_1",
                "expires_at_ms": time.time_ns() // 1_000_000 + 5000}
        result = await (await self.client.post("/v1/turn", json=data)).json()
        self.assertEqual(result["proposal"]["intent"], {"kind": "settings.preview", "page": "display"})
        for request in (data, {**data, "request_id": "expired", "expires_at_ms": 1}):
            res = await self.client.post("/v1/turn", json=request)
            self.assertEqual((res.status, await res.json()), (409, {"error": "stale_request"}))
        cancel = await self.client.post("/v1/cancel", json={"session_id": "s"})
        self.assertEqual(await cancel.json(), {"cancelled": True})
        with self.assertRaises(ValueError):
            self.client.server.app[server.SERVICE].proposals.consume("s", result["proposal"]["id"])

    async def test_mock_kurisu_japanese_caption_and_language_override(self):
        await self.start()
        data = {"text": "こんにちは", "session_id": "jp"}
        response = await self.client.post("/v1/chat/stream", json=data)
        frames = (await response.text()).strip().split("\n\n")
        text = "".join(json.loads(f.split("data: ")[1])["delta"] for f in frames[:-1])
        result = json.loads(frames[-1].split("data: ")[1])
        self.assertEqual(result["text"], text)
        self.assertIn("牧瀬紅莉栖", result["speech_ja"])
        self.assertIn("牧濑红莉栖", text)
        self.assertEqual((result["language"], result["emotion"], result["source"]), ("zh", "curious", "mock"))
        self.assertEqual(result["speech_language"], "ja-JP")
        self.assertEqual(result["subtitle_position"], "bottom")
        self.assertEqual(result["action"], "wave")
        self.assertIsNone(result["proposal"])
        forced = await brain.MockBrain("zh").reply("こんにちは", [])
        self.assertIn("牧濑红莉栖", forced.text)
        self.assertEqual(forced.speech_ja, result["speech_ja"])

    async def test_late_stop_cannot_discard_newer_proposal(self):
        await self.start()
        params = {"text": "请预览声音设置", "session_id": "sample"}
        old, new = [await (await self.client.post("/v1/turn", json=params)).json() for _ in range(2)]
        self.assertNotEqual(old["turn_id"], new["turn_id"])
        for turn, status in ((old, 409), (new, 200)):
            r = await self.client.post("/v1/cancel", json={"session_id": "sample", "turn_id": turn["turn_id"]})
            self.assertEqual(r.status, status)
        self.assertEqual(await r.json(), {"cancelled": True})

    async def test_cloud_cannot_read_legacy_retrieve(self):
        await self.fake_memory()
        with patch.object(self.store, "retrieve_for_cloud", None):
            memory = self.client.server.app[server.SERVICE].memory
            self.assertEqual(await memory.recall("还记得吗", cloud=True), [])
            self.assertEqual(self.store.queries, [])

    async def test_only_latest_turn_commits(self):
        model = DelayedBrain()
        await self.fake_memory(brain=model)
        old = asyncio.create_task(self.post("旧请求"))
        await asyncio.wait_for(model.started.wait(), 2)
        self.assertEqual((await self.post("你好", "other"))[0], 200)
        self.assertFalse(model.interrupted.is_set())
        self.assertEqual((await self.post("请举手"))[1]["action"], "raise_hand")
        self.assertEqual(await old, (409, {"error": "cancelled"}))
        await self.client.close()
        self.assertEqual([e[2] for e in self.store.events if e[1] == "user"], ["你好", "请举手"])
        self.assertEqual(len(self.store.events), 4)

    async def test_peer_disconnect_cannot_commit_late_reply(self):
        model = DelayedBrain()
        await self.fake_memory(brain=model)
        pending = asyncio.create_task(self.post("旧请求"))
        await asyncio.wait_for(model.started.wait(), 2)
        pending.cancel()
        with self.assertRaises(asyncio.CancelledError):
            await pending
        await asyncio.wait_for(model.interrupted.wait(), 2)
        await self.client.close()
        self.assertEqual(self.store.events, [])

    async def test_timeout_cannot_commit_late_reply(self):
        await self.fake_memory(brain=DelayedBrain(), timeout=0.1)
        self.assertEqual(await self.post("旧请求"), (504, {"error": "timeout"}))
        await self.client.close()
        self.assertEqual(self.store.events, [])

    async def test_missing_store_falls_back_without_saving(self):
        with patch.object(memory_bridge, "MODULE", Path(__file__).with_name("absent_store.py")):
            await self.start(memory_db=":memory:")
        self.assertEqual((await self.health())["memory"], "unavailable")
        self.assertEqual((await self.post("你好"))[0], 200)

    async def test_store_filter_and_temporary_timeout(self):
        await self.fake_memory()
        for message in ("不记录", "模拟筛除", "忙", "长" * 257):
            self.assertEqual((await self.post(message))[0], 200)
        self.assertIn("模拟资料", (await self.post("还记得吗"))[1]["text"])
        self.assertEqual((await self.health())["memory"], "ready")
        await self.client.close()
        self.assertEqual(self.store.queries, [("模拟筛除", 5), ("忙", 5), ("还记得吗", 5)])
        self.assertEqual([row[1] for row in self.store.events], ["user", "assistant"] * 3)
        self.assertEqual(self.store.events[0], ("sample", "user", "忙", None))

    async def test_cloud_context_needs_explicit_permission(self):
        class Capture:
            name = "openai"

            async def reply(self, text, memories):
                self.seen = memories
                return brain.Reply("收到")

        for enabled in (False, True):
            capture = Capture()
            await self.fake_memory(brain=capture, send_memory=enabled)
            self.assertEqual((await self.post("还记得吗"))[0], 200)
            self.assertEqual(capture.seen, ["已授权摘要"] if enabled else [])
            self.assertEqual(self.store.queries, [])
            await self.client.close()

    @unittest.skipUnless(memory_bridge.MODULE.is_file(), "optional sibling memory module absent")
    async def test_real_store_in_disposable_database(self):
        folder = self.enterContext(tempfile.TemporaryDirectory(dir=Path(__file__).parent))
        path = Path(folder) / "demo.sqlite"
        await self.start(memory_db=path)
        self.assertEqual((await self.health())["memory"], "ready")
        self.assertEqual((await self.post("我喜欢蓝色积木"))[0], 200)
        await self.client.close()
        await self.start(memory_db=path)
        self.assertIn("蓝色积木", (await self.post("还记得我喜欢哪种积木吗？", "new"))[1]["text"])
