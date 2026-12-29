"""Offline contract checks with synthetic PCM only. No device or synthesis."""
import asyncio
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

if __package__:
    from . import brain, clips, voice_session as voice
else:
    import brain
    import clips
    import voice_session as voice


AUDIO = voice.Audio(b"\x00\x10\x00\xf0" * 8000, 16000, "test")


class ChannelChecks(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.line = await brain.MockBrain().reply("午饭", [])
        self.final = {**self.line.payload(), "speech_ja": self.line.speech_ja, "language": "zh",
                      "emotion": self.line.emotion, "speech_language": "ja-JP", "turn_id": "a" * 32,
                      "subtitle_position": "bottom", "source": "mock", "proposal": None}
        self.synthesize = self.enterContext(patch.object(voice, "synthesize", return_value=AUDIO))
        self.channel = voice.VoiceSession(system_voice=True)

    async def test_ordinary_conversation_chinese_and_japanese(self):
        bot = brain.MockBrain()
        for zh, ja, caption, spoken in (
            ("午饭", "お昼", "一起去", "一緒に行く"),
            ("你是谁", "自己紹介", "脑科学", "脳の研究"),
            ("实验室", "ラボ", "实验条件", "実験の条件"),
            ("时光机", "タイムマシン", "怎么验证", "どうやって確かめる"),
        ):
            reply = await bot.reply(zh, [])
            self.assertEqual(reply, await bot.reply(ja, []))
            self.assertIn(caption, reply.text)
            self.assertIn(spoken, reply.speech_ja)
            self.assertNotIn("Amadeus", reply.speech_ja)

    async def test_mute_or_proposal_never_synthesizes(self):
        silent = voice.VoiceSession()
        self.assertIsNone(await silent.prepare(silent.reserve(), self.final))
        ticket = self.channel.reserve()
        self.assertIsNone(await self.channel.prepare(ticket, dict(self.final, proposal={"id": "pending"})))
        self.assertTrue(self.channel.is_current(ticket))
        self.synthesize.assert_not_called()

    async def test_reject_preview_invalid_gesture_and_wrong_language_before_tts(self):
        for change in (dict(preview=True), dict(action="run"), dict(emotion="unknown"),
                       dict(source="file"), dict(text="你好ｱ"), dict(language="ja"),
                       dict(speech_ja="中文"), dict(speech_language="zh-CN")):
            with self.assertRaises(ValueError):
                await self.channel.prepare(self.channel.reserve(), dict(self.final, **change))
        self.synthesize.assert_not_called()

    async def test_speech_only_and_visible_fields(self):
        ch, tid = self.channel, self.final["turn_id"]
        ticket = ch.reserve()
        self.assertIs(await ch.prepare(ticket, self.final), AUDIO)
        self.synthesize.assert_awaited_once_with({"speech_ja": self.line.speech_ja})
        self.assertIsNone(ch.frame(tid, 0))
        start = voice.visual_fields(ch.frame(tid, 320))
        self.assertEqual(set(start), {"text", "action", "emotion", "state", "mouth_open"})
        self.assertGreater(start["mouth_open"], 0)
        self.assertEqual(start["text"], self.line.text)
        self.assertEqual(ch.frame(tid, 640)["action"], "none")
        self.assertEqual(ch.frame(tid, 16000)["event"], "end")
        self.assertFalse(ch.is_current(ticket))

    async def test_stale_and_interrupted_callbacks(self):
        ch, tid = self.channel, self.final["turn_id"]
        stale, ticket = ch.reserve(), ch.reserve()
        self.assertIsNone(await ch.prepare(stale, self.final))
        self.assertIs(await ch.prepare(ticket, self.final), AUDIO)
        self.assertIsNone(ch.interrupt(stale))
        self.assertEqual(ch.frame(tid, 320)["event"], "start")
        stopped = ch.interrupt(ticket)
        self.assertEqual((stopped["event"], stopped["text"], stopped["mouth_open"]), ("cancel", "", 0))
        self.assertIsNone(ch.frame(tid, 640))
        self.assertIsNone(ch.interrupt(ticket))

    async def test_pending_tts_is_cancelled_and_cannot_commit(self):
        started = asyncio.Event()

        async def slow(_):
            started.set()
            await asyncio.Event().wait()

        self.synthesize.side_effect = slow
        ticket = self.channel.reserve()
        task = asyncio.create_task(self.channel.prepare(ticket, self.final))
        await asyncio.wait_for(started.wait(), 2)
        self.channel.interrupt(ticket)
        with self.assertRaises(asyncio.CancelledError):
            await asyncio.wait_for(task, 2)
        self.assertFalse(self.channel.is_current(ticket))
        self.assertIsNone(self.channel.frame(self.final["turn_id"], 320))

    async def test_unavailable_or_long_keeps_caption_without_audio(self):
        self.synthesize.side_effect = [TimeoutError(), voice.TTSUnavailable(),
                                       voice.Audio(bytes(32_000 * 16), 16_000, "test")]
        for _ in range(3):
            ticket = self.channel.reserve()
            self.assertIsNone(await self.channel.prepare(ticket, self.final))
            self.assertTrue(self.channel.is_current(ticket))
            self.assertIsNone(self.channel.frame(self.final["turn_id"], 100))

    async def test_local_preapproved_clip_is_exact_and_detects_replacement(self):
        folder = self.enterContext(tempfile.TemporaryDirectory(dir=Path(__file__).parent))
        path = Path(folder) / "sample.wav"
        path.write_bytes(AUDIO.wav())
        ch = voice.VoiceSession(system_voice=True, catalog={"午饭": clips.read_clip(path, self.line)})
        final = dict(self.final, source="clip")
        for trigger, change in (("wrong", {}), ("午饭", {"speech_ja": "違う"}), ("午饭", {"text": "不匹配"})):
            with self.assertRaises(ValueError):
                await ch.prepare(ch.reserve(), dict(final, **change), trigger=trigger)
        result = await ch.prepare(ch.reserve(), final, trigger=" 午饭 ")
        self.assertEqual((result.pcm, result.voice), (AUDIO.pcm, "local-clip"))
        path.write_bytes(voice.Audio(bytes(32000), 16000, "test").wav())
        self.assertIsNone(await ch.prepare(ch.reserve(), final, trigger="午饭"))
        path.write_bytes(b"broken")
        self.assertIsNone(await ch.prepare(ch.reserve(), final, trigger="午饭"))
        self.synthesize.assert_not_called()
