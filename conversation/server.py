"""Amadeus loopback chat service. Run with python conversation/server.py."""

import argparse
import asyncio
import json
import logging
import re
import secrets
import socket
import sys
import time

from aiohttp import web

if __package__:
    from .brain import CLOUD_PROVIDERS, LANGUAGES, MockBrain, OpenAIBrain, fixed_reply
    from .fixed_lines import SPEECH_LANGUAGES
    from .budget import MODELS
    from .chat_history import CONTEXT_CHARS, CONTEXT_PAIRS, ID as THREAD_ID, local_notice, protected
    from .clips import Player, load_catalog
    from .memory_bridge import Memory
    from .proposals import ProposalBook
    from .streaming import unique_fields
else:
    from brain import CLOUD_PROVIDERS, LANGUAGES, MockBrain, OpenAIBrain, fixed_reply
    from fixed_lines import SPEECH_LANGUAGES
    from budget import MODELS
    from chat_history import CONTEXT_CHARS, CONTEXT_PAIRS, ID as THREAD_ID, local_notice, protected
    from clips import Player, load_catalog
    from memory_bridge import Memory
    from proposals import ProposalBook
    from streaming import unique_fields


HOST = "127.0.0.1"
PORT = 18765
MAX_TURNS = 16
TOPIC_TTL = 600
MAX_TOPICS = 32
_SPEECH_FOLLOWUP = re.compile(r"(?:那就?|然后)?你?(?:给我)?(?:试一?下|试一?试|(?:说|讲)一?句(?:试试|听听)?)[吧呀啊]?")


def respond(data, status=200):
    return web.json_response(data, status=status, headers={"Cache-Control": "no-store"})


def error(code, status):
    return respond({"error": code}, status)


@web.middleware
async def local_requests(request, handler):
    # No cross-site browser access and no arbitrary Host (DNS rebinding).
    port = request.transport.get_extra_info("sockname")[1]
    hosts = {f"{HOST}:{port}", f"localhost:{port}"}
    if port == 80:
        hosts.update((HOST, "localhost"))
    if (len(request.headers.getall("Host", [])) != 1 or request.host not in hosts
            or any(origin != f"http://{request.host}" for origin in request.headers.getall("Origin", []))
            or request.headers.get("Sec-Fetch-Site") == "cross-site"):
        return error("forbidden", 403)
    if "Content-Encoding" in request.headers:
        return error("unsupported_encoding", 415)
    try:
        return await handler(request)
    except web.HTTPException as exc:
        return error({404: "not_found", 405: "method_not_allowed", 408: "request_timeout", 409: "stale_request",
                      413: "too_large", 415: "unsupported_type", 429: "busy"}.get(exc.status, "bad_request"), exc.status)
    except Exception:
        return error("server_error", 500)


async def read_fields(request, fields, *, extended=False, threaded=False):
    if request.content_type != "application/json":
        raise web.HTTPUnsupportedMediaType()
    try:
        async with asyncio.timeout(5):
            raw = await request.read()
        value = json.loads(raw.decode("utf-8"), object_pairs_hook=unique_fields)
        if not isinstance(value, dict):
            raise ValueError
        if extended and "speech_language" in value:
            if value["speech_language"] not in SPEECH_LANGUAGES:
                raise ValueError
            fields["speech_language"] = 5
        # A pointer to an immediate desktop trial may select one fixed greeting
        # only. It cannot supply audio, free text, a cache id or an action.
        if request.path == "/v1/turn" and "speech_trial" in value:
            text = value.get("text")
            if (value["speech_trial"] != "followup" or "speech_language" not in fields
                    or type(text) is not str or len(text) > 32
                    or not _SPEECH_FOLLOWUP.fullmatch(re.sub(r"\s+", "", text).rstrip("！!。？?~～."))):
                raise ValueError
            fields["speech_trial"] = 8
        if threaded and "thread_id" in value:
            if type(value["thread_id"]) is not str or not THREAD_ID.fullmatch(value["thread_id"]):
                raise ValueError
            fields["thread_id"] = 32
        if request.path == "/v1/cancel" and value.keys() == fields.keys() | {"turn_id"}:
            if type(value["turn_id"]) is not str or not re.fullmatch("[0-9a-f]{32}", value["turn_id"]):
                raise ValueError
        elif extended and value.keys() == fields.keys() | {"request_id", "expires_at_ms"}:
            if (type(value["expires_at_ms"]) is not int or type(value["request_id"]) is not str
                    or not re.fullmatch(r"[a-zA-Z0-9_-]{1,64}", value["request_id"])):
                raise ValueError
        elif value.keys() != fields.keys():
            raise ValueError
        for name, limit in fields.items():
            item = value[name]
            if not isinstance(item, str) or not item.strip() or len(item) > limit or "\x00" in item:
                raise ValueError
            item.encode("utf-8")
        return value
    except TimeoutError:
        raise web.HTTPRequestTimeout() from None
    except (ValueError, RecursionError):
        raise web.HTTPBadRequest() from None


