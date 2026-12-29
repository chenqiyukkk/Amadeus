"""Local A voice reader. It never imports the chat service, a microphone or a player."""
import argparse
import array
import asyncio
import base64
from collections import OrderedDict
from contextlib import suppress
import hashlib
import http.client
import io
import json
import logging
import os
from pathlib import Path
import re
import socket
import struct
import subprocess
import sys
import time
import wave
import webbrowser

from aiohttp import web

try:
    import numpy as np  # Optional fast PCM path on the local reader.
except ImportError:
    np = None

if __package__:
    from .gsv_cache import PHRASES, RATE, MAX_PCM, read_fixed
    from .streaming import unique_fields
else:
    from gsv_cache import PHRASES, RATE, MAX_PCM, read_fixed
    from streaming import unique_fields


HERE = Path(__file__).resolve().parent
HOST = "127.0.0.1"
PORT = 18766
NAME = "amadeus-read-aloud"
MAX_CHARS = 240
KANA = re.compile("[ぁ-ゖァ-ヺｦ-ﾝ]")
WORD = re.compile("[㐀-䶿一-鿿ぁ-ゖァ-ヺｦ-ﾝ]")
TEXT = re.compile(r"""[㐀-䶿一-鿿ぁ-ゖァ-ヺｦ-ﾝ々〆ヶーゝゞヽヾＡ-Ｚａ-ｚA-Za-z０-９0-9，。！？、；：…─—～・「」『』（）“”‘’《》【】％,.!?;~'"\- %　]+""")
CHUNK = 26
IDLE = 600
CACHE_BYTES = 32 * 1024 * 1024
CACHE_ENTRIES = 96
COLD = 180
WARM = 40


class BadInput(Exception):
    pass


def parse(payload):
    if type(payload) is not dict or payload.keys() - {"text", "language", "stream"}:
        raise BadInput("invalid_text")
    text = payload.get("text")
    streaming = payload.get("stream", False)
    if (type(text) is not str or not text.strip() or len(text) > MAX_CHARS
            or type(streaming) is not bool):
        raise BadInput("invalid_text")
    text = re.sub(r"[\r\n\t]+", " ", text.strip())
    if not TEXT.fullmatch(text) or not WORD.search(text):
        raise BadInput("unsupported_text")
    locale = payload.get("language", "auto")
    if locale == "auto":
        locale = "ja-JP" if KANA.search(text) else "zh-CN"
    if locale not in ("zh-CN", "ja-JP") or (locale == "zh-CN" and KANA.search(text)):
        raise BadInput("invalid_language")
    return text, locale, streaming


def segments(text, locale):
    # Read known cached answers intact. Otherwise prefer sentence ends, then
    # clauses. Never silently skip a trailing number or a short final word.
    if any(p.line(locale) == text for p in PHRASES.values()):
        return [text]
    parts = []
    while len(text) > CHUNK or (not parts and len(text) > 14):
        sample = text[:CHUNK]
        hard = [i+1 for i, c in enumerate(sample) if c in "。？！?!；;" and i >= 4]
        soft = [i+1 for i, c in enumerate(sample) if c in "、，, " and i >= 7]
        if not parts:
            # A natural short opening clause starts playback sooner without
            # splitting a name in half just to meet a smaller token limit.
            early = [i for i in hard + soft if i <= 16 and len(text)-i >= 5
                     and WORD.search(text[:i]) and WORD.search(text[i:])]
            if not early and len(text) <= CHUNK:
                break
            end = early[0] if early else hard[0] if hard else soft[-1] if soft else CHUNK
        else:
            end = hard[0] if hard else soft[-1] if soft else CHUNK
        while end < len(text) and text[end] in "，。！？、；…」』）”!? ":
            end += 1
        if end > CHUNK+4 or not WORD.search(text[:end]):
            raise BadInput("unsupported_text")
        if len(text)-end <= 3 and len(text) <= CHUNK+3:
            break
        parts.append(text[:end])
        text = text[end:]
    if text:
        if not WORD.search(text):
            if not parts or len(parts[-1])+len(text) > CHUNK+4:
                raise BadInput("unsupported_text")
            parts[-1] += text
        else:
            parts.append(text)
    return parts


