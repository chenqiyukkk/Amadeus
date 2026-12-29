"""Offline-first desktop child. Only the private pipes can configure a provider."""

import argparse
import asyncio
from datetime import datetime
import json
import logging
import os
from pathlib import Path
import secrets
import socket
import stat
import sys


def failure(code):
    return {"ok": False, "error": code}


def send(message):
    # Binary writes keep the protocol independent of the Windows code page.
    raw = json.dumps(message, ensure_ascii=True, separators=(",", ":")).encode("ascii")
    pending = memoryview(raw + b"\n")
    while pending:
        written = sys.stdout.buffer.write(pending)
        if not written:
            raise BrokenPipeError
        pending = pending[written:]
    sys.stdout.buffer.flush()


class Arguments(argparse.ArgumentParser):
    def error(self, message):
        raise ValueError("arguments")


def options(default_port):
    parser = Arguments(add_help=False, allow_abbrev=False)
    parser.add_argument("--port", type=int, default=default_port)
    parser.add_argument("--memory-db")
    parser.add_argument("--test-delay-ms", type=int, default=300)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--review-only", action="store_true")
    mode.add_argument("--simulate-online", action="store_true")
    mode.add_argument("--private-ai", action="store_true")
    args = parser.parse_args()
    if args.simulate_online and (args.memory_db or args.port != 0):
        raise ValueError("simulation requires an ephemeral test service")
    if not 0 <= args.port <= 65535 or not 0 <= args.test_delay_ms <= 15000:
        raise ValueError("arguments")
    return args


def local_database(path):
    if not path.strip() or path.lower().startswith(("\\\\", "//", "file:", ":memory:")):
        return False
    if os.name == "nt":
        import ctypes
        drive = Path(path).absolute().anchor
        # Exclude mapped network drives as well as UNC paths.
        return ctypes.windll.kernel32.GetDriveTypeW(drive) in (2, 3, 6)
    return True


def existing_profile(value):
    """Never create a fresh database just to inspect a disabled profile."""
    if not value or not local_database(value):
        return False
    path = Path(value).absolute()
    try:
        for part in (*reversed(path.parents), path):
            info = part.lstat()
            if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
                return False
        if not stat.S_ISREG(info.st_mode):
            return False
        with path.open("rb") as stream:
            header = stream.read(72)
        return header.startswith(b"SQLite format 3\0") and header[68:72] == b"AMEM"
    except (OSError, ValueError):
        return False


def memory_label(row):
    labels = {"study": "学习", "preference": "偏好", "fact": "事实", "task": "任务",
              "plan": "计划", "hypothesis": "模型推测", "rule": "规则", "exception": "例外"}
    date = datetime.fromisoformat(row["valid_from"]).strftime("%Y年%m月%d日")
    label = f'{date} · {labels.get(row["kind"], "记忆")} #{row["id"]}'
    if row.get("topic"):
        label += " · " + row["topic"]
    if row.get("withdrawn_at"):
        label += " · 已撤回"
    elif row["superseded_at"]:
        label += " · 已更正"
    elif row["supersedes_id"] is not None:
        label += " · 更正后"
    return label


def items(snapshot):
    links = {e["event_id"]: e["memory_id"] for e in snapshot["evidence"]}
    rows = []

    def append(kind, row, label):
        rows.append((row["recorded_at"], {"kind": kind, "id": row["id"],
                     "text": row.get("text", "（内容已隐去）"), "label": label}))

    for row in snapshot["memories"]:
        append("memory", row, memory_label(row))
    for row in snapshot["events"]:
        date = datetime.fromisoformat(row["occurred_at"]).strftime("%Y年%m月%d日 %H:%M")
        label = date + (" · 用户原话" if row["role"] == "user" else " · 助手回复")
        if row["id"] in links:
            label += f' · 记忆 #{links[row["id"]]} 的来源'
        append("event", row, label)
    return [item for _, item in sorted(rows, key=lambda pair: pair[0], reverse=True)]


PAGE = 50
EDITS = ("confirm", "revise", "undo_correction", "withdraw")


def review_page(store, command):
    query, offset, view = command["query"].strip(), command["offset"], command["view"]
    if view in ("current", "history"):
        records = store.list_memories(query, include_history=view == "history", offset=offset, limit=PAGE + 1)
        rows = [{"kind": "memory", "id": r["id"], "text": r["text"], "label": memory_label(r)}
                for r in records]
    else:
        # The export also contains unlinked dialogue, absent from list_memories.
        rows = [r for r in items(store.export_data(include_text=True))
                if (view == "all" or r["kind"] == "event") and
                query.casefold() in (r["label"] + " " + r["text"]).casefold()]
        rows.sort(key=lambda r: r["kind"] != "memory")
        rows = rows[offset:offset + PAGE + 1]
    return {"ok": True, "items": rows[:PAGE], "more": len(rows) > PAGE}


