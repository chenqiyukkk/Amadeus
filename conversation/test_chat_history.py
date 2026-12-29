"""Native profile history. All credentials, transcripts and model replies are synthetic."""
import asyncio
import json
import os
from pathlib import Path
import secrets
import tempfile
import time
import unittest
from unittest.mock import patch

from aiohttp import TCPConnector, web
from aiohttp.test_utils import TestClient, TestServer

if __package__:
    from . import brain, chat_history, private_ai, server
    from .private_credential import HistoryFile, ProfileCredential
    from .test_model_providers import Synthetic, response
else:
    import brain, chat_history, private_ai, server
    from private_credential import HistoryFile, ProfileCredential
    from test_model_providers import Synthetic, response


class PrivacyRequests(unittest.TestCase):
    def test_instruction_vs_discussion(self):
        for text in ("不需要保密", "为什么要保密？", "我只在本机安装了软件", "什么是保密？",
                     "不用保密", "不要忘记记录", "聊聊密码、病历和地址"):
            with self.subTest(text=text):
                self.assertFalse(brain.protected(text))
        for text in ("这句话请你保密", "请保密我的信息", "请不要把这段话发到云端",
                     "请对这段话保密", "别把这件事告诉其他人", "这条只在本机处理"):
            with self.subTest(text=text):
                self.assertTrue(brain.protected(text))


