"""Pure in-memory PCM fixtures. No playback, recording, HTTP server or TTS."""

import json
import struct
import unittest

if __package__:
    from .lipsync import LipSync
else:
    from lipsync import LipSync


RATE = 16000
BLOCK = RATE // 50


def pcm(*levels, rate=RATE):
    # Non-musical constant-level test blocks of exactly 20 ms each.
    return b"".join(struct.pack("<h", value) * (rate // 50) for value in levels)


def reply(**changes):
    data = {
        "turn_id": "turn-a", "text": "你好，今天想聊什么？",
        "speech_ja": "こんにちは。今日は何を話そうか？", "language": "zh",
        "speech_language": "ja-JP", "subtitle_position": "bottom",
        "state": "speaking", "action": "wave", "emotion": "curious",
        "source": "mock", "fallback": None, "proposal": None, "playback_allowed": True,
    }
    data.update(changes)
    data.setdefault("speech_zh", data["text"])
    data.setdefault("subtitles", {"zh": data["text"], "ja": data["speech_ja"]})
    return data


class LipSyncTests(unittest.TestCase):
    def setUp(self):
        self.sync = LipSync()
        self.ticket = self.sync.reserve()

    def bind(self, final=None, audio=None, rate=RATE):
        result = self.sync.start(final if final is not None else reply(),
                                 audio if audio is not None else pcm(0, 3200, 0, 25000),
                                 rate, ticket=self.ticket)
        self.assertTrue(result)

    def assert_idle(self, frame, event):
        self.assertEqual(frame["event"], event)
        self.assertEqual(frame["subtitle_position"], "bottom")
        self.assertEqual(frame["state"], "idle")
        self.assertEqual(frame["emotion"], "neutral")
        self.assertEqual(frame["action"], "none")
        self.assertEqual(frame["mouth_open"], 0.0)
        self.assertEqual((frame["text"], frame["speech_ja"]), ("", ""))
        self.assertEqual((frame["speech_language"], frame["speech_zh"]), ("", ""))
        self.assertEqual(frame["subtitles"], {"zh": "", "ja": ""})
        self.assertEqual(self.sync.display_fields(frame)["subtitles"], {"zh": "", "ja": ""})

    def test_turn_or_sse_final_pairs_text_with_speech_without_forwarding_metadata(self):
        data = reply(source="openai", fallback="host-only")
        self.bind(json.loads(json.dumps(data)))
        self.assertIsNone(self.sync.frame("turn-a", 0))
        first = self.sync.frame("turn-a", BLOCK)
        self.assertEqual(first["event"], "start")
        self.assertEqual(first["action"], "wave")
        self.assertEqual(first["mouth_open"], 0.0)
        voiced = self.sync.frame("turn-a", BLOCK * 2)
        self.assertEqual(voiced["event"], "frame")
        self.assertEqual(voiced["action"], "none")
        self.assertTrue(0 < voiced["mouth_open"] < 1)
        for frame in (first, voiced):
            self.assertEqual(frame["subtitle_position"], "bottom")
            for key in ("turn_id", "text", "speech_ja", "speech_zh", "subtitles", "speech_language",
                        "emotion", "language", "state"):
                self.assertEqual(frame[key], data[key])
            self.assertNotIn("proposal", frame)
            self.assertNotIn("host-only", json.dumps(frame))
            self.assertNotIn("pcm", frame)

    def test_choice_of_voice_keeps_both_original_subtitles(self):
        for locale, key in (("zh-CN", "zh"), ("ja-JP", "ja")):
            with self.subTest(locale=locale):
                self.ticket = self.sync.reserve()
                data = reply(speech_language=locale)
                target = self.sync.speech_target(data, ticket=self.ticket)
                self.assertEqual(target, (locale, data["subtitles"][key]))
                self.bind(data)
                frame = self.sync.frame("turn-a", BLOCK)
                self.assertEqual(frame["language"], "zh")
                self.assertEqual(frame["speech_language"], locale)
                self.assertEqual(frame["subtitles"], {"zh": data["text"], "ja": data["speech_ja"]})
                self.assert_idle(self.sync.cancel("turn-a"), "cancel")
                self.assertIsNone(self.sync.display_fields(frame))
                self.assertIsNone(self.sync.speech_target(data, ticket=self.ticket))

    def test_previous_protocol_defaults_to_japanese_and_derives_both_lines(self):
        data = reply()
        for key in ("speech_zh", "subtitles", "speech_language", "playback_allowed"):
            del data[key]
        self.assertEqual(self.sync.speech_target(data, ticket=self.ticket), ("ja-JP", data["speech_ja"]))
        self.bind(data)
        frame = self.sync.frame("turn-a", BLOCK)
        self.assertEqual(frame["speech_zh"], data["text"])
        self.assertEqual(frame["subtitles"], {"zh": data["text"], "ja": data["speech_ja"]})

    def test_private_or_proposal_turn_denied_before_synthesis_and_playback(self):
        for data in (reply(playback_allowed=False), reply(playback_allowed=1),
                     reply(playback_allowed=None), reply(proposal={"id": "host-only"})):
            with self.assertRaises(ValueError):
                self.sync.speech_target(data, ticket=self.ticket)
            with self.assertRaises(ValueError):
                self.sync.start(data, pcm(0), RATE, ticket=self.ticket)
            self.assertIsNone(self.sync.frame("turn-a", 1))

    def test_pair_mismatch_or_swapped_languages_are_rejected(self):
        pair = reply()["subtitles"]
        for data in (reply(speech_zh="另一句。"), reply(subtitles={"zh": pair["zh"]}),
                     reply(subtitles=None), reply(subtitles={**pair, "ja": "違う話。"}),
                     reply(subtitles={**pair, "zh": "另一句。"}),
                     reply(subtitles={**pair, "extra": "host-only"}),
                     reply(text=pair["ja"], speech_ja=pair["zh"]),
                     reply(text="<b>你好</b>"), reply(speech_ja="こんにちは\n。")):
            with self.assertRaises(ValueError):
                self.sync.start(data, pcm(0), RATE, ticket=self.ticket)

    def test_cannot_relabel_pcm_while_synthesis_is_pending(self):
        self.sync.speech_target(reply(), ticket=self.ticket)
        for data in (reply(turn_id="another"), reply(speech_language="zh-CN"),
                     reply(text="晚安。", speech_ja="おやすみ。")):
            with self.assertRaises(ValueError):
                self.sync.start(data, pcm(0), RATE, ticket=self.ticket)
        self.assertTrue(self.sync.cancel_pending(self.ticket))
        self.assertFalse(self.sync.start(reply(), pcm(0), RATE, ticket=self.ticket))

    def test_only_current_locally_issued_display_fields_are_exported(self):
        data = reply(fallback="host-only")
        self.bind(data)
        data["subtitles"]["zh"] = "host-only"
        first = self.sync.frame("turn-a", BLOCK)
        self.assertIsNone(self.sync.display_fields(first.copy()))
        first["subtitles"]["ja"] = "host-only"
        first["text"] = "host-only"
        view = self.sync.display_fields(first)
        self.assertEqual(set(view), {"text", "subtitles", "state", "action", "emotion", "mouth_open"})
        self.assertEqual(view["subtitles"], reply()["subtitles"])
        self.assertNotIn("host-only", json.dumps(view))
        view["subtitles"]["zh"] = "host-only"
        self.assertEqual(self.sync.display_fields(first)["subtitles"], reply()["subtitles"])
        next_frame = self.sync.frame("turn-a", 2 * BLOCK)
        self.assertIsNone(self.sync.display_fields(first))
        self.sync.reserve()
        self.assertIsNone(self.sync.display_fields(next_frame))

    def test_mouth_uses_only_played_pcm_and_is_independent_of_polling_rate(self):
        self.bind()
        sparse = LipSync()
        sparse.start(reply(source="clip"), pcm(0, 3200, 0, 25000), RATE, ticket=sparse.reserve())
        for position in range(1, 2 * BLOCK, 17):
            self.sync.frame("turn-a", position)
        for position in (2 * BLOCK, 3 * BLOCK, 4 * BLOCK - 1):
            a = self.sync.frame("turn-a", position)
            b = sparse.frame("turn-a", position)
            self.assertEqual(a["mouth_open"], b["mouth_open"])
            if position == 3 * BLOCK:
                self.assertEqual(a["mouth_open"], 0.0)
        self.assertEqual(a["mouth_open"], 1.0)

    def test_sample_rate_sign_and_noise_floor(self):
        for rate in (8000, 22050, 24000, 44100, 48000, 96000):
            with self.subTest(rate=rate):
                self.ticket = self.sync.reserve()
                self.bind(audio=pcm(-32768, 30, 32767, 0, rate=rate), rate=rate)
                values = [self.sync.frame("turn-a", i * (rate // 50))["mouth_open"]
                          for i in (1, 2, 3)]
                self.assertEqual(values, [1.0, 0.0, 1.0])

    def test_out_of_order_and_duplicate_frames_do_not_retrigger(self):
        self.bind()
        self.assertEqual(self.sync.frame("turn-a", BLOCK)["event"], "start")
        for position in (BLOCK, BLOCK - 1, 0):
            self.assertIsNone(self.sync.frame("turn-a", position))
        self.assertEqual(self.sync.frame("turn-a", BLOCK + 1)["action"], "none")

    def test_exact_end_and_device_overshoot_clear_once(self):
        for extra in (0, 100):
            self.ticket = self.sync.reserve()
            self.bind()
            self.sync.frame("turn-a", 2 * BLOCK)
            end = self.sync.frame("turn-a", 4 * BLOCK + extra)
            self.assert_idle(end, "end")
            self.assertEqual(end["played_frames"], 4 * BLOCK)
            self.assertEqual(end["total_frames"], 4 * BLOCK)
            self.assertIsNone(self.sync.frame("turn-a", 5 * BLOCK))
            self.assertIsNone(self.sync.stop("turn-a"))

    def test_cancel_and_stop_clear_both_captions_and_reject_future_frames(self):
        for name in ("cancel", "stop"):
            self.ticket = self.sync.reserve()
            self.bind()
            self.assertGreater(self.sync.frame("turn-a", 2 * BLOCK)["mouth_open"], 0)
            self.assert_idle(getattr(self.sync, name)("turn-a"), name)
            self.assertIsNone(self.sync.frame("turn-a", 3 * BLOCK))
            self.assertIsNone(self.sync.cancel("turn-a"))

    def test_replaced_turn_rejects_old_position_stop_and_audio_completion(self):
        self.bind()
        self.sync.frame("turn-a", 1)
        new = self.sync.reserve()
        self.assertFalse(self.sync.start(reply(), pcm(0), RATE, ticket=self.ticket))
        other = reply(turn_id="turn-b", text="晚安。", speech_ja="おやすみ。", action="nod")
        self.assertTrue(self.sync.start(other, pcm(8192, 0), RATE, ticket=new))
        self.assertIsNone(self.sync.frame("turn-a", 100000))
        self.assertIsNone(self.sync.stop("turn-a"))
        self.assertIsNone(self.sync.cancel("turn-a"))
        current = self.sync.frame("turn-b", BLOCK)
        self.assertEqual((current["text"], current["speech_ja"]), ("晚安。", "おやすみ。"))
        self.assertEqual(current["action"], "nod")

    def test_cancel_before_final_and_consume_ticket_once(self):
        self.assertTrue(self.sync.cancel_pending(self.ticket))
        self.assertFalse(self.sync.cancel_pending(self.ticket))
        self.assertFalse(self.sync.start(reply(), pcm(0), RATE, ticket=self.ticket))
        self.ticket = self.sync.reserve()
        self.bind()
        self.assertFalse(self.sync.start(reply(), pcm(0), RATE, ticket=self.ticket))
        self.assertFalse(self.sync.cancel_pending(self.ticket))

    def test_invalid_input_or_partial_caption_cannot_start(self):
        for data in ({"delta": "你"}, reply(state="idle"), reply(language="ja"),
                     reply(speech_language="en-US"), reply(subtitle_position="top"),
                     reply(turn_id=""), reply(speech_ja=None), reply(text="   "),
                     reply(emotion="bad"), reply(action="unknown")):
            with self.assertRaises(ValueError):
                self.sync.start(data, pcm(0), RATE, ticket=self.ticket)
        for audio, rate in ((b"", RATE), (b"x", RATE), (pcm(0), 0), (pcm(0), True)):
            with self.assertRaises(ValueError):
                self.sync.start(reply(), audio, rate, ticket=self.ticket)
        self.bind()
        for position in (-1, 0.01, True):
            with self.assertRaises(ValueError):
                self.sync.frame("turn-a", position)


if __name__ == "__main__":
    unittest.main()