def wav(pcm):
    out = io.BytesIO()
    with wave.open(out, "wb") as w:
        w.setparams((1, 2, RATE, 0, "NONE", ""))
        w.writeframes(pcm)
    return out.getvalue()


def decode(data):
    # The owned worker emits a canonical 44-byte header and mono 48 kHz PCM.
    pcm = data[44:]
    if not 2 <= len(pcm) <= MAX_PCM or len(pcm)%2 or not any(pcm) or data != wav(pcm):
        raise ValueError("bad voice frame")
    return pcm


def audition_level(pcm, locale):
    # Same static gain and peak guard as JapaneseSource.AtAuditionLevel.
    gain = 10**((7.6 if locale == "zh-CN" else 6.7)/20)
    if np is not None:
        samples = np.frombuffer(pcm, dtype="<i2")
        peak = max(1, abs(int(samples.min())), abs(int(samples.max())))
        scaled = samples.astype(np.float64) * min(gain, 23170 / peak)
        return np.rint(scaled).astype("<i2").tobytes()
    samples = array.array("h", pcm)
    gain = min(gain, 23170/max(1, max(map(abs, samples))))
    return array.array("h", (round(s * gain) for s in samples)).tobytes()


async def start_worker():
    # Launch the base interpreter with the venv identity directly. Killing only
    # Windows' venv launcher would otherwise orphan its GPU child on cancellation.
    venv = Path.home()/"vibevoice_env"
    launcher = venv/"Scripts"/"python.exe"
    config = (venv/"pyvenv.cfg").read_text("utf-8")
    home = next(line.partition("=")[2].strip() for line in config.splitlines()
                if line.partition("=")[0].strip().lower()=="home")
    base = Path(home)/"python.exe"
    if not launcher.is_file() or not base.is_absolute() or not base.is_file():
        raise RuntimeError("missing local voice runtime")
    env = {k: os.environ[k] for k in ("USERPROFILE", "SYSTEMROOT", "WINDIR", "SYSTEMDRIVE",
                                        "LOCALAPPDATA", "TEMP", "TMP") if k in os.environ}
    env["__PYVENV_LAUNCHER__"] = str(launcher)
    return await asyncio.create_subprocess_exec(
        str(base), "-I", "-B", "-u", "-X", "utf8", str(HERE/"gsv_worker.py"), "--reader", "--warm",
        cwd=HERE, env=env, stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE,
        stderr=asyncio.subprocess.DEVNULL, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))


