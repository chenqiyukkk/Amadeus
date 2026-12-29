"""Optional, one-shot Windows recording and local transcription. No HTTP routes."""

import argparse
import asyncio
import importlib.util
import json
import os
import shutil
import subprocess
import sys
import threading
from contextlib import suppress
from dataclasses import dataclass, field
from pathlib import Path


RATE = 16_000
MAX_SECONDS = 15
DECODE_TIMEOUT = 90
_busy = threading.Lock()


class SpeechError(Exception):
    """Fixed error codes only. Never include device names, audio or transcript."""


@dataclass(frozen=True)
class SpeechDraft:
    language: str
    text: str = field(repr=False)


def _snapshot():
    root = Path.home() / ".cache/huggingface/hub/models--openai--whisper-small/snapshots"
    required = ("config.json", "generation_config.json", "model.safetensors",
                "preprocessor_config.json", "tokenizer.json", "tokenizer_config.json",
                "vocab.json", "merges.txt")
    for directory in sorted(root.glob("*")):
        if all((directory / f).is_file() for f in required):
            return directory
    return None


def _recorder():
    return shutil.which("ffmpeg.exe") if sys.platform == "win32" else None


def _runtime_found():
    return all(importlib.util.find_spec(name) is not None
               for name in ("numpy", "torch", "transformers", "safetensors"))


def manual_ready():
    return bool(_snapshot() and _runtime_found() and
                all(importlib.util.find_spec(name) for name in ("tokenizers", "huggingface_hub")))


def _validate_pcm(pcm, language):
    if language not in ("zh", "ja"):
        raise SpeechError("invalid_language")
    if (not isinstance(pcm, bytes) or len(pcm) % 2
            or not RATE // 2 <= len(pcm) <= RATE * 2 * MAX_SECONDS):
        raise SpeechError("invalid_pcm")
    # A simple near-silence guard, not voice activity detection.
    if not any(abs(sample) >= 300 for sample in memoryview(pcm).cast("h")):
        raise SpeechError("too_quiet")


def _environment():
    # Do not pass provider keys, FFREPORT, proxies or model download settings.
    # PyTorch uses getpass.getuser() to choose its local cache directory.
    keep = ("SYSTEMROOT", "WINDIR", "PATH", "USERPROFILE", "USERNAME", "USER", "HOME", "APPDATA",
            "LOCALAPPDATA", "TEMP", "TMP", "SYSTEMDRIVE", "PROGRAMFILES")
    env = {k: os.environ[k] for k in keep if k in os.environ}
    env.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1",
               CUDA_VISIBLE_DEVICES="-1", OMP_NUM_THREADS="2", MKL_NUM_THREADS="2",
               PYTHONIOENCODING="utf-8")
    return env


async def _run(args, timeout, *, payload=None, stage):
    try:
        child = await asyncio.create_subprocess_exec(
            *args, env=_environment(), creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
            stdin=subprocess.PIPE if payload is not None else subprocess.DEVNULL,
            stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
        )
        # Keep draining pipes while aborting the child. Dropping an await on a
        # thread running a recognizer would leave that recognizer alive.
        io = asyncio.create_task(child.communicate(payload))
        try:
            async with asyncio.timeout(timeout):
                output, _ = await asyncio.shield(io)
        finally:
            if child.returncode is None:
                with suppress(ProcessLookupError):
                    child.kill()
                with suppress(OSError):
                    await io
                await child.wait()
        if child.returncode:
            raise SpeechError(stage + "_failed")
        return output
    except TimeoutError:
        raise SpeechError(stage + "_timeout") from None
    except OSError:
        raise SpeechError(stage + "_failed") from None


def _decode(pcm, language):
    """Runs in a short-lived worker with no remote model identifier."""
    _validate_pcm(pcm, language)
    directory = _snapshot()
    if directory is None:
        raise SpeechError("missing_local_whisper")
    import numpy as np
    import torch
    from transformers import WhisperForConditionalGeneration, WhisperProcessor

    processor = WhisperProcessor.from_pretrained(str(directory), local_files_only=True)
    model = WhisperForConditionalGeneration.from_pretrained(
        str(directory), local_files_only=True, use_safetensors=True,
    ).eval()
    signal = np.frombuffer(pcm, dtype="<i2").astype(np.float32) / 32768
    inputs = processor(signal, sampling_rate=RATE, return_tensors="pt", return_attention_mask=True)
    with torch.inference_mode():
        tokens = model.generate(inputs.input_features, attention_mask=inputs.attention_mask,
                                language=language, task="transcribe", max_new_tokens=128,
                                do_sample=False)
    return processor.batch_decode(tokens, skip_special_tokens=True)[0].strip()


