"""Only synthetic bytes and doubles. Never switch on a real audio device."""

import asyncio
import subprocess
import unittest
from unittest.mock import AsyncMock, patch

if __package__:
    from . import speech_input as speech
else:
    import speech_input as speech


PCM = b"\x00\x00\x00\x03" * 8000


class InputTests(unittest.IsolatedAsyncioTestCase):
    def setUp(self):
        self.enterContext(patch.object(speech, "_snapshot", return_value="local"))
        self.enterContext(patch.object(speech, "_recorder", return_value="ffmpeg.exe"))
        self.enterContext(patch.object(speech, "_runtime_found", return_value=True))
        self.spawn = self.enterContext(patch.object(asyncio, "create_subprocess_exec", new_callable=AsyncMock))

    async def test_requires_explicit_confirmation_and_valid_options(self):
        for confirmation in (False, None, 1, "true"):
            with self.assertRaisesRegex(speech.SpeechError, "confirmation_required"):
                await speech.record_once("test", confirmed=confirmation)
        for options in ({"seconds": 0}, {"seconds": 16}, {"seconds": True},
                        {"language": "en"}, {"device": "a:video=b"}, {"device": " "}):
            with self.assertRaisesRegex(speech.SpeechError, "invalid_capture_options"):
                await speech.record_once(**{"device": "test", "confirmed": True, **options})
        with patch.object(speech, "_snapshot", return_value=None):
            with self.assertRaisesRegex(speech.SpeechError, "missing_local_components"):
                await speech.record_once("test", confirmed=True)
        self.spawn.assert_not_awaited()

    async def test_silence_and_invalid_pcm_never_reach_decoder(self):
        for pcm in (bytes(32000), b"abc", PCM + b"x", PCM * 16, "not PCM"):
            with self.assertRaises(speech.SpeechError):
                await speech.transcribe_pcm(pcm)
        self.spawn.assert_not_awaited()

    async def test_ja_and_zh_are_local_unsubmitted_drafts(self):
        for lang, phrase in (("ja", "おはよう"), ("zh", "早上好")):
            with patch.object(speech, "_run", side_effect=[PCM, phrase.encode()]) as runner:
                result = await speech.record_once("demo", lang, seconds=1, confirmed=True)
                capture, decode = runner.await_args_list
                args = capture.args[0]
                self.assertIn("audio=demo", args)
                self.assertEqual(args[args.index("-t") + 1], "1")
                self.assertEqual(args[-1], "pipe:1")
                self.assertEqual(decode.args[0][-1], lang)
                self.assertEqual(decode.kwargs["payload"], PCM)
                self.assertEqual((result.language, result.text), (lang, phrase))
                self.assertNotIn(phrase, repr(result))
        self.spawn.assert_not_awaited()

    async def test_cancel_capture_kills_child_and_does_not_queue_a_second_capture(self):
        started = asyncio.Event()
        stopped = asyncio.Event()

        class Child:
            returncode = None

            async def communicate(self, payload):
                started.set()
                await stopped.wait()
                return PCM, None

            def kill(self):
                self.returncode = -1
                stopped.set()

            async def wait(self):
                await stopped.wait()

        self.spawn.return_value = Child()
        task = asyncio.create_task(speech.record_once("test", confirmed=True))
        await asyncio.wait_for(started.wait(), 1)
        with self.assertRaisesRegex(speech.SpeechError, "busy"):
            await speech.record_once("another", confirmed=True)
        task.cancel()
        with self.assertRaises(asyncio.CancelledError):
            await asyncio.wait_for(task, 1)
        self.assertTrue(stopped.is_set())
        self.assertFalse(speech._busy.locked())
        self.assertEqual(self.spawn.await_count, 1)
        kwargs = self.spawn.await_args.kwargs
        self.assertEqual(kwargs["stderr"], subprocess.DEVNULL)
        self.assertNotIn("OPENAI_API_KEY", kwargs["env"])
        self.assertEqual(kwargs["env"]["HF_HUB_OFFLINE"], "1")

    async def test_expired_decoder_is_killed(self):
        stopped = asyncio.Event()
        child = self.spawn.return_value
        child.returncode = None
        child.kill = stopped.set

        async def pending(data):
            await stopped.wait()
            return b"late result", None

        child.communicate.side_effect = pending
        with patch.object(speech, "DECODE_TIMEOUT", 0.01):
            with self.assertRaisesRegex(speech.SpeechError, "decode_timeout"):
                await speech.transcribe_pcm(PCM)
        self.assertTrue(stopped.is_set())
        child.wait.assert_awaited_once()

    async def test_error_is_sanitized(self):
        self.spawn.side_effect = OSError("private device information")
        with self.assertRaisesRegex(speech.SpeechError, "^capture_failed$"):
            await speech.record_once("test", confirmed=True)
