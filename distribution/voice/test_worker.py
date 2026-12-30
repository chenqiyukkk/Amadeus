"""CPU worker contract. Runs without a model, desktop, provider or audio device."""
import io
import json
import struct
import unittest
import wave

from distribution.voice import worker


def frame(key, text):
    return (json.dumps({key: text}, ensure_ascii=False) + "\n").encode()


class SpeechProtocol(unittest.TestCase):
    def run_worker(self, payload, model):
        sink = io.BytesIO()
        code = worker.serve(io.BytesIO(payload), sink, lambda: model)
        return code, io.BytesIO(sink.getvalue())

    def test_two_languages_use_one_voice_and_can_resume(self):
        calls = []

        class Engine:
            def prepare(self, locale):
                calls.append(("prepare", locale))

            def resume(self):
                calls.append(("resume",))

            def park(self, light):
                calls.append(("park", light))

            def synthesize(self, text, locale):
                calls.append((text, locale))
                return b"\x01\x00" * 2400

        ja = "窓を開けてみましょう。"
        zh = "把窗户打开吧。"
        code, sink = self.run_worker(frame("speech_ja", ja) + b"@park-light\n" + frame("speech_zh", zh), Engine())
        self.assertEqual(code, 0)
        self.assertEqual(calls, [(ja, "ja-JP"), ("park", True), ("resume",), ("prepare", "zh-CN"), (zh, "zh-CN")])
        for index in range(2):
            if index:
                self.assertEqual(struct.unpack("<I", sink.read(4))[0], worker.PARKED)
            header, = struct.unpack("<I", sink.read(4))
            self.assertEqual(header & worker.READY, worker.READY)
            with wave.open(io.BytesIO(sink.read(header ^ worker.READY))) as clip:
                self.assertEqual(clip.getparams()[:4], (1, 2, 48000, 2400))
        self.assertEqual(sink.read(), b"")

    def test_invalid_input_never_starts_the_engine(self):
        bad = [b'{"speech_zh":"one","speech_zh":"two"}\n', b"@park\n", b"x" * 4097,
               frame("speech_ja", "abc"), frame("speech_zh", "かな"), frame("speech_zh", "句" * 241)]
        for payload in bad:
            loaded = []
            sink = io.BytesIO()
            code = worker.serve(io.BytesIO(payload), sink, lambda: loaded.append(True))
            self.assertEqual((code, sink.getvalue(), loaded), (1, bytes(4), []))

    def test_errors_or_silence_never_become_playback(self):
        class Broken:
            def synthesize(self, text, locale):
                raise RuntimeError("synthetic marker")

        class Silent:
            def synthesize(self, text, locale):
                return bytes(4800)

        for model in (Broken(), Silent()):
            code, sink = self.run_worker(frame("speech_ja", "お元気ですか。"), model)
            self.assertEqual((code, sink.read()), (1, bytes(4)))


if __name__ == "__main__":
    unittest.main()
