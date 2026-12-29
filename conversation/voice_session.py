"""One native output channel. No microphone, remote calls, or playback device."""

import asyncio
import math

if __package__:
    from .brain import ACTIONS, EMOTIONS, validate_pair
    from .japanese_tts import Audio, TTSUnavailable, synthesize
    from .lipsync import LipSync
    from .fixed_lines import SPEECH_LANGUAGES, PHRASES, OFFLINE_PHRASES
    from .phrase_cache import ROOT, lookup
else:
    from brain import ACTIONS, EMOTIONS, validate_pair
    from japanese_tts import Audio, TTSUnavailable, synthesize
    from lipsync import LipSync
    from fixed_lines import SPEECH_LANGUAGES, PHRASES, OFFLINE_PHRASES
    from phrase_cache import ROOT, lookup


class VoiceSession:
    """Run on the host event loop. The host owns the real audio device."""

    def __init__(self, *, system_voice=False, catalog=None, cache_root=ROOT,
                 loader=None, idle_seconds=30):
        if (type(idle_seconds) not in (float, int) or not math.isfinite(idle_seconds)
                or not 0 < idle_seconds <= 3600 or (loader is not None and system_voice)):
            raise ValueError("invalid voice configuration")
        self._sync = LipSync()
        self._system_voice = system_voice is True
        self._catalog = catalog or {}
        self._ticket = self._pending = self._turn = None
        self._cache = cache_root
        self._loader = loader
        self._engine = self._timer = self._expiry = None
        self._lock = asyncio.Lock()
        self._idle = idle_seconds
        self._mode = "active"
        self._generation = 0

    def _disarm(self):
        self._generation += 1
        if self._timer:
            self._timer.cancel()
            self._timer = None

    async def _unload(self, generation):
        async with self._lock:
            if generation == self._generation and self._engine is not None:
                await self._engine.aclose()
                self._engine = None

    def _expire(self, generation):
        self._timer = None
        self._expiry = asyncio.create_task(self._unload(generation))
        self._expiry.add_done_callback(self._finished_unload)

    def _finished_unload(self, task):
        if not task.cancelled() and task.exception() is not None:
            # Keep ownership of a failing engine. Never load a second one.
            self._mode = "privacy"
            self.interrupt(self._ticket)

    async def set_activity(self, mode):
        """Invalidate locally before waiting for a cooperative engine to exit."""
        if mode not in ("active", "game", "privacy"):
            raise ValueError("invalid activity")
        if self._mode == mode:
            return None
        self._mode = mode
        if mode == "active":
            return None
        task = self._pending
        reset = self.interrupt(self._ticket)
        if task:
            await asyncio.gather(task, return_exceptions=True)
        self._disarm()
        await self._unload(self._generation)
        return reset

    async def aclose(self):
        await self.set_activity("privacy")
        if self._expiry:
            await self._expiry

    async def _dynamic(self, line, language):
        if self._system_voice:
            if language == "ja-JP":
                return await synthesize(line)
            return await synthesize(line, language=language)
        if self._loader is None:
            return None
        async with self._lock:
            self._disarm()
            if self._mode != "active":
                return None
            try:
                if self._engine is None:
                    self._engine = await self._loader()
                if self._mode == "active" and not asyncio.current_task().cancelling():
                    return await self._engine.synthesize(line, language=language)
            finally:
                if self._engine is not None and self._mode == "active":
                    self._timer = asyncio.get_running_loop().call_later(
                        self._idle, self._expire, self._generation)

    def reserve(self):
        """Call before dispatch. The caller first stops any outstanding playback."""
        if self._mode != "active":
            return None
        if self._pending:
            self._pending.cancel()
            self._pending = None
        self._turn = None
        self._ticket = self._sync.reserve()
        return self._ticket

    def interrupt(self, ticket):
        """Only the owner can interrupt. Also stop the native audio device."""
        if ticket is not self._ticket or ticket is None:
            return None
        self._ticket = None
        if self._pending:
            self._pending.cancel()
            self._pending = None
        if self._turn:
            turn, self._turn = self._turn, None
            return self._sync.cancel(turn)
        self._sync.cancel_pending(ticket)
        return None

    async def _audio(self, final, trigger):
        language = final["speech_language"]
        if final["source"] == "clip":
            if language != "ja-JP":
                return None
            # Never use paths or voice selectors from an HTTP response.
            clip = self._catalog.get(trigger.strip())
            if (clip is None or final["text"] != clip.reply.text
                    or final["speech_ja"] != clip.reply.speech_ja
                    or final["action"] != clip.reply.action or final["emotion"] != clip.reply.emotion):
                raise ValueError("clip and final do not match")
            pcm = await asyncio.to_thread(clip.samples)
            return Audio(pcm, clip.rate, "local-clip")
        key = final.get("cache_id")
        if key is not None:
            if type(key) is not str or final["source"] != "mock":
                raise ValueError("unknown local line")
            item = PHRASES.get(key) or OFFLINE_PHRASES.get(key)
            if item is None:
                raise ValueError("unknown local line")
            if ((final["text"], final["speech_ja"], final["action"], final["emotion"])
                    != (item.zh, item.ja, item.action, item.emotion)):
                raise ValueError("mismatched local line")
            if key in PHRASES:
                # Windows has a separate, smaller allowlist. A missing fixed
                # recording stays silent. Never wake a model on a cache miss.
                if self._system_voice:
                    return await asyncio.to_thread(lookup, key, language, self._cache)
                return None
            # Only the role voice pre-generates offline mock replies. Other
            # adapters keep their original dynamic behavior for these lines.
        line = {"speech_zh": final["text"]} if language == "zh-CN" else {"speech_ja": final["speech_ja"]}
        async with asyncio.timeout(30) as deadline:
            result = await self._dynamic(line, language)
        return None if deadline.expired() else result

    async def prepare(self, ticket, final, *, trigger=""):
        """Get local audio for one final. Never read a provisional caption aloud.

        Returns None for an inactive turn. For an active but muted or unavailable
        voice, use is_current(ticket) before displaying the caption without audio.
        """
        if not self.is_current(ticket) or self._pending or self._turn:
            return None
        if (type(final) is not dict or final.get("speech_language") not in SPEECH_LANGUAGES
                or final.get("language") != "zh" or final.get("subtitle_position") != "bottom"
                or final.get("state") != "speaking" or final.get("preview") is not None
                or final.get("emotion") not in EMOTIONS or final.get("action") not in ACTIONS
                or final.get("source") not in ("mock", "openai", "clip")
                or type(final.get("turn_id")) is not str or not 0 < len(final["turn_id"]) <= 128
                or not final["turn_id"].isprintable() or not final["turn_id"].strip()):
            raise ValueError("expected final bilingual reply")
        final = final.copy()
        validate_pair(final.get("text"), final.get("speech_ja"))
        expected = {"zh": final["text"], "ja": final["speech_ja"]}
        if (final.get("speech_zh", final["text"]) != final["text"]
                or final.get("subtitles", expected) != expected
                or (final["speech_language"] == "zh-CN" and "speech_zh" not in final)):
            raise ValueError("inconsistent bilingual reply")
        final["subtitles"] = expected
        if (final.get("playback_allowed", True) is not True or final.get("proposal") is not None
                or self._sync.speech_target(final, ticket=ticket) is None):
            return None
        task = self._pending = asyncio.create_task(self._audio(final, trigger))
        try:
            audio = await task
            if (self.is_current(ticket) and audio and audio.duration <= 15
                    and self._sync.start(final, audio.pcm, audio.sample_rate, ticket=ticket)):
                self._turn = final["turn_id"]
                return audio
        except (TTSUnavailable, TimeoutError, OSError):
            return None
        finally:
            if self._pending is task:
                self._pending = None
        return None

    def is_current(self, ticket):
        return ticket is not None and ticket is self._ticket

    def frame(self, turn_id, played_frames):
        frame = self._sync.frame(turn_id, played_frames)
        if frame and frame["event"] == "end":
            self._ticket = self._turn = None
        return frame

    def display_fields(self, frame):
        return self._sync.display_fields(frame)


def visual_fields(frame, *, bilingual=False):
    """Only these values are visual. Adapt to the old three-field page as needed."""
    fields = {key: frame[key] for key in ("state", "text", "emotion", "action", "mouth_open")}
    if bilingual:
        fields["subtitles"] = frame["subtitles"].copy()
    return fields
