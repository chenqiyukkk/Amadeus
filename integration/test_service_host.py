"""Synthetic subprocess tests. No default port, desktop, audio, or profile."""

from concurrent.futures import ThreadPoolExecutor
from http.client import HTTPConnection, RemoteDisconnected
import json
from pathlib import Path
from queue import Queue
import socket
import subprocess
import sys
import tempfile
from threading import Thread
import time
import unittest
from unittest.mock import patch


SCRIPT = str(Path(__file__).with_name("service.py").resolve())
HEADER = "X-Amadeus-Session"
LOOPBACK = "127.0.0.1"


class Child:
    def __init__(self, test, *extra, port=0, no_site=False, offline=False):
        cmd = [sys.executable, "-B", "-X", "utf8", "-u"]
        if no_site:
            cmd += ["-I", "-S"]
        if offline:
            # Limit only this child process. No DNS, outbound Internet or host network changes.
            cmd += ["-c", """
import runpy, sys
def loopback_only(event, args):
    if event in ('socket.getaddrinfo', 'socket.gethostbyname'):
        host = args[0]
    elif event in ('socket.connect', 'socket.bind', 'socket.sendto'):
        host = args[-1][0]
    else:
        return
    if host not in ('127.0.0.1', '::1'):
        raise OSError('Test network is offline')
sys.addaudithook(loopback_only)
sys.argv = sys.argv[1:]
runpy.run_path(sys.argv[0], run_name='__main__')
"""]
        cmd += [SCRIPT, "--port", str(port), *map(str, extra)]
        self.proc = subprocess.Popen(cmd, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                     stderr=subprocess.PIPE)
        self.lines = Queue()
        self.reader = Thread(target=self._receive, daemon=True)
        self.reader.start()
        test.addCleanup(self.close)
        reply = self._next()
        self.error = reply.get("error")
        self.port = reply.get("port")
        self.memory = reply.get("memory")
        self.token = reply.get("token")
        if reply["ok"]:
            if "--review-only" in extra:
                test.assertEqual(reply, {"ok": True, "memory": "ready", "mode": "review"})
            else:
                test.assertTrue(0 < self.port <= 65535 and len(self.token) == 64)
        else:
            test.assertTrue(set(reply) == {"ok", "error"})

    def _receive(self):
        for line in self.proc.stdout:
            self.lines.put(line)
        self.lines.put(None)

    def _next(self):
        line = self.lines.get(timeout=10)
        if not line or not line.isascii():
            raise AssertionError("expected an ASCII protocol response")
        return json.loads(line)

    def close(self):
        if not self.proc.stdin.closed:
            self.proc.stdin.close()
        try:
            self.proc.wait(timeout=7)
        except subprocess.TimeoutExpired:
            self.proc.kill()
            self.proc.wait()
            raise
        finally:
            self.reader.join(timeout=2)
            self.proc.stdout.close()
            self.proc.stderr.close()

    def exited(self, test, code=0):
        test.assertEqual(self.proc.wait(timeout=7), code)
        test.assertTrue(self.lines.get(timeout=3) is None, "unexpected protocol output")
        test.assertTrue(not self.proc.stderr.read(), "unexpected diagnostic output")

    def command(self, op, **fields):
        line = op if isinstance(op, bytes) else json.dumps({"op": op, **fields}).encode()
        self.proc.stdin.write(line + b"\n")
        self.proc.stdin.flush()
        return self._next()

    def http(self, path="/health", body=None, *, auth=True, headers=()):
        c = HTTPConnection(LOOPBACK, self.port, timeout=6)
        try:
            c.putrequest("GET" if body is None else "POST", path,
                         skip_host=any(k.lower() == "host" for k, _ in headers))
            if auth:
                c.putheader(HEADER, self.token)
            for key, value in headers:
                c.putheader(key, value)
            data = None
            if body is not None:
                data = json.dumps(body, ensure_ascii=False).encode()
                c.putheader("Content-Type", "application/json")
                c.putheader("Content-Length", str(len(data)))
            c.endheaders(data)
            response = c.getresponse()
            if "Access-Control-Allow-Origin" in response.headers:
                raise AssertionError("unexpected CORS grant")
            return response.status, json.loads(response.read())
        finally:
            c.close()

    def chat(self, text):
        return self.http("/v1/chat", {"text": text, "session_id": "synthetic"})


