"""Order and cancellation regressions, using only in-memory aiohttp requests."""

import asyncio
import json
import time
import unittest
from unittest.mock import AsyncMock, Mock

from aiohttp.test_utils import make_mocked_request

if __package__:
    from . import brain, server
else:
    import brain
    import server


class Body:
    """Stop after the first chunk, once the server has entered Request.read()."""

    def __init__(self, data, paused=False):
        raw = json.dumps(data).encode()
        self.chunks = iter((raw[:1], raw[1:]))
        self.waiting = asyncio.Event()
        self.release = asyncio.Event()
        if not paused:
            self.release.set()

    async def readany(self):
        chunk = next(self.chunks, b"")
        if len(chunk) > 1:
            self.waiting.set()
            await self.release.wait()
        return chunk


class FakeBrain(brain.OpenAIBrain):
    """Exercise the native mode switch and emit callback without any provider."""

    def __init__(self):
        super().__init__()
        self.mode = "mock"
        self.calls = []
        self.started = asyncio.Event()
        self.interrupted = asyncio.Event()

    @property
    def name(self):
        return self.mode

    def configure(self, enabled, *, credits_confirmed=False):
        self.mode = "openai" if enabled and credits_confirmed else "mock"
        return self.status()

    async def reply(self, text, memories, *, emit=None):
        self.calls.append((self.name, text))
        if text in ("blocked", "late-delta"):
            self.started.set()
            try:
                await asyncio.Future()
            except asyncio.CancelledError:
                self.interrupted.set()
                # Simulate an adapter which ignores cancellation and tries
                # both possible output paths: a delta or a complete reply.
                if text == "late-delta":
                    await emit("late")
                return brain.Reply("late")
        return brain.Reply("ok")


class InterruptionTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.fake = FakeBrain()
        self.service = server.create_app(self.fake, timeout=2)[server.SERVICE]
        self.service.memory.record = Mock()

    def request(self, text, *, path="/v1/turn", session="same", paused=False, **extra):
        data = {"session_id": session, **extra}
        if text is not None:
            data["text"] = text
        headers = {"Content-Type": "application/json", "Host": "127.0.0.1:18765"}
        transport = Mock()
        transport.get_extra_info.side_effect = {"sockname": ("127.0.0.1", 18765)}.get
        return make_mocked_request("POST", path, headers=headers, transport=transport,
                                   payload=Body(data, paused))

    async def post(self, request):
        handler = self.service.cancel if request.path == "/v1/cancel" else self.service.chat
        return await server.local_requests(request, handler)

    async def slow_body(self, **kwargs):
        request = self.request("old", paused=True, **kwargs)
        task = asyncio.create_task(self.post(request))
        self.addCleanup(task.cancel)
        await asyncio.wait_for(request.content.waiting.wait(), 1)
        return request.content.release, task

    async def assert_stale(self, release, task):
        release.set()
        response = await asyncio.wait_for(task, 1)
        self.assertEqual(response.status, 409)
        self.assertEqual(json.loads(response.body), {"error": "stale_request"})

    async def test_slow_local_request_cannot_cross_cloud_enable(self):
        release, task = await self.slow_body(path="/v1/chat")
        self.service.set_cloud(True, credits_confirmed=True)
        self.assertEqual(self.fake.name, "openai")
        await self.assert_stale(release, task)
        self.assertEqual(self.fake.calls, [])
        self.service.memory.record.assert_not_called()

    async def test_old_request_cannot_replace_newer_turn_even_with_valid_ttl(self):
        expiry = time.time_ns() // 1_000_000 + 30_000
        release, task = await self.slow_body(request_id="first", expires_at_ms=expiry)
        newer = self.request("new", request_id="second", expires_at_ms=expiry)
        self.assertEqual((await self.post(newer)).status, 200)
        await self.assert_stale(release, task)
        self.assertEqual(self.fake.calls, [("mock", "new")])
        self.service.memory.record.assert_called_once_with("same", "new", "ok")

    async def test_expired_body_cannot_interrupt_live_turn(self):
        current = self.request("blocked")
        active = asyncio.create_task(self.post(current))
        self.addCleanup(active.cancel)
        await asyncio.wait_for(self.fake.started.wait(), 1)
        expired = self.request("old", request_id="expired", expires_at_ms=1)
        response = await self.post(expired)
        self.assertEqual(response.status, 409)
        self.assertEqual(json.loads(response.body), {"error": "stale_request"})
        self.assertFalse(self.fake.interrupted.is_set())
        cancel = await self.post(self.request(None, path="/v1/cancel"))
        self.assertEqual(json.loads(cancel.body), {"cancelled": True})
        self.assertEqual((await asyncio.wait_for(active, 1)).status, 409)
        self.assertEqual(self.fake.calls, [("mock", "blocked")])
        self.service.memory.record.assert_not_called()

    async def test_later_cancel_rejects_unfinished_body(self):
        release, task = await self.slow_body()
        cancel = self.request(None, path="/v1/cancel")
        self.assertEqual((await self.post(cancel)).status, 200)
        await self.assert_stale(release, task)
        self.assertEqual(self.fake.calls, [])
        self.service.memory.record.assert_not_called()

    async def test_other_session_does_not_supersede_slow_turn(self):
        release, task = await self.slow_body()
        newer = self.request("new", session="other")
        self.assertEqual((await self.post(newer)).status, 200)
        release.set()
        self.assertEqual((await asyncio.wait_for(task, 1)).status, 200)
        self.assertEqual(self.fake.calls, [("mock", "new"), ("mock", "old")])

    async def interrupted_stream(self, text, reason):
        if reason == "timeout":
            self.service.timeout = 0.05
        request = self.request(text, path="/v1/chat/stream")
        request.writer.write = AsyncMock()
        task = asyncio.create_task(self.post(request))
        self.addCleanup(task.cancel)
        await asyncio.wait_for(self.fake.started.wait(), 1)
        if reason == "cancelled":
            await self.post(self.request(None, path="/v1/cancel"))
        await asyncio.wait_for(task, 1)
        self.assertTrue(self.fake.interrupted.is_set())
        wire = b"".join(call.args[0] for call in request.writer.write.await_args_list).decode()
        self.assertNotIn("event: caption", wire)
        self.assertNotIn("event: final", wire)
        self.assertEqual(wire.count("event: error"), 1)
        self.assertEqual(json.loads(wire.split("data: ", 1)[1]), {"error": reason})
        self.service.memory.record.assert_not_called()

    async def test_swallowed_cancel_cannot_finish_subtitles(self):
        await self.interrupted_stream("blocked", "cancelled")

    async def test_swallowed_timeout_cannot_finish_subtitles(self):
        await self.interrupted_stream("blocked", "timeout")

    async def test_swallowed_cancel_cannot_emit_delta(self):
        await self.interrupted_stream("late-delta", "cancelled")

    async def test_swallowed_timeout_cannot_emit_delta(self):
        await self.interrupted_stream("late-delta", "timeout")


if __name__ == "__main__":
    unittest.main()
