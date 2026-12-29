"""Regression cases through the desktop turn endpoint, with loopback-only transport."""

import json
import unittest
from unittest.mock import patch

from aiohttp import TCPConnector, web
from aiohttp.test_utils import TestClient, TestServer

if __package__:
    from . import brain, server
else:
    import brain
    import server


# Input, required topic in the local reply, distinct bilingual upstream fixture.
CASES = (
    ("你好，今天过得怎么样？我想和你聊聊", "聊|今天",
     "今天刚整理完实验记录，正好有空聊聊。你呢？", "今日は実験記録を整理し終えたところ。あなたはどう？"),
    ("能用生活中的例子解释网络延迟吗", "延迟",
     "就像打电话时，你说完半秒后对方才听到。这半秒就是延迟。", "電話で声が相手に届くまでの半秒が、遅延の例よ。"),
    ("复习得有点累，你能陪我聊聊吗", "复习",
     "复习先暂停一下吧。我陪你聊，今天有什么有趣的事吗？", "復習は少し休んで話そう。今日、何か面白いことはあった？"),
)


class DialogueCases(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.requests = []
        upstream = web.Application()
        upstream.router.add_route("*", "/{path:.*}", self.respond)
        fake = await self.enterAsyncContext(TestServer(upstream, host="127.0.0.1"))
        self.enterContext(patch.object(brain, "RESPONSES_URL", str(fake.make_url("/v1/responses"))))
        self.enterContext(patch.object(brain, "getenv", return_value="fixture-only"))
        app = server.create_app(brain.OpenAIBrain())
        self.service = app[server.SERVICE]
        local = TestServer(app, host="127.0.0.1")
        connect = TCPConnector.connect

        async def loopback_only(connector, req, *args, **kwargs):
            if req.host != "127.0.0.1" or req.port not in (local.port, fake.port) or req.proxy:
                raise AssertionError("Unexpected destination")
            return await connect(connector, req, *args, **kwargs)

        self.enterContext(patch.object(TCPConnector, "connect", loopback_only))
        self.client = await self.enterAsyncContext(TestClient(local))

    async def respond(self, request):
        if (request.method, request.path) != ("POST", "/v1/responses"):
            self.requests.append((request.method, request.path))
            return web.json_response({"error": "unexpected route"}, status=400)
        body = await request.json()
        message = json.loads(body["input"])["message"]
        self.requests.append(message)
        pairs = {prompt: (zh, ja) for prompt, _, zh, ja in CASES}
        if message not in pairs:
            return web.json_response({"error": "unknown fixture"}, status=400)
        zh, ja = pairs[message]
        answer = {"text": zh, "speech_ja": ja, "emotion": "neutral", "action": "none",
                  "intent": {"kind": "none", "page": "none"}}
        return web.json_response({
            "status": "completed", "usage": {"input_tokens": 600, "output_tokens": 120},
            "output": [{"type": "message", "role": "assistant",
                        "content": [{"type": "output_text", "text": json.dumps(answer)}]}],
        })

    async def turn(self, prompt, session):
        async with self.client.post("/v1/turn", json={"text": prompt, "session_id": session}) as response:
            self.assertEqual(response.status, 200)
            payload = await response.json()
        self.assertRegex(payload["speech_ja"], "[ぁ-ゖァ-ヺ]")
        self.assertEqual(payload["speech_zh"], payload["text"])
        self.assertEqual(payload["subtitles"], {"zh": payload["text"], "ja": payload["speech_ja"]})
        return payload

    async def test_offline_answers_acknowledge_mode_and_address_each_topic(self):
        for index, (message, topic, _, _) in enumerate(CASES):
            with self.subTest(message=message):
                answer = await self.turn(message, f"offline-{index}")
                self.assertEqual(answer["source"], "mock")
                self.assertNotEqual(answer["cache_id"], "greeting")
                self.assertIn("离线", answer["text"])
                self.assertRegex(answer["text"], topic)
        self.assertEqual(self.requests, [])

    async def test_free_questions_reach_upstream_once_with_matching_bilingual_reply(self):
        self.service.set_cloud(True, credits_confirmed=True)
        for index, (message, _, zh, ja) in enumerate(CASES):
            with self.subTest(message=message):
                answer = await self.turn(message, f"online-{index}")
                self.assertEqual(answer["source"], "openai")
                self.assertIsNone(answer["cache_id"])
                self.assertEqual(answer["subtitles"], {"zh": zh, "ja": ja})
        self.assertEqual(self.requests, [message for message, *_ in CASES])

    async def test_exact_greeting_stays_local_even_when_cloud_enabled(self):
        self.service.set_cloud(True, credits_confirmed=True)
        answer = await self.turn("你好", "greeting")
        self.assertEqual((answer["cache_id"], answer["action"]), ("greeting", "wave"))
        self.assertEqual(self.requests, [])
