"""Silent ja-JP and zh-CN synthesis. Only --pipe exports audio, via stdout."""

import asyncio
import io
import json
import os
import re
import subprocess
import sys
import wave
from dataclasses import dataclass, field
from pathlib import Path


_FIELDS = {"ja-JP": "speech_ja", "zh-CN": "speech_zh"}
_SAMPLES = {"ja-JP": "朝の空は青いですね。", "zh-CN": "早晨的天空真蓝啊。"}


class TTSUnavailable(RuntimeError):
    def __init__(self):
        super().__init__("local female voice unavailable")


@dataclass(frozen=True)
class Audio:
    pcm: bytes = field(repr=False)
    sample_rate: int
    voice: str

    @property
    def duration(self):
        return len(self.pcm) / (2 * self.sample_rate)

    def wav(self) -> bytes:
        buffer = io.BytesIO()
        with wave.open(buffer, "wb") as output:
            output.setparams((1, 2, self.sample_rate, 0, "NONE", "not compressed"))
            output.writeframes(self.pcm)
        return buffer.getvalue()


def _read_audio(data):
    name, _, raw = data.partition(b"\n")
    try:
        voice = name.decode("utf-8")
        if not 1 <= len(voice) <= 128 or not voice.isprintable():
            raise TTSUnavailable()
        with wave.open(io.BytesIO(raw), "rb") as src:
            rate, frames = src.getframerate(), src.getnframes()
            if (src.getnchannels() != 1 or src.getsampwidth() != 2 or src.getcomptype() != "NONE"
                    or not 16000 <= rate <= 48000 or not 0 < frames <= rate * 30):
                raise TTSUnavailable()
            pcm = src.readframes(frames)
            if len(pcm) != frames * 2 or not any(pcm):
                raise TTSUnavailable()
            return Audio(pcm, rate, voice)
    except (ValueError, EOFError, wave.Error, OSError):
        raise TTSUnavailable() from None


async def _start(language):
    if sys.platform != "win32":
        raise TTSUnavailable()
    # Do not forward the host's API credentials or search PATH for an executable.
    env = {k: os.environ[k] for k in ("SystemRoot", "WINDIR", "SystemDrive", "LOCALAPPDATA",
                                        "USERPROFILE", "TEMP", "TMP") if k in os.environ}
    exe = Path(env["SystemRoot"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    return await asyncio.create_subprocess_exec(
        str(exe), "-NoLogo", "-NoProfile", "-NonInteractive", "-File",
        str(Path(__file__).resolve().with_suffix(".ps1")), "-Language", language, env=env,
        stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE,
        stderr=asyncio.subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW,
    )


def _line(reply, language):
    if type(language) is not str or language not in _FIELDS:
        raise ValueError("unsupported voice language")
    field_name = _FIELDS[language]
    line = reply.get(field_name) if isinstance(reply, dict) else getattr(reply, field_name, None)
    if (type(line) is not str or not 1 <= len(line) <= 240
            or any(c in "<>" or (not c.isprintable() and c != "　") for c in line)):
        raise ValueError(f"invalid {field_name}")
    kana = re.search("[ぁ-ゖァ-ヺｦ-ﾝ]", line)
    if (language == "ja-JP" and not kana) or (language == "zh-CN" and (kana or not re.search("[一-鿿]", line))):
        raise ValueError(f"invalid {field_name}")
    return line


async def synthesize(reply, *, timeout=6.0, language="ja-JP") -> Audio:
    """Read only the requested voice field. Cancel the task to stop synthesis."""
    line = _line(reply, language)
    if type(timeout) not in (float, int) or not 0 < timeout <= 30:
        raise ValueError("invalid synthesis timeout")
    try:
        async with asyncio.timeout(timeout):
            proc = await _start(language)
            transfer = asyncio.create_task(proc.communicate(line.encode("utf-8")))
            try:
                data, _ = await asyncio.shield(transfer)
            except asyncio.CancelledError:
                if proc.returncode is None:
                    try:
                        proc.kill()
                    except ProcessLookupError:
                        pass
                await asyncio.gather(transfer, return_exceptions=True)
                raise
            if proc.returncode != 0:
                raise TTSUnavailable()
            return _read_audio(data)
    except TimeoutError:
        raise
    except OSError:
        raise TTSUnavailable() from None


def _one_field(pairs):
    if len(pairs) != 1 or pairs[0][0] not in _FIELDS.values():
        raise ValueError("expected exactly one voice field")
    return dict(pairs)


def _cached(reply):
    try:
        if __package__:
            from .phrase_cache import cached_line
        else:
            from phrase_cache import cached_line
    except ImportError:
        return None
    return cached_line(reply)


def main():
    args = sys.argv[1:]
    check = args == ["--check"] or (len(args) == 2 and args[0] == "--check" and args[1] in _FIELDS)
    if not check and args != ["--pipe"]:
        print("Usage: japanese_tts.py --check [ja-JP|zh-CN] | --pipe", file=sys.stderr)
        return 2
    language = "ja-JP"
    try:
        audio = None
        if check:
            if len(args) == 2:
                language = args[1]
            reply = {_FIELDS[language]: _SAMPLES[language]}
        else:
            raw = sys.stdin.buffer.read(4097)
            if len(raw) > 4096:
                return 2
            reply = json.loads(raw.decode("utf-8-sig"), object_pairs_hook=_one_field)
            if type(reply) is not dict:
                return 2
            language = "zh-CN" if "speech_zh" in reply else "ja-JP"
            _line(reply, language)
            audio = _cached(reply)
        if audio is None:
            audio = asyncio.run(synthesize(reply, language=language))
        if check:
            print(f"{language} {audio.voice}, {audio.sample_rate} Hz, {len(audio.pcm)} PCM bytes")
        else:
            sys.stdout.buffer.write(audio.wav())
        return 0
    except (ValueError, RecursionError):
        return 2
    except TimeoutError:
        print(f"{language} timeout", file=sys.stderr)
        return 4
    except (TTSUnavailable, OSError):
        print(f"{language} unavailable", file=sys.stderr)
        return 3


if __name__ == "__main__":
    raise SystemExit(main())
