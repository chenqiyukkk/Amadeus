"""Private native controller tests. Fake credentials, isolated storage, loopback provider."""
import asyncio
import json
import secrets
import unittest
from unittest.mock import patch

from aiohttp import TCPConnector, web
from aiohttp.test_utils import TestClient, TestServer

if __package__:
    from . import brain, private_ai, server
else:
    import brain
    import private_ai
    import server


class FakeStore:
    raw = None

    def read(self):
        return self.raw

    def save(self, raw):
        self.raw = raw

    def delete(self):
        self.raw = None


class Settings(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.ticket = secrets.token_hex(32)
        self.secret = "sk-" + secrets.token_hex(20)
        self.store = FakeStore()
        self.requests = []
        self.mode = "normal"
        self.started = asyncio.Event()
        self.enterContext(patch.object(brain, "getenv", side_effect=AssertionError("environment read")))
        remote = web.Application()
        remote.router.add_post("/v1/responses", self.upstream)
        fake = await self.enterAsyncContext(TestServer(remote, host="127.0.0.1"))
        self.enterContext(patch.object(brain, "RESPONSES_URL", str(fake.make_url("/v1/responses"))))
        self.enterContext(patch.object(private_ai,"_storage",return_value=self.store))
        with patch.object(private_ai.stat, "S_ISFIFO", return_value=True):
            app, self.ai = private_ai.create_private_app(self.ticket, timeout=3)
        self.service = app[server.SERVICE]
        self.client = await self.enterAsyncContext(TestClient(TestServer(app, host="127.0.0.1")))
        connect = TCPConnector.connect
        ports = (fake.port, self.client.port)

        async def guarded(connector, req, *args, **kwargs):
            if req.host != "127.0.0.1" or req.port not in ports or req.proxy:
                raise AssertionError("only loopback tests are allowed")
            return await connect(connector, req, *args, **kwargs)
        self.enterContext(patch.object(TCPConnector, "connect", guarded))
        self.header = {"X-Amadeus-Session": self.ticket}

    async def upstream(self, request):
        if request.headers.get("Authorization") != "Bearer " + self.secret:
            return web.Response(status=401)
        self.requests.append(await request.json())
        self.started.set()
        if self.mode == "sleep":
            await asyncio.Future()
        if self.mode == "quota":
            return web.json_response({"error":{"code":"insufficient_quota","message":self.secret}},status=429)
        if self.mode == "auth":
            return web.Response(status=401)
        msg = {"text":"测试正常。", "speech_ja":"テストは正常よ。", "action":"nod",
               "emotion":"neutral", "intent":{"kind":"none","page":"none"}}
        return web.json_response({"status":"completed", "usage":{"input_tokens":600,"output_tokens":120},
           "output":[{"type":"message","role":"assistant","content":[{"type":"output_text","text":json.dumps(msg)}]}]})

    async def call(self, action, **extras):
        raw = json.dumps({"op":"ai."+action, "session":self.ticket, **extras}).encode() + b"\n"
        result = await self.ai.handle(raw)
        self.assertFalse(any(s in json.dumps(result) for s in (self.secret,self.ticket,"api_key")))
        return result

    async def save(self, **details):
        return await self.call("save", **{**private_ai.DEFAULTS,"api_key":self.secret,**details})

    async def approve(self, op, **details):
        view = (await self.call("status"))["ai"]
        return await self.call(op, **{"approval":view["approval"],"approved":True,
                                     "credits_confirmed":True,**details})

    async def probe_status(self):
        result = await self.approve("test")
        self.assertEqual(result["ai"]["test"],"running")
        await asyncio.wait_for(self.ai.test_job,5)
        return (await self.call("status"))["ai"]

    async def turn(self, text):
        res = await self.client.post("/v1/turn", headers=self.header,json={"session_id":"local","text":text})
        return res.status, await res.json()

    async def test_missing_key_no_env_or_public_control(self):
        self.assertEqual((await self.approve("enable"))["error"],"key_unavailable")
        self.assertFalse((await self.call("status"))["ai"]["enabled"])
        self.assertEqual((await self.client.get("/v1/status")).status,403)
        for path in ("/v1/ai/save","/v1/ai/enable","/v1/ai/test","/v1/status","/v1/chat"):
            res = await self.client.post(path,headers=self.header,json={"op":"ai.enable","api_key":self.secret})
            self.assertIn(res.status,(400,404,405))
        self.assertEqual((await self.turn("解释网络延迟。"))[1]["source"], "mock")
        self.assertEqual(self.requests,[])
        self.assertIsNone(self.store.raw)

    async def test_ticket_and_schema_strict(self):
        self.assertEqual(await self.call("delete",session="not-a-session"), {"ok":False,"error":"forbidden"})
        self.assertIsNone(await self.ai.handle(b'{"op":"review"}'))
        self.assertIsNone(await self.ai.handle(b"stop\n"))
        for raw in (b'{"op":"ai.save","op":"ai.delete"}', b'x'*8193, b'\xff'):
            self.assertEqual((await self.ai.handle(raw))["error"],"invalid_request")
        for extras in [{"endpoint":"https://other.invalid"}, {"model":"unspecified"},
                       {"budget_usd":0.1},{"budget_usd":"1e2"},{"budget_usd":"0"},
                       {"max_output_tokens":True},{"api_key":""},{"api_key":"abc\nx"},{"api_key":None}]:
            self.assertFalse((await self.save(**extras))["ok"])
        self.assertIsNone(self.store.raw)
        self.assertEqual(self.requests,[])

    async def test_required_approval_expiry_replay_and_credential_change(self):
        first = (await self.save())["ai"]
        self.assertFalse(first["enabled"])
        for kw in ({"approved":1},{"credits_confirmed":"true"},{"approved":False}):
            self.assertEqual((await self.approve("test",**kw))["error"],"approval_required")
        self.assertEqual((await self.approve("enable",approval=first["approval"]))["error"],"stale_approval")
        view = (await self.call("status"))["ai"]
        self.ai.approval = view["approval"], 0
        self.assertEqual((await self.call("test",approved=True,credits_confirmed=True,
                                          approval=view["approval"]))["error"],"stale_approval")
        self.store.raw = self.store.raw.replace(self.secret,"sk-"+secrets.token_hex(20))
        self.assertEqual((await self.approve("enable"))["error"],"storage_error")
        self.assertEqual(self.requests,[])

    async def test_probe_is_private_and_never_arms_chat(self):
        await self.save()
        state = await self.probe_status()
        self.assertEqual((state["mode"],state["test"],state["enabled"]),("offline","passed",False))
        self.assertFalse(state["verified"])
        self.assertEqual(state["budget"]["spent_usd"],"0.000120000")
        self.assertEqual(len(self.requests),1)
        self.assertFalse(self.requests[0]["store"])
        self.assertEqual(json.loads(self.requests[0]["input"]), {"message":private_ai.PROBE,"past_messages":[]})
        self.assertNotIn("tools", self.requests[0])
        self.assertEqual((await self.turn("你好"))[1]["route"],"fixed")
        self.assertEqual((await self.turn("解释网络延迟。"))[1]["source"],"mock")
        self.assertEqual(len(self.requests),1)
        self.assertEqual((await self.approve("enable"))["ai"]["mode"],"configured")
        self.assertEqual((await self.turn("你好"))[1]["route"],"fixed")
        self.assertEqual(len(self.requests),1)
        self.assertEqual((await self.turn("解释网络延迟。"))[1]["source"],"openai")
        self.assertEqual((await self.call("status"))["ai"]["mode"],"verified")
        self.assertEqual(len(self.requests),2)

    async def test_save_preserves_spent_and_delete_disarms(self):
        first = (await self.save())["ai"]
        after = await self.probe_status()
        switched = (await self.call("save",model="gpt-5.6-luna",max_output_tokens=192,
                                    budget_usd="0.0001"))["ai"]
        self.assertTrue(switched["has_key"])
        self.assertEqual(switched["budget"]["spent_usd"],after["budget"]["spent_usd"])
        self.assertEqual((await self.approve("enable"))["error"],"budget")
        await self.call("save",model="gpt-5.6-luna",max_output_tokens=192,budget_usd="0.05")
        self.assertTrue((await self.approve("enable"))["ai"]["enabled"])
        await self.turn("解释延迟。")
        self.assertEqual(self.requests[-1]["model"],"gpt-5.6-luna")
        self.assertEqual(self.requests[-1]["max_output_tokens"],192)
        view = (await self.call("delete"))["ai"]
        self.assertFalse(view["enabled"] or view["has_key"])
        self.assertIsNone(view["profile_id"])
        self.assertEqual([p["id"] for p in view["profiles"]], [first["profile_id"]])
        self.assertEqual(self.store.raw.count(self.secret), 1)
        self.assertEqual(view["model"], "gpt-5.6-luna")
        self.assertEqual(view["budget"]["spent_usd"],"0.000384000")
        self.assertEqual((await self.approve("test"))["error"],"key_unavailable")

    async def test_auth_and_quota_do_not_count_as_success(self):
        await self.save()
        for mode,error in (("auth","authentication"), ("quota","quota")):
            self.mode = mode
            status = await self.probe_status()
            self.assertEqual((status["test"],status["test_error"]),("failed", error))
            self.assertFalse(status["enabled"])
        self.assertGreater(float(status["budget"]["unconfirmed_usd"]),0)

    async def test_cancel_test_and_privacy_disarms(self):
        await self.save()
        self.mode = "sleep"
        await self.approve("test")
        await asyncio.wait_for(self.started.wait(),3)
        self.assertEqual((await self.approve("enable"))["error"],"busy")
        state = (await self.call("disable"))["ai"]
        self.assertEqual(state["test"],"cancelled")
        self.assertEqual(state["budget"]["reserved_usd"],"0.000000000")
        self.assertGreater(float(state["budget"]["unconfirmed_usd"]),0)
        await self.approve("enable")
        self.service.set_activity("privacy")
        self.assertEqual((await self.approve("test"))["error"],"paused")
        self.service.set_activity("active")
        self.assertFalse((await self.call("status"))["ai"]["enabled"])

    async def test_cancel_probe_keeps_previous_grant_after_model_fault(self):
        await self.save()
        self.assertTrue((await self.approve("enable"))["ai"]["auto_resume"])
        record = self.store.raw
        self.mode = "auth"
        self.assertEqual((await self.turn("解释延迟。"))[1]["fallback"], "authentication")
        self.started.clear()
        self.mode = "sleep"
        self.assertEqual((await self.approve("test"))["ai"]["test"], "running")
        await asyncio.wait_for(self.started.wait(), 3)
        probe = self.ai.test_job
        stopped = await self.call("cancel_test")
        self.assertTrue(stopped["ok"])
        state = stopped["ai"]
        self.assertTrue(probe.cancelled())
        self.assertEqual((state["mode"], state["test"], state["enabled"]), ("offline", "cancelled", False))
        self.assertTrue(state["auto_resume"])
        self.assertEqual(state["budget"]["reserved_usd"], "0.000000000")
        self.assertGreater(float(state["budget"]["unconfirmed_usd"]), 0)
        self.assertEqual(self.store.raw, record)
        self.assertEqual((await self.turn("解释延迟。"))[1]["source"], "mock")
        self.assertFalse((await self.call("resume"))["ai"]["enabled"])
        self.assertEqual(len(self.requests), 2)
        await self.ai.shutdown()
        fresh = server.create_app(brain.OpenAIBrain(allow_environment=False))[server.SERVICE]
        self.ai = private_ai.PrivateAI(fresh, self.ticket, storage=self.store)
        self.addAsyncCleanup(self.ai.shutdown)
        self.assertTrue((await self.call("resume"))["ai"]["enabled"])
        self.assertFalse((await self.call("disable"))["ai"]["auto_resume"])
        self.assertEqual(len(self.requests), 2)

    async def test_probe_cancel_before_start_and_after_completion_is_safe(self):
        await self.save()
        await self.approve("test")
        self.assertEqual((await self.call("cancel_test", session="bad"))["error"], "forbidden")
        self.assertEqual((await self.call("cancel_test", extra=True))["error"], "invalid_request")
        job = self.ai.test_job
        state = await self.call("cancel_test")
        self.assertTrue(state["ok"] and job.cancelled())
        self.assertFalse(state["ai"]["auto_resume"])
        self.assertEqual((await self.call("cancel_test"))["ai"]["test"], "cancelled")
        self.assertEqual(self.requests, [])
        self.assertEqual((await self.probe_status())["test"], "passed")
        self.assertEqual((await self.call("cancel_test"))["ai"]["test"], "passed")
        self.assertTrue((await self.approve("enable"))["ai"]["enabled"])
        stale = await self.call("cancel_test")
        self.assertEqual(stale["error"], "busy")
        self.assertTrue(stale["ai"]["enabled"] and stale["ai"]["auto_resume"])
        self.assertEqual(len(self.requests), 1)

    async def test_reconfigure_during_live_turn_settles_before_switch(self):
        await self.save()
        await self.approve("enable")
        self.mode = "sleep"
        turn = asyncio.create_task(self.turn("解释延迟。"))
        await asyncio.wait_for(self.started.wait(),3)
        state = (await self.save(model="gpt-5.6-luna"))["ai"]
        self.assertEqual((await turn)[0],409)
        self.assertGreater(float(state["budget"]["unconfirmed_usd"]),0)
        self.assertEqual(state["budget"]["reserved_usd"],"0.000000000")
        self.assertFalse(state["enabled"])

    async def test_storage_failure_offline_recovery(self):
        first = (await self.save())["ai"]
        await self.approve("enable")
        with patch.object(self.store,"save",side_effect=OSError(self.secret)):
            saved = await self.save()
        self.assertFalse(saved["ai"]["enabled"])
        self.assertEqual(saved["error"],"storage_error")
        select = await self.call("select", profile_id=first["profile_id"])
        self.assertEqual(select["error"], "storage_error")
        self.assertFalse(select["ai"]["enabled"])
        self.assertEqual((await self.call("delete"))["ai"]["reason"],"key_unavailable")
        self.assertIsNone(self.store.raw)

    async def test_resume_needs_startup_command_and_never_restores_ticket(self):
        saved = await self.save()
        await self.approve("enable")
        await self.ai.shutdown()
        self.ai = private_ai.PrivateAI(self.service,self.ticket,storage=self.store)
        self.addAsyncCleanup(self.ai.shutdown)
        state = (await self.call("status"))["ai"]
        self.assertTrue(state["has_key"])
        self.assertFalse(state["enabled"])
        self.assertTrue(state["auto_resume"])
        self.assertNotEqual(state["approval"], saved["ai"]["approval"])
        self.assertEqual((await self.call("resume", session="wrong"))["error"], "forbidden")
        resumed = (await self.call("resume"))["ai"]
        self.assertTrue(resumed["enabled"])
        self.assertFalse(resumed["verified"])
        self.assertEqual(self.requests, [])
        self.assertEqual((await self.turn("解释一下网络延迟。"))[1]["source"], "openai")
        self.assertEqual(len(self.requests), 1)
        self.service.set_activity("privacy")
        self.service.set_activity("active")
        self.assertFalse((await self.call("resume"))["ai"]["enabled"])
        self.assertEqual((await self.approve("enable",approval=saved["ai"]["approval"]))["error"],
                         "stale_approval")
        self.assertEqual(len(self.requests), 1)

    async def test_startup_cancel_does_not_consume_the_restore_grant(self):
        await self.save()
        await self.approve("enable")
        await self.ai.shutdown()
        self.ai = private_ai.PrivateAI(self.service, self.ticket, storage=self.store)
        self.addAsyncCleanup(self.ai.shutdown)
        cancel = await self.client.post("/v1/cancel", headers=self.header, json={"session_id":"old"})
        self.assertEqual(cancel.status, 200)
        self.assertFalse((await cancel.json())["cancelled"])
        self.assertTrue((await self.call("resume"))["ai"]["enabled"])
        self.assertEqual(self.requests, [])

    async def test_startup_grant_cannot_rearm_after_user_message(self):
        await self.save()
        await self.approve("enable")
        await self.ai.shutdown()
        self.ai = private_ai.PrivateAI(self.service, self.ticket, storage=self.store)
        self.addAsyncCleanup(self.ai.shutdown)
        self.assertEqual((await self.turn("解释网络延迟。"))[1]["source"], "mock")
        self.assertFalse((await self.call("resume"))["ai"]["enabled"])
        self.assertEqual(self.requests, [])

    async def test_corrupt_collection_or_external_edit_never_arms_or_overwrites(self):
        await self.save()
        await self.approve("enable")
        original = json.loads(self.store.raw)
        item, = original["profiles"]
        for change in ({"profiles":[item, item]}, {"profile_id":"0"*32},
                       {"profiles":[dict(item, speech_authorized=True)]},
                       {"profiles":[dict(item, auto_resume=1)]},
                       {"profiles":[dict(item, api_key=None)]}):
            await self.ai.shutdown()
            raw = self.store.raw = json.dumps({**original, **change})
            self.ai = private_ai.PrivateAI(self.service, self.ticket, storage=self.store)
            for operation in ("resume", "delete"):
                result = await self.call(operation)
                self.assertEqual(result["error"], "storage_error")
                self.assertFalse(result["ai"]["enabled"])
                self.assertEqual(self.store.raw, raw)
        await self.ai.shutdown()
        self.store.raw = json.dumps(original)
        self.ai = private_ai.PrivateAI(self.service, self.ticket, storage=self.store)
        self.addAsyncCleanup(self.ai.shutdown)
        self.store.raw = self.store.raw.replace(self.secret, "sk-" + secrets.token_hex(20))
        self.assertEqual((await self.call("resume"))["error"], "storage_error")
        self.assertEqual(self.requests, [])


if __name__ == "__main__":
    unittest.main()
