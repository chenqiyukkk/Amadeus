"""The fixed reaction bank must work offline without capturing user text."""
from collections import Counter
from pathlib import Path
import re
import tempfile
import unittest
from unittest.mock import Mock, patch

if __package__:
    from . import companion_cache as bank
    from . import gsv_engine
    from .fixed_takes import PROFILES, TAKES
else:
    import companion_cache as bank
    import gsv_engine
    from fixed_takes import PROFILES, TAKES

DESKTOP = Path(__file__).resolve().parents[1] / "desktop"


class CompanionCacheTests(unittest.TestCase):
    def test_selected_takes_apply_only_to_fixed_cache_repair(self):
        catalog = {**bank.cache._LINES, **bank.INDEX}
        self.assertEqual(len(catalog), 474)
        known = {(key, locale) for (_, locale), key in catalog.items()}
        self.assertTrue(TAKES.keys() <= known)
        self.assertTrue(PROFILES.keys() <= TAKES.keys())
        self.assertTrue(all(lang == "zh-CN" and preset in gsv_engine._SAMPLING and preset != "regular"
                            for (_, lang), preset in PROFILES.items()))
        self.assertEqual(gsv_engine._SAMPLING["regular"], (15, 1.0))
        self.assertTrue(all(type(seed) is int and 0 <= seed < 2**31 and seed != 2026
                            for seed in TAKES.values()))
        engine = Mock()
        for (line, locale), key in catalog.items():
            bank.cache._render_fixed(engine, line, locale, catalog=catalog)
            if (key, locale) in PROFILES:
                engine.synthesize.assert_called_once_with(line, locale, seed=TAKES[key, locale],
                                                          profile=PROFILES[key, locale])
            elif (key, locale) in TAKES:
                engine.synthesize.assert_called_once_with(line, locale, seed=TAKES[key, locale])
            else:
                engine.synthesize.assert_called_once_with(line, locale)
            engine.reset_mock()
        with self.assertRaises(KeyError):
            bank.cache._render_fixed(engine, "not a fixed phrase", "ja-JP", catalog=catalog)
        engine.synthesize.assert_not_called()
        for value in (None, "20", True, -1, 2**31):
            with self.assertRaisesRegex(ValueError, "invalid_seed"):
                gsv_engine.GsvEngine.synthesize(None, "test", "ja-JP", seed=value)
        for value in (None, "steady", "custom", True, {}, 0):
            with self.assertRaisesRegex(ValueError, "invalid_profile"):
                gsv_engine.GsvEngine.synthesize(None, "test", "ja-JP", profile=value)

    def test_name_reading_does_not_change_subtitles_or_captions(self):
        changed = []
        for key, pair in bank.cache.PHRASES.items():
            self.assertEqual(gsv_engine._spoken_text(pair.zh, "zh-CN"), pair.zh)
            spoken = gsv_engine._spoken_text(pair.ja, "ja-JP")
            if spoken != pair.ja:
                self.assertIn("クリス", spoken)
                self.assertIn("紅莉栖", pair.ja)
                self.assertNotIn("紅莉栖", spoken)
                self.assertEqual(bank.cache._LINES[pair.ja, "ja-JP"], key)
                changed.append(key)
        self.assertCountEqual(changed, ("greeting", "offline.intro", "offline.name"))

    def test_native_phrases(self):
        def source(filename):
            return (DESKTOP / filename).read_text(encoding="utf-8-sig")

        self.assertIn(bank.source().strip(), source("JapaneseSource.cs"))
        self.assertEqual(len(bank.INDEX), 2 * len(bank.ROWS))
        self.assertEqual(Counter(r[0] for r in bank.ROWS),
                         {"Aside": 128, "Gesture": 72, "Drop": 15})
        self.assertEqual(sum(not row[1].startswith("companion.") for row in bank.ROWS), 10)
        pools = re.findall(r'static readonly string\[,\] \w+=\{(.*?)\n *\};',
                           source("AmbientLines.cs"), re.S)
        asides = re.findall(r'\{"[^"]+","([^"]+)"\}', '\n'.join(pools))
        drops = re.findall(r'case DropStage\.\w+:text="([^"]+)"', source("DropSpeech.cs"))
        for kind, lines in (("Aside", asides), ("Drop", drops)):
            self.assertCountEqual(lines, [row[2] for row in bank.ROWS if row[0] == kind])

    def test_every_demonstration_has_a_bilingual_recording(self):
        ids = """wave nod wink raise_hand explain ponder shake_head shrug hands_on_hips
                 cheer bow salute peace thumbs_up heart clap high_five shush facepalm
                 cross_arms stretch yawn rub_eye fix_hair adjust_tie check_time
                 look_left look_right listen tilt_head point_left point_right point_up
                 point_down idea beckon stop_palm present apologize surprised laugh
                 blush sigh victory balance dance spin welcome farewell""".split()
        gestures = {key.removeprefix("companion.gesture."): (zh, ja)
                    for key, zh, ja in bank.phrases("Gesture")}
        self.assertEqual(len(gestures), 75)
        self.assertEqual(len(ids), 49)
        self.assertTrue(set(ids) <= gestures.keys())
        for name in ids:
            zh, ja = gestures[name]
            key = name if name in bank.SHARED_GESTURES else "companion.gesture." + name
            self.assertEqual(bank.INDEX[zh, "zh-CN"], key)
            self.assertEqual(bank.INDEX[ja, "ja-JP"], key)
        for name in ("moving", "blocked", "orbit", "reduced", "unavailable"):
            self.assertIn(gestures[name][0], (DESKTOP / "CompanionOptions.cs").read_text("utf-8-sig"))
        for key, zh, ja in bank.phrases("Drop"):
            self.assertEqual("已经放进回收站了" in zh, key == "companion.drop.recycled")
            self.assertEqual("ごみ箱に移した" in ja, key == "companion.drop.recycled")

    def test_ordinary_cache_is_separate_and_bad_audio_rejected(self):
        cache = bank.cache
        _, key, zh, ja = next(row for row in bank.ROWS if row[1].startswith("companion."))
        with tempfile.TemporaryDirectory() as d, patch.object(cache, "ROOT", Path(d)/"bank"):
            pcm = b"\x01\x02\x00\x00"*12000
            cache._write(ja, "ja-JP", pcm, catalog=bank.INDEX)
            self.assertIsNone(cache.read_fixed(ja, "ja-JP"))
            self.assertEqual(cache._read(ja, "ja-JP", catalog=bank.INDEX), pcm)
            with self.assertRaises(KeyError):
                cache._write("private message", "ja-JP", pcm, catalog=bank.INDEX)
            directory = cache.ROOT/cache.VERSION
            path = directory/(key+".ja-JP.wav")
            raw = bytearray(path.read_bytes())
            (directory/(key+".zh-CN.wav")).write_bytes(raw)
            self.assertIsNone(cache._read(zh, "zh-CN", catalog=bank.INDEX))
            raw[80] ^= 1
            path.write_bytes(raw)
            self.assertIsNone(cache._read(ja, "ja-JP", catalog=bank.INDEX))

    def test_no_synthesis_when_complete(self):
        with patch.object(bank.cache, "_read", return_value=b"ok"), \
                patch.object(bank.cache, "_engine") as model:
            stats = bank.check_or_build(build=True)
            self.assertEqual((stats["ready"], stats["built"], stats["missing"]), (430, 0, 0))
            model.assert_not_called()
