"""Offline CPU voice process. See desktop/GsvPipe.cs for the wire protocol."""
import io
import json
import os
from pathlib import Path
import re
import struct
import sys
import wave
from concurrent.futures import ThreadPoolExecutor

HERE = Path(__file__).resolve().parent
MAX_REQUEST = 4096
RATE = 48000
READY = 0x80000000
LOADING = 0x40000000
PARKED = 0x20000000


def request(raw):
    """Accept exactly one field, including rejecting duplicate JSON keys."""
    if len(raw) > MAX_REQUEST or not raw.endswith(b"\n"):
        raise ValueError("bad frame")
    pairs = json.loads(raw.decode("utf-8"), object_pairs_hook=tuple)
    if type(pairs) is not tuple or len(pairs) != 1:
        raise ValueError("bad object")
    field, line = pairs[0]
    locale = {"speech_ja": "ja-JP", "speech_zh": "zh-CN"}.get(field)
    if (not locale or type(line) is not str or not line.strip()
            or len(line.encode("utf-16-le")) > 480
            or any(c in "<>:/\\" or (not c.isprintable() and c != "　") for c in line)):
        raise ValueError("bad line")
    kana = re.search("[ぁ-ゖァ-ヺｦ-ﾝ]", line)
    if ((locale == "ja-JP" and not kana)
            or (locale == "zh-CN" and (kana or not re.search("[一-鿿]", line)))):
        raise ValueError("bad locale")
    return line, locale


def wave_bytes(pcm):
    if (type(pcm) is not bytes or not 2 <= len(pcm) <= 30 * RATE
            or len(pcm) % 2 or not any(pcm)):
        raise ValueError("bad PCM")
    data = io.BytesIO()
    with wave.open(data, "wb") as f:
        f.setparams((1, 2, RATE, 0, "NONE", ""))
        f.writeframes(pcm)
    return data.getvalue()


def serve(source, sink, load, warm=False):
    def send(word, payload=b""):
        sink.write(struct.pack("<I", word) + payload)
        sink.flush()

    # The native host plays the fixed recordings directly. Only genuine
    # synthesis requests enter this thread. Polling must never block on loading.
    with ThreadPoolExecutor(max_workers=1) as pool:
        model = pool.submit(load) if warm else None
        parked = prepared_zh = False

        def wake(previous, resume, chinese):
            engine = previous.result()
            if resume:
                engine.resume()
            if chinese:
                engine.prepare("zh-CN")
            return engine

        def ensure_ready(chinese):
            nonlocal model, parked, prepared_zh
            if model is None:
                model = pool.submit(load)
            if parked or (chinese and not prepared_zh):
                model = pool.submit(wake, model, parked, chinese and not prepared_zh)
                prepared_zh |= chinese
                parked = False

        while True:
            raw = source.readline(MAX_REQUEST + 1)
            if not raw:
                return 0
            try:
                if raw in (b"@warm\n", b"@warm-zh\n"):
                    ensure_ready(raw == b"@warm-zh\n")
                    if model.done():
                        model.result()  # Propagate loader failure before accepting text.
                        send(READY)
                    else:
                        send(LOADING)
                    continue
                if raw in (b"@park\n", b"@park-light\n"):
                    if parked or model is None or not model.done():
                        raise ValueError("not ready")
                    light = raw == b"@park-light\n"
                    pool.submit(model.result().park, light).result()
                    if light:
                        prepared_zh = False
                    parked = True
                    send(PARKED)
                    continue
                line, locale = request(raw)
                ensure_ready(locale == "zh-CN")
                pcm = pool.submit(model.result().synthesize, line, locale).result()
                data = wave_bytes(pcm)
                send(READY | len(data), data)
                del raw, line, pcm, data
            except Exception:
                # Never pass through model exceptions, prompt text or native logs.
                send(0)
                return 1


def main():
    if sys.argv[1:] not in ([], ["--warm"]):
        return 2
    # stderr and stdout share the host pipe. Duplicate it privately before
    # loading third-party libraries, then silence both native descriptors.
    with os.fdopen(os.dup(sys.stdout.fileno()), "wb") as sink:
        with open(os.devnull, "wb") as quiet:
            os.dup2(quiet.fileno(), 1)
            os.dup2(quiet.fileno(), 2)
        if os.name == "nt":
            import msvcrt
            msvcrt.setmode(sink.fileno(), os.O_BINARY)
            msvcrt.setmode(sys.stdin.fileno(), os.O_BINARY)
        sys.path.insert(0, str(HERE))

        def load():
            from engine import GsvEngine
            return GsvEngine()

        return serve(sys.stdin.buffer, sink, load, "--warm" in sys.argv)


if __name__ == "__main__":
    raise SystemExit(main())