class Captions:
    def __init__(self, active, session, deadline, turn_id):
        self.response = web.StreamResponse(headers={
            "Content-Type": "text/event-stream; charset=utf-8", "Cache-Control": "no-store"})
        self.active, self.session, self.deadline = active, session, deadline
        self.turn_id = turn_id
        self.shown = ""

    async def send(self, kind, data):
        payload = json.dumps(data, ensure_ascii=False, separators=(",", ":"))
        await self.response.write(f"event: {kind}\ndata: {payload}\n\n".encode("utf-8"))
        return self.response

    async def emit(self, delta):
        if asyncio.get_running_loop().time() >= self.deadline:
            raise TimeoutError
        task = asyncio.current_task()
        if self.active.get(self.session) is not task or task.cancelling():
            raise asyncio.CancelledError
        await self.send("caption", {"delta": delta, "turn_id": self.turn_id, "preview": True})
        self.shown += delta

    async def finish_text(self, text):
        if not text.startswith(self.shown):
            raise ValueError("inconsistent caption")
        tail = text[len(self.shown):]
        for start in range(0, len(tail), 8):
            await self.emit(tail[start:start + 8])
            if start + 8 < len(tail):
                await asyncio.sleep(0.025)  # Pace local/mock captions, with time to interrupt.


class Conversation:
    def __init__(self, brain, memory, timeout, send_memory, player, speech_language="ja-JP", continuity=False):
        if speech_language not in SPEECH_LANGUAGES:
            raise ValueError("invalid speech language")
        self.speech_language = speech_language
        self.activity = "active"
        self.on_activity_change = None
        self.reply_speech = None  # Installed only by the authenticated desktop child.
        self.history = None       # Opened separately, only by a native chat.* pipe command.
        self.brain = brain
        self.memory = memory
        self.player = player
        self.timeout = timeout
        self.send_memory = send_memory
        self.continuity = continuity is True
        self._topics = {}
        self.active = {}
        self.turn_ids = {}
        self.proposals = ProposalBook()
        self.recent = {}
        self.sequence = self.barrier = self.reading = 0
        self.chat_started = False
        self.newer = {}

    async def health(self, request):
        return respond({"status": "ok", "provider": self.brain.name, "memory": self.memory.status,
                        "clips": "ready" if self.player else "off"})

    def host_status(self):
        """No user data, keys, guesses about account credit or network probes."""
        adapter = isinstance(self.brain, OpenAIBrain)
        info = self.brain.status() if adapter else {}
        provider = self.brain.name
        reason = info.get("reason") if adapter else ("offline_only" if provider == "mock" else None)
        mode = ("paused" if self.activity != "active" else
                "simulated" if provider == "simulated" else
                "offline" if provider not in CLOUD_PROVIDERS else
                "verified" if info.get("verified") else "configured")
        history = {"mode":"topic_only" if adapter and self.continuity else "off",
                   "ttl_seconds":TOPIC_TTL if adapter and self.continuity else 0,
                   "approved_memory":bool(adapter and self.send_memory)}
        if self.history is not None:
            history.update(mode="temporary" if self.temporary else "encrypted",
                           context_pairs=CONTEXT_PAIRS, context_chars=CONTEXT_CHARS)
        return {"version": 1, "mode": mode, "provider": provider, "reason": reason,
                "model": info.get("model"), "last_error": info.get("last_error"),
                "credits_confirmed": info.get("credits_confirmed", False),
                "pending": len(self.active), "timeout_ms": int(self.timeout*1000),
                "activity": self.activity, "memory": self.memory.status,
                "history": history}

    async def status(self, request):
        return respond(self.host_status())

    def clear_history(self, session=None):
        for key in list(self._topics) if session is None else (session,):
            old = self._topics.pop(key, None)
            if old:
                old[1].cancel()

    def reset_session(self, session):
        """Native reset hook. Rotate the client session id after calling this."""
        self.interrupt(session)
        self.clear_history(session)

    def _commit_topic(self, session, reply):
        if not self.continuity:
            return
        self.clear_history(session)
        if (self.brain.name not in CLOUD_PROVIDERS or reply.source != self.brain.name or not reply.topic
                or reply.intent["kind"] != "none" or reply.fallback or not reply.playback_allowed):
            return
        if len(self._topics) >= MAX_TOPICS:
            self.clear_history(next(iter(self._topics)))
        timer = asyncio.get_running_loop().call_later(TOPIC_TTL, self.clear_history, session)
        self._topics[session] = (reply.topic, timer)

    def set_cloud(self, enabled, *, credits_confirmed=False):
        """Trusted native controller only. Never registered as an HTTP handler."""
        if not isinstance(self.brain, OpenAIBrain):
            raise ValueError("offline-only host")
        if enabled and self.activity != "active":
            raise ValueError("paused")
        self.stop_all()
        return self.brain.configure(enabled, credits_confirmed=credits_confirmed)

    def set_activity(self, mode):
        """Called by the trusted host on this event loop, never by an HTTP command."""
        if mode not in ("active", "game", "privacy"):
            raise ValueError("invalid activity")
        if mode != self.activity:
            self.stop_all()
            self.activity = mode
            if self.on_activity_change:
                self.on_activity_change(mode)
            if mode == "privacy" and isinstance(self.brain, OpenAIBrain):
                self.brain.configure(False)

    async def cost(self, request):
        if isinstance(self.brain, OpenAIBrain):
            return respond(self.brain.status())
        return respond({"provider": "mock", "spent_usd": "0", "reason": "offline_only"})

    async def generate(self, text, clip, captions, end, session=None, *, history=None):
        async with asyncio.timeout_at(end) as deadline:
            if clip:
                reply = clip.reply
            elif protected(text):
                # No database read or network for a private turn.
                reply = local_notice()
            elif history is not None and self.brain.name == "mock" and (recall := history.local_recall(text)):
                reply = recall
            else:
                cloud = self.brain.name in CLOUD_PROVIDERS
                context = []
                if (not self.temporary and not fixed_reply(text)
                        and (not cloud or self.send_memory)):
                    context = await self.memory.recall(text, cloud=cloud)
                if self.brain.name in CLOUD_PROVIDERS and not cloud:
                    raise asyncio.CancelledError  # Never promote a local recall to a cloud request.
                options = {}
                if isinstance(self.brain, OpenAIBrain):
                    if captions:
                        options["emit"] = captions.emit
                    if history is not None and cloud and not context:
                        recent = history.context(self.brain.history_scope())
                        if recent:
                            options["recent_turns"] = recent
                    # Never turn revocable retrieved facts into a reusable topic.
                    if self.continuity and cloud and not context and session:
                        options["topic"] = self._topics.get(session, ("",))[0]
                reply = await self.brain.reply(text, context, **options)
            if captions:
                await captions.finish_text(reply.text)
        if deadline.expired() or asyncio.get_running_loop().time() >= end:
            raise TimeoutError
        return reply

    def interrupt(self, session):
        self.turn_ids.pop(session, None)
        discarded = self.proposals.discard(session)
        stopped = self.player.stop(session) if self.player else False
        speech = self.reply_speech and self.reply_speech.clear(session)
        old = self.active.pop(session, None)
        if old is None:
            return bool(stopped or discarded or speech)
        old.cancel()
        return True

    @property
    def temporary(self):
        return self.history is not None and self.history.temporary

    async def receive(self, request, *, chat=False, extended=False):
        # A slow body must not cross an offline/online switch, undo a cancel,
        # or supersede a newer message which finished reading first.
        self.sequence += 1
        serial = self.sequence
        self.reading += 1
        try:
            fields = {"session_id": 128}
            if chat:
                fields["text"] = 2000
            data = await read_fields(request, fields, extended=extended,
                                     threaded=request.path == "/v1/turn" and self.history is not None)
            session = data["session_id"]
            if serial <= self.barrier or serial < self.newer.get(session, 0):
                raise web.HTTPConflict()
            if "turn_id" in data and self.turn_ids.get(session) != data["turn_id"]:
                raise web.HTTPConflict()
            if "request_id" in data:
                now = time.time_ns() // 1_000_000
                ttl = data["expires_at_ms"] - now
                self.recent = {k: v for k, v in self.recent.items() if v > now}
                key = (session, data["request_id"])
                if not 0 < ttl <= 60_000 or key in self.recent:
                    raise web.HTTPConflict()
                if len(self.recent) >= 2048:
                    raise web.HTTPTooManyRequests()
                self.recent[key] = data["expires_at_ms"]
            if self.reading > 1:
                self.newer[session] = serial
            return data
        finally:
            self.reading -= 1
            if not self.reading:
                self.newer.clear()

    async def cancel(self, request):
        data = await self.receive(request)
        return respond({"cancelled": self.interrupt(data["session_id"])})

    async def chat(self, request):
        # A startup /cancel also advances sequence but does not constitute a
        # conversation. Block a late profile restore as soon as a chat arrives,
        # including a request whose body is still being read offline.
        self.chat_started = True
        extended = request.path != "/v1/chat"
        data = await self.receive(request, chat=True, extended=extended)
        if self.activity != "active":
            return error("paused", 409)
        session, text = data["session_id"], data["text"].strip()
        history = None
        if "thread_id" in data:
            history = self.history
            if history is None or data["thread_id"] != history.thread_id:
                return error("stale_request", 409)
            if any(other != session for other in self.active):
                return error("busy", 429)
        limit = self.timeout
        if "request_id" in data:
            limit = min(limit, data["expires_at_ms"] / 1000 - time.time())
        end = asyncio.get_running_loop().time() + limit
        self.interrupt(session)
        if len(self.active) >= MAX_TURNS:
            return error("busy", 429)
        trial = "speech_trial" in data
        clip = self.player.catalog.get(text) if self.player and not trial else None
        turn_id = secrets.token_hex(16)
        if self.reply_speech:
            self.reply_speech.begin(turn_id)
        captions = (Captions(self.active, session, end, turn_id)
                    if request.path == "/v1/chat/stream" else None)

        async def run():
            if captions:
                await captions.response.prepare(request)
            if asyncio.get_running_loop().time() >= end:
                raise TimeoutError
            if trial:
                return fixed_reply("你好")
            return await self.generate(text, clip, captions, end, session, history=history)

        async def fail(code, status):
            if captions and captions.response.prepared:
                return await captions.send("error", {"error": code})
            return error(code, status)

        job = asyncio.create_task(run())
        self.active[session] = job
        self.turn_ids[session] = turn_id
        try:
            reply = await job
            if asyncio.current_task().cancelling():
                raise asyncio.CancelledError
            # A slow adapter might swallow cancellation. Only the current
            # turn can cross this point, with no await until response creation.
            if self.active.get(session) is not job:
                return await fail("cancelled", 409)
            if "expires_at_ms" in data and time.time_ns() // 1_000_000 >= data["expires_at_ms"]:
                return await fail("stale_request", 409)
            payload = reply.payload()
            if extended:
                language = data.get("speech_language", self.speech_language)
                route = ("cloud" if reply.source in CLOUD_PROVIDERS else
                         "clip" if clip else "simulated" if reply.source == "simulated" else
                         "fixed" if trial or fixed_reply(text) else "offline")
                payload.update(turn_id=turn_id, speech_ja=reply.speech_ja, speech_zh=reply.text,
                               speech_language=language, subtitles={"zh": reply.text, "ja": reply.speech_ja},
                               cache_id=reply.cache_id, playback_allowed=reply.playback_allowed
                               and reply.intent["kind"] == "none" and not (clip and language != "ja-JP"),
                               subtitle_position="bottom", emotion=reply.emotion, language="zh",
                               source=reply.source, route=route,
                               fallback=reply.fallback or ("offline_only" if route == "offline" else None),
                               proposal=self.proposals.issue(session, reply.intent))
                if reply.gesture_hint is not None:
                    payload["gesture_hint"] = reply.gesture_hint
                if self.reply_speech and request.path == "/v1/turn" and not clip:
                    self.reply_speech.offer(session, payload)
            # No await between last identity check and committing the turn.
            del self.active[session]
            if payload.get("proposal"):
                # Match the proposal lifetime without retaining every old session.
                asyncio.get_running_loop().call_later(60, self.forget_turn, session, turn_id)
            elif not payload.get("speech_parts"):
                self.turn_ids.pop(session, None)
            self._commit_topic(session, reply)
            if history is not None:
                payload["history"] = history.append(text, reply, self.brain.history_scope())
            if (reply.fallback != "local_only" and not self.temporary
                    and (history is None or payload["history"] in ("saved", "full"))):
                self.memory.record(session, text, reply.text)
            if clip and not extended and self.speech_language == "ja-JP":
                # Legacy endpoint owns its optional playback. Extended hosts start
                # playback only once they have paired the final with local PCM.
                self.player.play(session, clip)
            if captions:
                return await captions.send("final", payload)
            return respond(payload)
        except asyncio.CancelledError:
            if asyncio.current_task().cancelling():
                raise  # Client disconnected or server is shutting down.
            return await fail("cancelled", 409)
        except TimeoutError:
            if isinstance(self.brain, OpenAIBrain) and self.brain.name in CLOUD_PROVIDERS:
                self.brain.last_error = "timeout"
            return await fail("timeout", 504)
        except Exception:
            return await fail("provider_error", 502)
        finally:
            if self.brain.name not in CLOUD_PROVIDERS:
                self.clear_history()
            if self.active.get(session) is job:
                del self.active[session]
                self.turn_ids.pop(session, None)

    def forget_turn(self, session, turn_id):
        if self.turn_ids.get(session) == turn_id:
            self.turn_ids.pop(session, None)

    def stop_all(self):
        self.barrier = self.sequence
        if self.reply_speech:
            self.reply_speech.disable()
        self.clear_history()
        self.turn_ids.clear()
        self.proposals.clear()
        for session in list(self.active):
            self.interrupt(session)
        if self.player:
            self.player.stop(self.player.owner)

    async def shutdown(self, app):
        self.stop_all()
        if isinstance(self.brain, OpenAIBrain):
            self.brain.configure(False)

    async def cleanup(self, app):
        self.memory.close()


