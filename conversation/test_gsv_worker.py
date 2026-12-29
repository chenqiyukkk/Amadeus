"""Private framing tests. No weights, network or audio device."""
import io
import json
import struct
import threading
import unittest
import wave
from concurrent.futures import Future
from unittest.mock import patch

if __package__:
    from . import gsv_worker as worker
else:
    import gsv_worker as worker


def pack(value):
    return json.dumps(value, ensure_ascii=False).encode() + b"\n"


def read(sink):
    (flags,) = struct.unpack("<I", sink.read(4))
    with wave.open(io.BytesIO(sink.read(flags & 0x7fffffff))) as f:
        assert (f.getframerate(), f.getsampwidth(), f.getnchannels()) == (48000, 2, 1)
        return flags >> 31, f.readframes(f.getnframes())


class WorkerTest(unittest.TestCase):
    def test_checked_reference_and_cuda_headroom(self):
        # Both the exact length and the pinned digest must match. The
        # unverified path must reserve space for the extra encoder.
        import hashlib
        import tempfile
        from pathlib import Path
        from unittest.mock import Mock
        if __package__:
            from . import gsv_engine as engine
        else:
            import gsv_engine as engine
        cuda = Mock()
        gib = 1024 ** 3
        cuda.mem_get_info.return_value = (4 * gib, 8 * gib)
        cuda.is_available.return_value = True
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            path = Path(folder).resolve()
            data = bytes(range(148)) * 8
            ref = path / "reference-v1.bin"
            with patch.object(engine, "_RUNTIME", path), patch.object(engine, "_TOKEN_HASH", hashlib.sha256(data).hexdigest()):
                for altered in (None, b"X" + data[1:], data + b"X", data[:-1]):
                    if altered is not None:
                        ref.write_bytes(altered)
                    self.assertIsNone(engine._load_tokens())
                    with self.assertRaises(RuntimeError):
                        engine._check_cuda(cuda, compact=engine._load_tokens() is not None)
                ref.write_bytes(data)
                self.assertEqual(engine._load_tokens(), data)
                engine._check_cuda(cuda, compact=engine._load_tokens() is not None)
        cuda.mem_get_info.return_value = (int(3.5 * gib), 8 * gib)
        with self.assertRaises(RuntimeError):
            engine._check_cuda(cuda, compact=True)
        cuda.mem_get_info.return_value = (5 * gib, 8 * gib)
        engine._check_cuda(cuda, compact=False)
        cuda.is_available.return_value = False
        with self.assertRaises(RuntimeError):
            engine._check_cuda(cuda, compact=True)

    def test_desktop_parks_and_restores_only_when_needed(self):
        calls = []
        class Model:
            def prepare(self, locale):
                calls.append(("prepare", locale))
            def park(self):
                calls.append("park")
            def resume(self):
                calls.append("resume")
            def synthesize(self, line, locale):
                calls.append(("speech", locale))
                return b"\x12\x00"*30
        def load():
            calls.append("load")
            return Model()
        cache = b"\x16\x00"*30
        def cached(line, locale):
            return cache if line == "准备好了。" else None
        packets = [pack({"speech_ja":"こんにちは。"}), b"@park\n", pack({"speech_zh":"准备好了。"}),
                   b"@warm-zh\n", b"@warm-zh\n", pack({"speech_zh":"明天见。"})]
        sink = io.BytesIO()
        self.assertEqual(worker.serve(io.BytesIO(b"".join(packets)), sink, load, cached), 0)
        sink.seek(0)
        self.assertEqual(read(sink)[0], 1)
        self.assertEqual(sink.read(4), struct.pack("<I", 0x20000000))
        self.assertEqual(read(sink), (0, cache))
        for _ in range(2):
            self.assertIn(struct.unpack("<I", sink.read(4))[0], (0x40000000,0x80000000))
        self.assertEqual(read(sink)[0], 1)
        self.assertEqual(calls, ["load", ("speech","ja-JP"), "park", "resume",
                                  ("prepare","zh-CN"), ("speech","zh-CN")])
        self.assertFalse(sink.read())

    def test_standby_is_private_no_model_no_probe(self):
        for message, reader in ((b"@park\n",False), (b"@park\n",True), (b"@warm-zh\n",True),
                                (b"@park \n",False),(b"@warm-zh\r\n",False)):
            sink = io.BytesIO()
            loads = []
            self.assertEqual(worker.serve(io.BytesIO(message), sink, lambda: loads.append(1),
                                          lambda *unused: None, reader=reader), 1)
            self.assertFalse(loads)
            self.assertEqual(sink.getvalue(), bytes(4))

    def test_desktop_poll_never_waits_for_load_or_synthesizes_a_probe(self):
        for eager in (False, True):
            with self.subTest(warm=eager):
                start = threading.Event()
                release = threading.Event()
                loads, calls, flushes = [], [], []

                class Model:
                    def synthesize(self, line, locale):
                        calls.append((line, locale))
                        return b"\x12\x00"*30

                def load():
                    loads.append(True)
                    start.set()
                    if not release.wait(4):
                        raise TimeoutError("status poll waited for the model")
                    return Model()

                class Sink(io.BytesIO):
                    def flush(self):
                        flushes.append(self.tell())
                        if len(flushes) == 3:  # The cached reply precedes model readiness.
                            if not start.wait(4):
                                raise TimeoutError("poll did not start the model")
                            release.set()

                dest = Sink()
                cached = b"\x01\x00"*20
                def cache(line, locale):
                    return cached if line == "你好。" else None
                raw = (b"@warm\n@warm\n" + pack({"speech_zh":"你好。"}) +
                       pack({"speech_zh":"新句子。"}) + b"@warm\n")
                try:
                    self.assertEqual(worker.serve(io.BytesIO(raw), dest, load, cache, warm=eager), 0)
                finally:
                    release.set()
                self.assertEqual(loads, [True])
                self.assertEqual(calls, [("新句子。", "zh-CN")])
                self.assertEqual(len(flushes), 5)
                self.assertEqual(flushes[:2], [4, 8])
                dest.seek(0)
                self.assertEqual(dest.read(8), struct.pack("<II", 0x40000000, 0x40000000))
                self.assertEqual(read(dest), (0, cached))
                self.assertEqual(read(dest), (1, b"\x12\x00"*30))
                self.assertEqual(dest.read(), struct.pack("<I", 0x80000000))

    def test_desktop_poll_failure_stops_before_the_next_request(self):
        failed = Future()
        failed.set_exception(RuntimeError("synthetic failure"))
        source = io.BytesIO(b"@warm\n@warm\n")
        dest = io.BytesIO()
        with patch.object(worker, "ThreadPoolExecutor") as executor:
            submit = executor.return_value.__enter__.return_value.submit
            submit.return_value = failed
            self.assertEqual(worker.serve(source, dest, self.fail, self.fail), 1)
            submit.assert_called_once()
        self.assertEqual(dest.getvalue(), bytes(4))
        self.assertEqual(source.read(), b"@warm\n")

    def test_desktop_poll_requires_the_exact_frame_and_is_not_a_reader_command(self):
        for frame, reader in ((b"@warm\n", True), (b"@warm", False), (b"@warm\r\n", False),
                              (b" @warm\n", False), (b"@warm \n", False)):
            with self.subTest(frame=frame, reader=reader):
                dest = io.BytesIO()
                with patch.object(worker, "ThreadPoolExecutor") as executor:
                    self.assertEqual(worker.serve(io.BytesIO(frame), dest, self.fail, self.fail,
                                                  reader=reader), 1)
                    executor.return_value.__enter__.return_value.submit.assert_not_called()
                self.assertEqual(dest.getvalue(), bytes(4))

    def test_han_only_japanese_requires_standalone_reader(self):
        frame = pack({"speech_ja":"東京駅"})
        with self.assertRaises(ValueError):
            worker.request(frame)
        self.assertEqual(worker.request(frame, reader=True), ("東京駅", "ja-JP"))

    def test_malformed_frame_does_not_consume_next(self):
        for frame in (b"[]\n", b'{"x":"1"}\n', b'{"speech_zh":42}\n', b"null\n",
                      b'{"speech_ja":"a","speech_ja":"b"}\n', b"[]",
                      b"\xff\n", b"x"*4097, pack({"speech_zh":"你\n好"}),
                      pack({"speech_zh":"こんにちは"}), pack({"speech_ja":"你好"}),
                      pack({"speech_zh":"打开/test"}), pack({"speech_zh":"我"*241})):
            with self.subTest(raw=frame[:30]), self.assertRaises(ValueError):
                worker.request(frame)
        source = io.BytesIO(b"{}\n" + pack({"speech_zh":"你好"}))
        dest = io.BytesIO()
        self.assertEqual(worker.serve(source, dest, self.fail, self.fail), 1)
        self.assertEqual(dest.getvalue(), bytes(4))
        self.assertTrue(source.read())

    def test_cache_without_dynamic_load(self):
        dest = io.BytesIO()
        raw = pack({"speech_ja":"またね。"})
        self.assertEqual(worker.serve(io.BytesIO(raw), dest, self.fail, lambda *a: b"\x01\x00"*80), 0)
        dest.seek(0)
        self.assertEqual(read(dest), (0, b"\x01\x00"*80))

    def test_serial_reuse(self):
        rendered = []
        class Stub:
            def __init__(self):
                rendered.append(threading.get_ident())
            def synthesize(self, text, locale):
                rendered.append((threading.get_ident(),text,locale))
                return b"\x12\x34"
        dest = io.BytesIO()
        raw = pack({"speech_zh":"你好"})+pack({"speech_ja":"そうね。"})
        self.assertEqual(worker.serve(io.BytesIO(raw), dest, Stub, lambda *a: None, True), 0)
        dest.seek(0)
        self.assertEqual([read(dest), read(dest)], [(1,b"\x12\x34")]*2)
        self.assertEqual(rendered[1:], [(rendered[0],"你好","zh-CN"),(rendered[0],"そうね。","ja-JP")])
        self.assertFalse(dest.read())

    def test_reader_warm_ack_never_sends_probe_or_changes_desktop_frames(self):
        dest = io.BytesIO()
        calls = []
        class Fake:
            def synthesize(self, line, locale):
                calls.append((line, locale))
                return bytes([len(calls), 0]) * 50
        raw = pack({"speech_zh":"新句子"})
        self.assertEqual(worker.serve(io.BytesIO(raw), dest, Fake, lambda *a: None,
                                      warm=True, reader=True), 0)
        dest.seek(0)
        self.assertEqual(dest.read(4), struct.pack("<I", 0x80000000))
        self.assertEqual(read(dest), (1, bytes([2, 0])*50))
        self.assertEqual(calls[1:], [("新句子", "zh-CN")])
        dest = io.BytesIO()
        self.assertEqual(worker.serve(io.BytesIO(raw), dest, lambda:None, self.fail,
                                      warm=True, reader=True), 1)
        self.assertEqual(dest.getvalue(), bytes(4))

    def test_corrupt_audio_is_not_forwarded(self):
        for pcm in (None, b"", bytes(20), b"\x01", b"\x01"*(48000*30+2)):
            with self.assertRaises(ValueError):
                worker.wave_bytes(pcm)


if __name__ == "__main__":
    unittest.main()
