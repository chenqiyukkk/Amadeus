"""In-memory MiniMax HTTP fixtures. No credentials, network or audio device."""

import asyncio
import json
import traceback
import unittest
from unittest.mock import MagicMock, patch

if __package__:
    from . import minimax_speech as speech
else:
    import minimax_speech as speech


KEY = "synthetic-no-credentials"
LINE = "实验内容已整理。"
PCM = b"\x01\x00\xf0\xff" * 100


def success():
    return {"base_resp": {"status_code": 0},
            "data": {"status": 2, "audio": PCM.hex()},
            "extra_info": {"audio_format": "pcm", "audio_sample_rate": 24000,
                           "audio_channel": 1, "audio_size": len(PCM)}}


class SpeechTests(unittest.IsolatedAsyncioTestCase):
    def setUp(self):
        self.session = self.enterContext(patch.object(speech.aiohttp, "ClientSession"))
        self.session.return_value.__aenter__.return_value = MagicMock()
        self.post = self.session.return_value.__aenter__.return_value.post
        self.post.return_value.__aenter__.return_value = MagicMock()
        self.response = self.post.return_value.__aenter__.return_value
        self.response.status = 200
        self.response.headers = {}
        self.raw = json.dumps(success()).encode()

        async def chunks(size):
            for index in range(0, len(self.raw), min(size, 127)):
                yield self.raw[index:index + min(size, 127)]

        self.response.content.iter_chunked.side_effect = chunks

    async def expect(self, expected, *, text=LINE, key=KEY):
        with self.assertRaises(speech.SpeechError) as failure:
            await speech.synthesize(text, key=key)
        error = failure.exception
        self.assertEqual(error.code, expected)
        self.assertEqual(str(error), expected)
        self.assertIsNone(error.__context__)
        rendered = "".join(traceback.format_exception(error))
        self.assertNotIn(KEY, rendered)
        self.assertNotIn(LINE, rendered)

    async def test_fixed_destination_and_pcm(self):
        self.assertEqual(await speech.synthesize(LINE, key=KEY), PCM)
        self.session.assert_called_once_with(trust_env=False, auto_decompress=False)
        self.post.assert_called_once()
        args, opts = self.post.call_args
        self.assertEqual(args, ("https://api.minimax.cn/v1/t2a_v2",))
        self.assertIs(opts["allow_redirects"], False)
        self.assertEqual(opts["headers"]["Authorization"], "Bearer " + KEY)
        self.assertEqual(opts["json"], {
            "model": "speech-2.8-turbo", "text": LINE, "stream": False, "output_format": "hex",
            "voice_setting": {"voice_id": "Chinese (Mandarin)_Gentle_Senior"},
            "audio_setting": {"format": "pcm", "sample_rate": 24000, "channel": 1},
        })
        self.assertEqual(await speech.synthesize("好" * 480, key=KEY), PCM)

    async def test_reject_invalid_input_before_network(self):
        for value in ("", " ", "好" * 481, "<#99#>", "句子\n", KEY, "\ud800", None, {"text": LINE}):
            await self.expect("invalid_text", text=value)
        for value in ("", " a", "token\r\nnew", "x" * 1025, "密钥", None):
            await self.expect("authentication", key=value)
        self.session.assert_not_called()

    async def test_http_errors_never_follow_or_retry(self):
        for status, expected in ((307, "rejected"), (401, "authentication"), (429, "rate_limit"),
                                 (402, "quota"), (503, "unavailable")):
            self.response.status = status
            self.response.headers = {"Location": "https://example.org/" + KEY}
            await self.expect(expected)
        self.assertEqual(self.post.call_count, 5)
        self.response.content.iter_chunked.assert_not_called()

    async def test_sanitized_provider_errors_and_exceptions(self):
        for status, expected in ((1004, "authentication"), (1008, "quota"), (1001, "timeout"),
                                 (1002, "rate_limit"), (1026, "rejected")):
            self.raw = json.dumps({"base_resp": {"status_code": status, "status_msg": KEY + LINE},
                                   "data": None}).encode()
            await self.expect(expected)
        self.post.side_effect = TimeoutError(KEY + LINE)
        await self.expect("timeout")
        self.post.side_effect = speech.aiohttp.ClientError(KEY + LINE)
        await self.expect("unavailable")

    async def test_incomplete_wrong_format_or_corrupt(self):
        for field, value in (("status", 1), ("audio", "https://example.org/audio"),
                             ("audio", "bad"), ("audio", "gggg"), ("audio", "0000"),
                             ("audio", "00" * len(PCM)), ("audio_format", "mp3"),
                             ("audio_sample_rate", 44100), ("audio_channel", 2), ("audio_size", 1)):
            doc = success()
            doc["data" if field in doc["data"] else "extra_info"][field] = value
            self.raw = json.dumps(doc).encode()
            await self.expect("invalid_audio")
        for self.raw in (b"{", b'{"x":0,"x":1}', b"[]", b"null"):
            await self.expect("invalid_audio")

    async def test_stream_limit_and_compression(self):
        with patch.object(speech, "_MAX_BODY", 150):
            await self.expect("invalid_audio")
        self.response.headers = {"Content-Encoding": "gzip"}
        await self.expect("invalid_audio")

    async def test_cancel_during_read_closes_resources(self):
        started = asyncio.Event()

        async def wait_for_data(size):
            started.set()
            await asyncio.Event().wait()
            yield b""

        self.response.content.iter_chunked.side_effect = wait_for_data
        task = asyncio.create_task(speech.synthesize(LINE, key=KEY))
        await asyncio.wait_for(started.wait(), 2)
        task.cancel()
        with self.assertRaises(asyncio.CancelledError):
            await task
        self.post.return_value.__aexit__.assert_awaited_once()
        self.session.return_value.__aexit__.assert_awaited_once()
        self.post.assert_called_once()


if __name__ == "__main__":
    unittest.main()