class Voice:
    """One worker. Preloading and any one in-flight GPU operation are shared."""
    def __init__(self, *, launcher=start_worker, idle=IDLE, max_bytes=CACHE_BYTES):
        self.launcher = launcher
        self.idle = idle
        self.process = self.timer = self.retiring = None
        self.job = None
        self.failed = False
        self.cache = OrderedDict()
        self.cache_bytes = 0
        self.max_bytes = max_bytes

    @property
    def state(self):
        if self.failed:
            return "failed"
        if self.process is not None and self.process.returncode is None:
            return "ready"
        return "loading" if self.job is not None else "cold"

    def _disarm(self):
        if self.timer:
            self.timer.cancel()
            self.timer = None

    def _arm(self):
        self._disarm()
        self.timer = asyncio.get_running_loop().call_later(self.idle, self._expire)

    def _expire(self):
        self.cache.clear()
        self.cache_bytes = 0
        self._retire()

    def _retire(self):
        self._disarm()
        child, self.process = self.process, None
        if child is not None:
            if child.returncode is None:
                with suppress(ProcessLookupError):
                    child.kill()
            child.stdin.close()
            # Drain stdout even if a cancelled read had paused the transport.
            self.retiring = asyncio.create_task(child.communicate())

    async def _wait(self):
        if self.retiring is not None:
            await asyncio.shield(self.retiring)
            self.retiring = None

    async def close(self):
        if self.job is not None:
            job = self.job
            job.cancel()
            await asyncio.gather(job, return_exceptions=True)
        self._expire()
        self.failed = False
        await self._wait()

    def _start(self, coro):
        self._disarm()
        self.failed = False
        self.job = asyncio.create_task(coro)
        self.job.add_done_callback(self._finished)
        return self.job

    def _finished(self, job):
        # Fetch exceptions even if a disconnected browser stopped awaiting.
        error = not job.cancelled() and job.exception() is not None
        if self.job is job:
            self.job = None
            if error or job.cancelled():
                self._retire()
                self.failed = error
            if self.process or self.cache:
                self._arm()

    async def _initialise(self):
        if self.process is not None:
            self._retire()
        await self._wait()
        async with asyncio.timeout(COLD):
            child = await self.launcher()
            try:
                if await child.stdout.readexactly(4) != b"\x00\x00\x00\x80":
                    raise ValueError("model warmup failed")
            finally:
                # Ownership transfers even on failure or cancellation.
                self.process = child

    def warm(self):
        if self.job is None:
            if self.state == "ready":
                self._arm()
            else:
                self._start(self._initialise())

    async def _exchange(self, line, locale):
        async with asyncio.timeout(WARM):
            child = self.process
            key = "speech_zh" if locale == "zh-CN" else "speech_ja"
            child.stdin.write(json.dumps({key: line}, ensure_ascii=False).encode()+b"\n")
            await child.stdin.drain()
            size, = struct.unpack("<I", await child.stdout.readexactly(4))
            size &= 0x7fffffff
            if not 46 <= size <= MAX_PCM+44:
                raise ValueError("voice unavailable")
            return decode(await child.stdout.readexactly(size))

    async def render(self, line, locale):
        key = hashlib.sha256((locale + "\0" + line).encode()).digest()
        if key in self.cache:
            self.cache.move_to_end(key)
            if self.job is None:
                self._arm()
            return self.cache[key]
        pcm = read_fixed(line, locale)
        if pcm is None:
            self.warm()
            if self.job is not None:
                # Wait for startup or drain one cancelled chunk. Stop never
                # queues the remainder of a request or caches a discarded chunk.
                await asyncio.shield(self.job)
            pcm = await asyncio.shield(self._start(self._exchange(line, locale)))
        result = await asyncio.to_thread(audition_level, pcm, locale)
        if len(result) <= self.max_bytes:
            while (len(self.cache) >= CACHE_ENTRIES or
                   self.cache_bytes + len(result) > self.max_bytes):
                self.cache_bytes -= len(self.cache.popitem(last=False)[1])
            self.cache[key] = result
            self.cache_bytes += len(result)
        if self.job is None:
            self._arm()
        return result


def exclusive_game():
    # QUNS_RUNNING_D3D_FULL_SCREEN only. Do not scan apps or window titles,
    # and do not confuse a maximized browser with an exclusive D3D session.
    if sys.platform == "win32":
        import ctypes
        try:
            state = ctypes.c_int()
            result = ctypes.windll.shell32.SHQueryUserNotificationState(ctypes.byref(state))
            return result == 0 and state.value == 3
        except (OSError, AttributeError):
            pass
    return False


HEADERS = {"Cache-Control":"no-store", "X-Content-Type-Options":"nosniff",
           "Referrer-Policy":"no-referrer", "X-Frame-Options":"DENY",
           "Cross-Origin-Resource-Policy":"same-origin",
           "Permissions-Policy":"microphone=(), camera=(), geolocation=()",
           "Content-Security-Policy":"default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; "
                                     "connect-src 'self'; media-src 'self' blob:; base-uri 'none'; "
                                     "form-action 'none'; frame-ancestors 'none'"}


def error(code, status):
    return web.json_response({"error": code}, status=status, headers=HEADERS)


