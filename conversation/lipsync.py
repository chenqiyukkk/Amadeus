"""Local, playback-clocked mouth opening and bilingual presentation. No audio I/O."""

import math
import re
import struct
from dataclasses import dataclass
from threading import Lock
from typing import TypedDict


# Keep the host utility independent of the HTTP stack in brain.py.
if __package__:
    from .gestures import ACTIONS as _ACTIONS
else:
    from gestures import ACTIONS as _ACTIONS
_EMOTIONS = ("neutral", "curious", "amused", "embarrassed", "concerned", "serious")
_KANA = re.compile("[ぁ-ゖァ-ヺｦ-ﾝ]")


class Subtitles(TypedDict):
    zh: str
    ja: str


class DisplayFields(TypedDict):
    state: str
    text: str
    subtitles: Subtitles
    emotion: str
    action: str
    mouth_open: float


class Frame(DisplayFields):
    turn_id: str
    event: str
    speech_zh: str
    speech_ja: str
    speech_language: str
    language: str
    subtitle_position: str
    played_frames: int
    total_frames: int


def _text(value: object, limit: int) -> str:
    if (type(value) is not str or not value.strip() or len(value) > limit
            or any(c in "<>" or not c.isprintable() and c != "\u3000" for c in value)):
        raise ValueError("invalid presentation field")
    value.encode("utf-8")
    return value


def _presentation(final: dict) -> tuple[str, Subtitles]:
    if (type(final) is not dict or final.get("state") != "speaking"
            or final.get("language") != "zh" or final.get("subtitle_position", "bottom") != "bottom"
            or final.get("emotion") not in _EMOTIONS or final.get("action") not in _ACTIONS):
        raise ValueError("expected a bilingual final reply")
    if final.get("playback_allowed", True) is not True or final.get("proposal") is not None:
        raise ValueError("playback not permitted")
    language = final.get("speech_language", "ja-JP")
    if language not in ("ja-JP", "zh-CN"):
        raise ValueError("unsupported speech language")
    _text(final.get("turn_id"), 128)
    zh = _text(final.get("text"), 2048)
    ja = _text(final.get("speech_ja"), 2048)
    pair: Subtitles = {"zh": zh, "ja": ja}
    declared = final.get("subtitles", pair)
    if (not re.search("[一-鿿]", zh) or _KANA.search(zh) or not _KANA.search(ja)
            or final.get("speech_zh", zh) != zh or type(declared) is not dict or declared != pair):
        raise ValueError("inconsistent bilingual captions")
    return language, pair