async def transcribe_pcm(pcm: bytes, language="zh") -> SpeechDraft:
    """Accept mono 16 kHz PCM16LE from a trusted native client, never a URL."""
    _validate_pcm(pcm, language)
    if not _snapshot():
        raise SpeechError("missing_local_whisper")
    result = await _run([sys.executable, "-B", str(Path(__file__).resolve()), "--_decode", language],
                        DECODE_TIMEOUT, payload=pcm, stage="decode")
    text = result.decode("utf-8", errors="replace").strip()
    if not text or len(text) > 2000 or "\x00" in text or "\ufffd" in text:
        raise SpeechError("invalid_draft")
    return SpeechDraft(language=language, text=text)


async def transcribe_sample(pcm: bytes, rate: int, language="ja") -> SpeechDraft:
    """Resample only the in-memory recognition copy of reviewed mono PCM16LE."""
    if (type(rate) is not int or not RATE <= rate <= 48000 or type(pcm) is not bytes
            or not rate // 2 <= len(pcm) <= rate * 2 * MAX_SECONDS or len(pcm) % 2):
        raise SpeechError("invalid_pcm")
    if rate != RATE:
        ffmpeg = _recorder()
        if not ffmpeg:
            raise SpeechError("missing_local_components")
        pcm = await _run([ffmpeg, "-nostdin", "-hide_banner", "-loglevel", "error",
                          "-protocol_whitelist", "pipe", "-f", "s16le", "-ac", "1", "-ar", str(rate),
                          "-i", "pipe:0", "-f", "s16le", "-ar", str(RATE), "pipe:1"],
                         5, payload=pcm, stage="resample")
    return await transcribe_pcm(pcm, language=language)


async def record_once(device, language="zh", seconds=5, *, confirmed=False) -> SpeechDraft:
    """Call only from an explicit native user gesture. Cancel the task to discard."""
    if confirmed is not True:
        raise SpeechError("confirmation_required")
    if (type(seconds) is not int or not 1 <= seconds <= MAX_SECONDS
            or language not in ("zh", "ja") or not isinstance(device, str)
            or not device.strip() or len(device) > 200 or not device.isprintable() or ":" in device):
        raise SpeechError("invalid_capture_options")
    ffmpeg = _recorder()
    if not ffmpeg or not _snapshot() or not _runtime_found():
        raise SpeechError("missing_local_components")
    if not _busy.acquire(blocking=False):
        raise SpeechError("busy")
    try:
        pcm = await _run([
            ffmpeg, "-nostdin", "-loglevel", "error", "-f", "dshow", "-i", "audio=" + device,
            "-t", str(seconds), "-vn", "-ac", "1", "-ar", str(RATE),
            "-c:a", "pcm_s16le", "-f", "s16le", "pipe:1",
        ], seconds + 3, stage="capture")
        return await transcribe_pcm(pcm, language)
    finally:
        _busy.release()


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--check", action="store_true", help="inspect files only (default)")
    mode.add_argument("--record-once", action="store_true", help="confirm a single microphone capture")
    mode.add_argument("--pcm-stdin", action="store_true", help="read PCM16LE 16 kHz mono from stdin")
    mode.add_argument("--_decode", choices=("zh", "ja"), help=argparse.SUPPRESS)
    parser.add_argument("--device", help="Windows microphone display name")
    parser.add_argument("--seconds", type=int, default=5)
    parser.add_argument("--language", choices=("zh", "ja"), default="zh")
    args = parser.parse_args()
    if args._decode:
        try:
            pcm = sys.stdin.buffer.read(RATE * 2 * MAX_SECONDS + 1)
            sys.stdout.buffer.write(_decode(pcm, args._decode).encode("utf-8"))
            return 0
        except Exception:
            return 1
    try:
        if args.record_once:
            draft = asyncio.run(record_once(args.device, args.language, args.seconds, confirmed=True))
        elif args.pcm_stdin:
            pcm = sys.stdin.buffer.read(RATE * 2 * MAX_SECONDS + 1)
            draft = asyncio.run(transcribe_pcm(pcm, args.language))
        else:
            print(json.dumps({"ffmpeg_found": bool(_recorder()), "whisper_small_cached": bool(_snapshot()),
                              "python_modules_found": _runtime_found(), "microphone_open": False}))
            return 0
        # The local caller must keep stdout private and ask before submitting.
        print(json.dumps({"type": "draft", "language": draft.language, "text": draft.text,
                          "requires_confirmation": True}))
        return 0
    except SpeechError as exc:
        print(json.dumps({"error": str(exc)}))
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
