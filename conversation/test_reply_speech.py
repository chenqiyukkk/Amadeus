"""Private speech integration, fake credentials and providers, loopback HTTP only."""

import asyncio
from decimal import Decimal
import json
import secrets
import unittest
from unittest.mock import patch

from aiohttp import ClientSession, TCPConnector
from aiohttp.test_utils import TestClient, TestServer

if __package__:
    from . import budget, minimax_speech, private_ai, reply_speech, server
    from .test_private_ai import FakeStore
    from .test_model_providers import PAIR, Synthetic, response
else:
    import budget, minimax_speech, private_ai, reply_speech, server
    from test_private_ai import FakeStore
    from test_model_providers import PAIR, Synthetic, response


TEXT = "  先把这一段的实验记录拿出来，再看看 MiniMax 返回的语音能不能跟上回答。  "
PCM = b"\x01\x00" * 512


class Parts(unittest.TestCase):
    def test_lossless(self):
        for token in ("MiniMax-M3.1-Flash", "👨‍👩‍👦", "👍🏽", "🇨🇳", "e\u0301", "1️⃣"):
            for offset in range(18, 30):
                text = "早" * offset + token + " 还有点困。 "
                parts = reply_speech.split_parts(text)
                self.assertEqual("".join(parts), text)
                self.assertTrue(any(token in s for s in parts))
                self.assertTrue(all(0 < len(s) <= 28 for s in parts))
        for text in ("", "   ", "a" * 29, "字" * 481):
            self.assertFalse(reply_speech.split_parts(text))
        text = "字" * 28 + "。 "
        parts = reply_speech.split_parts(text)
        self.assertEqual("".join(parts), text)
        self.assertTrue(all("字" in part for part in parts))
        self.assertEqual(len(reply_speech.split_parts("好" * 480)), 18)

    def test_speech_and_text_share_a_single_ceiling(self):
        ledger = budget.Budget(budget_usd="0.0003")
        hold = ledger.reserve_speech(3)
        self.assertEqual(ledger.status()["reserved_usd"], "0.000180000")
        with self.assertRaises(budget.BudgetExceeded):
            ledger.reserve({})
        ledger.settle(hold, None)
        ledger.settle(hold, None)
        self.assertEqual(ledger.status()["spent_usd"], "0.000180000")
        with self.assertRaises(budget.BudgetExceeded):
            ledger.reserve_speech(3)