@unittest.skipUnless(os.name == "nt", "Uses disposable Windows DPAPI records")
class NativeHistory(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.folder = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.profile = ProfileCredential(self.folder / "synthetic.dpapi")
        self.calls, self.clients = [], []
        self.entered, self.release = asyncio.Event(), asyncio.Event()
        self.enterContext(patch.object(private_ai, "_storage", return_value=self.profile))
        self.enterContext(patch.object(brain, "getenv", side_effect=AssertionError("no environment keys")))
        upstream = web.Application()
        upstream.router.add_post("/v1/chat/completions", self.complete)
        self.remote = await self.enterAsyncContext(TestServer(upstream, host="127.0.0.1"))
        self.base = str(self.remote.make_url("/v1"))
        connect = TCPConnector.connect

        async def guarded(connector, req, *args, **kwargs):
            if req.host != "127.0.0.1" or req.port not in (self.remote.port, self.client.port) or req.proxy:
                raise AssertionError("Only disposable loopback endpoints allowed.")
            return await connect(connector, req, *args, **kwargs)

        self.enterContext(patch.object(TCPConnector, "connect", guarded))
        await self.start()

    async def start(self, *, memory=False):
        if self.clients:
            await self.clients[-1].close()
        self.token = secrets.token_hex(32)
        options = {"memory_db":str(self.folder / "scratch-memory.db")} if memory else {}
        with patch.object(private_ai.stat, "S_ISFIFO", return_value=True):
            app, self.controls = private_ai.create_private_app(self.token, timeout=5, **options)
        self.service = app[server.SERVICE]
        self.client = await self.enterAsyncContext(TestClient(TestServer(app, host="127.0.0.1")))
        self.clients.append(self.client)
        self.headers = {"X-Amadeus-Session":self.token}
        handshake = await self.client.get("/v1/status", headers=self.headers)
        self.assertEqual((await handshake.json())["mode"], "offline")
        return await self.command("ai.resume")

    async def command(self, op, **fields):
        frame = json.dumps({"op":op, "session":self.token, **fields}).encode()
        data = await self.controls.handle(frame)
        self.assertIsNotNone(data, op)
        self.assertNotIn(self.token, json.dumps(data))
        self.assertNotIn("api_key", json.dumps(data))
        return data

    async def chat(self, action="list", **fields):
        result = await self.command("chat." + action, **fields)
        self.assertTrue(result["ok"], result.get("error"))
        self.thread = result["chat"]["thread_id"]
        self.assertRegex(self.thread, r"^[0-9a-f]{32}$")
        return result["chat"]

    async def enable(self, model="fixture-A", **fields):
        saved = await self.command("ai.save", provider="local", model=model, base_url=self.base,
                                   input_usd_m="0", output_usd_m="0", budget_usd="1",
                                   max_output_tokens=512, **fields)
        self.assertTrue(saved["ok"], saved.get("error"))
        enabled = await self.command("ai.enable", approval=saved["ai"]["approval"],
                                     approved=True, credits_confirmed=True)
        self.assertTrue(enabled["ai"]["enabled"])
        return enabled["ai"]["profile_id"]

    async def complete(self, request):
        data = await request.json()
        prompt = json.loads(data["messages"][-1]["content"])
        self.calls.append(prompt)
        if prompt["message"] == "先等一下再回":
            self.entered.set()
            await self.release.wait()
        zh = "上回你说的是青柠。" if any("青柠" in row["user"] for row in prompt.get("recent_turns", [])) else "那就记作第一组。"
        pair = {"text":zh, "speech_ja":"第一組にしましょう。", "action":"nod", "emotion":"curious",
                "intent":{"kind":"none","page":"none"}}
        return web.json_response({"usage":{"prompt_tokens":30,"completion_tokens":25},
            "choices":[{"finish_reason":"stop","message":{"role":"assistant", "content":json.dumps(pair)}}]})

    async def send(self, text, *, status=200, sid="desktop-a", **extra):
        fields = {"session_id":sid, "text":text, "thread_id":self.thread, "speech_language":"zh-CN",
                  "request_id":secrets.token_hex(16), "expires_at_ms":int(time.time() * 1000) + 10000}
        res = await self.client.post("/v1/turn", headers=self.headers, json={**fields, **extra})
        body = await res.json()
        self.assertEqual(res.status, status, body.get("error"))
        return body

    async def test_cold_start_restores_model_thread_and_real_followup_context(self):
        await self.enable()
        initial = await self.chat()
        self.assertFalse(initial["temporary"])
        self.assertTrue(initial["stored"])
        self.assertEqual(initial["turns"], [])
        first = await self.send("第一组的代号是青柠。")
        self.assertEqual(first["history"], "saved")
        self.assertNotIn("recent_turns", self.calls[0])
        reloaded = await self.start()
        self.assertTrue(reloaded["ai"]["enabled"])
        self.assertEqual(len(self.calls), 1)
        state = await self.chat()
        self.assertEqual(state["thread_id"], initial["thread_id"])
        self.assertEqual(state["threads"][0]["count"], 1)
        self.assertIn("青柠", state["threads"][0]["title"])
        entry, = state["turns"]
        self.assertEqual(set(entry), {"user", "assistant", "japanese", "source", "created_at"})
        self.assertEqual((entry["assistant"], entry["japanese"], entry["source"]),
                         (first["text"], first["speech_ja"], "local"))
        second = await self.send("第一组的代号是什么？", sid="desktop-b")
        self.assertEqual(second["text"], "上回你说的是青柠。")
        self.assertEqual(self.calls[1]["recent_turns"], [{"user":entry["user"], "assistant":entry["assistant"]}])
        self.assertEqual(self.calls[1]["past_messages"], [])
        self.assertNotIn(self.thread, json.dumps(self.calls))
        self.assertNotIn(self.token, json.dumps(self.calls))
        self.assertEqual(len((await self.chat())["turns"]), 2)
        for path in self.folder.rglob("*.dpapi"):
            for marker in ("青柠", "第一组", self.thread):
                self.assertNotIn(marker.encode(), path.read_bytes())
                self.assertNotIn(json.dumps(marker)[1:-1].encode(), path.read_bytes())

    async def test_custom_provider_restore_no_probe_no_leak_and_explicit_disable(self):
        base = "https://desktop-fixture.invalid/v1"
        credential = "synthetic-" + secrets.token_hex(16)
        sent = []

        def capture(client, url, **options):
            self.assertEqual(url, base + "/chat/completions")
            self.assertEqual(options["headers"]["Authorization"], "Bearer " + credential)
            self.assertFalse(options["allow_redirects"])
            payload = options["json"]
            self.assertNotIn(credential, str(payload))
            self.assertNotIn(self.token, str(payload))
            self.assertNotIn(self.thread, str(payload))
            sent.append(json.loads(payload["messages"][-1]["content"]))
            return Synthetic(response("chat"))

        with patch.object(brain.aiohttp.ClientSession, "post", capture):
            saved = await self.command("ai.save", provider="custom", base_url=base, model="fixture-C",
                input_usd_m="1", output_usd_m="2", max_output_tokens=512,
                budget_usd="1", api_key=credential)
            self.assertTrue((await self.command("ai.enable", approved=True, credits_confirmed=True,
                                               approval=saved["ai"]["approval"]))["ai"]["enabled"])
            await self.chat()
            self.assertEqual((await self.send("第一组的代号是青柠。"))["source"], "custom")
            status = (await self.start())["ai"]
            self.assertTrue(status["enabled"] and status["auto_resume"])
            self.assertFalse(status["verified"])
            self.assertEqual(status["budget"]["spent_usd"], "0.000035000")
            await self.chat()
            self.assertEqual(len(sent), 1)
            self.assertEqual((await self.send("第一组叫什么？"))["source"], "custom")
            self.assertIn("青柠", str(sent[-1]["recent_turns"]))
            await self.command("ai.disable")
            disabled = (await self.start())["ai"]
            self.assertFalse(disabled["enabled"] or disabled["auto_resume"])
            self.assertEqual(disabled["budget"]["spent_usd"], "0.000070000")
            await self.chat()
            self.assertEqual((await self.send("保持离线。"))["source"], "mock")
            self.assertEqual(len(sent), 2)

    async def test_selection_deletion_clear_and_stale_request(self):
        await self.enable()
        one = (await self.chat())["thread_id"]
        await self.send("第一组的代号是青柠。")
        two = (await self.chat("new"))["thread_id"]
        self.assertNotEqual(one, two)
        self.assertEqual((await self.send("迟到的请求", thread_id=one, status=409))["error"], "stale_request")
        await self.send("第二组是蛋糕。")
        self.assertNotIn("recent_turns", self.calls[-1])
        first = await self.chat("select", thread_id=one)
        self.assertEqual(len(first["threads"]), 2)
        self.assertEqual((await self.send("刚才说哪个？"))["text"], "上回你说的是青柠。")
        self.assertNotIn("蛋糕", str(self.calls[-1]))
        deleted = await self.chat("delete", thread_id=two)
        self.assertEqual(deleted["thread_id"], one)
        self.assertEqual((await self.command("chat.select", thread_id=two))["error"], "thread_not_found")
        self.assertEqual((await self.chat("clear"))["turns"], [])
        await self.send("重新开始做实验吧。")
        self.assertNotIn("recent_turns", self.calls[-1])
        active = self.thread
        self.assertFalse((await self.chat("delete", thread_id=active))["turns"])
        self.assertNotEqual(self.thread, active)
        await self.start()
        self.assertFalse((await self.chat())["threads"])

    async def test_local_temporary_bypasses_long_term_memory_and_forgets_on_restart(self):
        await self.start(memory=True)
        await self.enable()
        original = (await self.chat())["thread_id"]
        await self.send("第一组的代号是青柠。")
        self.assertTrue((await self.chat("temporary"))["temporary"])
        with (patch.object(self.service.memory, "record", side_effect=AssertionError("temporary write")),
              patch.object(self.service.memory, "recall", side_effect=AssertionError("temporary recall"))):
            self.assertEqual((await self.send("我们今天改聊咖啡。"))["history"], "temporary")
            self.assertNotIn("recent_turns", self.calls[-1])
            await self.send("刚才提到哪一种饮料？")
            self.assertIn("咖啡", str(self.calls[-1]["recent_turns"]))
            await self.command("ai.disable")
            await self.send("还记得第一组叫什么吗？")
        state = await self.chat()
        self.assertEqual(len(state["turns"]), 3)
        self.assertEqual([item["id"] for item in state["threads"]], [original])
        await self.start(memory=True)
        state = await self.chat()
        self.assertTrue(state["temporary"])
        self.assertFalse(state["turns"])
        self.assertFalse((await self.chat("select", thread_id=original))["temporary"])
        self.assertIn("青柠", str((await self.chat())["turns"]))
        await self.start()
        self.assertFalse((await self.chat())["temporary"])

    async def test_same_profile_only_and_offline_history_never_resent(self):
        await self.chat()
        self.assertEqual((await self.send("离线的面包"))["history"], "saved")
        ident = await self.enable()
        await self.send("第一组的代号是青柠。")
        self.assertNotIn("recent_turns", self.calls[-1])
        await self.enable("fixture-B")
        await self.send("另一个模型的名字。")
        self.assertNotIn("recent_turns", self.calls[-1])
        self.assertTrue((await self.command("ai.select", profile_id=ident))["ok"])
        self.assertEqual((await self.send("第一组叫什么？"))["text"], "上回你说的是青柠。")
        self.assertNotIn("另一个模型", str(self.calls[-1]))
        await self.enable(api_key="another-fixture-only")
        self.assertEqual((await self.send("换个身份继续。"))["source"], "local")
        self.assertNotIn("recent_turns", self.calls[-1])

    async def test_normal_topics_reach_model_and_stay_in_conversation(self):
        await self.enable()
        await self.chat()
        samples = ("给我说个绕口令", "密码和私钥有什么区别？", "隐私和保密协议有什么关系？",
                   "不用保密，聊聊过敏", r"查看 D:\test", "再来一个")
        for text in samples:
            self.assertEqual((await self.send(text))["history"], "saved", text)
            self.assertEqual(self.calls[-1]["message"], text)
        self.assertEqual([p["user"] for p in self.calls[-1]["recent_turns"]], list(samples[:-1]))

    async def test_declined_turns_do_not_reappear_in_titles_records_or_prompts(self):
        await self.enable()
        await self.chat()
        for text in ("请不要记录这句话，山楂。", "这件事请帮我保密", "我只在本机讨论桂花",
                     "do not save durian", "パイナップルを記録しないで", "别告诉别人，今天吃了苹果"):
            self.assertEqual((await self.send(text))["history"], "skipped")
        self.assertFalse((await self.chat())["threads"])
        await self.send("继续聊吧。")
        self.assertNotIn("recent_turns", self.calls[-1])
        self.assertNotIn("桂花", str(self.calls))
        self.assertEqual(len((await self.chat())["turns"]), 1)

    async def test_history_is_authenticated_bounded_and_legacy_routes_remain_opt_out(self):
        self.assertEqual((await self.command("chat.list", session="invalid"))["error"], "forbidden")
        for op, fields in (("list", {"thread_id":"a"*32}), ("select", {"thread_id":"./private"}),
                           ("delete", {}), ("enable", {}), ("clear", {"all":True})):
            self.assertEqual((await self.command("chat." + op, **fields))["error"], "invalid_request")
        await self.enable()
        await self.chat()
        for invalid in (True, None, "A"*32, "../bad"):
            await self.send("非法会话", thread_id=invalid, status=400)
        for i in range(12):
            await self.send(f"合成实验小组{i}。")
        self.assertEqual(len(self.calls[-1]["recent_turns"]), 8)
        self.assertEqual(self.calls[-1]["recent_turns"][0]["user"], "合成实验小组3。")
        for i in range(7):
            await self.send("长" * 490 + str(i))
        recent = self.calls[-1]["recent_turns"]
        self.assertLessEqual(sum(len(r["user"] + r["assistant"]) for r in recent), 2400)
        self.assertTrue(recent[-1]["user"].endswith("5"))
        legacy = await self.client.post("/v1/turn", headers=self.headers,
                                         json={"text":"兼容旧界面","session_id":"desktop-a"})
        self.assertNotIn("history", await legacy.json())
        self.assertNotIn("recent_turns", self.calls[-1])
        self.assertEqual(len((await self.chat())["turns"]), 19)
        self.assertEqual((await self.client.get("/v1/history", headers=self.headers)).status, 404)

    async def test_cancelled_generation_cannot_repopulate_or_switch_history(self):
        await self.enable()
        await self.chat()
        pending = asyncio.create_task(self.send("先等一下再回", status=409))
        try:
            await asyncio.wait_for(self.entered.wait(), 2)
            for op in ("new", "clear", "temporary"):
                self.assertEqual((await self.command("chat." + op))["error"], "busy")
            response = await self.client.post("/v1/cancel", headers=self.headers,
                                              json={"session_id":"desktop-a"})
            self.assertTrue((await response.json())["cancelled"])
            self.assertEqual((await pending)["error"], "cancelled")
            self.assertEqual((await self.chat())["turns"], [])
        finally:
            self.release.set()

    async def test_offline_followup_quotes_only_visible_local_turns_in_this_thread(self):
        await self.chat()
        await self.send("今天打算用青柠做汽水。")
        await self.start()
        await self.chat()
        recall = await self.send("我刚才说了什么？")
        self.assertIn("青柠", recall["text"])
        self.assertFalse(recall["playback_allowed"])
        self.assertEqual(recall["history"], "skipped")
        self.assertEqual(len((await self.chat())["turns"]), 1)
        await self.chat("new")
        self.assertNotIn("青柠", (await self.send("刚才聊到哪了？"))["text"])
        await self.chat("temporary")
        await self.send("临时聊聊樱桃。")
        self.assertIn("樱桃", (await self.send("上句话是什么"))["text"])
        await self.chat("clear")
        self.assertNotIn("樱桃", (await self.send("上句话是什么"))["text"])

    async def test_damage_in_other_thread_never_hides_the_working_chat_or_overwrites_files(self):
        await self.enable()
        first = (await self.chat())["thread_id"]
        await self.send("第一组的代号是青柠。")
        active = (await self.chat("new"))["thread_id"]
        await self.send("接下来改聊海边。")
        await self.client.close()
        damaged = self.folder / "chat" / (first + ".dpapi")
        damaged.write_bytes(b"not-valid-ciphertext")
        self.assertTrue((await self.start())["ai"]["enabled"])
        view = await self.chat()
        self.assertTrue(view["stored"])
        self.assertEqual(view["thread_id"], active)
        self.assertIn("海边", str(view["turns"]))
        self.assertEqual((await self.command("chat.select", thread_id=first))["error"], "history_storage")
        self.assertEqual((await self.send("继续这个话题。"))["history"], "saved")
        self.assertEqual(damaged.read_bytes(), b"not-valid-ciphertext")
        self.assertEqual((await self.chat("delete", thread_id=first))["thread_id"], active)
        self.assertFalse(damaged.exists())

    async def test_unreadable_current_thread_remains_deletable_and_defaults_to_temporary(self):
        active = (await self.chat())["thread_id"]
        await self.send("旧会话中的内容。")
        await self.client.close()
        damaged = self.folder / "chat" / (active + ".dpapi")
        damaged.write_bytes(b"unreadable")
        await self.start()
        state = await self.chat()
        self.assertTrue(state["temporary"] and state["stored"])
        self.assertNotEqual(state["thread_id"], active)
        self.assertEqual(state["threads"][0]["count"], 0)
        self.assertEqual((await self.send("临时消息"))["history"], "temporary")
        self.assertEqual(damaged.read_bytes(), b"unreadable")
        await self.chat("delete", thread_id=active)
        self.assertFalse(damaged.exists())
        self.assertFalse((await self.chat("new"))["temporary"])

    async def test_corruption_after_startup_does_not_erase_history_during_switch(self):
        damaged_id = (await self.chat())["thread_id"]
        await self.send("第一段对话。")
        current = (await self.chat("new"))["thread_id"]
        await self.send("第二段对话。")
        damaged = self.folder / "chat" / (damaged_id + ".dpapi")
        damaged.write_bytes(b"broken")
        response = await self.command("chat.select", thread_id=damaged_id)
        self.assertEqual(response["error"], "history_storage")
        state = await self.chat()
        self.assertTrue(state["stored"])
        self.assertEqual(state["thread_id"], current)
        self.assertIn("第二段", str(state["turns"]))
        self.assertEqual([row["count"] for row in state["threads"] if row["id"] == damaged_id], [0])
        self.assertEqual(damaged.read_bytes(), b"broken")

    async def test_status_reports_mode_without_dialogue_content(self):
        await self.chat()
        await self.send("第一组的代号是青柠。")
        for mode in ("encrypted", "temporary"):
            if mode == "temporary":
                await self.chat("temporary")
            status = await (await self.client.get("/v1/status", headers=self.headers)).json()
            self.assertEqual(status["history"]["mode"], mode)
            self.assertEqual(status["history"]["context_pairs"], 8)
            self.assertEqual(status["history"]["context_chars"], 2400)
            self.assertFalse(status["history"]["approved_memory"])
            self.assertNotIn(self.thread, str(status))
            self.assertNotIn("青柠", str(status))

    async def test_restart_loads_only_active_unchanged_transcript_and_discards_title_cache(self):
        first = (await self.chat())["thread_id"]
        await self.send("第一组用青柠。")
        second = (await self.chat("new"))["thread_id"]
        await self.send("第二组用樱桃。")
        active = (await self.chat("new"))["thread_id"]
        await self.send("第三组用西瓜。")
        await self.client.close()
        folder = self.folder / "chat"
        cache = folder / "catalog.dpapi"
        self.assertTrue(cache.exists())
        self.assertNotIn("青柠".encode(), cache.read_bytes())
        (folder / (second + ".dpapi")).write_bytes(b"broken after shutdown")
        observed = []
        original = HistoryFile.read

        def observe(record):
            observed.append(record._path.stem)
            return original(record)

        with patch.object(HistoryFile, "read", observe):
            await self.start()
            state = await self.chat()
        self.assertNotIn(first, observed)
        self.assertIn(active, observed)
        self.assertIn(second, observed)
        self.assertFalse(cache.exists())
        self.assertEqual([t["count"] for t in state["threads"] if t["id"] == second], [0])
        self.assertIn("青柠", str(state["threads"]))
        await self.chat("delete", thread_id=first)
        self.assertFalse((folder / (first + ".dpapi")).exists())
        await self.start()
        self.assertNotIn("青柠", str(await self.chat()))

    async def test_temporary_prevents_sqlite_when_a_legacy_request_omits_thread_id(self):
        await self.start(memory=True)
        await self.chat("temporary")
        with (patch.object(self.service.memory, "record", side_effect=AssertionError("temporary write")),
              patch.object(self.service.memory, "recall", side_effect=AssertionError("temporary recall"))):
            for endpoint in ("/v1/turn", "/v1/chat"):
                res = await self.client.post(endpoint, headers=self.headers,
                    json={"text":"这句不带会话参数", "session_id":"legacy"})
                self.assertEqual(res.status, 200)
        self.assertFalse((await self.chat())["turns"])

    async def test_history_io_error_does_not_disable_the_model_or_lose_the_old_file(self):
        await self.enable()
        await self.chat()
        await self.send("第一组的代号是青柠。")
        original = self.folder / "chat" / (self.thread + ".dpapi")
        ciphertext = original.read_bytes()
        with patch.object(self.service.history.files, "thread", side_effect=OSError("synthetic")):
            result = await self.send("这次存储失败。")
        self.assertEqual(result["history"], "storage_error")
        self.assertTrue((await self.command("ai.status"))["ai"]["enabled"])
        self.assertFalse((await self.chat())["stored"])
        self.assertEqual(original.read_bytes(), ciphertext)
        self.assertTrue((await self.start())["ai"]["enabled"])
        view = await self.chat()
        self.assertTrue(view["stored"])
        self.assertEqual(len(view["turns"]), 1)
        self.assertIn("青柠", str(view["turns"]))

    async def test_full_threads_never_silently_replace_old_messages(self):
        with patch.object(chat_history, "MAX_PAIRS", 2), patch.object(chat_history, "MAX_THREADS", 2):
            first = (await self.chat())["thread_id"]
            for text in ("第一条", "第二条"):
                self.assertEqual((await self.send(text))["history"], "saved")
            self.assertEqual((await self.send("第三条"))["history"], "full")
            self.assertEqual([p["user"] for p in (await self.chat())["turns"]], ["第一条", "第二条"])
            await self.chat("new")
            await self.send("第二组第一条。")
            self.assertEqual((await self.command("chat.new"))["error"], "history_full")
            await self.start()
            self.assertEqual(len((await self.chat())["threads"]), 2)
            await self.chat("delete", thread_id=first)
            self.assertFalse((await self.chat("new"))["turns"])

    async def test_sensitive_indicator_does_not_falsely_report_a_disconnected_model(self):
        await self.enable()
        await self.chat()
        for text in ("请不要记录我的密码。", "保密：私钥", "不要上云，我想聊聊黄桃。", "仅限本机处理",
                     "这句话要保密", "请保​密，今天聊水果", "keep this private"):
            result = await self.send(text)
            self.assertEqual((result["history"], result["fallback"]), ("skipped", "local_only"))
            self.assertNotIn("离线模式", result["text"])
            self.assertFalse(result["playback_allowed"])
        self.assertTrue((await self.command("ai.status"))["ai"]["enabled"])
        self.assertEqual(self.calls, [])
        self.assertEqual((await self.send("现在继续。"))["source"], "local")
        self.assertNotIn("recent_turns", self.calls[-1])


if __name__ == "__main__":
    unittest.main()
