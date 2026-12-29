"""Opt-in playback of locally supplied, pre-recorded lines. No synthesis."""

import asyncio
import hashlib
import json
import math
import re
import stat
import wave
from array import array
from dataclasses import dataclass
from pathlib import Path

if __package__:
    from .brain import ACTIONS, EMOTIONS, Reply, validate_pair
    from .streaming import unique_fields
else:
    from brain import ACTIONS, EMOTIONS, Reply, validate_pair
    from streaming import unique_fields


DIRECTORY = Path(__file__).resolve().parent / "clips"


@dataclass(frozen=True)
class Clip:
    path: Path
    reply: Reply
    duration: float
    peak: float
    rms: float
    rate: int
    fingerprint: bytes

    def samples(self):
        """Discard a replaced, corrupt or missing local recording until reloaded."""
        try:
            pcm, rate = read_pcm(self.path)
            if rate == self.rate and hashlib.sha256(pcm).digest() == self.fingerprint:
                return pcm
        except (OSError, EOFError, ValueError, wave.Error):
            pass
        raise OSError("clip unavailable") from None


def check_local(path):
    attrs = path.lstat()
    if path.is_symlink() or getattr(attrs, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
        raise ValueError("linked path")


def read_pcm(path):
    check_local(path.parent)
    check_local(path)
    if not path.is_file() or path.stat().st_size > 2 * 1024 * 1024:
        raise ValueError("invalid size")
    with wave.open(str(path), "rb") as source:
        rate = source.getframerate()
        frames = source.getnframes()
        if (source.getnchannels() != 1 or source.getsampwidth() != 2
                or source.getcomptype() != "NONE" or not 16000 <= rate <= 48000
                or not 0 < frames <= 15 * rate):
            raise ValueError("invalid WAV format")
        pcm = source.readframes(frames)
        if len(pcm) != 2 * frames:
            raise ValueError("truncated WAV")
    return pcm, rate


def read_clip(path, reply):
    pcm, rate = read_pcm(path)
    samples = array("h", pcm)  # Windows PCM16, little endian
    frames = len(samples)
    peak = max(map(abs, samples)) / 32768
    rms = math.sqrt(sum(s * s for s in samples) / frames) / 32768
    return Clip(path, reply, frames / rate, peak, rms, rate, hashlib.sha256(pcm).digest())


def load_catalog(directory=DIRECTORY):
    check_local(directory)
    manifest = directory / "catalog.json"
    check_local(manifest)
    if not manifest.is_file() or manifest.stat().st_size > 128 * 1024:
        raise ValueError("invalid catalog")
    entries = json.loads(manifest.read_text(encoding="utf-8-sig"), object_pairs_hook=unique_fields)
    if not isinstance(entries, list) or not 1 <= len(entries) <= 64:
        raise ValueError("invalid catalog")
    catalog = {}
    fields = {"trigger", "file", "text", "action", "language", "transcript", "emotion"}
    for entry in entries:
        if not isinstance(entry, dict) or entry.keys() != fields:
            raise ValueError("invalid entry")
        for value in entry.values():
            if not isinstance(value, str) or not value.strip() or len(value) > 500 or "\x00" in value:
                raise ValueError("invalid field")
            value.encode("utf-8")
        filename = entry["file"]
        trigger = entry["trigger"].strip()
        if not re.fullmatch(r"[A-Za-z0-9_-]{1,64}\.wav", filename):
            raise ValueError("invalid filename")
        if entry["action"] not in ACTIONS or trigger in catalog or entry["language"] != "ja-JP":
            raise ValueError("invalid mapping")
        validate_pair(entry["text"], entry["transcript"])
        emotion = entry["emotion"] if entry["emotion"] in EMOTIONS else "neutral"
        reply = Reply(entry["text"], entry["action"], emotion, source="clip",
                      speech_ja=entry["transcript"])
        catalog[trigger] = read_clip(directory / filename, reply)
    return catalog


class Player:
    """One local output channel. An unrelated session cannot stop its owner."""

    def __init__(self, catalog, sound):
        self.catalog = catalog
        self.sound = sound
        self.owner = None
        self.timer = None

    def _finish(self):
        self.owner = None
        self.timer = None

    def stop(self, session):
        if self.owner != session or self.owner is None:
            return False
        self.timer.cancel()
        self._finish()
        try:
            self.sound.PlaySound(None, 0)
            return True
        except (RuntimeError, OSError):
            return False

    def play(self, session, clip):
        if self.owner is not None:
            return
        sound = self.sound
        try:
            clip.samples()
            flags = sound.SND_FILENAME | sound.SND_ASYNC | sound.SND_NODEFAULT
            sound.PlaySound(str(clip.path), flags)
        except (OSError, RuntimeError, ValueError):
            return  # Keep the caption and gesture when audio is unavailable.
        self.owner = session
        self.timer = asyncio.get_running_loop().call_later(clip.duration, self._finish)
