"""Single-use speech parts for the current private, approved MiniMax turn."""

import asyncio
import unicodedata

from aiohttp import web

if __package__:
    from . import minimax_speech, server
    from .brain import LOCAL_ONLY
    from .budget import BudgetExceeded
else:
    import minimax_speech
    import server
    from brain import LOCAL_ONLY
    from budget import BudgetExceeded


PATH = "/v1/reply-audio"
ERROR_HEADER = "X-Amadeus-Speech-Error"
BASE = "https://api.minimax.cn/v1"
MAX_PART = 28
MAX_PCM = 15 * 2 * minimax_speech.SAMPLE_RATE
LIFETIME = 180
_STATUS = {"invalid_request": 400, "forbidden": 403, "stale_request": 409, "budget": 402,
           "timeout": 504, "rate_limit": 429, "authentication": 502, "quota": 502,
           "invalid_audio": 502, "invalid_text": 502, "unavailable": 503, "rejected": 502}


def error(code):
    if code not in _STATUS:
        code = "unavailable"
    return web.Response(status=_STATUS[code], headers={ERROR_HEADER: code, "Cache-Control": "no-store"})


def _word(c):
    return (c.isalnum() and unicodedata.east_asian_width(c) not in ("W", "F")) or c == "_"


def _boundaries(text):
    """Keep combining marks, joined emoji, flag pairs and alphabetic words together."""
    flags = 0
    for i in range(1, len(text)):
        a, b = text[i - 1], text[i]
        flags = flags + 1 if "🇦" <= a <= "🇿" else 0
        if (a == "\u200d" or b == "\u200d" or unicodedata.category(b).startswith("M")
                or "🏻" <= b <= "🏿" or "\U000e0020" <= b <= "\U000e007f"
                or flags % 2 and "🇦" <= b <= "🇿"):
            continue
        if (_word(a) and _word(b)
                or _word(a) and b in "'’-." and i + 1 < len(text) and _word(text[i + 1])
                or a in "'’-." and _word(b) and i >= 2 and _word(text[i - 2])):
            continue
        yield i
    yield len(text)


def split_parts(text):
    """Return a lossless partition, or use captions alone when no safe cut fits."""
    if type(text) is not str or not 0 < len(text) <= minimax_speech.MAX_CHARS:
        return ()
    # Keep trailing punctuation, emoji and spaces attached to something audible.
    last_word = max((i for i, char in enumerate(text) if char.isalnum()), default=-1)
    ends = [i for i in _boundaries(text) if i == len(text) or i <= last_word]
    start, result = 0, []
    while start < len(text):
        cuts = [i for i in ends if start < i <= start + MAX_PART and any(map(str.isalnum, text[start:i]))]
        if not cuts or len(result) >= 32:
            return ()
        # Prefer real pauses; avoid a request for each tiny phrase.
        stop = cuts[-1]
        if stop != len(text):
            for punct in ("。？！?!；;…", "，,:：、 "):
                pause = next((i for i in reversed(cuts)
                              if i - start >= 10 and text[i - 1] in punct), None)
                if pause:
                    stop = pause
                    break
        result.append(text[start:stop])
        start = stop
    return tuple(result)


class ReplySpeech:
    def __init__(self, service):
        self.service = service
        self.authorized = False
        self.jobs = set()
        self.latest = self.session = self.timer = self.job = None
        self.parts = ()
        self.index = 0
        self.expires = 0

    @property
    def enabled(self):
        adapter = self.service.brain
        return (self.authorized and self.service.activity == "active" and adapter.name == "minimax"
                and adapter.base_url == BASE and adapter.credits_confirmed)

    def disable(self):
        self.authorized = False
        self.clear()

    def clear(self, session=None):
        if session is not None and session != self.session:
            return False
        held = bool(self.parts)
        if held:
            self.service.forget_turn(self.session, self.latest)
        if self.timer:
            self.timer.cancel()
        if self.job and not self.job.done():
            self.job.cancel()
        self.latest = self.session = self.timer = self.job = None
        self.parts = ()
        self.index = self.expires = 0
        return held

    def begin(self, turn_id):
        # Even a different session, a local answer or a streaming turn supersedes
        # the previous voice channel. Older text requests can still finish.
        self.clear()
        self.latest = turn_id

    def offer(self, session, payload):
        if (not self.enabled or self.latest != payload["turn_id"]
                or payload["source"] != "minimax" or payload["route"] != "cloud"
                or payload["speech_language"] != "zh-CN" or not payload["playback_allowed"]
                or payload["proposal"] or payload["fallback"] or LOCAL_ONLY.search(payload["text"])):
            return
        parts = split_parts(payload["text"])
        if parts:
            self.session, self.parts = session, parts
            self.expires = asyncio.get_running_loop().time() + LIFETIME
            self.timer = asyncio.get_running_loop().call_at(self.expires, self.clear)
            payload["speech_parts"] = list(parts)

    def _current(self, fields):
        return (self.enabled and self.parts and self.session == fields["session_id"]
                and self.latest == fields["turn_id"] == self.service.turn_ids.get(self.session)
                and fields["part"] == str(self.index)
                and asyncio.get_running_loop().time() < self.expires)

    async def _render(self, fields):
        if not self._current(fields):
            raise minimax_speech.SpeechError("stale_request")
        adapter = self.service.brain
        text = self.parts[self.index]
        ticket = adapter.budget.reserve_speech(len(text))
        try:
            return await minimax_speech.synthesize(text, key=adapter._key)
        finally:
            # No token usage is reported by speech. Retain the full estimate
            # even on cancellation or timeout, as dispatch may already be billed.
            adapter.budget.settle(ticket, None)

    async def fetch(self, request):
        try:
            fields = await server.read_fields(request, {"session_id": 128, "turn_id": 32, "part": 2})
        except web.HTTPException:
            return error("invalid_request")
        if not self._current(fields) or self.job is not None:
            return error("stale_request")
        job = self.job = asyncio.create_task(self._render(fields))
        self.jobs.add(job)
        job.add_done_callback(self.jobs.discard)
        try:
            pcm = await job
            if asyncio.current_task().cancelling():
                raise asyncio.CancelledError
            if self.job is not job or not self._current(fields):
                return error("stale_request")
            if type(pcm) is not bytes or not 0 < len(pcm) <= MAX_PCM or len(pcm) % 2:
                return error("invalid_audio")
            self.index += 1
            if self.index < len(self.parts):
                self.job = None
            return web.Response(body=pcm, content_type="application/octet-stream",
                                headers={"Cache-Control": "no-store"})
        except asyncio.CancelledError:
            if asyncio.current_task().cancelling():
                raise
            return error("stale_request")
        except BudgetExceeded:
            return error("budget")
        except minimax_speech.SpeechError as exc:
            return error(exc.code)
        except TimeoutError:
            return error("timeout")
        except Exception:
            return error("unavailable")
        finally:
            # A failed/last segment cannot be retried. A stale completion must
            # never invalidate a newer turn or release its in-flight lock.
            if self.job is job:
                self.clear()
