"""No real recordings, model imports or live-cache access."""

import io
import json
import os
import stat
import sys
import tempfile
import unittest
import wave
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock, patch

if __package__:
    from . import gsv_cache as cache
    from .fixed_takes import TAKES
else:
    import gsv_cache as cache
    from fixed_takes import TAKES


def synthetic(line, locale, *, seed=2026, profile="regular"):
    # A short artificial non-musical signal, with language-specific amplitudes.
    return (b"\x10\x01\x00\xff" if locale == "ja-JP" else b"\x00\x03\x00\xfd") * 480


class CacheTests(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(self.enterContext(tempfile.TemporaryDirectory(dir=Path(__file__).parent)))
        self.root = self.tmp / "private"
        self.enterContext(patch.object(cache, "ROOT", self.root))
        self.directory = self.root / cache.VERSION
        self.synthesize = Mock(side_effect=synthetic)
        self.factory = self.enterContext(patch.object(cache, "_engine",
                                          return_value=SimpleNamespace(synthesize=self.synthesize)))
        self.line = cache.PHRASES["greeting"].ja
        self.locale = "ja-JP"
        self.path = self.directory / "greeting.ja-JP.wav"
        self.pcm = synthetic(self.line, self.locale)

    def cli(self, mode):
        output = io.StringIO()
        with patch.object(sys, "argv", ["gsv_cache.py", mode]), redirect_stdout(output), redirect_stderr(io.StringIO()):
            status = cache.main()
        return status, json.loads(output.getvalue())

    def test_check_is_read_only_builds_exactly_64_and_warm_build_avoids_engine(self):
        code, first = self.cli("--check")
        self.assertEqual((code, first["missing"]), (1, 64))
        self.assertFalse(self.root.exists())
        self.factory.assert_not_called()
        code, summary = self.cli("--build")
        self.assertEqual((code, summary["ready"], summary["built"]), (0, 64, 64))
        expected = {(phrase.line(locale), locale) for phrase in cache.PHRASES.values()
                    for locale in ("ja-JP", "zh-CN")}
        self.assertCountEqual([call.args for call in self.synthesize.call_args_list], expected)
        self.assertEqual(len(list(self.directory.iterdir())), 64)
        for line, locale in expected:
            self.assertEqual(cache.read_fixed(line, locale), synthetic(line, locale))
        with wave.open(str(self.path)) as reader:
            self.assertEqual((reader.getnchannels(), reader.getsampwidth(), reader.getframerate()), (1, 2, 48000))
            self.assertEqual(reader.readframes(reader.getnframes()), self.pcm)
        self.assertEqual(self.cli("--check")[0], 0)
        self.assertEqual(self.cli("--build")[1]["built"], 0)
        self.factory.assert_called_once_with()

    def test_non_fixed_text_and_paths_never_touch_storage(self):
        with patch.object(cache, "_folder", side_effect=AssertionError("unexpected cache access")):
            for text, locale in (("帮我记下私人信息", "zh-CN"), ("../outside", "zh-CN"),
                                 (self.line, "zh-CN"), (self.line, "../ja-JP"), ([], "ja-JP"),
                                 (self.line + " ", "ja-JP"), (self.line, None)):
                self.assertIsNone(cache.read_fixed(text, locale))
            with self.assertRaises(KeyError):
                cache._write("../user-input", "zh-CN", self.pcm)
        self.assertFalse(self.root.exists())
        self.factory.assert_not_called()

    def test_header_identity_transcript_and_pcm_tampering_are_misses(self):
        cache._write(self.line, self.locale, self.pcm)
        original = self.path.read_bytes()
        for field in (b"greeting", self.line.encode(), self.locale.encode(), cache.VERSION.encode(), b"sha256"):
            self.assertIn(field, original)
        for index in [0, 22, 24, 34, 40, 44, original.index(b"greeting"),
                      original.index(self.line.encode()), original.index(self.locale.encode()),
                      original.index(cache.VERSION.encode()), original.index(b"sha256")]:
            with self.subTest(index=index):
                raw = bytearray(original)
                raw[index] ^= 1
                self.path.write_bytes(raw)
                self.assertIsNone(cache.read_fixed(self.line, self.locale))
        for raw in (b"", original[:-1], original + b"x", bytes(cache.MAX_PCM + 5000)):
            self.path.write_bytes(raw)
            self.assertIsNone(cache.read_fixed(self.line, self.locale))

    def test_partial_build_resumes_and_corrupt_item_alone_is_rebuilt(self):
        self.synthesize.side_effect = [self.pcm, RuntimeError("private failure")]
        self.assertEqual(self.cli("--build"), (1, {"error": "cache_build_failed"}))
        self.assertEqual(self.cli("--check")[1]["ready"], 1)
        self.synthesize.side_effect = synthetic
        self.assertEqual(self.cli("--build")[1]["built"], len(cache._LINES)-1)
        self.synthesize.reset_mock()
        self.path.write_bytes(b"broken")
        self.assertEqual(self.cli("--build")[1]["built"], 1)
        self.synthesize.assert_called_once_with(self.line, self.locale, seed=TAKES["greeting", self.locale])
        self.assertEqual(cache.read_fixed(self.line, self.locale), self.pcm)

    def test_pcm_limits_and_failed_replacement_preserve_last_complete_entry(self):
        maximum = b"\x01\x00" * (48000 * 15)
        cache._write(self.line, self.locale, maximum)
        self.assertEqual(cache.read_fixed(self.line, self.locale), maximum)
        for bad in (b"", b"\x00", maximum + b"ab", b"RIFF1234WAVE"):
            with self.assertRaises(ValueError):
                cache._write(self.line, self.locale, bad)
        with patch.object(os, "replace", side_effect=OSError):
            with self.assertRaises(OSError):
                cache._write(self.line, self.locale, self.pcm)
        self.assertEqual(cache.read_fixed(self.line, self.locale), maximum)
        self.assertEqual(list(self.directory.iterdir()), [self.path])

    def test_reparse_points_and_symlinks_block_build_before_engine_load(self):
        cache._write(self.line, self.locale, self.pcm)
        original = Path.lstat
        for unsafe in (self.root, self.directory, self.path):
            def fake_stat(path):
                if path == unsafe:
                    return SimpleNamespace(st_mode=stat.S_IFLNK if path == self.path else stat.S_IFDIR,
                                           st_file_attributes=stat.FILE_ATTRIBUTE_REPARSE_POINT)
                return original(path)

            with patch.object(Path, "lstat", fake_stat):
                self.assertIsNone(cache.read_fixed(self.line, self.locale))
                self.assertEqual(self.cli("--build")[0], 1)
                self.assertEqual(self.cli("--check")[0], 1)
        self.factory.assert_not_called()

    def test_multiple_link_count_blocks_read_and_replacement(self):
        cache._write(self.line, self.locale, self.pcm)
        before = self.path.read_bytes()
        original = Path.lstat

        def fake_stat(path):
            return SimpleNamespace(st_mode=stat.S_IFREG, st_nlink=2) if path == self.path else original(path)

        with patch.object(Path, "lstat", fake_stat):
            self.assertIsNone(cache.read_fixed(self.line, self.locale))
            self.assertEqual(self.cli("--build")[0], 1)
        self.assertEqual(self.path.read_bytes(), before)
        self.factory.assert_not_called()
