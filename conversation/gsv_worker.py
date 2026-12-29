"""Owned, offline desktop child. Bounded JSON lines in, little-endian WAV frames out."""
import io
import json
import os
from pathlib import Path
import struct
import sys
import wave
from concurrent.futures import ThreadPoolExecutor

HERE = Path(__file__).resolve().parent
MAX_REQUEST = 4096
RATE = 48000


def request(raw, *, reader=False):
    if len(raw) > MAX_REQUEST or not raw.endswith(b"\n"):
        raise ValueError("bad frame")
    pairs = json.loads(raw.decode("utf-8"), object_pairs_hook=lambda x: tuple(x))
    if type(pairs) is not tuple or len(pairs) != 1:
        raise ValueError("bad object")
    field, line = pairs[0]
    locale = {"speech_ja": "ja-JP", "speech_zh": "zh-CN"}.get(field)
    if (not locale or type(line) is not str or not line.strip() or len(line) > 240
            or any(c in "<>:/\\" or (not c.isprintable() and c != "　") for c in line)):
        raise ValueError("bad line")
    import re
    kana = re.search("[ぁ-ゖァ-ヺｦ-ﾝ]", line)
    han = re.search("[㐀-䶿一-鿿]" if reader else "[一-鿿]", line)
    if ((locale == "ja-JP" and not kana and not (reader and han))
            or (locale == "zh-CN" and (kana or not han))):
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


def serve(source, sink, load, cached, warm=False, *, reader=False):
    # Cached lines need neither PyTorch imports nor a completed background warm-up.
    # CUDA loading and use stay on a single thread. The host queues only one chunk.
    with ThreadPoolExecutor(max_workers=1) as thread:
        model = thread.submit(load) if warm else None
        parked = prepared_zh = False

        def wake(previous, resume, chinese):
            engine = previous.result()
            if resume:
                engine.resume()
            if chinese:
                prepare = getattr(engine, "prepare", None)
                if prepare is not None:
                    prepare("zh-CN")
            return engine

        def ensure_ready(chinese=False):
            nonlocal model, parked, prepared_zh
            if model is None:
                model = thread.submit(load)
            if parked or (chinese and not prepared_zh):
                model = thread.submit(wake, model, parked, chinese and not prepared_zh)
                prepared_zh |= chinese
                parked = False

        if reader and warm:
            # Only the standalone reader negotiates this readiness frame. Run
            # a short private probe through the actual vocoder to initialise
            # CUDA kernels and the Chinese frontend. Never play or persist it.
            try:
                sample = thread.submit(model.result().synthesize, "准备好了。", "zh-CN").result()
                wave_bytes(sample)
                del sample
            except Exception:
                sink.write(bytes(4))
                sink.flush()
                return 1
            sink.write(struct.pack("<I", 0x80000000))
            sink.flush()
        while True:
            raw = source.readline(MAX_REQUEST + 1)
            if not raw:
                return 0
            if not reader and raw in (b"@park\n", b"@park-light\n"):
                # Only the desktop issues this after five minutes idle, under
                # the same exclusive lease as requests. No text is retained.
                try:
                    if parked or model is None or not model.done():
                        raise ValueError("not ready")
                    if raw == b"@park-light\n":
                        thread.submit(model.result().park, True).result()
                        prepared_zh = False
                    else:
                        thread.submit(model.result().park).result()
                    parked = True
                except Exception:
                    sink.write(bytes(4))
                    sink.flush()
                    return 1
                sink.write(struct.pack("<I", 0x20000000))
                sink.flush()
                continue
            if not reader and raw in (b"@warm\n", b"@warm-zh\n"):
                # A desktop poll has exactly one status word, no WAV payload.
                # Do not join the loader here: cached speech remains available.
                ensure_ready(raw == b"@warm-zh\n")
                if not model.done():
                    status = 0x40000000
                elif model.cancelled() or model.exception() is not None:
                    status = 0
                else:
                    status = 0x80000000
                sink.write(struct.pack("<I", status))
                sink.flush()
                if not status:
                    return 1
                continue
            try:
                line, locale = request(raw, reader=reader)
                pcm = cached(line, locale)
                if pcm is None:
                    ensure_ready()
                    pcm = thread.submit(model.result().synthesize, line, locale).result()
                data = wave_bytes(pcm)
            except Exception:
                sink.write(bytes(4))
                sink.flush()
                return 1
            # A cache reply can precede GPU initialization. Reserve the high bit
            # for readiness so the first dynamic line gets the cold-start budget.
            ready = not parked and model is not None and model.done() and model.exception() is None
            sink.write(struct.pack("<I", len(data) | (0x80000000 if ready else 0)) + data)
            sink.flush()
            del raw, line, data, pcm


def main():
    if sys.argv[1:] not in ([], ["--warm"], ["--reader"], ["--reader", "--warm"]):
        return 2
    # Preserve a private binary descriptor. Native libraries and progress bars
    # can write to either stdout or stderr, including during imports.
    with os.fdopen(os.dup(sys.stdout.fileno()), "wb") as sink:
        with open(os.devnull, "wb") as quiet:
            os.dup2(quiet.fileno(), 1)
            os.dup2(quiet.fileno(), 2)
        if os.name == "nt":
            import msvcrt
            msvcrt.setmode(sink.fileno(), os.O_BINARY)
            msvcrt.setmode(sys.stdin.fileno(), os.O_BINARY)
            system = Path(os.environ["SystemRoot"])
            torch_lib = Path(sys.prefix) / "Lib/site-packages/torch/lib"
            os.environ["PATH"] = os.pathsep.join(map(str, (system / "System32", system, torch_lib)))
        sys.path.insert(0, str(HERE))
        from gsv_cache import read_fixed

        def load():
            from gsv_engine import GsvEngine
            return GsvEngine()

        return serve(sys.stdin.buffer, sink, load, read_fixed, "--warm" in sys.argv,
                     reader="--reader" in sys.argv)


if __name__ == "__main__":
    raise SystemExit(main())