def review_detail(store, record):
    row = store.inspect_memory(record)
    fields = ("id", "text", "status", "origin", "confidence", "scope", "valid_from",
              "valid_until", "recorded_at", "evidence_count", "supersedes_id")
    detail = {key: row[key] for key in fields}
    detail["sources"] = [{key: source[key] for key in ("id", "role", "text", "occurred_at", "linked_at")}
                         for source in row["sources"]]
    return {"ok": True, "detail": detail}


def access_memory(bridge, command):
    # This runs on Memory's only worker, after any record() queued at chat
    # commit. Recheck status here in case the preceding write failed.
    if bridge.status != "ready":
        return failure("memory_unavailable")
    if command["op"] == "status":
        # Queued behind record() so a failed write cannot leave the UI showing "on".
        return {"ok": True}
    store = bridge._store
    op = command["op"]
    if op == "list":
        return {"ok": True, "items": items(store.export_data(include_text=True))}
    if op == "review":
        return review_page(store, command)
    if op == "inspect" or op in EDITS:
        record = command["id"]
        try:
            if op == "inspect":
                return review_detail(store, record)
            if op == "confirm":
                store.confirm(record)
            elif op == "revise":
                record = store.revise(record, command["text"].strip())
            elif op == "undo_correction":
                record = store.undo_correction(record)
            elif op == "withdraw":
                store.withdraw(record)
            return {"ok": True, "id": record}
        except ValueError:
            return failure("review_declined")
    if op == "clear":
        store.clear()
    elif op == "delete":
        if command["kind"] == "memory":
            removed = store.delete(command["id"])
        else:
            try:
                removed = store.delete_event(command["id"])
            except ValueError:
                return failure("linked_event")
        if not removed:
            return failure("not_found")
    else:
        return failure("invalid_request")
    return {"ok": True}


def parse_command(raw, unique_fields):
    try:
        line = raw.decode("utf-8-sig").strip()
        if line == "stop":
            return {"op": "stop"}
        value = json.loads(line, object_pairs_hook=unique_fields)
        if not isinstance(value, dict):
            return None
        if value.keys() == {"op"} and value["op"] in ("stop", "list", "clear", "status"):
            return value
        op = value.get("op")
        if (op == "review" and value.keys() == {"op", "view", "query", "offset"}
                and value["view"] in ("all", "current", "history", "events")
                and type(value["offset"]) is int and 0 <= value["offset"] < 2**31
                and isinstance(value["query"], str) and len(value["query"]) <= 256
                and "\0" not in value["query"]):
            value["query"].encode("utf-8")
            return value
        if type(value.get("id")) is not int or not 0 < value["id"] < 2**63:
            return None
        if value.keys() == {"op", "kind", "id"}:
            if op == "delete" and value["kind"] in ("memory", "event"):
                return value
            if value["kind"] == "memory" and op in ("inspect", "confirm", "undo_correction", "withdraw"):
                return value
        if (op == "revise" and value.keys() == {"op", "kind", "id", "text"}
                and value["kind"] == "memory" and isinstance(value["text"], str)
                and value["text"].strip() and len(value["text"]) <= 480 and "\0" not in value["text"]):
            value["text"].encode("utf-8")
            return value
    except (ValueError, RecursionError):
        pass
    return None


def read_frame():
    # Same wire limit as PrivateAI. Drain an oversized line in bounded chunks
    # so its tail cannot be interpreted as a separate command.
    stream = sys.stdin.buffer
    raw = stream.readline(8193)
    if len(raw) <= 8192:
        return raw
    while raw and not raw.endswith(b"\n"):
        raw = stream.readline(8193)
    return b"\n"


async def commands(bridge, unique_fields, service=None, controls=None):
    while raw := await asyncio.to_thread(read_frame):
        command = parse_command(raw, unique_fields)
        if command is None:
            # Only the explicitly selected desktop adapter receives AI frames.
            # Its own strict parser verifies the session ticket and approvals.
            result = await controls.handle(raw) if controls is not None else None
            if result is None:
                result = failure("invalid_request")
        elif command["op"] == "stop":
            return True
        elif bridge.status == "off":
            result = failure("memory_off")
        elif (service is not None and command["op"] in ("delete", "clear", *EDITS)
              and (service.active or service.reading)):
            # A generation that recalled data before the deletion must not
            # commit an echo of it after deletion.
            result = failure("busy")
        else:
            try:
                result = await asyncio.get_running_loop().run_in_executor(
                    bridge._worker, access_memory, bridge, command)
            except Exception:
                result = failure("memory_unavailable")
        del raw
        await asyncio.to_thread(send, result)
    return False


