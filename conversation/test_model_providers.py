"""Offline protocol, adapter, budget and credential-isolation tests."""
import asyncio
import json
import secrets
import unittest
from pathlib import Path
from unittest.mock import patch

from aiohttp import TCPConnector, web
from aiohttp.test_utils import TestServer

if __package__:
    from . import brain, model_providers as providers, private_ai, server
    from .test_private_ai import FakeStore
else:
    import brain, model_providers as providers, private_ai, server
    from test_private_ai import FakeStore


PAIR = {"text":"已收到。", "speech_ja":"届いたよ。", "action":"nod", "emotion":"neutral",
        "intent":{"kind":"none","page":"none"}}
TEXT = json.dumps(PAIR, ensure_ascii=False)


def response(protocol, text=TEXT):
    if protocol == "chat":
        return {"choices":[{"message":{"role":"assistant","content":text},"finish_reason":"stop"}],
                "usage":{"prompt_tokens":25,"completion_tokens":5}}
    if protocol == "messages":
        return {"role":"assistant","stop_reason":"end_turn","content":[{"type":"text","text":text}],
                "usage":{"input_tokens":20,"cache_creation_input_tokens":3,
                         "cache_read_input_tokens":2,"output_tokens":5}}
    if protocol == "gemini":
        return {"candidates":[{"finishReason":"STOP","content":{"role":"model","parts":[
                    {"text":"hidden","thought":True},{"text":text}]}}],
                "usageMetadata":{"promptTokenCount":25,"totalTokenCount":30}}
    return {"status":"completed","usage":{"input_tokens":25,"output_tokens":5},
            "output":[{"type":"message","role":"assistant","content":[{"type":"output_text","text":text}]}]}


class Synthetic:
    status = 200

    def __init__(self, body):
        self.body = body

    async def __aenter__(self):
        return self

    async def __aexit__(self, *args):
        return False

    async def json(self):
        return self.body