def _opening(pcm: bytes, rate: int, played: int) -> float:
    # A trailing 20 ms RMS window, independent of render rate. Never look ahead.
    first = max(0, played - rate // 50)
    samples = struct.iter_unpack("<h", pcm[first * 2:played * 2])
    rms = math.sqrt(sum(s * s for (s,) in samples) / (played - first)) / 32768
    # Suppress near-silence; loud speech can open the mouth fully without clipping.
    return min(1.0, max(0.0, (rms - 0.008) / (0.20 - 0.008)))


@dataclass(slots=True, repr=False)
class _Playing:
    turn_id: str
    text: str
    speech_ja: str
    speech_language: str
    emotion: str
    action: str
    pcm: bytes
    rate: int
    played: int = 0

    def snapshot(self, event: str) -> Frame:
        speaking = event in ("start", "frame")
        zh, ja = (self.text, self.speech_ja) if speaking else ("", "")
        return {
            "turn_id": self.turn_id, "event": event,
            "state": "speaking" if speaking else "idle",
            "text": zh, "speech_zh": zh, "speech_ja": ja,
            "subtitles": {"zh": zh, "ja": ja},
            "speech_language": self.speech_language if speaking else "",
            "language": "zh", "subtitle_position": "bottom",
            "emotion": self.emotion if speaking else "neutral",
            "action": self.action if event == "start" else "none",
            "mouth_open": _opening(self.pcm, self.rate, self.played) if speaking else 0.0,
            "played_frames": self.played, "total_frames": len(self.pcm) // 2,
        }


class LipSync:
    """One output channel. Reserve before the request, bind only the final reply."""

    def __init__(self):
        self._lock = Lock()
        self._pending: object | None = None
        self._target: tuple[str, str, str, str] | None = None
        self._current: _Playing | None = None
        self._latest: Frame | None = None
        self._view: DisplayFields | None = None

    def reserve(self) -> object:
        """Invalidate the previous turn even when its final/PCM is still pending."""
        with self._lock:
            self._current = None
            self._latest = self._view = None
            self._target = None
            self._pending = object()
            return self._pending

    def cancel_pending(self, ticket: object) -> bool:
        with self._lock:
            if self._pending is None or ticket is not self._pending:
                return False
            self._pending = None
            self._target = None
            return True

    def _bind_target(self, final: dict) -> tuple[str, Subtitles]:
        language, pair = _presentation(final)
        target = final["turn_id"], language, pair["zh"], pair["ja"]
        if self._target is not None and target != self._target:
            raise ValueError("speech target changed")
        self._target = target
        return language, pair

    def speech_target(self, final: dict, *, ticket: object) -> tuple[str, str] | None:
        """Check playback permission before selecting a local clip or synthesizing."""
        with self._lock:
            if self._pending is None or ticket is not self._pending:
                return None
            language, pair = self._bind_target(final)
            return language, pair["zh" if language == "zh-CN" else "ja"]

    def start(self, final: dict, pcm16: bytes, sample_rate: int, *, ticket: object) -> bool:
        """Pair a final response with its mono PCM16LE. Nothing is displayed yet."""
        with self._lock:
            if self._pending is None or ticket is not self._pending:
                return False
            language, pair = self._bind_target(final)
            if type(sample_rate) is not int or not 8000 <= sample_rate <= 96000:
                raise ValueError("invalid sample rate")
            if type(pcm16) is not bytes or not pcm16 or len(pcm16) % 2:
                raise ValueError("expected non-empty mono PCM16LE bytes")
            self._current = _Playing(
                final["turn_id"], pair["zh"], pair["ja"], language,
                final["emotion"], final["action"], pcm16, sample_rate,
            )
            self._pending = None
            self._target = None
            return True

    def _publish(self, current: _Playing, event: str) -> Frame:
        frame = current.snapshot(event)
        self._latest = frame
        # Keep trusted display values separate from mutable caller-owned data.
        self._view = {
            "text": frame["text"], "subtitles": frame["subtitles"].copy(),
            "state": frame["state"], "action": frame["action"],
            "emotion": frame["emotion"], "mouth_open": frame["mouth_open"],
        }
        return frame

    def display_fields(self, frame: Frame | None) -> DisplayFields | None:
        """Only project our latest local frame. Call at UI dispatch, before serialization."""
        with self._lock:
            if frame is not self._latest or self._view is None:
                return None
            return {**self._view, "subtitles": self._view["subtitles"].copy()}

    def frame(self, turn_id: str, played_frames: int) -> Frame | None:
        """Pass cumulative *played*, not queued, frames in this PCM's time base."""
        with self._lock:
            current = self._current
            if current is None or current.turn_id != turn_id:
                return None
            if type(played_frames) is not int or played_frames < 0:
                raise ValueError("expected a non-negative integer playback position")
            if played_frames <= current.played:
                return None
            first = current.played == 0
            total = len(current.pcm) // 2
            current.played = min(played_frames, total)
            if current.played == total:
                self._current = None
                return self._publish(current, "end")
            return self._publish(current, "start" if first else "frame")

    def _reset(self, turn_id: str, event: str) -> Frame | None:
        with self._lock:
            current = self._current
            if current is None or current.turn_id != turn_id:
                return None
            self._current = None
            return self._publish(current, event)

    def cancel(self, turn_id: str) -> Frame | None:
        return self._reset(turn_id, "cancel")

    def stop(self, turn_id: str) -> Frame | None:
        return self._reset(turn_id, "stop")
