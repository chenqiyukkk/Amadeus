"""Tests never synthesize or play audio. The manual --check verifies installed voices."""

import asyncio
import io
import sys
import unittest
from types import SimpleNamespace
from unittest.mock import patch

if __package__:
    from . import japanese_tts as tts
else:
    import japanese_tts as tts


class Engine:
    def __init__(self, *, block=False, code=0):
        self.returncode = None
        self.started = asyncio.Event()
        self.done = asyncio.Event()
        self.code = code
        if not block:
            self.done.set()

    async def communicate(self, data):
        self.data = data
        self.started.set()
        await self.done.wait()
        self.returncode = self.code
        audio = tts.Audio(b"\x01\x00" * 400, 16000, "Test")
        return b"Test\n" + audio.wav(), None

    def kill(self):
        self.code = -1
        self.done.set()


class VoiceTests(unittest.IsolatedAsyncioTestCase):
    async def test_only_japanese_field_goes_to_engine(self):
        engine = Engine()
        reply = SimpleNamespace(text="中文只显示。", speech_ja="今朝は晴れですね。", speech_zh="未选台词。")
        with patch.object(tts, "_start", return_value=engine) as start:
            audio = await tts.synthesize(reply)
            start.assert_awaited_once_with("ja-JP")
        self.assertEqual(engine.data, reply.speech_ja.encode())
        self.assertEqual((audio.voice, audio.sample_rate, audio.duration), ("Test", 16000, 0.025))
        self.assertEqual(audio.wav()[44:], audio.pcm)

    async def test_explicit_mandarin_uses_only_selected_field(self):
        engine = Engine()
        reply = {"text": "只作字幕", "speech_ja": "はい。", "speech_zh": "好的。"}
        with (patch.object(tts, "_start", return_value=engine) as start,
              patch.object(tts, "_cached") as cache):
            await tts.synthesize(reply, language="zh-CN")
            start.assert_awaited_once_with("zh-CN")
            cache.assert_not_called()
        self.assertEqual(engine.data, "好的。".encode())

    async def test_missing_or_mismatched_chinese_never_starts(self):
        with patch.object(tts, "_start") as start:
            for line in (None, "Hello", "こんにちは", "你好です", "<speak>你好</speak>", "好" * 241):
                with self.assertRaises(ValueError):
                    await tts.synthesize({"text": "字幕", "speech_zh": line}, language="zh-CN")
            for lang in ("zh-CN", "en-US", None):
                with self.assertRaises(ValueError):
                    await tts.synthesize({"text": "字幕", "speech_ja": "はい。"}, language=lang)
            start.assert_not_called()

    async def test_invalid_or_missing_never_starts(self):
        with patch.object(tts, "_start") as start:
            for line in (None, [], "中文", "日本語", "ー", "あ" * 241, "お\x00は", "<speak>こんにちは</speak>"):
                with self.assertRaises(ValueError):
                    await tts.synthesize({"text": "字幕", "speech_ja": line})
            with self.assertRaises(ValueError):
                await tts.synthesize({"text": "こんにちは"})
            start.assert_not_called()

    async def test_no_voice_or_provider_no_fallback(self):
        for language in ("zh-CN", "ja-JP"):
            with patch.object(tts, "_start", return_value=Engine(code=3)) as start:
                with self.assertRaisesRegex(tts.TTSUnavailable, "unavailable"):
                    await tts.synthesize({"speech_ja": "あ" * 240, "speech_zh": "中" * 240}, language=language)
                start.assert_awaited_once_with(language)

    async def test_cancellation_reaps_worker(self):
        engine = Engine(block=True)
        with patch.object(tts, "_start", return_value=engine):
            task = asyncio.create_task(tts.synthesize({"speech_ja": "はい。"}))
            await asyncio.wait_for(engine.started.wait(), 1)
            task.cancel()
            with self.assertRaises(asyncio.CancelledError):
                await task
        self.assertEqual(engine.returncode, -1)

    async def test_timeout_reaps_worker(self):
        engine = Engine(block=True)
        with patch.object(tts, "_start", return_value=engine):
            with self.assertRaises(TimeoutError):
                await tts.synthesize({"speech_ja": "はい。"}, timeout=0.05)
        self.assertEqual(engine.returncode, -1)

    def test_invalid_pcm(self):
        for raw in (b"", tts.Audio(bytes(500), 16000, "Test").wav(),
                    tts.Audio(b"\x01\x00" * 480001, 16000, "Test").wav()):
            with self.assertRaises(tts.TTSUnavailable):
                tts._read_audio(b"Test\n" + raw)

    def test_pipe_single_field_and_no_echo(self):
        for data in ('{"text":"private"}', '{"speech_ja":"はい","text":"private"}',
                     '{"speech_ja":"はい","speech_zh":"好的"}', '{"speech_zh":"你好です"}',
                     '{"speech_zh":"好","speech_zh":"好"}', '{"speech_zh":"中文","text":"private"}',
                     '{"speech_ja":"はい","speech_ja":"private"}', '{"speech_ja":"private"}'):
            source = SimpleNamespace(buffer=io.BytesIO(data.encode()))
            output = SimpleNamespace(buffer=io.BytesIO())
            with (patch.object(sys, "argv", ["tts", "--pipe"]), patch.object(sys, "stdin", source),
                  patch.object(sys, "stdout", output), patch.object(sys, "stderr", io.StringIO()) as errors,
                  patch.object(tts, "_start") as start, patch.object(tts, "_cached") as cache):
                self.assertEqual(tts.main(), 2)
                self.assertEqual(output.buffer.getvalue(), b"")
                self.assertNotIn("private", errors.getvalue())
                start.assert_not_called()
                cache.assert_not_called()

    def test_pipe_cache_hit_and_miss(self):
        cached = tts.Audio(b"\x02\x00" * 32, 16000, "Fixture")
        for key, line, lang in (("speech_zh", "好。", "zh-CN"), ("speech_ja", "はい。", "ja-JP")):
            for hit in (cached, None):
                source = SimpleNamespace(buffer=io.BytesIO(('{"%s":"%s"}' % (key, line)).encode()))
                output = SimpleNamespace(buffer=io.BytesIO())
                with (patch.object(sys, "argv", ["tts", "--pipe"]), patch.object(sys, "stdin", source),
                      patch.object(sys, "stdout", output), patch.object(tts, "_cached", return_value=hit) as cache,
                      patch.object(tts, "_start", return_value=Engine()) as start):
                    self.assertEqual(tts.main(), 0)
                    cache.assert_called_once_with({key: line})
                    if hit:
                        self.assertEqual(output.buffer.getvalue(), cached.wav())
                        start.assert_not_called()
                    else:
                        self.assertTrue(output.buffer.getvalue().startswith(b"RIFF"))
                        start.assert_awaited_once_with(lang)
