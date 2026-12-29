"""Synthetic desktop pipe checks: python -B integration/test-private-ai.py

No child, listener, disk profile, DPAPI, model or real HTTP transport.
"""

import asyncio
from io import BytesIO
import json
import os
from pathlib import Path
import secrets
import socket
import sys
from types import SimpleNamespace
import unittest
from unittest.mock import AsyncMock, MagicMock, Mock, patch

import aiohttp
from aiohttp import web
from aiohttp.test_utils import make_mocked_request

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from conversation import brain, memory_bridge, private_ai, private_credential, server
from integration import service as host


class FakeStore:
    record = None

    def read(self):
        return self.record

    def save(self, record):
        self.record = record

    def delete(self):
        self.record = None


class PrivateHost(unittest.IsolatedAsyncioTestCase):
    def setUp(self):
        self.token = secrets.token_hex(32)
        self.key = "sk-" + secrets.token_hex(16)
        self.store = FakeStore()
        self.storage = self.enterContext(patch.object(private_ai, "_storage", return_value=self.store))
        # The factory checks both descriptors. Supply real anonymous pipe
        # metadata without redirecting or reading the test runner's stdin.
        pipe = os.pipe()
        for fd in pipe:
            self.addCleanup(os.close, fd)
        self.enterContext(patch.object(private_ai, "os", SimpleNamespace(fstat=lambda fd: os.fstat(pipe[fd]))))
        for module, method in ((private_ai, "ProfileCredential"), (private_credential, "HistoryFiles"),
                               (memory_bridge, "open_store"),
                               (brain, "getenv"), (socket, "getaddrinfo"), (socket.socket, "bind"),
                               (socket.socket, "connect"), (socket.socket, "connect_ex"),
                               (aiohttp.ClientSession, "_request")):
            blocked = self.enterContext(patch.object(module, method, side_effect=AssertionError("unexpected I/O")))
            self.addCleanup(lambda guard=blocked: self.assertFalse(guard.called, "unexpected I/O"))

    def options(self, *flags):
        with patch.object(sys, "argv", ["service.py", "--port", "0", *flags]):
            return host.options(server.PORT)

    async def start(self, *flags):
        self.app, self.controls = host.desktop_app(server, web, self.options(*flags), self.token)
        self.app.freeze()
        await self.app.startup()
        self.addAsyncCleanup(self.app.cleanup)
        self.addAsyncCleanup(self.app.shutdown)
        self.service = self.app[server.SERVICE]

    async def pipe(self, data):
        raw = data if isinstance(data, bytes) else json.dumps(data).encode()
        out = BytesIO()
        streams = SimpleNamespace(stdin=SimpleNamespace(buffer=BytesIO(raw + b"\n")),
                                  stdout=SimpleNamespace(buffer=out))
        with patch.object(host, "sys", streams):
            stopped = await host.commands(self.service.memory, server.unique_fields, self.service, self.controls)
        self.assertFalse(self.key.encode() in out.getvalue() or self.token.encode() in out.getvalue())
        if stopped:
            self.assertFalse(out.getvalue())
            return "stop"
        return json.loads(out.getvalue())

    async def ai(self, name, **values):
        return await self.pipe({"op": "ai." + name, "session": self.token, **values})

    async def save(self):
        data = await self.ai("save", **private_ai.DEFAULTS, api_key=self.key)
        self.assertTrue(data["ok"] and data["ai"]["has_key"] and not data["ai"]["enabled"])
        return data["ai"]["approval"]

    async def http(self, path, data=None, *, tickets=None):
        headers = [("Host", "127.0.0.1:43210"), ("Content-Type", "application/json")]
        for ticket in ([self.token] if tickets is None else tickets):
            headers.append(("X-Amadeus-Session", ticket))
        payload = Mock(readany=AsyncMock(side_effect=[json.dumps(data).encode(), b""]))
        transport = Mock()
        transport.get_extra_info.return_value = ("127.0.0.1", 43210)
        req = make_mocked_request("GET" if data is None else "POST", path, headers=headers,
                                  app=self.app, transport=transport, payload=payload)
        response = await self.app._handle(req)
        self.assertFalse(self.key.encode() in response.body or self.token.encode() in response.body)
        return response.status, json.loads(response.body)

    async def test_mode_isolation(self):
        for flags in (("--review-only", "--private-ai"), ("--private-ai", "--simulate-online"),
                      ("--review-only", "--simulate-online"), ("--private",)):
            with self.assertRaises(ValueError):
                self.options(*flags)
        for flags, expected in (((), "mock"), (("--simulate-online",), "simulated")):
            await self.start(*flags)
            self.assertIsNone(self.controls)
            self.assertEqual((await self.http("/health"))[1]["provider"], expected)
            self.assertEqual((await self.ai("status"))["error"], "invalid_request")
            self.assertEqual(await self.pipe(b"stop"), "stop")
        self.storage.assert_not_called()

    async def test_child_handshake_shares_pipe_with_memory_and_stop(self):
        # Exercise the runner and shutdown hooks, substituting just the
        # listener, anonymous streams, token generator and in-memory store.
        listener = MagicMock()
        sock = listener.socket.return_value.__enter__.return_value
        sock.getsockname.return_value = ("127.0.0.1", 43210)
        site = Mock(return_value=SimpleNamespace(start=AsyncMock()))
        source = b"\n".join(json.dumps(frame).encode() for frame in (
            {"op": "ai.status", "session": self.token},
            {"op": "review", "view": "current", "query": "合成", "offset": 0},
            {"op": "stop"})) + b"\n"
        for flag in ("--private-ai", "--review-only"):
            out = BytesIO()
            streams = SimpleNamespace(stdin=SimpleNamespace(buffer=BytesIO(source)),
                                      stdout=SimpleNamespace(buffer=out))
            records = Mock()
            records.list_memories.return_value = []
            with (patch.object(host, "socket", listener), patch.object(web, "SockSite", site),
                  patch.object(host, "secrets", SimpleNamespace(token_hex=lambda _: self.token)),
                  patch.object(host, "sys", streams), patch.object(host, "local_database", return_value=True),
                  patch.object(host, "existing_profile", return_value=True),
                  patch.object(memory_bridge, "open_store", return_value=records)):
                code = await host.run(server, web, self.options(flag, "--memory-db", "synthetic"))
            self.assertEqual(code, 0)
            hello, ai, page, done = map(json.loads, out.getvalue().splitlines())
            self.assertEqual(hello["memory"], "ready")
            if flag == "--private-ai":
                self.assertTrue(hello["token"] == self.token and hello["port"] == 43210)
                self.assertTrue(ai["ok"] and ai["ai"]["mode"] == "offline")
            else:
                self.assertEqual(hello, {"ok": True, "mode": "review", "memory": "ready"})
                self.assertEqual(ai["error"], "invalid_request")
            self.assertEqual(page, {"ok": True, "items": [], "more": False})
            self.assertEqual(done, {"ok": True})
            records.close.assert_called_once_with()
        self.storage.assert_called_once_with()
        site.return_value.start.assert_awaited_once_with()
        sock.bind.assert_called_once_with(("127.0.0.1", 0))

    async def test_authentication_and_http_allowlist(self):
        await self.start("--private-ai")
        self.assertFalse(self.service.brain.allow_environment or self.service.send_memory or self.service.continuity)
        self.assertEqual((await self.http("/v1/status"))[1]["mode"], "offline")
        routes = {(r.method, r.resource.canonical) for r in self.app.router.routes()}
        self.assertEqual(routes, {(m, p) for m in ("GET", "HEAD") for p in ("/health", "/v1/status", "/v1/cost")}
                         | {("POST", p) for p in ("/v1/chat", "/v1/turn", "/v1/chat/stream", "/v1/cancel",
                                                  "/v1/reply-audio")})
        for tickets in ([], ["invalid"], [self.token, self.token]):
            self.assertEqual((await self.http("/health", tickets=tickets))[0], 403)
        body = {"op": "ai.save", "session": self.token, "api_key": self.key, **private_ai.DEFAULTS}
        for path in ("/v1/ai", "/ai.save"):
            self.assertEqual((await self.http(path, body))[0], 404)
        self.assertEqual((await self.http("/v1/turn", body))[0], 400)
        self.assertEqual((await self.ai("save", session="invalid", api_key=self.key,
                                        **private_ai.DEFAULTS))["error"], "forbidden")
        self.assertEqual((await self.pipe({"op": "ai.status"}))["error"], "forbidden")
        self.assertEqual((await self.ai("status", api_key=self.key))["error"], "invalid_request")
        self.assertEqual((await self.pipe(b'{"op":"ai.save","op":"stop"}'))["error"], "invalid_request")
        self.assertEqual((await self.pipe(b" " * 8193 + b"stop"))["error"], "invalid_request")
        self.assertIsNone(self.store.record)
        self.assertEqual((await self.pipe({"op": "list"}))["error"], "memory_off")
        self.assertEqual(await self.pipe({"op": "stop"}), "stop")

    async def test_history_pipe_has_no_http_control_or_live_profile_fallback(self):
        await self.start("--private-ai")
        self.assertEqual((await self.pipe({"op":"chat.list"}))["error"], "forbidden")
        command = {"op":"chat.list", "session":self.token}
        self.assertEqual((await self.http("/v1/history", command))[0], 404)
        state = (await self.pipe(command))["chat"]
        self.assertTrue(state["temporary"])
        self.assertFalse(state["stored"])
        code, turn = await self.http("/v1/turn", {"text":"你好", "session_id":"s",
                                                 "thread_id":state["thread_id"]})
        self.assertEqual((code, turn["history"]), (200, "storage_error"))
        state = (await self.pipe(command))["chat"]
        self.assertEqual(len(state["turns"]), 1)
        self.assertEqual(state["threads"], [])
        self.assertIsNone(self.store.record)

    async def test_explicit_test_enable_disable_and_delete(self):
        await self.start("--private-ai")
        approval = await self.save()
        denied = await self.ai("enable", approval=approval, approved=True, credits_confirmed=False)
        self.assertEqual(denied["error"], "approval_required")
        approved = dict(approved=True, credits_confirmed=True)
        self.assertEqual((await self.ai("enable", approval=approval, **approved))["error"], "stale_approval")
        approval = (await self.ai("status"))["ai"]["approval"]

        async def probe(adapter, text, memories):
            self.assertFalse(memories or adapter.allow_environment)
            self.assertEqual(text, private_ai.PROBE)
            adapter.verified = True
            return brain.Reply("合成测试", source="openai")

        with patch.object(brain.OpenAIBrain, "reply", probe):
            result = await self.ai("test", approval=approval, **approved)
            self.assertEqual(result["ai"]["test"], "running")
            if self.controls.test_job:
                await asyncio.wait_for(self.controls.test_job, 2)
        info = (await self.ai("status"))["ai"]
        self.assertEqual((info["test"], info["mode"]), ("passed", "offline"))
        self.assertEqual((await self.ai("enable", approval=approval, **approved))["error"], "stale_approval")
        approval = (await self.ai("status"))["ai"]["approval"]
        enabled = (await self.ai("enable", approval=approval, **approved))["ai"]
        self.assertTrue(enabled["enabled"] and enabled["mode"] == "configured" and not enabled["verified"])
        self.assertEqual((await self.ai("disable"))["ai"]["mode"], "offline")
        self.assertTrue((await self.ai("save", **private_ai.DEFAULTS))["ai"]["has_key"])
        self.assertFalse((await self.ai("delete"))["ai"]["has_key"])
        self.assertIsNone(self.store.record)

    async def test_preexisting_key_does_not_grant_consent(self):
        self.store.record = json.dumps({**private_ai.DEFAULTS, "api_key": self.key})
        await self.start("--private-ai")
        status = (await self.ai("status"))["ai"]
        self.assertTrue(status["has_key"] and not status["enabled"] and status["mode"] == "offline")
        _, answer = await self.http("/v1/turn", {"text": "合成样本", "session_id": "synthetic"})
        self.assertEqual((answer["source"], answer["route"]), ("mock", "offline"))

    async def test_storage_failure_is_offline_and_redacted(self):
        self.store.read = Mock(side_effect=OSError(self.key))
        await self.start("--private-ai")
        info = (await self.ai("status"))["ai"]
        self.assertEqual((info["mode"], info["reason"], info["approval"]), ("offline", "storage_error", None))
        self.assertEqual((await self.ai("enable", approved=True, credits_confirmed=True,
                                        approval="unused"))["error"], "storage_error")

    async def test_shutdown_cancels_probe_and_invalidates_consent(self):
        await self.start("--private-ai")
        approval = await self.save()
        entered = asyncio.Event()

        async def wait_for_cancel(*args):
            entered.set()
            await asyncio.Event().wait()

        with patch.object(brain.OpenAIBrain, "reply", wait_for_cancel):
            await self.ai("test", approval=approval, approved=True, credits_confirmed=True)
            await asyncio.wait_for(entered.wait(), 2)
            job = self.controls.test_job
            await self.app.shutdown()
            self.assertTrue(job.cancelled() and self.controls.closed and self.controls.approval is None)
        self.assertEqual((await self.ai("status"))["error"], "closed")

    async def test_stop_probe_via_pipe_keeps_reconnect_consent(self):
        await self.start("--private-ai")
        approval = await self.save()
        grant = dict(approved=True, credits_confirmed=True)
        self.assertTrue((await self.ai("enable", approval=approval, **grant))["ai"]["enabled"])
        record = self.store.record
        with patch.object(aiohttp.ClientSession, "post", side_effect=aiohttp.ClientConnectionError) as remote:
            _, turn = await self.http("/v1/turn", {"text": "合成样本", "session_id": "synthetic"})
            self.assertEqual(turn["fallback"], "network")
            self.assertEqual(remote.call_count, 1)
        entered = asyncio.Event()

        async def probe(*args):
            entered.set()
            await asyncio.Event().wait()

        with patch.object(brain.OpenAIBrain, "reply", probe):
            approval = (await self.ai("status"))["ai"]["approval"]
            await self.ai("test", approval=approval, **grant)
            await asyncio.wait_for(entered.wait(), 2)
            job = self.controls.test_job
            stopped = await self.ai("cancel_test")
            self.assertTrue(stopped["ok"] and job.cancelled())
        self.assertEqual(stopped["ai"]["test"], "cancelled")
        self.assertTrue(stopped["ai"]["auto_resume"] and not stopped["ai"]["enabled"])
        self.assertEqual(self.store.record, record)
        self.assertFalse((await self.ai("disable"))["ai"]["auto_resume"])

    async def test_provider_fault_requires_new_consent(self):
        await self.start("--private-ai")
        body = {"text": "合成样本", "session_id": "synthetic"}
        for fault, reason in ((TimeoutError, "timeout"), (ValueError, "provider_error"),
                              (aiohttp.ClientConnectionError, "network")):
            grant = await self.save()
            self.assertTrue((await self.ai("enable", approval=grant, approved=True, credits_confirmed=True))["ok"])
            with patch.object(aiohttp.ClientSession, "post", side_effect=fault(self.key)) as fake:
                code, data = await self.http("/v1/turn", body)
                self.assertEqual(data.get("error", data.get("fallback")), reason)
                self.assertEqual(code, {"timeout": 504, "provider_error": 502, "network": 200}[reason])
                info = (await self.ai("status"))["ai"]
                self.assertEqual((info["mode"], info["reason"]), ("offline", reason))
                self.assertEqual((await self.http("/v1/turn", body))[1]["source"], "mock")
                self.assertEqual(fake.call_count, 1)


if __name__ == "__main__":
    unittest.main()