def desktop_app(server, web, args, token, **kwargs):
    if args.private_ai:
        # This is the only path that may open the user's protected profile.
        # No long-term facts or legacy model-generated topics are shared.
        # The authenticated chat.* pipe separately selects the current thread.
        from conversation.private_ai import create_private_app
        app, controls = create_private_app(token, send_memory=False, continuity=False, **kwargs)
        service = app[server.SERVICE]

        @web.middleware
        async def fail_offline(request, handler):
            try:
                return await handler(request)
            finally:
                # Rejected credentials and network failures already disarm in
                # the adapter. Also require fresh consent after a timeout or a
                # malformed provider response, without retrying the message.
                adapter = service.brain
                if adapter.name != "mock" and adapter.last_error in ("timeout", "provider_error"):
                    adapter.disarm(adapter.last_error)
                    service.stop_all()

        app.middlewares.append(fail_offline)
        return app, controls

    class DelayedMock(server.MockBrain):
        async def reply(self, text, memories):
            await asyncio.sleep(args.test_delay_ms / 1000)
            return await super().reply(text, memories)

    class Simulated(DelayedMock):
        # Test-only loopback fixture. No upstream client, key, files, or model.
        name = "simulated"

        async def reply(self, text, memories):
            from conversation.brain import Reply
            await asyncio.sleep(0.9)
            if text == "测试服务失败":
                raise RuntimeError("simulation")
            return Reply("这是模拟在线回复，消息没有离开本机。", "hands_on_hips", "neutral",
                         source="simulated", speech_ja="これはテスト用の返事よ。",
                         playback_allowed=False)

    @web.middleware
    async def authenticate(request, handler):
        values = request.headers.getall("X-Amadeus-Session", [])
        if len(values) != 1 or not values[0].isascii() or not secrets.compare_digest(values[0], token):
            return server.error("forbidden", 403)
        return await handler(request)

    app = server.create_app(Simulated() if args.simulate_online else DelayedMock(), **kwargs)
    app.middlewares.insert(0, authenticate)
    return app, None


async def run(server, web, args):
    if args.review_only:
        if not existing_profile(args.memory_db):
            send(failure("memory_unavailable"))
            return 1
        from conversation.memory_bridge import Memory
        bridge = Memory(args.memory_db)
        try:
            if bridge.status != "ready":
                send(failure("memory_unavailable"))
                return 1
            send({"ok": True, "memory": "ready", "mode": "review"})
            acknowledge = await commands(bridge, server.unique_fields)
        finally:
            bridge.close()
        if acknowledge:
            send({"ok": True})
        return 0

    token = secrets.token_hex(32)
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
        if hasattr(socket, "SO_EXCLUSIVEADDRUSE"):
            sock.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
        try:
            sock.bind(("127.0.0.1", args.port))
        except OSError:
            send(failure("port_busy"))
            return 1

        kwargs = {}
        if args.memory_db is not None:
            if not local_database(args.memory_db):
                send(failure("memory_unavailable"))
                return 1
            kwargs["memory_db"] = args.memory_db
        app, controls = desktop_app(server, web, args, token, **kwargs)
        runner = web.AppRunner(app, access_log=None, handler_cancellation=True, shutdown_timeout=2)
        try:
            await runner.setup()
            service = app[server.SERVICE]
            memory = service.memory.status
            if memory != ("ready" if args.memory_db is not None else "off"):
                send(failure("memory_unavailable"))
                return 1
            await web.SockSite(runner, sock).start()
            send({"ok": True, "port": sock.getsockname()[1], "token": token, "memory": memory})
            acknowledge = await commands(service.memory, server.unique_fields, service, controls)
        finally:
            # The upstream shutdown hook cancels generation. Its cleanup hook
            # drains the worker and closes SQLite on its owning thread.
            await runner.cleanup()
    if acknowledge:
        send({"ok": True})
    return 0


def main():
    # Refuse interactive consoles and file redirection. The token and memory
    # snapshot are only returned on a pipe owned by the desktop.
    if not all(stat.S_ISFIFO(os.fstat(fd).st_mode) for fd in (0, 1)):
        return 2
    logging.disable(logging.CRITICAL)
    if sys.version_info < (3, 11):
        send(failure("dependency"))
        return 1
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
    try:
        from aiohttp import web
        from conversation import server
    except ImportError:
        send(failure("dependency"))
        return 1
    try:
        return asyncio.run(run(server, web, options(server.PORT)))
    except (BrokenPipeError, ConnectionResetError, KeyboardInterrupt):
        return 1
    except Exception:
        send(failure("startup"))
        return 1


if __name__ == "__main__":
    sys.exit(main())