SERVICE = web.AppKey("conversation", Conversation)


def create_app(brain=None, *, memory_db=None, timeout=20, send_memory=False, player=None,
               speech_language="ja-JP", continuity=False):
    service = Conversation(brain or MockBrain(), Memory(memory_db), timeout, send_memory, player,
                           speech_language, continuity)
    app = web.Application(client_max_size=32 * 1024, middlewares=[local_requests],
                          handler_args={"auto_decompress": False})
    app[SERVICE] = service
    app.router.add_get("/health", service.health)
    app.router.add_get("/v1/status", service.status)
    app.router.add_get("/v1/cost", service.cost)
    app.router.add_post("/v1/chat", service.chat)
    app.router.add_post("/v1/turn", service.chat)
    app.router.add_post("/v1/chat/stream", service.chat)
    app.router.add_post("/v1/cancel", service.cancel)
    app.on_shutdown.append(service.shutdown)
    app.on_cleanup.append(service.cleanup)
    return app


def show_cost(info):
    print(f"{info['provider']} | {info['model']} | 600 in + 120 out ~ USD {info['example_usd']} | "
          f"used ~ USD {info['spent_usd']} | remaining ~ USD {info['remaining_usd']} | "
          f"{info['reason'] or 'enabled'}", flush=True)


async def console_controls(app):
    """Opt-in local Windows terminal only. No keyboard hook or HTTP toggle."""
    import msvcrt
    service = app[SERVICE]

    async def listen():
        print("Y = I confirm active API credit and enable cloud (paid balance may be used). "
              "N = disable. S = cost. Ctrl+C = exit.", flush=True)
        show_cost(service.brain.status())
        while True:
            await asyncio.sleep(0.1)
            if msvcrt.kbhit():
                key = msvcrt.getwch().lower()
                if key in ("y", "n"):
                    show_cost(service.set_cloud(key == "y", credits_confirmed=key == "y"))
                elif key == "s":
                    show_cost(service.brain.status())
                elif key in ("\x00", "\xe0"):
                    msvcrt.getwch()

    task = asyncio.create_task(listen())
    yield
    task.cancel()
    await asyncio.gather(task, return_exceptions=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--port", type=int, default=PORT, help="0 for an available port")
    parser.add_argument("--timeout", type=float, default=20, help="turn timeout in seconds")
    parser.add_argument("--provider", choices=("mock", "openai"), default="mock")
    parser.add_argument("--model", choices=MODELS, default="gpt-6-luna")
    parser.add_argument("--language", choices=LANGUAGES, default="auto")
    parser.add_argument("--speech-language", choices=SPEECH_LANGUAGES, default="ja-JP")
    parser.add_argument("--max-output-tokens", type=int, default=256)
    parser.add_argument("--budget-usd", default="0.02", help="estimated ceiling per service run")
    parser.add_argument("--credits-confirmed", action="store_true",
                        help="confirm active API credit for this run (paid balance may be used)")
    parser.add_argument("--console", action="store_true", help="Y/N cloud switch in this Windows console")
    parser.add_argument("--memory-db", help="opt into the local, single-profile memory store")
    parser.add_argument("--send-memory", action="store_true", help="only explicitly cloud-approved facts")
    parser.add_argument("--continuity", action="store_true",
                        help="reuse a short model-generated topic in this session (10 minutes, RAM only)")
    audio = parser.add_mutually_exclusive_group()
    audio.add_argument("--clips", action="store_true", help="play local pre-recorded replies on Windows")
    audio.add_argument("--check-clips", action="store_true", help="validate local clips silently and exit")
    args = parser.parse_args()
    player = None
    if args.clips or args.check_clips:
        try:
            catalog = load_catalog()
        except Exception:
            parser.error("invalid or missing conversation/clips/catalog.json or PCM WAV files")
        if args.check_clips:
            for index, clip in enumerate(catalog.values(), 1):
                print(f"{index}: {clip.duration:.3f}s peak={clip.peak:.3f} rms={clip.rms:.3f}")
            return
        try:
            import winsound
        except ImportError:
            parser.error("--clips requires Windows")
        player = Player(catalog, winsound)
    if not 0 <= args.port <= 65535 or not 0.05 <= args.timeout <= 120:
        parser.error("expected port 0..65535 and timeout 0.05..120")
    if args.send_memory and not args.memory_db:
        parser.error("--send-memory requires --memory-db")
    if args.console and (sys.platform != "win32" or not sys.stdin or not sys.stdin.isatty()):
        parser.error("--console requires an interactive Windows terminal")
    try:
        brain = OpenAIBrain(args.model, language=args.language, max_output_tokens=args.max_output_tokens,
                            budget_usd=args.budget_usd)
    except ValueError:
        parser.error("expected output tokens 96..512 and positive budget in USD")
    brain.configure(args.provider == "openai", credits_confirmed=args.credits_confirmed)
    # aiohttp's default malformed-request logger can include raw request bytes.
    logging.getLogger("aiohttp.server").disabled = True
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
        if hasattr(socket, "SO_EXCLUSIVEADDRUSE"):
            sock.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
        try:
            sock.bind((HOST, args.port))
        except OSError:
            parser.exit(1, f"Cannot bind {HOST}:{args.port}. Check the port or use --port 0.\n")
        url = f"http://{HOST}:{sock.getsockname()[1]}"
        app = create_app(brain, memory_db=args.memory_db, timeout=args.timeout,
                         send_memory=args.send_memory, player=player, speech_language=args.speech_language,
                         continuity=args.continuity)
        if args.console:
            app.cleanup_ctx.append(console_controls)
        web.run_app(app, sock=sock, access_log=None, handler_cancellation=True,
                    print=lambda _: print(url, flush=True), shutdown_timeout=3)


if __name__ == "__main__":
    main()
