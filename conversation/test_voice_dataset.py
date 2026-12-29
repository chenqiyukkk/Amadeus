"""Disposable non-musical PCM fixtures only. Never look in the user's voice_data."""

import asyncio
import json
import random
import tempfile
import unittest
import wave
from array import array
from pathlib import Path
from unittest.mock import patch

if __package__:
    from . import voice_dataset as data
else:
    import voice_dataset as data


def source(name, group=None, training=True, playback=True):
    return {"group": group or name, "file": name + ".wav",
            "rights": {"confirmed": True, "reference": "AUTH-fixture", "prepare": True,
                       "training": training, "playback": playback},
            "segments": [{"id": name, "speaker": "target", "speaker_checked": True,
                          "overlap": False, "music": False, "clean": True, "proofread": True,
                          "start_ms": 500, "end_ms": 3500, "language": "ja-JP",
                          "transcript": "テスト", "emotion": "neutral",
                          "clip": {"trigger": name, "text": "测试字幕", "action": "nod"}}]}


class DatasetTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory(dir=Path(__file__).parent)))
        self.audio = self.root / "source_audio"
        self.audio.mkdir()
        self.export = self.root / "exports" / "demo"

    def sound(self, name, seed=1, pcm=None):
        rng = random.Random(seed)
        if pcm is None:
            pcm = array("h", (rng.randint(-5000, 5000) for _ in range(64000))).tobytes()
        data._save_wav(self.audio / (name + ".wav"), 16000, pcm)
        return pcm

    def process(self, *sources, **options):
        manifest = {"target_speaker": "target", "sources": sources}
        (self.root / "manifest.json").write_text(json.dumps(manifest), encoding="utf-8")
        return data.prepare(self.root, **options)

    def test_unconfirmed_rights_rejected_before_opening_audio(self):
        for overrides in ({"reference": ""}, {"reference": "unknown"}, {"confirmed": 1},
                          {"prepare": False}, {"training": "yes"}, {"playback": None},
                          {"training": False, "playback": False}):
            src = source("a")
            src["rights"].update(overrides)
            with patch.object(data, "_cut") as cut:
                self.assertEqual(self.process(src)["rows"][0]["reason"], "missing_permission")
                cut.assert_not_called()

    def test_manual_screening_rejects_unsafe_segments_without_audio(self):
        src = source("a")
        row = src["segments"][0]
        invalid = ({"speaker": "other"}, {"speaker_checked": 1}, {"overlap": True},
                   {"music": True}, {"clean": None}, {"language": "zh-CN"},
                   {"proofread": False}, {"transcript": "文字"}, {"transcript": "あ" * 241},
                   {"emotion": "unknown"}, {"start_ms": -1}, {"end_ms": 18000})
        src["segments"] = [{**row, "id": f"id{i}", **item} for i, item in enumerate(invalid)]
        with patch.object(data, "_cut") as cut:
            self.assertEqual(self.process(src)["summary"]["rejected"], len(invalid))
            cut.assert_not_called()

    def test_chinese_caption_and_action_gate(self):
        for override in ({"text": "字かな"}, {"text": "English"}, {"text": "字" * 241},
                         {"action": "shell"}, {"trigger": ""}):
            src = source("a")
            src["segments"][0]["clip"].update(override)
            self.assertEqual(self.process(src)["rows"][0]["reason"], "invalid_caption_or_action")

    def test_flags_bad_audio_and_duplicates(self):
        self.sound("silent", pcm=bytes(128000))
        self.sound("clipped", pcm=b"\xff\x7f\x00\x80" * 32000)
        self.sound("dc", pcm=b"\x00\x10" * 64000)
        self.sound("short", pcm=bytes(16000))
        self.sound("good")
        self.sound("copy")
        report = self.process(*(source(k, "group") for k in ("silent", "clipped", "dc", "short", "good", "copy")))
        self.assertEqual(report["summary"]["issues"], {"too_quiet": 1, "clipping": 1,
                         "dc_offset": 1, "invalid_audio": 1, "duplicate_audio": 1})
        self.assertEqual([r["id"] for r in report["shortlist"]], ["good"])
        self.assertFalse(self.export.parent.exists())

    def test_split_by_recording_group_and_shortlist_excludes_validation(self):
        sources = [source("a", "SOURCE"), source("b", "source"), source("c", "different")]
        for i, name in enumerate(("a", "b", "c")):
            self.sound(name, i)
        first = self.process(*sources, batch="demo")
        second = self.process(*reversed(sources))
        splits = lambda result: {r["id"]: r["split"] for r in result["rows"]}
        self.assertEqual(splits(first), splits(second))
        self.assertEqual(splits(first)["a"], splits(first)["b"])
        self.assertNotEqual(splits(first)["a"], splits(first)["c"])
        self.assertTrue(first["shortlist"])
        self.assertTrue(all(r["split"] == "train" for r in first["shortlist"]))
        for split in ("train", "validation"):
            entries = json.loads((self.export / (split + ".json")).read_text(encoding="utf-8"))
            self.assertEqual(len(entries), first["summary"]["splits"][split])
            self.assertTrue(all((self.export / r["audio"]).is_file() for r in entries))
        self.assertFalse((self.export / "clips").exists())

    def test_scoped_permissions_precise_trim_and_existing_playback_adapter(self):
        pcm = self.sound("play")
        self.sound("learn", 2)
        report = self.process(source("play", training=False), source("learn", playback=False),
                              batch="demo", clips=True)
        self.assertEqual(report["summary"]["splits"], {"playback_only": 1, "unsplit": 1})
        self.assertEqual([r["id"] for r in report["shortlist"]], ["learn"])
        self.assertEqual(set(data.load_catalog(self.export / "clips")), {"play"})
        with wave.open(str(self.export / "clips/play.wav")) as wav:
            self.assertEqual(wav.getnframes(), 48000)
            self.assertEqual(wav.readframes(48000), pcm[16000:112000])
        self.assertEqual({p.name for p in self.export.rglob("*.wav")}, {"learn.wav", "play.wav"})
        self.assertFalse((self.export / "train.json").exists())
        self.assertFalse((self.export / "validation.json").exists())
        self.assertFalse((self.export / "unsplit/play.wav").exists())

    def test_renamed_recordings_cannot_span_groups(self):
        self.sound("first")
        self.sound("alias")
        with self.assertRaises(RuntimeError):
            self.process(source("first"), source("alias"), batch="demo")
        self.assertFalse(self.export.exists())

    def test_invalid_paths_and_non_overwriting_exports(self):
        self.sound("x")
        for filename in ("../outside.wav", "CON.wav", "file:alternate.wav", "https://example.invalid"):
            with self.assertRaises(ValueError):
                self.process({**source("x"), "file": filename})
        with self.assertRaises(ValueError):
            self.process(source("x"), batch="../bad")
        self.process(source("x"), batch="demo")
        with self.assertRaises(FileExistsError):
            self.process(source("x"), batch="demo")

    def test_duplicate_triggers_never_publish_partial_catalog(self):
        a, b = source("a"), source("b")
        self.sound("a", 1)
        self.sound("b", 2)
        b["segments"][0]["clip"]["trigger"] = "a"
        with self.assertRaises(ValueError):
            self.process(a, b, batch="demo", clips=True)
        self.assertFalse(self.export.exists())

    def test_draft_rejects_unreviewed_and_ambiguous_without_opening(self):
        for field in ({"music": True}, {"overlap": True}, {"speaker_checked": False},
                      {"clean": None}, {"language": "zh-CN"}, {"end_ms": 50000}):
            src = source("x")
            src["segments"][0].update(field)
            self.process(src)
            with patch.object(data, "_cut") as cut, self.assertRaises(ValueError):
                asyncio.run(data.draft_segment("x", self.root))
            cut.assert_not_called()
        for src in (source("x", training=False, playback=False), source("x")):
            if src["rights"]["training"]:
                src["segments"].append(dict(src["segments"][0], id="X"))
            (self.root / "manifest.json").write_text(
                json.dumps({"target_speaker": "target", "sources": [src]}), encoding="utf-8")
            with patch.object(data, "_cut") as cut, self.assertRaises(ValueError):
                asyncio.run(data.draft_segment("x", self.root))
            cut.assert_not_called()

    def test_draft_is_private_unconfirmed_and_never_replaces_original(self):
        pcm = self.sound("x")
        src = source("x", training=False)
        src["segments"][0].update(transcript="", proofread=False, emotion=None)
        self.process(src)
        original = (self.root / "manifest.json").read_bytes()
        draft = data.speech_input.SpeechDraft("ja", "大丈夫なの？")
        with patch.object(data.speech_input, "transcribe_pcm", return_value=draft) as decode:
            self.assertEqual(asyncio.run(data.draft_segment("x", self.root)),
                             {"drafts": 1, "requires_review": True})
            with self.assertRaises(FileExistsError):
                asyncio.run(data.draft_segment("x", self.root))
            decode.assert_awaited_once_with(pcm[16000:112000], language="ja")
        result = json.loads((self.root / "drafts/x.json").read_text(encoding="utf-8"))
        self.assertEqual((result["transcript"], result["emotion_hint"]), (draft.text, "concerned"))
        self.assertIsNone(result["emotion"])
        self.assertFalse(result["proofread"])
        self.assertEqual((self.root / "manifest.json").read_bytes(), original)
        self.assertEqual(data.prepare(self.root)["summary"]["approved"], 0)

    def test_draft_only_resamples_the_copy_and_never_opens_a_device(self):
        speech = data.speech_input
        text = speech.SpeechDraft("ja", "朝の空は青いですね。")
        pcm, downsampled = bytes(96000), bytes(32000)
        with patch.object(speech, "_recorder", return_value="ffmpeg"), \
             patch.object(speech, "_run", return_value=downsampled) as worker, \
             patch.object(speech, "transcribe_pcm", return_value=text) as decode:
            self.assertEqual(asyncio.run(speech.transcribe_sample(pcm, 48000)), text)
            decode.assert_awaited_once_with(downsampled, language="ja")
            args = worker.await_args.args[0]
            self.assertEqual(args[args.index("-i") + 1], "pipe:0")
            self.assertEqual(args[-1], "pipe:1")
            self.assertNotIn("dshow", args)
            self.assertIsNone(data._emotion_hint(text.text))
