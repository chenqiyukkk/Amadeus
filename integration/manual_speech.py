"""One-shot microphone worker. Only the two-stage native pipe can arm it."""

import asyncio
import ctypes as ct
import importlib.util
import json
import os
from pathlib import Path
import re
import stat
import sys
import time

if __name__ == "__main__":
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from conversation import speech_input as speech


SECONDS = 5
CAPACITY = speech.RATE * SECONDS * 2


class Format(ct.Structure):
    _pack_ = 1
    _fields_ = [("tag", ct.c_uint16), ("channels", ct.c_uint16), ("rate", ct.c_uint32),
                ("bytes_per_sec", ct.c_uint32), ("align", ct.c_uint16), ("bits", ct.c_uint16),
                ("extra", ct.c_uint16)]


class Header(ct.Structure):
    _fields_ = [("data", ct.c_void_p), ("length", ct.c_uint32), ("recorded", ct.c_uint32),
                ("user", ct.c_size_t), ("flags", ct.c_uint32), ("loops", ct.c_uint32),
                ("next", ct.c_void_p), ("reserved", ct.c_size_t)]


def join_job(name):
    # The actual Python interpreter joins before capture or spawning the model.
    # This also handles a venv launcher that starts a second python.exe.
    if not re.fullmatch(r"Local\\AmadeusSpeech-[0-9a-f]{32}", name):
        return False
    kernel = ct.WinDLL("kernel32")
    kernel.OpenJobObjectW.restype = ct.c_void_p
    handle = ct.c_void_p(kernel.OpenJobObjectW(1, False, name))  # JOB_OBJECT_ASSIGN_PROCESS
    if not handle.value:
        return False
    try:
        joined = kernel.AssignProcessToJobObject(handle, ct.c_void_p(-1))
    finally:
        # Only the host may keep the kill-on-close job handle open.
        closed = kernel.CloseHandle(handle)
    return bool(joined and closed)


def emit(stage, **fields):
    print(json.dumps({"type": stage, **fields}, ensure_ascii=True), flush=True)


def capture(winmm, notify):
    """One finite WinMM buffer, never refilled. No file or playback device."""
    def check(result):
        if result != 0:
            raise speech.SpeechError("capture_failed")

    handle = ct.c_void_p()
    wave = Format(1, 1, speech.RATE, speech.RATE * 2, 2, 16, 0)
    buffer = ct.create_string_buffer(CAPACITY)
    header = Header(ct.addressof(buffer), CAPACITY)
    args = handle, ct.byref(header), ct.sizeof(header)
    # WAVE_MAPPER | WAVE_MAPPED_DEFAULT_COMMUNICATION_DEVICE. Never try
    # another input if the user's default communications device is unavailable.
    check(winmm.waveInOpen(ct.byref(handle), ct.c_uint32(0xffffffff),
                           ct.byref(wave), None, None, 0x10))
    try:
        check(winmm.waveInPrepareHeader(*args))
        try:
            check(winmm.waveInAddBuffer(*args))
            try:
                check(winmm.waveInStart(handle))
                deadline = time.monotonic() + SECONDS + 0.5
                notify("recording")
                while not (header.flags & 1):  # WHDR_DONE
                    if time.monotonic() >= deadline:
                        raise speech.SpeechError("capture_timeout")
                    time.sleep(0.025)
            finally:
                check(winmm.waveInReset(handle))
        finally:
            check(winmm.waveInUnprepareHeader(*args))
    finally:
        check(winmm.waveInClose(handle))
    if header.recorded != CAPACITY:
        raise speech.SpeechError("capture_failed")
    return buffer.raw


def run_pipe(read, send):
    # Gate 1: private host and lifetime containment. No model loading,
    # microphone queries or microphone access on a plain script launch.
    line = read()
    if not line.startswith("check ") or not join_job(line[6:]):
        raise speech.SpeechError("isolation_failed")
    if (sys.version_info < (3, 11) or not speech._snapshot() or not speech._runtime_found() or
            not all(importlib.util.find_spec(name) for name in ("tokenizers", "huggingface_hub"))):
        raise speech.SpeechError("missing_local_components")
    send("ready")
    # Gate 2: host has rechecked the original foreground click and focus.
    language = {"record-once-zh-5": "zh", "record-once-ja-5": "ja"}.get(read())
    if language is None:
        raise speech.SpeechError("confirmation_required")
    pcm = capture(ct.WinDLL("winmm"), send)
    send("transcribing")
    draft = asyncio.run(speech.transcribe_pcm(pcm, language=language))
    send("draft", text=draft.text, language=draft.language, requires_confirmation=True)


def main():
    if (sys.platform != "win32" or len(sys.argv) != 1 or
            not all(stat.S_ISFIFO(os.fstat(fd).st_mode) for fd in (0, 1))):
        return 2
    try:
        # The host uses only ASCII, even under a legacy Windows console code page.
        run_pipe(lambda: sys.stdin.buffer.readline(128).decode("utf-8-sig").rstrip("\r\n"), emit)
        return 0
    except speech.SpeechError as exc:
        emit("error", code=str(exc))
    except Exception:
        emit("error", code="worker_failed")
    return 1


if __name__ == "__main__":
    sys.exit(main())