class ServiceHostTests(unittest.TestCase):
    @unittest.skipUnless(sys.platform == "win32", "Windows DPAPI fixture")
    def test_disposable_native_history_uses_only_fixture_files(self):
        fixture = Path(__file__).with_name("verify-private-child.py").resolve()
        with patch.object(sys.modules[__name__], "SCRIPT", str(fixture)):
            child = Child(self, "--private-ai", offline=True)
            initial = child.command("chat.list", session=child.token)
            self.assertTrue(initial["ok"])
            self.assertTrue(initial["chat"]["stored"])
            self.assertEqual(initial["chat"]["turns"], [])
            sid = initial["chat"]["thread_id"]
            status, turn = child.http("/v1/turn", {"session_id":"native", "thread_id":sid, "text":"你好"})
            self.assertEqual((status, turn["history"]), (200,"saved"))
            self.assertEqual(child.command("chat.list", session=child.token)["chat"]["threads"][0]["count"], 1)
            self.assertEqual(child.command("chat.list", session="wrong")["error"], "forbidden")
            child.command("stop")
            child.exited(self)
            fresh = Child(self, "--private-ai", offline=True)
            self.assertFalse(fresh.command("chat.list", session=fresh.token)["chat"]["threads"])
            fresh.command("stop")
            fresh.exited(self)

    def test_loopback_chat_with_external_network_denied(self):
        child = Child(self, offline=True)
        for prompt, action in [("请挥手", "wave"), ("请举手", "raise_hand"), ("请点头", "nod")]:
            status, reply = child.chat(prompt)
            self.assertEqual(status, 200)
            self.assertEqual(reply["action"], action)
        self.assertTrue(child.command("stop")["ok"])
        child.exited(self)

    def memory_child(self, delay=0):
        folder = self.enterContext(tempfile.TemporaryDirectory())
        self.path = Path(folder) / "合成 样本.sqlite3"
        child = Child(self, "--memory-db", self.path, "--test-delay-ms", delay)
        self.assertEqual(child.memory, "ready")
        return child

    def test_http_is_private_even_health_and_unknown_paths(self):
        c = Child(self)
        self.assertEqual(c.memory, "off")
        self.assertEqual(c.http(), (200, {"status": "ok", "memory": "off",
                                         "provider": "mock", "clips": "off"}))
        for path in ("/health", "/v1/chat", "/v1/cancel", "/unknown"):
            self.assertEqual(c.http(path, auth=False)[0], 403)
        self.assertEqual(c.http(auth=False, headers=[(HEADER, "invalid")])[0], 403)
        for pair in ((HEADER, c.token), ("Host", "other.invalid"), ("Origin", "null"),
                     ("Sec-Fetch-Site", "cross-site")):
            self.assertEqual(c.http(headers=[pair])[0], 403)
        self.assertEqual(c.http("/unknown")[0], 404)
        self.assertEqual(c.http("/v1/chat", {})[0], 400)
        self.assertEqual(c.chat("请举手")[1]["action"], "raise_hand")
        self.assertEqual(c.command("list"), {"ok": False, "error": "memory_off"})
        self.assertEqual(c.command("stop"), {"ok": True})
        c.exited(self)

    def test_busy_port_does_not_fall_back_or_create_memory(self):
        folder = self.enterContext(tempfile.TemporaryDirectory())
        path = Path(folder) / "unused.db"
        first = Child(self)
        second = Child(self, "--memory-db", path, port=first.port)
        self.assertEqual(second.error, "port_busy")
        second.exited(self, 1)
        self.assertFalse(path.exists())
        self.assertTrue(first.command(b"stop")["ok"])
        first.exited(self)
        third = Child(self, port=first.port)
        self.assertEqual(third.port, first.port)
        self.assertTrue(first.token != third.token)
        self.assertEqual(third.http(auth=False, headers=[(HEADER, first.token)])[0], 403)

    def test_invalid_start_and_unavailable_database(self):
        for option, value, error in (("--test-delay-ms", -1, "startup"),
                                     ("--provider", "mock", "startup"),
                                     ("--memory-db", ":memory:", "memory_unavailable")):
            child = Child(self, option, value)
            self.assertEqual(child.error, error)
            child.exited(self, 1)
        folder = self.enterContext(tempfile.TemporaryDirectory())
        invalid = Path(folder) / "invalid.db"
        invalid.write_bytes(b"synthetic data")
        child = Child(self, "--memory-db", invalid)
        self.assertEqual(child.error, "memory_unavailable")
        child.exited(self, 1)
        self.assertEqual(invalid.read_bytes(), b"synthetic data")
        missing = Child(self, no_site=True)
        self.assertEqual(missing.error, "dependency")
        missing.exited(self, 1)

    def test_strict_pipe_protocol(self):
        c = self.memory_child()
        for line in (b"!", b"[]", b"{}", b'{"op":"clear","op":"clear"}',
                     b'{"op":"stop","extra":1}', b'{"op":"delete","kind":"event","id":true}',
                     b'{"op":"delete","kind":"memory","id":-1}', b'{"op":"delete","kind":"bad","id":1}'):
            self.assertEqual(c.command(line), {"ok": False, "error": "invalid_request"})
        self.assertEqual(c.command("delete", kind="event", id=1)["error"], "not_found")
        self.assertEqual(c.command(b'\xef\xbb\xbf{"op":"list"}'), {"ok": True, "items": []})

    def test_review_source_correction_withdraw_and_delete(self):
        c = self.memory_child()
        original, corrected = "桂花乌龙茶", "柠檬红茶🍋"
        spoken = "偏好[合成饮品]：" + original
        self.assertEqual(c.chat(spoken)[0], 200)
        page = c.command("review", view="current", query="合成饮品", offset=0)
        self.assertEqual(len(page["items"]), 1)
        self.assertFalse(page["more"])
        mid = page["items"][0]["id"]

        def read(key):
            d = c.command("inspect", kind="memory", id=key)["detail"]
            self.assertEqual(d["scope"], "local_only")
            self.assertNotIn("session_hash", str(d))
            return d

        old = read(mid)
        self.assertEqual(old["confidence"], "declared")
        self.assertEqual(old["sources"][0]["text"], spoken)
        self.assertEqual(old["evidence_count"], 1)
        self.assertTrue(c.command("confirm", kind="memory", id=mid)["ok"])
        self.assertEqual(read(mid)["confidence"], "confirmed")
        # Match the desktop's raw UTF-8 anonymous pipe, independent of the console code page.
        request = {"op": "revise", "kind": "memory", "id": mid, "text": corrected}
        revised = c.command(json.dumps(request, ensure_ascii=False).encode("utf-8"))["id"]
        self.assertEqual(read(mid)["status"], "superseded")
        self.assertEqual(read(revised)["sources"][0]["text"], corrected)
        self.assertEqual(c.command("confirm", kind="memory", id=mid)["error"], "review_declined")
        self.assertIn(corrected, c.chat("还记得我合成饮品的偏好吗？")[1]["text"])
        restored = c.command("undo_correction", kind="memory", id=revised)["id"]
        self.assertEqual(read(restored)["text"], original)
        self.assertEqual(read(restored)["supersedes_id"], revised)
        self.assertTrue(c.command("withdraw", kind="memory", id=restored)["ok"])
        self.assertEqual(read(restored)["status"], "withdrawn")
        for view, expected in (("current", 0), ("history", 3)):
            rows = c.command("review", view=view, query="合成饮品", offset=0)["items"]
            self.assertEqual(len(rows), expected)
        self.assertNotIn(original, c.chat("还记得我合成饮品的偏好吗？")[1]["text"])
        self.assertTrue(c.command("delete", kind="memory", id=restored)["ok"])
        self.assertEqual(c.command("inspect", kind="memory", id=mid)["error"], "review_declined")
        self.assertFalse(any("来源" in row["label"] for row in c.command("list")["items"]))

    def test_review_only_has_no_listener_and_requires_existing_profile(self):
        c = self.memory_child()
        self.assertEqual(c.chat("我喜欢手绘星图")[0], 200)
        self.assertTrue(c.command("stop")["ok"])
        c.exited(self)
        viewer = Child(self, "--review-only", "--memory-db", self.path, offline=True)
        self.assertIsNone(viewer.port)
        self.assertIsNone(viewer.token)
        row, = viewer.command("review", view="current", offset=0, query="星图")["items"]
        self.assertTrue(viewer.command("confirm", kind="memory", id=row["id"])["ok"])
        self.assertTrue(viewer.command("stop")["ok"])
        viewer.exited(self)
        next_viewer = Child(self, "--review-only", "--memory-db", self.path)
        detail = next_viewer.command("inspect", kind="memory", id=row["id"])["detail"]
        self.assertEqual(detail["confidence"], "confirmed")
        self.assertEqual(detail["scope"], "local_only")
        self.assertTrue(next_viewer.command("clear")["ok"])
        self.assertEqual(next_viewer.command("list")["items"], [])
        missing = self.path.with_name("missing.sqlite3")
        refused = Child(self, "--review-only", "--memory-db", missing)
        self.assertEqual(refused.error, "memory_unavailable")
        refused.exited(self, 1)
        self.assertFalse(missing.exists())
        missing.write_bytes(b"not a profile")
        other = Child(self, "--review-only", "--memory-db", missing)
        self.assertEqual(other.error, "memory_unavailable")
        other.exited(self, 1)
        self.assertEqual(missing.read_bytes(), b"not a profile")

    def test_review_rejects_http_invalid_commands_and_cloud_grants(self):
        off = Child(self)
        self.assertEqual(off.command("inspect", kind="memory", id=1)["error"], "memory_off")
        c = self.memory_child()
        self.assertEqual(c.chat("我喜欢乌龙茶")[0], 200)
        request = {"kind": "memory", "id": 1}
        for op in ("inspect", "confirm", "revise", "undo_correction", "withdraw", "set_cloud_eligible"):
            self.assertEqual(c.http("/v1/" + op, request)[0], 404)
            self.assertEqual(c.http("/v1/chat", {"op": op, **request})[0], 400)
        for op, fields in [
            ("set_cloud_eligible", {**request, "allowed": True}), ("confirm", {**request, "cloud": True}),
            ("confirm", {"kind": "event", "id": 1}), ("withdraw", {**request, "id": True}),
            ("inspect", {**request, "id": 2**63}), ("revise", {**request, "text": " "}),
            ("revise", {**request, "text": "字" * 481}), ("revise", {**request, "text": "\ud800"}),
            ("review", {"view": "all", "query": "", "offset": -1}),
            ("review", {"view": "all", "query": "", "offset": False}),
            ("review", {"view": "unknown", "query": "", "offset": 0}),
        ]:
            self.assertEqual(c.command(op, **fields), {"ok": False, "error": "invalid_request"})
        self.assertEqual(c.command("revise", **request, text="请勿记录此句")["error"], "review_declined")
        self.assertEqual(c.command("undo_correction", **request)["error"], "review_declined")
        result = c.command("inspect", **request)["detail"]
        self.assertEqual((result["text"], result["scope"], result["confidence"]),
                         ("我喜欢乌龙茶", "local_only", "declared"))

    def test_review_paging_and_event_filter(self):
        c = self.memory_child()
        for n in range(26):
            self.assertEqual(c.chat("合成对话第%d次" % n)[0], 200)
        page = c.command("review", view="events", query="", offset=0)
        tail = c.command("review", view="events", query="", offset=50)
        self.assertTrue(page["more"])
        self.assertFalse(tail["more"])
        self.assertEqual(len({i["id"] for i in page["items"] + tail["items"]}), 52)
        self.assertEqual(len(c.command("review", view="all", query="合成对话", offset=0)["items"]), 26)

    def test_reject_non_pipe_stdout(self):
        finished = subprocess.run([sys.executable, "-B", "-X", "utf8", "-u", SCRIPT, "--port", "0"],
                                  input=b"stop\n", stdout=subprocess.DEVNULL,
                                  stderr=subprocess.PIPE, timeout=8)
        self.assertEqual(finished.returncode, 2)
        self.assertTrue(not finished.stderr)

    def test_large_list_is_one_complete_line(self):
        c = self.memory_child()
        texts = {"积木" * 950 + str(n) for n in range(8)}
        for text in texts:
            self.assertEqual(c.chat(text)[0], 200)
        rows = c.command("list")["items"]
        self.assertEqual(len(rows), 16)
        self.assertTrue(texts.issubset(r["text"] for r in rows))
        self.assertTrue(c.command("clear")["ok"])
        self.assertEqual(c.command("list")["items"], [])

    def test_versions_evidence_correction_and_clear(self):
        c = self.memory_child()
        for text in ("2025-04-02学习3h", "更正2025-04-02学习3h为4h"):
            self.assertEqual(c.chat(text)[0], 200)
        rows = c.command("list")["items"]
        self.assertEqual(len(rows), 6)
        self.assertTrue(all(set(row) == {"kind", "id", "text", "label"} for row in rows))
        old = next(row for row in rows if "已更正" in row["label"])
        self.assertIn("3 小时", old["text"])
        self.assertTrue(any("更正后" in r["label"] and "4 小时" in r["text"] for r in rows))
        self.assertIn("4 小时", c.chat("还记得2025-04-02学习多久吗？")[1]["text"])
        source = next(row for row in rows if "来源" in row["label"])
        self.assertEqual(c.command("delete", kind="event", id=source["id"])["error"], "linked_event")
        self.assertTrue(c.command("delete", kind="memory", id=old["id"])["ok"])
        remaining = c.command("list")["items"]
        self.assertEqual(len(remaining), 4)
        self.assertTrue(all(r["kind"] == "event" and "来源" not in r["label"] for r in remaining))
        self.assertTrue(c.command("delete", kind="event", id=remaining[0]["id"])["ok"])
        self.assertEqual(len(c.command("list")["items"]), 3)
        self.assertTrue(c.command("clear")["ok"])
        self.assertEqual(c.command("list")["items"], [])

    def test_exception_overrides_rule_and_privacy_suppresses_echo(self):
        c = self.memory_child()
        for text in ("规则[提醒]:每天提醒学习", "例外[提醒]:今天不要打扰"):
            self.assertEqual(c.chat(text)[0], 200)
        self.assertIn("不要打扰", c.chat("还记得今天的提醒吗？")[1]["text"])
        before = c.command("list")
        self.assertTrue(any("例外" in r["label"] for r in before["items"]))
        self.assertEqual(c.chat("请不要记录这句话")[0], 200)
        self.assertEqual(c.command("list"), before)

    def test_eof_flushes_memory_and_releases_listener(self):
        c = self.memory_child()
        self.assertEqual(c.chat("我喜欢蓝色积木")[0], 200)
        c.proc.stdin.close()
        c.exited(self)
        with self.assertRaises(OSError):
            socket.create_connection((LOOPBACK, c.port), timeout=0.5).close()
        restarted = Child(self, "--memory-db", self.path, "--test-delay-ms", 0)
        self.assertEqual(len(restarted.command("list")["items"]), 3)
        self.assertIn("蓝色积木", restarted.chat("还记得我喜欢哪种积木吗？")[1]["text"])
        self.assertTrue(restarted.command("clear")["ok"])
        self.assertTrue(restarted.command("stop")["ok"])
        restarted.exited(self)
        self.path.unlink()

    def pending_turn(self, child, pool):
        task = pool.submit(child.chat, "我喜欢蓝色积木")
        until = time.monotonic() + 3
        while time.monotonic() < until:
            result = child.command("delete", kind="event", id=1)
            if result.get("error") == "busy":
                return task
            time.sleep(.02)
        self.fail("chat did not enter the generation phase")

    def test_http_cancel_does_not_commit(self):
        c = self.memory_child(5000)
        with ThreadPoolExecutor() as pool:
            task = self.pending_turn(c, pool)
            self.assertEqual(c.command("clear")["error"], "busy")
            for op in ("confirm", "withdraw", "undo_correction"):
                self.assertEqual(c.command(op, kind="memory", id=1)["error"], "busy")
            self.assertEqual(c.command("revise", kind="memory", id=1, text="新版本")["error"], "busy")
            cancel = c.http("/v1/cancel", {"session_id": "synthetic"})
            self.assertEqual(cancel, (200, {"cancelled": True}))
            self.assertEqual(task.result(timeout=3), (409, {"error": "cancelled"}))
            self.assertEqual(c.command("list")["items"], [])

    def test_stop_interrupts_pending_turn_and_drains(self):
        c = self.memory_child(15000)
        with ThreadPoolExecutor() as pool:
            task = self.pending_turn(c, pool)
            self.assertTrue(c.command("stop")["ok"])
            c.exited(self)
            try:
                self.assertEqual(task.result(timeout=3)[0], 409)
            except (ConnectionResetError, RemoteDisconnected):
                pass
        restarted = Child(self, "--memory-db", self.path)
        self.assertEqual(restarted.command("list")["items"], [])


if __name__ == "__main__":
    unittest.main()