class PrivateSpeech(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.ticket = secrets.token_hex(32)
        self.secret = "synthetic-" + secrets.token_hex(12)
        self.headers = {"X-Amadeus-Session": self.ticket}
        self.store = FakeStore()
        with patch.object(private_ai.stat, "S_ISFIFO", return_value=True), \
             patch.object(private_ai, "_storage", return_value=self.store):
            app, self.ai = private_ai.create_private_app(self.ticket)
        self.service = app[server.SERVICE]
        self.client = await self.enterAsyncContext(TestClient(TestServer(app, host="127.0.0.1")))
        connect = TCPConnector.connect

        async def guard(connector, req, *args, **kwargs):
            if req.host != "127.0.0.1" or req.port != self.client.port or req.proxy:
                raise AssertionError("external connection")
            return await connect(connector, req, *args, **kwargs)

        self.enterContext(patch.object(TCPConnector, "connect", guard))
        self.pair = dict(PAIR, text=TEXT)

        def upstream(session, url, **kwargs):
            data = response("chat")
            data["choices"][0]["message"]["content"] = json.dumps(self.pair)
            return Synthetic(data)

        self.enterContext(patch.object(ClientSession, "post", upstream))
        self.tts = self.enterContext(patch.object(minimax_speech, "synthesize", return_value=PCM))

    async def command(self, op, **fields):
        raw = json.dumps({"op": "ai." + op, "session": self.ticket, **fields}).encode()
        value = await self.ai.handle(raw)
        self.assertNotIn(self.secret, json.dumps(value))
        return value

    async def enable(self, provider="minimax", *, op="enable", **extra):
        state = await self.command("save", provider=provider, base_url=reply_speech.BASE,
                                   model="MiniMax-M3.1-Flash", max_output_tokens=2048,
                                   budget_usd="1", api_key=self.secret,
                                   input_usd_m="0.15", output_usd_m="0.60")
        self.assertTrue(state["ok"], state.get("error"))
        return await self.command(op, approval=state["ai"]["approval"], approved=True,
                                  credits_confirmed=True, **extra)

    async def turn(self, text="解释这次实验。", session="local", language="zh-CN"):
        res = await self.client.post("/v1/turn", headers=self.headers,
                                     json={"session_id": session, "speech_language": language, "text": text})
        self.assertEqual(res.status, 200)
        turn = await res.json()
        self.assertNotIn(self.secret, json.dumps(turn))
        return turn

    async def fetch(self, turn, part="0", **fields):
        return await self.client.post(reply_speech.PATH, headers=self.headers, json={
            "session_id": "local", "turn_id": turn["turn_id"], "part": part, **fields})

    async def rejected(self, res, code):
        self.assertGreaterEqual(res.status, 400)
        self.assertEqual(res.headers[reply_speech.ERROR_HEADER], code)
        self.assertEqual(await res.read(), b"")

    async def test_consent_and_private_route(self):
        self.assertNotIn(reply_speech.PATH, [r.resource.canonical for r in server.create_app().router.routes()])
        await self.rejected(await self.client.post(reply_speech.PATH, json={}), "forbidden")
        for fields in ({"speech": 1}, {"speech": False}, {"speech": True, "op": "test"},
                       {"provider": "custom", "speech": True}):
            self.assertFalse((await self.enable(**fields))["ok"])
        self.assertFalse((await self.enable())["ai"]["speech_enabled"])
        turn = await self.turn()
        self.assertNotIn("speech_parts", turn)
        await self.rejected(await self.fetch(turn), "stale_request")
        self.assertTrue((await self.enable(speech=True))["ai"]["speech_enabled"])
        self.assertTrue(json.loads(self.store.raw)["profiles"][0]["speech_authorized"])
        for args in ({"text": "你好"}, {"text": "不要上传。"}, {"language": "ja-JP"}):
            self.assertNotIn("speech_parts", await self.turn(**args))
        self.pair["text"] = "这段仅限本机。"
        self.assertNotIn("speech_parts", await self.turn())
        self.pair.update(text=TEXT, intent={"kind": "help", "page": "none"})
        explicit = await self.turn("请显示桌面助手帮助")
        self.assertEqual(explicit["proposal"]["intent"]["kind"], "help")
        self.assertNotIn("speech_parts", explicit)
        self.tts.assert_not_awaited()

    async def test_casual_request_keeps_reply_and_voice_despite_model_help_tag(self):
        await self.enable(speech=True)
        self.pair.update(text="先问问他自己想不想谈恋爱吧。", speech_ja="まず本人に恋愛したいか聞いてみたら？",
                         intent={"kind": "help", "page": "none"})
        for question in ("我有个朋友，帮我劝他赶紧找个女朋友吧", "帮我写一句给朋友的祝福。"):
            turn = await self.turn(question)
            self.assertEqual(turn["source"], "minimax")
            self.assertIsNone(turn["proposal"])
            self.assertEqual(turn["text"], self.pair["text"])
            self.assertTrue(turn["playback_allowed"])
            self.assertEqual("".join(turn["speech_parts"]), turn["text"])
        self.tts.assert_not_awaited()

    async def test_order_identity_and_single_use(self):
        await self.enable(speech=True)
        turn = await self.turn()
        parts = turn["speech_parts"]
        self.assertEqual("".join(parts), TEXT)
        self.assertGreater(len(parts), 1)
        self.tts.assert_not_awaited()
        await self.rejected(await self.fetch(turn, text="客户端注入"), "invalid_request")
        await self.rejected(await self.fetch(turn, 0), "invalid_request")
        for extras in ({"part": "1"}, {"part": "00"}, {"turn_id": "0" * 32}, {"session_id": "other"}):
            await self.rejected(await self.fetch(turn, **extras), "stale_request")
        ledger = self.service.brain.budget
        before = Decimal(ledger.status()["spent_usd"])
        for i, part in enumerate(parts):
            res = await self.fetch(turn, str(i))
            self.assertEqual(res.status, 200)
            self.assertEqual(res.content_type, "application/octet-stream")
            self.assertEqual(res.headers["Cache-Control"], "no-store")
            self.assertEqual(await res.read(), PCM)
            self.tts.assert_awaited_with(part, key=self.secret)
            await self.rejected(await self.fetch(turn, str(i)), "stale_request")
        self.assertEqual(self.tts.await_count, len(parts))
        self.assertEqual(Decimal(ledger.status()["spent_usd"]) - before, Decimal("0.00006") * len(TEXT))
        self.assertFalse(self.service.turn_ids or self.ai.speech.parts)

    async def test_expiry_disable_and_next_turn(self):
        await self.enable(speech=True)
        old = await self.turn()
        await self.turn(session="next")
        await self.rejected(await self.fetch(old), "stale_request")
        with patch.object(reply_speech, "LIFETIME", 0):
            stale = await self.turn()
        await self.rejected(await self.fetch(stale), "stale_request")
        active = await self.turn()
        self.assertFalse((await self.command("disable"))["ai"]["speech_enabled"])
        await self.rejected(await self.fetch(active), "stale_request")
        await self.enable(speech=True)
        active = await self.turn()
        self.service.set_activity("privacy")
        self.service.set_activity("active")
        self.assertFalse((await self.command("status"))["ai"]["speech_enabled"])
        await self.rejected(await self.fetch(active), "stale_request")
        self.tts.assert_not_awaited()

    async def test_cancel_while_rendering_prevents_replay(self):
        await self.enable(speech=True)
        turn = await self.turn()
        started = asyncio.Event()

        async def slow(*args, **kw):
            started.set()
            await asyncio.Future()

        self.tts.side_effect = slow
        request = asyncio.create_task(self.fetch(turn))
        await asyncio.wait_for(started.wait(), 5)
        await self.rejected(await self.fetch(turn), "stale_request")
        reply = await self.client.post("/v1/cancel", headers=self.headers,
                                       json={"session_id": "local", "turn_id": turn["turn_id"]})
        self.assertTrue((await reply.json())["cancelled"])
        await self.rejected(await request, "stale_request")
        await self.rejected(await self.fetch(turn), "stale_request")
        self.assertEqual(self.tts.await_count, 1)
        self.assertEqual(self.service.brain.budget.status()["reserved_usd"], "0.000000000")

    async def test_budget_failures_and_large_audio_fall_back(self):
        await self.enable(speech=True)
        ledger = self.service.brain.budget
        for failure, code in ((TimeoutError(self.secret), "timeout"),
                              (minimax_speech.SpeechError(self.secret), "unavailable"),
                              (b"x" * 720002, "invalid_audio")):
            turn = await self.turn()
            before = Decimal(ledger.status()["spent_usd"])
            self.tts.side_effect = [failure]
            await self.rejected(await self.fetch(turn), code)
            await self.rejected(await self.fetch(turn), "stale_request")
            self.assertEqual(Decimal(ledger.status()["spent_usd"]) - before,
                             Decimal("0.00006") * len(turn["speech_parts"][0]))
        turn = await self.turn()
        ledger.reconfigure(ledger.model, 2048, "0.00001", rate=budget.model_price("0.15", "0.60"))
        await self.rejected(await self.fetch(turn), "budget")
        self.assertEqual(self.tts.await_count, 3)


if __name__ == "__main__":
    unittest.main()
