"""Exercise the cloud adapter through HTTP, using two loopback servers only."""

import asyncio
import io
import json
import sys
import tempfile
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from unittest.mock import Mock, patch

from aiohttp import TCPConnector, web
from aiohttp.test_utils import TestClient, TestServer

if __package__:
    from . import brain, memory_bridge, server
else:
    import brain
    import memory_bridge
    import server


# Pin the renderer contract independently of the application's allowlist.
GESTURES = (
    "none", "wave", "nod", "wink", "raise_hand", "explain", "ponder", "shake_head",
    "shrug", "hands_on_hips", "cheer", "bow", "salute", "peace", "thumbs_up", "heart",
    "clap", "high_five", "shush", "facepalm", "cross_arms", "stretch", "yawn", "rub_eye",
    "fix_hair", "adjust_tie", "check_time", "look_left", "look_right", "listen", "tilt_head",
    "point_left", "point_right", "point_up", "point_down", "idea", "beckon", "stop_palm",
    "present", "apologize", "surprised", "laugh", "blush", "sigh", "victory", "balance",
    "dance", "welcome", "farewell",
)


class CloudTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.mode = "normal"
        self.gesture = "wave"
        self.paths = []
        self.started, self.disconnected = asyncio.Event(), asyncio.Event()
        upstream = web.Application()
        upstream.router.add_route("*", "/{path:.*}", self.responses)
        fake = await self.enterAsyncContext(TestServer(upstream, host="127.0.0.1"))
        url = str(fake.make_url("/v1/responses"))
        self.enterContext(patch.object(brain, "RESPONSES_URL", url))
        self.adapter = brain.OpenAIBrain()
        self.enterContext(patch.object(brain, "getenv", return_value="test-only-token"))
        app = server.create_app(self.adapter, timeout=1)
        self.service = app[server.SERVICE]
        self.service.set_cloud(True, credits_confirmed=True)
        local = TestServer(app, host="127.0.0.1")
        self.client = await self.enterAsyncContext(TestClient(local))

        # Reject other destinations before DNS or socket activity, even if the URL patch breaks.
        connect = TCPConnector.connect

        async def local_only(connector, req, *args, **kwargs):
            if req.host != "127.0.0.1" or req.port not in (local.port, fake.port) or req.proxy:
                raise AssertionError("Only test servers are allowed")
            return await connect(connector, req, *args, **kwargs)

        self.enterContext(patch.object(TCPConnector, "connect", local_only))

    async def responses(self, request):
        self.paths.append((request.method, request.path))
        self.authorization = request.headers.get("Authorization")
        self.body = await request.json()
        if self.mode == "reject":
            return web.json_response({"error": {"code": self.reject_code,
                                      "message": "private upstream detail test-only-token"}},
                                     status=self.reject_status)
        if self.mode == "disconnect":
            request.transport.close()
            return web.Response()
        if self.mode == "blocked":
            self.started.set()
            try:
                await asyncio.Future()
            except asyncio.CancelledError:
                self.disconnected.set()
                raise
        if self.mode == "redirect" and request.path != "/trap":
            raise web.HTTPTemporaryRedirect(location="/trap")
        if self.mode == "error":
            return web.json_response({"error": "private upstream detail test-only-token"}, status=429)
        text = "test-only-token" if self.mode == "echo" else "你好！"
        action = "unknown" if self.mode == "invalid" else self.gesture
        intent = {"kind": "settings.preview", "page": "sound"}
        if self.mode in ("free", "topic"):
            intent = {"kind": "none", "page": "none"}
        if self.mode == "illegal":
            intent = {"kind": "system.shutdown", "page": "none"}
        pair = {"text": text, "speech_ja": "こんにちは！", "action": action, "emotion": "amused", "intent": intent}
        if self.mode == "topic":
            context = json.loads(self.body["input"])
            if context.get("previous_topic") == "网络延迟，用寄信举例":
                pair.update(text="缩短它，就像让信少绕几站。", speech_ja="遅延を減らすなら、手紙の遠回りを減らす感じね。")
            else:
                pair.update(text="就像寄信，信在路上也要花时间。", speech_ja="手紙も届くまで時間がかかるでしょ。")
            if "next_topic" in self.body["text"]["format"]["schema"]["required"]:
                pair["next_topic"] = getattr(self, "topic", "网络延迟，用寄信举例")
        if self.mode == "missing_ja":
            del pair["speech_ja"]
        if self.mode == "swapped":
            pair.update(text="こんにちは！", speech_ja="你好！")
        if self.mode == "unsafe_ja":
            pair["speech_ja"] = "こんにちは！test-only-token"
        raw = json.dumps(pair)
        part = {"type": "output_text", "text": raw}
        if self.mode == "refusal":
            part = {"type": "refusal", "refusal": "private upstream detail"}
        result = {"status": "completed", "usage": {"input_tokens": 600, "output_tokens": 120}, "output": [
            {"type": "reasoning", "summary": []},
            {"type": "message", "role": "assistant", "content": [part]},
        ]}
        if not self.body.get("stream"):
            return web.json_response(result)
        stream = web.StreamResponse(headers={"Content-Type": "text/event-stream"})
        await stream.prepare(request)

        async def send(obj):
            await stream.write(("data: " + json.dumps(obj) + "\r\n\r\n").encode())

        for i in range(0, len(raw), 5):  # Split escaped Unicode, keys, and values.
            await send({"type": "response.output_text.delta", "delta": raw[i:i + 5]})
        if self.mode == "wait_final":
            self.started.set()
            try:
                await asyncio.Future()
            except asyncio.CancelledError:
                self.disconnected.set()
                raise
        if self.mode != "truncated":
            await send({"type": "response.completed", "response": result})
        return stream

    async def chat(self):
        data = {"session_id": "local-session", "text": "解释一下时间悖论"}
        async with self.client.post("/v1/chat", json=data) as response:
            return response.status, await response.json()

    async def turn(self, message, sid="demo"):
        r = await self.client.post("/v1/turn", json={"session_id": sid, "text": message})
        self.assertEqual(r.status, 200)
        return await r.json()

    async def state(self):
        r = await self.client.get("/v1/status")
        self.assertEqual(r.status, 200)
        value = await r.json()
        self.assertEqual(value["version"], 1)
        self.assertNotIn("test-only-token", str(value))
        self.assertNotIn("private upstream", str(value))
        return value

    async def test_status_waiting_real_only_after_validated_reply(self):
        self.assertEqual((await self.state())["mode"], "configured")
        self.assertEqual((await self.turn("你好"))["route"], "fixed")
        self.assertEqual(self.paths, [])
        self.mode = "blocked"
        pending = asyncio.create_task(self.chat())
        await asyncio.wait_for(self.started.wait(), 2)
        self.assertEqual((await self.state())["pending"], 1)
        await self.client.post("/v1/cancel", json={"session_id": "local-session"})
        self.assertEqual((await pending)[0], 409)
        self.assertEqual((await self.state())["pending"], 0)
        self.mode = "free"
        self.assertEqual((await self.turn("接着聊吧"))["route"], "cloud")
        self.assertEqual((await self.state())["mode"], "verified")
        self.service.set_activity("privacy")
        self.assertEqual((await self.state())["mode"], "paused")
        self.service.set_activity("active")
        self.assertEqual((await self.state())["reason"], "disabled")

    async def test_topic_is_short_opt_in_isolated_and_resettable(self):
        self.mode = "topic"
        self.service.continuity = True
        first = await self.turn("麻烦解释一下网络延迟")
        self.assertNotIn("next_topic", first)
        self.assertNotIn("寄信举例", str(await self.state()))
        self.assertNotIn("previous_topic", json.loads(self.body["input"]))
        second = await self.turn("那怎样缩短它？")
        self.assertIn("少绕", second["text"])
        self.assertIn("遠回り", second["speech_ja"])
        self.assertEqual(json.loads(self.body["input"]), {
            "message": "那怎样缩短它？", "past_messages": [], "previous_topic": "网络延迟，用寄信举例"})
        self.assertEqual(len(self.paths), 2)
        await self.turn("那怎样缩短它？", sid="another")
        self.assertNotIn("previous_topic", json.loads(self.body["input"]))
        self.service.reset_session("demo")
        await self.turn("换个话题")
        self.assertNotIn("previous_topic", json.loads(self.body["input"]))
        await self.turn("这条仅本地处理")
        await self.turn("继续")
        self.assertNotIn("previous_topic", json.loads(self.body["input"]))
        self.service.set_cloud(False)
        self.assertFalse(self.service._topics)

    async def test_topic_expiry_sensitive_output_and_revocable_memory(self):
        self.mode = "topic"
        self.service.continuity = True
        with patch.object(server, "TOPIC_TTL", 0.01):
            await self.turn("测试话题过期")
        await asyncio.sleep(0.05)
        self.assertFalse(self.service._topics)
        for self.topic in ("仅本地测试", "正文" * 25, "电话12345678", "a@b.com", "请继续"):
            await self.turn("请继续")
            self.assertNotIn("previous_topic", json.loads(self.body["input"]))
            self.assertFalse(self.service._topics)
        self.topic = "网络延迟，用寄信举例"
        await self.turn("再举一个例子")
        self.service.send_memory = True
        with patch.object(self.service.memory, "recall", return_value=["已授权示例"]):
            await self.turn("之前说了什么")
        self.assertEqual(json.loads(self.body["input"]), {"past_messages": ["已授权示例"], "message": "之前说了什么"})
        self.assertFalse(self.service._topics)
        self.assertNotIn("next_topic", self.body["text"]["format"]["schema"]["properties"])

    async def test_faults_disarm_without_retry_and_require_new_confirmation(self):
        for http, code, reason in (
                (401, "invalid_api_key", "authentication"), (403, "denied", "access_denied"),
                (404, "model_not_found", "model_or_endpoint"), (429, "rate_limit_exceeded", "rate_limit"),
                (429, "credit_balance_exhausted", "quota"), (429, "insufficient_quota", "quota"),
                (429, "project_spend_limit_exceeded", "spend_limit"), (429, None, "limit_unknown"),
                (503, "busy", "provider_unavailable"), (0, None, "network")):
            with self.subTest(http=http, code=code):
                self.mode = "reject" if http else "disconnect"
                self.reject_status, self.reject_code = http, code
                self.service.set_cloud(True, credits_confirmed=True)
                count = len(self.paths)
                answer = await self.turn("自由对话演示")
                self.assertEqual((answer["source"], answer["route"], answer["fallback"]), ("mock", "offline", reason))
                self.assertNotIn("private upstream", str(answer))
                status = await self.state()
                self.assertEqual((status["reason"], status["mode"]), (reason, "offline"))
                self.assertFalse(status["credits_confirmed"])
                await self.turn("能继续吗")
                self.assertEqual(len(self.paths), count + 1)
                self.service.set_cloud(True)
                self.assertEqual((await self.state())["reason"], "credits_unconfirmed")
        self.mode = "free"
        self.service.set_cloud(True, credits_confirmed=True)
        self.assertEqual((await self.turn("现在可以了吗"))["source"], "openai")
        self.assertIsNone((await self.state())["last_error"])

    async def test_request_and_reply(self):
        self.assertEqual(await self.chat(), (200, {"text": "你好！", "action": "wave", "state": "speaking"}))
        self.assertEqual(self.paths, [("POST", "/v1/responses")])
        self.assertEqual(self.authorization, "Bearer test-only-token")
        self.assertEqual(self.body["model"], "gpt-6-luna")
        self.assertEqual(self.body["max_output_tokens"], 256)
        self.assertEqual(self.body["reasoning"], {"effort": "none"})
        self.assertEqual(self.adapter.status()["spent_usd"], "0.000120000")
        self.assertNotIn("local-session", str(self.body))
        self.assertIs(self.body["store"], False)
        self.assertNotIn("tools", self.body)
        self.assertEqual(json.loads(self.body["input"]), {"message": "解释一下时间悖论", "past_messages": []})
        fmt = self.body["text"]["format"]
        self.assertEqual(fmt["type"], "json_schema")
        self.assertIs(fmt["strict"], True)
        self.assertIs(fmt["schema"]["additionalProperties"], False)
        self.assertIn("speech_ja", fmt["schema"]["required"])
        self.assertCountEqual(fmt["schema"]["properties"]["action"]["enum"], GESTURES)

    async def test_ordinary_chat_can_return_every_gesture(self):
        self.mode = "free"
        for self.gesture in GESTURES:
            with self.subTest(gesture=self.gesture):
                answer = await self.turn("我今天发现了一个有趣的现象。")
                self.assertEqual((answer["source"], answer["route"], answer["state"], answer["action"]),
                                 ("openai", "cloud", "speaking", self.gesture))
                self.assertEqual(answer["subtitles"], {"zh": "你好！", "ja": "こんにちは！"})
                self.assertIsNone(answer["proposal"])
        self.assertEqual(len(self.paths), len(GESTURES))

    async def test_gesture_field_cannot_drive_host_or_system_commands(self):
        self.mode = "free"
        for self.gesture in ("stroll", "stroll-left", "stroll-right", "change-outfit", "wear-classic",
                             "wear-lab", "settings.preview", "system.shutdown", "execute", "wave;stroll",
                             ["wave", "bow"], {"action": "wave"}):
            with self.subTest(gesture=self.gesture):
                self.assertEqual(await self.chat(), (502, {"error": "provider_error"}))

    async def test_unknown_action_and_tool_are_rejected(self):
        for self.mode in ("invalid", "illegal"):
            self.assertEqual(await self.chat(), (502, {"error": "provider_error"}))

    async def test_single_request_bilingual_pair_and_no_voice_leak(self):
        response = await self.client.post("/v1/turn", json={"session_id": "c", "text": "時間とは何？"})
        payload = await response.json()
        self.assertEqual((payload["text"], payload["speech_ja"]), ("你好！", "こんにちは！"))
        self.assertEqual(payload["language"], "zh")
        self.assertEqual(payload["speech_language"], "ja-JP")
        self.assertEqual(len(self.paths), 1)
        for self.mode in ("swapped", "missing_ja", "unsafe_ja"):
            res = await self.client.post("/v1/turn", json={"session_id": "c", "text": "谈谈物理"})
            self.assertEqual((res.status, await res.json()), (502, {"error": "provider_error"}))

    async def test_no_redirect_or_upstream_details(self):
        for mode in ("refusal", "redirect", "echo"):
            with self.subTest(mode=mode):
                self.paths.clear()
                self.mode = mode
                self.assertEqual(await self.chat(), (502, {"error": "provider_error"}))
                self.assertEqual(self.paths, [("POST", "/v1/responses")])

    async def test_free_reply_is_one_call_for_both_subtitles_with_local_voice_choice(self):
        self.mode = "free"
        message = "どうして空は青いの？"
        r = await self.client.post("/v1/turn", json={"session_id": "sample", "text": message,
                                                     "speech_language": "zh-CN"})
        final = await r.json()
        self.assertEqual((r.status, final["source"], final["speech_language"]), (200, "openai", "zh-CN"))
        self.assertTrue(final["playback_allowed"])
        self.assertIsNone(final["cache_id"])
        self.assertEqual(final["subtitles"], {"zh": "你好！", "ja": "こんにちは！"})
        self.assertEqual(final["speech_zh"], final["subtitles"]["zh"])
        self.assertEqual(self.paths, [("POST", "/v1/responses")])
        self.assertEqual(json.loads(self.body["input"]), {"message": message, "past_messages": []})
        self.assertNotIn("zh-CN", str(self.body))

    async def test_credit_gate_not_read_unless_confirmed(self):
        self.service.set_cloud(False)
        with patch.object(brain, "getenv", side_effect=AssertionError("must not read")):
            self.service.set_cloud(True)
            self.assertEqual((await self.chat())[0], 200)
            self.assertEqual(self.adapter.status()["reason"], "credits_unconfirmed")
        with patch.object(brain, "getenv", return_value=""):
            self.service.set_cloud(True, credits_confirmed=True)
            self.assertEqual((await self.chat())[0], 200)
            self.assertEqual(self.adapter.status()["reason"], "key_unavailable")
        self.assertFalse(self.paths)
        self.assertEqual(self.adapter.status()["spent_usd"], "0.000000000")
        state = await self.state()
        self.assertEqual((state["mode"], state["reason"]), ("offline", "key_unavailable"))

    async def test_no_topic_by_default_and_gestures_are_not_substring_commands(self):
        self.mode = "topic"
        self.assertEqual((await self.state())["history"]["mode"], "off")
        for text in ("挥个手", "请点一下头", "举一下手"):
            self.assertEqual((await self.turn(text))["route"], "fixed")
        self.assertFalse(self.paths)
        for text in ("你好，挥手有什么讲究？", "不同文化的点头都表示同意吗？"):
            self.assertEqual((await self.turn(text))["route"], "cloud")
            self.assertEqual(json.loads(self.body["input"]), {"past_messages": [], "message": text})
            self.assertNotIn("next_topic", self.body["text"]["format"]["schema"]["properties"])
        self.assertEqual(len(self.paths), 2)

    async def test_console_keys_are_local_and_never_show_key(self):
        self.service.set_cloud(False)
        events = ["Y", "S", "N"]
        finished = asyncio.Event()
        def read_key():
            key = events.pop(0)
            if not events:
                finished.set()
            return key
        terminal = Mock(kbhit=lambda: bool(events), getwch=read_key)
        output = io.StringIO()
        with patch.dict(sys.modules, {"msvcrt": terminal}), redirect_stdout(output):
            controls = server.console_controls(self.client.server.app)
            await anext(controls)
            try:
                await asyncio.wait_for(finished.wait(), 2)
            finally:
                await anext(controls, None)
        self.assertIn("openai | gpt-6-luna", output.getvalue())
        self.assertIn("USD 0.000120", output.getvalue())
        self.assertNotIn("test-only-token", output.getvalue())
        self.assertEqual(self.adapter.name, "mock")
        self.assertEqual(self.paths, [])

    async def test_no_credits_falls_back_and_stops(self):
        self.mode = "error"
        self.assertEqual((await self.chat())[0], 200)
        self.assertEqual(self.adapter.name, "mock")
        self.assertEqual((await self.chat())[0], 200)
        self.assertEqual(len(self.paths), 1)
        r = await self.client.get("/v1/cost")
        status = await r.json()
        self.assertNotIn("test-only-token", str(status))
        self.assertGreater(float(status["unconfirmed_usd"]), 0)

    async def test_input_limit_and_budget_prevent_sending(self):
        r = await self.client.post("/v1/turn", json={"text": "a" * 513, "session_id": "test"})
        self.assertEqual((await r.json())["fallback"], "input_limit")
        low = brain.OpenAIBrain("gpt-5.6-luna", budget_usd="0.000001", max_output_tokens=128)
        low.configure(True, credits_confirmed=True)
        self.assertEqual((await low.reply("解释一下时间悖论", [])).fallback, "budget")
        self.assertEqual(self.paths, [])

    async def test_local_context_never_sent_as_prompt(self):
        for text in ("请仅本地处理", "不要上传这条消息", "请帮我保密", "test-only-token"):
            r = await self.client.post("/v1/turn", json={"text": text, "session_id": "test"})
            self.assertEqual((await r.json())["fallback"], "local_only")
        self.assertEqual(self.paths, [])

    @unittest.skipUnless(memory_bridge.MODULE.is_file(), "optional memory module absent")
    async def test_cloud_body_respects_each_memory_and_revocation(self):
        folder = self.enterContext(tempfile.TemporaryDirectory(dir=Path(__file__).parent))
        self.addAsyncCleanup(self.client.close)
        path = Path(folder) / "test.sqlite"
        with memory_bridge.open_store(path) as store:
            if not hasattr(store, "retrieve_for_cloud"):
                self.skipTest("legacy memory module has no sharing contract")
            store.add_event("private", "user", "偏好[饮品]：桂花乌龙茶")
            key = store.list_memories()[0]["id"]
            store.add_event("private", "user", "偏好[饮品温度]：仅本地测试")
            store.confirm(key)
            self.service.memory.close()
            self.service.memory = memory_bridge.Memory(path)
            self.service.send_memory = True
            for allowed in (False, True, False):
                store.set_cloud_eligible(key, allowed)
                query = "还记得我的饮品偏好吗？"
                r = await self.client.post("/v1/turn", json={"text": query, "session_id": "private"})
                self.assertEqual(r.status, 200)
                self.assertEqual(json.loads(self.body["input"]),
                                 {"message": query, "past_messages": ["桂花乌龙茶"] if allowed else []})
                self.assertNotIn("private", str(self.body))
                self.assertNotIn("仅本地测试", str(self.body))

    async def stream(self):
        return await self.client.post("/v1/chat/stream", json={"session_id": "c", "text": "为什么音乐会被打断？"})

    async def test_stream_filters_json_then_commits(self):
        r = await self.stream()
        raw = await r.text()
        self.assertEqual(r.content_type, "text/event-stream")
        self.assertTrue(self.body["stream"])
        parts = raw.strip().split("\n\n")
        self.assertEqual("".join(json.loads(p.split("data: ")[1])["delta"] for p in parts[:-1]), "你好！")
        self.assertIn("event: final", parts[-1])
        final = json.loads(parts[-1].split("data: ")[1])
        self.assertNotIn("こんにちは", "".join(parts[:-1]))
        self.assertEqual(final["speech_ja"], "こんにちは！")
        self.assertTrue(all(json.loads(p.split("data: ")[1])["turn_id"] == final["turn_id"] for p in parts[:-1]))
        self.assertEqual(final["emotion"], "amused")
        self.assertTrue(final["proposal"]["requires_confirmation"])
        self.assertEqual(final["source"], "openai")
        self.assertEqual(self.service.proposals.consume("c", final["proposal"]["id"])["page"], "sound")

    async def test_bad_stream_never_commits(self):
        for self.mode in ("truncated", "echo", "illegal", "unsafe_ja", "missing_ja"):
            raw = await (await self.stream()).text()
            self.assertNotIn("event: final", raw)
            self.assertNotIn("test-only", raw)
            self.assertIn("event: error", raw)

    async def test_stream_only_releases_gestures_in_verified_final(self):
        self.mode = "free"
        for self.gesture in ("shake_head", "wear-classic"):
            with self.subTest(gesture=self.gesture):
                raw = await (await self.stream()).text()
                *captions, last = raw.strip().split("\n\n")
                self.assertTrue(captions)
                for event in captions:
                    self.assertIn("event: caption", event)
                    self.assertNotIn("action", event)
                    self.assertNotIn(self.gesture, event)
                payload = json.loads(last.split("data: ")[1])
                if self.gesture == "shake_head":
                    self.assertIn("event: final", last)
                    self.assertEqual(payload["action"], self.gesture)
                    self.assertIsNone(payload["proposal"])
                else:
                    self.assertIn("event: error", last)
                    self.assertEqual(payload, {"error": "provider_error"})

    async def test_disable_immediately_cancels_stream(self):
        self.mode = "wait_final"
        r = await self.stream()
        await asyncio.wait_for(self.started.wait(), 2)
        self.assertIn(b"event: caption", await r.content.readline())
        self.service.set_cloud(False)
        tail = (await r.content.read()).decode()
        self.assertIn("cancelled", tail)
        self.assertNotIn("event: final", tail)
        await asyncio.wait_for(self.disconnected.wait(), 2)
        self.assertGreater(float(self.adapter.status()["unconfirmed_usd"]), 0)

    async def test_cancel_closes_upstream(self):
        self.mode = "blocked"
        pending = asyncio.create_task(self.chat())
        await asyncio.wait_for(self.started.wait(), 2)
        async with self.client.post("/v1/cancel", json={"session_id": "local-session"}) as response:
            self.assertEqual(await response.json(), {"cancelled": True})
        self.assertEqual(await pending, (409, {"error": "cancelled"}))
        await asyncio.wait_for(self.disconnected.wait(), 2)

    async def test_timeout_closes_upstream(self):
        self.mode = "blocked"
        self.assertEqual(await self.chat(), (504, {"error": "timeout"}))
        self.assertEqual((await self.state())["last_error"], "timeout")
        await asyncio.wait_for(self.disconnected.wait(), 2)