@web.middleware
async def local(request, handler):
    port = request.transport.get_extra_info("sockname")[1]
    # Allow people to open a link to the blank page from another site.
    navigation = (request.method=="GET" and request.path=="/"
                  and request.headers.get("Sec-Fetch-Mode")=="navigate"
                  and request.headers.get("Sec-Fetch-Dest")=="document")
    if (len(request.headers.getall("Host", [])) != 1
            or request.host not in {f"{HOST}:{port}", f"localhost:{port}"}
            or any(origin != f"http://{request.host}" for origin in request.headers.getall("Origin", []))
            or (not navigation and request.headers.get("Sec-Fetch-Site", "none") not in ("none", "same-origin"))):
        return error("forbidden", 403)
    if request.query_string or "Content-Encoding" in request.headers:
        return error("invalid_text", 400)
    try:
        return await handler(request)
    except web.HTTPException as exc:
        return error("invalid_text" if exc.status==413 else "not_found", exc.status)
    except Exception:
        return error("unavailable", 503)


class Reader:
    def __init__(self, renderer):
        self.renderer = renderer
        self.busy = False
        self.active = None
        self.manual = self.game = False
        self.controls = asyncio.Lock()
        self.last_used = time.monotonic()

    @property
    def paused(self):
        return self.manual or self.game

    async def _stop(self):
        if self.active is not None:
            self.active.cancel()
        await self.renderer.close()

    async def game_mode(self, enabled):
        async with self.controls:
            if self.game == enabled:
                return
            self.game = enabled
            if enabled and not self.manual:
                await self._stop()

    async def index(self, request):
        self.last_used = time.monotonic()
        return web.Response(text=(HERE/"read_aloud.html").read_text("utf-8"),
                            content_type="text/html", headers=HEADERS)

    async def health(self, request):
        return web.json_response({"status":"ok", "service":NAME, "voice":"A", "busy":self.busy,
                                  "model":"paused" if self.paused else getattr(self.renderer, "state", "cold"),
                                  "pause_reason":"game" if self.game else "manual" if self.manual else None,
                                  "idle_seconds":IDLE,
                                  "max_chars":MAX_CHARS, "sample_rate":RATE}, headers=HEADERS)

    async def control(self, request):
        if request.content_type != "application/json":
            return error("invalid_text", 415)
        try:
            async with asyncio.timeout(5):
                data = await request.read()
            if json.loads(data.decode("utf-8")) != {}:
                return error("invalid_text", 400)
        except (ValueError, RecursionError, TimeoutError):
            return error("invalid_text", 400)
        async with self.controls:
            if request.path == "/v1/audio/pause":
                self.manual = True
                await self._stop()
            else:
                if request.path == "/v1/audio/resume":
                    self.manual = False
                if not self.paused:
                    self.last_used = time.monotonic()
                    self.renderer.warm()
        return await self.health(request)

    async def speech(self, request):
        if request.content_type != "application/json":
            return error("invalid_text", 415)
        if self.paused:
            return error("paused", 409)
        if self.busy:
            return error("busy", 429)
        try:
            async with asyncio.timeout(5):
                body = await request.read()
            payload = json.loads(body.decode("utf-8"), object_pairs_hook=unique_fields)
            text, locale, streaming = parse(payload)
            lines = segments(text, locale)
        except BadInput as exc:
            return error(str(exc), 400)
        except (ValueError, RecursionError, TimeoutError):
            return error("invalid_text", 400)

        if self.paused:
            return error("paused", 409)
        if self.busy:
            return error("busy", 429)
        self.busy = True
        stream = None

        async def send(event):
            await stream.write(json.dumps(event, separators=(",", ":")).encode()+b"\n")

        try:
            full = bytearray()
            async with asyncio.timeout(360):
                for index, line in enumerate(lines):
                    if self.paused:
                        raise InterruptedError()
                    self.active = asyncio.create_task(self.renderer.render(line, locale))
                    try:
                        pcm = await self.active
                    except asyncio.CancelledError:
                        if self.paused:
                            raise InterruptedError() from None
                        raise
                    finally:
                        self.active = None
                    if self.paused:
                        raise InterruptedError()
                    if not pcm or len(pcm)>MAX_PCM or len(pcm)%2 or not any(pcm):
                        raise ValueError("bad audio")
                    if streaming:
                        if stream is None:
                            stream = web.StreamResponse(headers={**HEADERS, "Content-Type":"application/x-ndjson"})
                            await stream.prepare(request)
                        await send({"type":"audio", "index":index, "language":locale,
                                    "audio":base64.b64encode(wav(pcm)).decode("ascii")})
                    else:
                        full.extend(pcm)
                if streaming:
                    await send({"type":"done"})
                    return stream
                return web.Response(body=wav(full), content_type="audio/wav", headers=HEADERS)
        except Exception as exc:
            code = "paused" if self.paused else "timeout" if isinstance(exc, TimeoutError) else "unavailable"
            if stream is not None and stream.prepared:
                with suppress(ConnectionError):
                    await send({"type":"error","error":code})
                return stream
            return error(code, {"paused":409, "timeout":504, "unavailable":503}[code])
        finally:
            self.last_used = time.monotonic()
            self.busy = False

    async def cleanup(self, app):
        await self.renderer.close()


