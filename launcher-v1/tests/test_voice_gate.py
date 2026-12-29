"""Run with python -I -B launcher-v1/tests/test_voice_gate.py. No writes or media I/O."""
from contextlib import ExitStack
import hashlib
import importlib.util
import io
import json
from pathlib import Path
import stat
from types import SimpleNamespace
import unittest
from unittest.mock import patch


ROOT = Path(__file__).absolute().parents[2]
spec = importlib.util.spec_from_file_location("voice_gate", ROOT / "launcher-v1/gate/voice.py")
gate = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gate)


class VoiceChecks(unittest.TestCase):
    def test_literal_contract_and_payload(self):
        weights, _ = gate._adapter(ROOT / "conversation")
        self.assertEqual(len(weights), 9)
        self.assertTrue(gate._phrases(ROOT / "conversation"))
        self.assertEqual(set(gate.PAYLOAD), {f"conversation/{name}.py"
                         for name in ("gsv_worker", "gsv_engine", "gsv_cache", "fixed_lines")})

    def test_changed_adapter_is_not_executed(self):
        with patch.object(gate, "_text", return_value="raise SystemExit(123)"):
            with self.assertRaises(ValueError):
                gate._adapter(ROOT)

    def test_parent_redirect_and_hardlink_are_refused(self):
        directory = SimpleNamespace(st_mode=stat.S_IFDIR)
        junction = SimpleNamespace(st_mode=stat.S_IFDIR, st_file_attributes=stat.FILE_ATTRIBUTE_REPARSE_POINT)
        hardlink = SimpleNamespace(st_mode=stat.S_IFREG, st_size=10, st_nlink=2)
        target = ROOT / "private" / "item"
        for mode in ("junction", "hardlink"):
            def fake_stat(path):
                if path == target.parent and mode == "junction":
                    return junction
                return hardlink if path == target else directory
            with patch.object(Path, "lstat", fake_stat), self.assertRaises(ValueError):
                gate._checked(target)

    def test_corrupt_bytes(self):
        with patch.object(gate, "_checked", return_value=SimpleNamespace(open=lambda _: io.BytesIO(b"changed"))):
            with self.assertRaises(ValueError):
                gate._verify(ROOT, hashlib.sha256(b"expected").hexdigest())

    def test_alternate_weights_rejected(self):
        with patch.object(gate, "_checked", return_value=SimpleNamespace(iterdir=lambda: [Path("other")])):
            with self.assertRaises(ValueError):
                gate._model_layout(ROOT, {})

    def test_reference_metadata_is_not_a_path_source(self):
        rows = [{"id": "test", "audio": "../untrusted", "transcript_ja": "secret"}]
        with patch.object(gate, "_text", return_value=json.dumps(rows)), patch.object(gate, "_verify") as read:
            with self.assertRaises(ValueError):
                gate._reference(ROOT, "test")
            read.assert_not_called()

    def simulate(self, failed=None):
        names = ("_adapter", "_verify", "_model_layout", "_reference", "_frontend",
                 "_runtime", "_gpu", "_audio", "_phrases", "_cache")
        with ExitStack() as stack:
            calls = {name: stack.enter_context(patch.object(gate, name, return_value=None)) for name in names}
            calls["_adapter"].return_value = ({str(i): "0" * 64 for i in range(9)}, "hidden-reference")
            calls["_phrases"].return_value = {"greeting": ("zh", "ja")}
            if failed:
                calls[failed].side_effect = FileNotFoundError("C:/Users/example/hidden-reference.wav")
            return gate.inspect_voice(ROOT / "sensitive-path")

    def test_required_failure_and_privacy(self):
        for failed in ("_adapter", "_verify", "_reference", "_model_layout", "_frontend",
                       "_runtime", "_gpu", "_audio", "_phrases"):
            with self.subTest(failed=failed):
                report = self.simulate(failed)
                self.assertFalse(report["ok"])
                self.assertTrue(report["errors"])
                self.assertNotRegex(json.dumps(report), r"Users|sensitive-path|hidden-reference|\.wav|example")

    def test_missing_cache_still_permits_dynamic_audio(self):
        report = self.simulate("_cache")
        self.assertTrue(report["ok"])
        self.assertEqual(report["errors"], [])
        self.assertEqual(sum(not row["ok"] and not row["required"] for row in report["resources"]), 2)


if __name__ == "__main__":
    unittest.main(verbosity=2)