class Protocols(unittest.TestCase):
    def test_gesture_guide_reaches_each_provider_as_instructions(self):
        manifest = Path(__file__).resolve().parents[1] / "avatar/offline-stage/ensemble/actions.json"
        labels = {entry["id"]: entry["label"] for entry in json.loads(manifest.read_text("utf-8-sig"))}
        self.assertEqual(len(labels), 49)
        current = "我今天发现了一个有趣的现象。"
        history = [{"user":"上次聊到光的折射。", "assistant":"你观察到了什么？"}]
        for name, preset in providers.PRESETS.items():
            with self.subTest(provider=name):
                body = brain.request_body(preset.model or "my-model", current, [], "zh", 256,
                                          recent_turns=history)
                _, payload = providers.prepare(name, preset.base_url or "https://example.org/v1",
                                               body, native_url=brain.RESPONSES_URL)
                if preset.protocol == "responses":
                    instructions, raw = payload["instructions"], payload["input"]
                    action = payload["text"]["format"]["schema"]["properties"]["action"]
                    self.assertCountEqual(action["enum"], ["none", *labels])
                elif preset.protocol == "messages":
                    instructions, raw = payload["system"], payload["messages"][0]["content"]
                elif preset.protocol == "gemini":
                    instructions = payload["systemInstruction"]["parts"][0]["text"]
                    raw = payload["contents"][0]["parts"][0]["text"]
                else:
                    system, user = payload["messages"]
                    self.assertEqual((system["role"], user["role"]), ("system", "user"))
                    instructions, raw = system["content"], user["content"]
                self.assertEqual(json.loads(raw), {"message":current, "past_messages":[], "recent_turns":history})
                self.assertNotIn("tools", payload)
                # Match the label on the same entry. A bare enum appended to
                # the prompt, or labels on adjacent entries, cannot satisfy it.
                for action, label in {"none":"不表演", **labels}.items():
                    self.assertRegex(instructions, rf"(?<![a-z_]){action}(?![a-z_])[^、，,；;。\n]{{0,10}}{label}")

    def test_compatible_protocols_share_gesture_validation(self):
        for provider in ("custom", "custom_messages", "custom_gemini"):
            def parse(action):
                sample = json.dumps({**PAIR, "action":action})
                body = response(providers.PRESETS[provider].protocol, sample)
                return brain.parse_output(providers.output_of(provider, body), source=provider)

            for action in brain.ACTIONS:
                with self.subTest(provider=provider, action=action):
                    self.assertEqual(parse(action).payload()["action"], action)
            for command in ("stroll", "wear-classic", "system.shutdown"):
                with self.subTest(provider=provider, command=command), self.assertRaises(ValueError):
                    parse(command)

    def test_preset_and_custom_destinations(self):
        for provider, t in providers.PRESETS.items():
            base = t.base_url or "https://example.org/api/v1"
            self.assertEqual(providers.normalize_base(provider, base + "/"), base)
            providers.check_model(provider, t.model or "test-model")
        self.assertEqual(providers.normalize_base("local", "http://localhost:1234/v1"), "http://127.0.0.1:1234/v1")
        self.assertEqual(providers.normalize_base("local", "http://[::1]:8000/v1"), "http://[::1]:8000/v1")
        self.assertEqual(providers.normalize_base("qwen", "https://demo.cn-beijing.maas.aliyuncs.com/compatible-mode/v1"),
                         "https://demo.cn-beijing.maas.aliyuncs.com/compatible-mode/v1")
        for bad in ("http://example.org/v1","https://user@host.example/v1","https://example.org/v1?k=fake",
                    "https://example.org/v1#x","https://example.org/v1%3Fk=fake", "https://x\\example.org/v1",
                    "https://example.org/../v1", "https://example.org/v1/chat/completions","https://a.b:99999/v1",
                    "https://x\n.example/v1", "https://127.0.0.1/v1", "https://localhost/v1"):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                providers.normalize_base("custom",bad)
        for bad in ("https://example.org/","http://127.0.0.1.example.net/v1","http://localhost.example.org/v1"):
            with self.assertRaises(ValueError):
                providers.normalize_base("local",bad)
        for provider in ("openai", "anthropic", "gemini", "qwen", "deepseek", "minimax"):
            with self.assertRaises(ValueError):
                providers.normalize_base(provider, "https://gateway.example.org/v1")
        for bad in ("../x", "m?key=a", "abc:x", "m/h", "x#y"):
            with self.assertRaises(ValueError):
                providers.check_model("gemini",bad)

    def test_malformed_messages_never_become_actions(self):
        for name, path, change in (
                ("custom",("choices",0),{"finish_reason":"length"}),
                ("custom",("choices",0,"message"),{"tool_calls":[{"name":"run"}]}),
                ("anthropic",(),{"stop_reason":"max_tokens"}),
                ("anthropic",(),{"content":[{"type":"tool_use","text":TEXT}]}),
                ("gemini",("candidates",0),{"finishReason":"SAFETY"}),
                ("gemini",("candidates",0,"content"),{"parts":[{"functionCall":{},"text":TEXT}]})):
            body = response(providers.PRESETS[name].protocol)
            cursor = body
            for part in path:
                cursor = cursor[part]
            cursor.update(change)
            with self.assertRaises(ValueError):
                providers.output_of(name,body)
        with self.assertRaises(ValueError):
            brain.parse_output(json.dumps({**PAIR, "action":"execute"}),source="anthropic")
        with self.assertRaises(ValueError):
            brain.parse_output(json.dumps({**PAIR,"intent":{"kind":"run","page":"none"}}),source="gemini")