READER = web.AppKey("reader", Reader)


def create_app(renderer=None):
    app = web.Application(middlewares=[local], client_max_size=8192,
                          handler_args={"auto_decompress":False})
    app[READER] = reader = Reader(renderer if renderer is not None else Voice())
    app.router.add_get("/", reader.index)
    app.router.add_get("/health", reader.health)
    app.router.add_post("/v1/audio/speech", reader.speech)
    for action in ("warm", "pause", "resume"):
        app.router.add_post(f"/v1/audio/{action}", reader.control)
    app.on_cleanup.append(reader.cleanup)
    return app


def running(port):
    conn = http.client.HTTPConnection(HOST, port, timeout=2)
    try:
        conn.request("GET", "/health")
        reply = conn.getresponse()
        return reply.status == 200 and json.loads(reply.read(2048)).get("service")==NAME
    except Exception:
        return False
    finally:
        conn.close()


async def serve(args):
    url = f"http://{HOST}:{args.port}/"
    if args.open and args.port and running(args.port):
        webbrowser.open(url)
        return
    app = create_app()
    reader = app[READER]
    await reader.game_mode(exclusive_game())
    runner = web.AppRunner(app, handler_cancellation=True, access_log=None, shutdown_timeout=2)
    await runner.setup()
    try:
        with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
            if hasattr(socket, "SO_EXCLUSIVEADDRUSE"):
                sock.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
            sock.bind((HOST, args.port))
            await web.SockSite(runner, sock).start()
            if args.preload and not reader.paused:
                reader.renderer.warm()
            url = f"http://{HOST}:{sock.getsockname()[1]}/"
            if sys.stdout:
                print(url, flush=True)
            if args.open:
                webbrowser.open(url)
            while True:
                await asyncio.sleep(2)
                await reader.game_mode(exclusive_game())
                if args.idle_exit and not reader.busy and time.monotonic()-reader.last_used >= args.idle_exit:
                    break
    finally:
        await runner.cleanup()


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--port", type=int, default=PORT)
    parser.add_argument("--preload", action="store_true", help="warm the local voice immediately")
    parser.add_argument("--open", action="store_true", help="open the reader in the default browser")
    parser.add_argument("--idle-exit", type=int, default=0, help="stop this local service after N idle seconds")
    args = parser.parse_args()
    if not 0 <= args.port <= 65535 or args.idle_exit < 0:
        parser.error("invalid port or idle timeout")
    logging.getLogger("aiohttp.server").disabled = True
    try:
        asyncio.run(serve(args))
    except KeyboardInterrupt:
        pass
    except OSError:
        parser.exit(1, "The local reader could not start. Check port availability or use --port 0.\n")


if __name__=="__main__":
    main()