class ProviderFlow(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.token = secrets.token_hex(32)
        self.secret = "sk-" + secrets.token_hex(24)
        self.store = FakeStore()
        self.adapter = brain.OpenAIBrain(allow_environment=False)
        self.service = server.create_app(self.adapter, send_memory=False, continuity=False)[server.SERVICE]
        self.ai = private_ai.PrivateAI(self.service,self.token,storage=self.store)
        self.addAsyncCleanup(self.ai.shutdown)
        self.enterContext(patch.object(brain, "getenv", side_effect=AssertionError("no environment keys")))
        self.calls = []
        self.protocol = None
        self.allowed_port = None
        connect = TCPConnector.connect

        async def guarded(connector,req,*args,**kwargs):
            if req.host != "127.0.0.1" or not self.allowed_port or req.port != self.allowed_port or req.proxy:
                raise AssertionError("external or unapproved socket")
            return await connect(connector,req,*args,**kwargs)
        self.enterContext(patch.object(TCPConnector,"connect",guarded))

    def fake(self,url,**options):
        self.calls.append((url,options))
        return Synthetic(response(self.protocol))

    async def call(self,op,**fields):
        raw = json.dumps({"op":"ai."+op, "session":self.token, **fields}).encode()
        result = await self.ai.handle(raw)
        self.assertNotIn(self.secret,json.dumps(result))
        return result

    async def save(self,provider,**options):
        preset = providers.PRESETS[provider]
        self.protocol = preset.protocol
        fields = {"provider":provider, "model":preset.model or "my-model",
                  "base_url":preset.base_url or "https://gateway.example.org/v1",
                  "input_usd_m":"1","output_usd_m":"5","max_output_tokens":1024,"budget_usd":"1"}
        fields.update(options)
        return await self.call("save",**fields)

    async def authorize(self,op,view):
        return await self.call(op,approval=view["approval"],credits_confirmed=True,approved=True)

    async def test_all_presets_and_custom_protocols(self):
        with patch.object(brain.aiohttp.ClientSession,"post",self.fake):
            for i,(name,t) in enumerate(providers.PRESETS.items()):
                with self.subTest(provider=name):
                    state = (await self.save(name,api_key=self.secret))["ai"]
                    self.assertFalse(state["enabled"])
                    self.assertEqual(state["provider"],name)
                    self.assertEqual(len(self.calls),i*2)
                    self.assertTrue((await self.authorize("test",state))["ok"])
                    await self.ai.test_job
                    checked = (await self.call("status"))["ai"]
                    self.assertEqual(checked["test"],"passed")
                    self.assertFalse(checked["enabled"])
                    self.assertTrue((await self.authorize("enable",checked))["ok"])
                    fixed = await self.adapter.reply("你好",[])
                    self.assertEqual(fixed.source,"mock")
                    hidden = await self.adapter.reply("不要上传，请保留在本地",[])
                    self.assertEqual(hidden.fallback,"local_only")
                    self.assertEqual(len(self.calls),i*2+1)
                    with patch.object(self.service.memory,"recall",side_effect=AssertionError("private memory")):
                        result = await self.service.generate("测试自定义接入。",None,None,
                                                             asyncio.get_running_loop().time()+2)
                    self.assertEqual((result.source,result.text,result.speech_ja),(name,PAIR["text"],PAIR["speech_ja"]))
                    self.assertEqual(self.service.host_status()["provider"],name)
                    self.assertTrue(self.adapter.verified)
                    self.assertEqual(len(self.calls),i*2+2)
                    url,args = self.calls[-1]
                    self.assertFalse(args["allow_redirects"])
                    self.assertNotIn(self.secret, url+json.dumps(args["json"]))
                    self.assertNotIn("tools",args["json"])
                    base = t.base_url or "https://gateway.example.org/v1"
                    if t.protocol=="gemini":
                        self.assertEqual(args["headers"],{"x-goog-api-key":self.secret})
                        self.assertEqual(url,base+"/models/"+state["model"]+":generateContent")
                        self.assertEqual(args["json"]["generationConfig"]["maxOutputTokens"],1024)
                    elif t.protocol=="messages":
                        self.assertEqual(args["headers"]["x-api-key"],self.secret)
                        self.assertEqual(url,base+"/messages")
                        self.assertEqual(args["json"]["messages"][0]["role"],"user")
                    else:
                        self.assertEqual(args["headers"]["Authorization"],"Bearer "+self.secret)
                        self.assertEqual(url,base+("/responses" if t.protocol=="responses" else "/chat/completions"))
                    status = (await self.call("disable"))["ai"]
                    self.assertFalse(status["enabled"])
                    self.assertEqual(status["budget"]["spent_usd"],f"{(i+1)*.0001:.9f}")

    async def test_minimax_preset_probe_and_captions(self):
        catalog = (await self.call("status"))["ai"]["providers"]
        preset, = (p for p in catalog if p["id"] == "minimax")
        self.assertEqual((preset["label"], preset["protocol"], preset["base_url"], preset["model"]),
                         ("MiniMax", "chat", "https://api.minimax.cn/v1", "MiniMax-M3.1-Flash"))
        self.assertEqual((preset["input_usd_m"], preset["output_usd_m"]), ("0.15", "0.60"))
        fields = {k: preset[k] for k in ("base_url", "model", "input_usd_m", "output_usd_m")}
        state = (await self.call("save", provider="minimax", max_output_tokens=preset["tokens"],
                                 budget_usd="0.02", api_key=self.secret, **fields))["ai"]
        self.assertTrue(state["has_key"])
        self.assertFalse(state["enabled"])
        self.assertEqual(self.calls, [])
        emitted = []

        async def emit(part):
            emitted.append(part)

        async def chunks():
            hidden = '{"text":"禁止显示"}'
            yield b": keepalive\r\n\r\n"
            sample = json.dumps({**PAIR, "action":"hands_on_hips"}, ensure_ascii=False)
            start, end = sample.split("hands_on_hips")
            parts = [
                {"role":"assistant", "reasoning_content":hidden, "content":None},
                {"reasoning_content":hidden, "content":'{"text": "已'},
                {"content":start.split("已",1)[1]+"hands_on_"},
                {"content":"hips"+end},
                {},
            ]
            for delta in parts:
                frame = {"choices":[{"index":0,"delta":delta,"finish_reason":None if delta else "stop"}]}
                yield b"data: " + json.dumps(frame,ensure_ascii=False).encode() + b"\r\n"
                yield b"\r\n"
            yield b'data: {"choices":[],"usage":{"prompt_tokens":25,"completion_tokens":5}}\n'
            yield b"\n"
            yield b"data: [DONE]\n"
            yield b"\n"

        def upstream(client, url, **options):
            self.calls.append((url, options))
            payload = response("chat")
            payload["choices"][0]["message"]["reasoning_content"] = "hidden"
            result = Synthetic(payload)
            if options["json"].get("stream"):
                result.content = chunks()
            return result

        with patch.object(brain.aiohttp.ClientSession, "post", upstream):
            self.assertTrue((await self.authorize("test", state))["ok"])
            await self.ai.test_job
            tested = (await self.call("status"))["ai"]
            self.assertEqual(tested["test"], "passed")
            self.assertFalse(tested["enabled"])
            self.assertTrue((await self.authorize("enable", tested))["ok"])
            reply = await self.adapter.reply("试试这个模型。", [], emit=emit)
        self.assertEqual((reply.source,reply.text,reply.speech_ja),("minimax",PAIR["text"],PAIR["speech_ja"]))
        self.assertEqual(reply.action, "hands_on_hips")
        self.assertEqual(emitted, ["已", "收到。"])
        self.assertEqual(len(self.calls), 2)
        for i, (url, options) in enumerate(self.calls):
            self.assertEqual(url, "https://api.minimax.cn/v1/chat/completions")
            self.assertEqual(options["headers"], {"Authorization":"Bearer "+self.secret})
            self.assertFalse(options["allow_redirects"])
            request = options["json"]
            self.assertEqual(request["model"], preset["model"])
            self.assertEqual(request["max_completion_tokens"], 2048)
            self.assertEqual(request["reasoning_effort"], "low")
            self.assertNotIn("max_tokens", request)
            self.assertNotIn("thinking", request)
            if i == 0:
                self.assertNotIn("stream", request)
                self.assertEqual(json.loads(request["messages"][1]["content"])["message"], private_ai.PROBE)
            else:
                self.assertTrue(request["stream"])
                self.assertEqual(request["stream_options"], {"include_usage":True})
        self.assertEqual(self.adapter.budget.status()["spent_usd"], "0.000013500")

    async def test_minimax_stream_rejects_bad_finals_and_actions(self):
        async def frames(choice, done):
            yield b"data: " + json.dumps({"choices":[choice]}).encode() + b"\n"
            yield b"\n"
            if done:
                yield b"data: [DONE]\n"
                yield b"\n"

        async def never(part):
            self.fail("Unexpected provisional text")

        for choice, done in (
                ({"delta":{"reasoning_content":TEXT}}, True),
                ({"delta":{},"finish_reason":"length"}, True),
                ({"delta":{},"finish_reason":"stop"}, False),
                ({"delta":{"tool_calls":[{"name":"run"}]},"finish_reason":"stop"}, True),
                ({"delta":{"content":'{"text":"'+self.secret+'"}'},"finish_reason":"stop"},True)):
            with self.assertRaises(ValueError):
                await brain.read_chat_stream(frames(choice, done), self.secret, never)

    async def test_loopback_keyless_http_and_limit(self):
        async def chat(request):
            self.calls.append((request.path,request.headers.get("Authorization")))
            return web.json_response(response("chat"))
        app = web.Application()
        app.router.add_post("/v1/chat/completions",chat)
        local = await self.enterAsyncContext(TestServer(app,host="127.0.0.1"))
        self.allowed_port = local.port
        fields = {"model":"org/model-q4:latest","base_url":str(local.make_url("/v1")),
                  "input_usd_m":"0","output_usd_m":"0"}
        checked = (await self.save("local",**fields))["ai"]
        self.assertFalse(checked["has_key"])
        self.assertTrue(checked["saved"])
        self.assertEqual(checked["budget"]["test_hold_usd"],"0.000000000")
        self.assertTrue((await self.authorize("enable",checked))["ok"])
        self.assertEqual((await self.adapter.reply("检查本机端口。",[])).source,"local")
        self.assertEqual(self.calls,[("/v1/chat/completions",None)])
        self.assertEqual((await self.call("delete"))["ai"]["saved"],False)
        self.assertEqual((await self.call("status"))["ai"]["approval"],None)

    async def test_incomplete_new_profile_leaves_active_selection_alone(self):
        old = (await self.save("custom",api_key=self.secret))["ai"]
        self.assertTrue((await self.authorize("enable",old))["ok"])
        failed = await self.save("anthropic")
        self.assertEqual(failed["error"], "new_key_required")
        self.assertEqual(failed["ai"]["profile_id"], old["profile_id"])
        self.assertTrue(failed["ai"]["enabled"])
        self.assertTrue(failed["ai"]["auto_resume"])
        self.assertEqual(self.calls, [])

    async def test_key_cannot_follow_provider_or_url(self):
        old = (await self.save("custom",api_key=self.secret))["ai"]
        for name,opts in (("anthropic",{}),("custom",{"base_url":"https://different.example.org/v1"}),
                          ("custom_messages",{"base_url":old["base_url"]})):
            self.assertEqual((await self.save(name,**opts))["error"],"new_key_required")
            state = (await self.call("status"))["ai"]
            self.assertEqual((state["provider"],state["base_url"]),("custom",old["base_url"]))
        self.assertEqual((await self.authorize("test",old))["error"],"stale_approval")
        self.assertTrue((await self.save("custom",model="user:deployment-v5"))["ai"]["has_key"])
        local = (await self.save("local"))["ai"]
        self.assertTrue(local["saved"])
        self.assertFalse(local["has_key"])
        stored = json.loads(self.store.raw)["profiles"]
        self.assertEqual([p["api_key"] for p in stored if p["provider"] == "local"], [""])
        self.assertEqual([p["api_key"] for p in stored if p["provider"] == "custom"], [self.secret]*2)
        self.assertEqual(self.calls,[])

    async def test_old_record_upgrade_and_new_restart(self):
        self.store.raw = json.dumps({**private_ai.DEFAULTS,"api_key":self.secret})
        await self.ai.shutdown()
        self.ai = private_ai.PrivateAI(self.service,self.token,storage=self.store)
        original = self.store.raw
        legacy = (await self.call("resume"))["ai"]
        self.assertTrue(legacy["has_key"])
        self.assertFalse(legacy["enabled"] or legacy["auto_resume"])
        self.assertEqual(self.store.raw, original)
        self.assertEqual(legacy["provider"],"openai")
        self.assertTrue((await self.save("gemini",api_key="google-test-key"))["ok"])
        await self.ai.shutdown()
        self.ai = private_ai.PrivateAI(self.service,self.token,storage=self.store)
        self.addAsyncCleanup(self.ai.shutdown)
        current = (await self.call("status"))["ai"]
        self.assertTrue(current["has_key"])
        self.assertFalse(current["enabled"])
        self.assertEqual(current["provider"],"gemini")
        self.assertEqual((await self.authorize("test",legacy))["error"],"stale_approval")
        restored = (await self.call("select",profile_id=legacy["profile_id"]))["ai"]
        self.assertEqual(restored["provider"], "openai")
        self.assertTrue(restored["has_key"])
        self.assertFalse(restored["enabled"])

    async def test_same_endpoint_profile_key_priority_and_rotation(self):
        a = (await self.save("custom", api_key=self.secret))["ai"]
        self.assertRegex(a["profile_id"], "^[0-9a-f]{32}$")
        self.assertTrue((await self.authorize("enable", a))["ok"])
        b = (await self.save("custom", model="other", api_key="another-test-key"))["ai"]
        self.assertFalse(b["enabled"] or b["auto_resume"])
        self.assertTrue((await self.authorize("enable", b))["ok"])
        # Normalization must find A and reuse A's key despite B being current.
        edited = (await self.save("custom", base_url=a["base_url"]+"/", max_output_tokens=512))["ai"]
        self.assertEqual(edited["profile_id"], a["profile_id"])
        self.assertEqual(len(edited["profiles"]), 2)
        self.assertFalse(edited["enabled"] or edited["auto_resume"])
        self.assertTrue((await self.authorize("enable", edited))["ok"])
        self.assertTrue(self.adapter._key == self.secret)
        other = (await self.call("select", profile_id=b["profile_id"]))["ai"]
        self.assertTrue(other["enabled"])
        self.assertTrue(self.adapter._key == "another-test-key")
        self.assertEqual((await self.call("select", profile_id="0"*32))["error"], "profile_not_found")
        self.assertEqual((await self.call("select", profile_id=True))["error"], "invalid_request")
        rotated = (await self.save("custom", model="other", api_key="third-test-key"))["ai"]
        self.assertFalse(rotated["auto_resume"] or rotated["enabled"])
        self.assertNotIn("another-test-key", self.store.raw)
        self.assertEqual((await self.save("custom", model=self.secret))["error"], "invalid_settings")
        self.assertEqual(self.calls, [])

    async def test_reject_unpriced_cloud_and_stop_before_send(self):
        for rate in ("0", "", "-1", "100000", "1e6", "0.0001"):
            result = await self.save("anthropic",input_usd_m=rate,api_key=self.secret)
            self.assertEqual(result["error"],"invalid_settings")
        for model in ("invalid id", "x\nkey", "a"*161):
            self.assertEqual((await self.save("custom",model=model,api_key=self.secret))["error"],"invalid_settings")
        active = (await self.save("custom",budget_usd="0.0001",api_key=self.secret))["ai"]
        self.assertTrue((await self.authorize("enable",active))["ok"])
        self.assertEqual((await self.adapter.reply("预算太低，不应发送",[])).fallback,"budget")
        self.assertEqual(self.calls,[])


if __name__ == "__main__":
    unittest.main()
