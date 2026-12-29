"""python -I -B -S launcher-v1/tests/test_attestation.py

Inspect the archived release once, then modify bytes only in memory. No live
desktop, project programs, shell, temporary folders or evidence files touched.
"""
from hashlib import sha256
import importlib.util
import json
from pathlib import Path
import re
import unittest
from unittest.mock import patch


ROOT = Path(__file__).absolute().parents[2]
spec = importlib.util.spec_from_file_location("attestation", ROOT / "launcher-v1/gate/attestation.py")
gate = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gate)
NATIVE = gate.LIVE + "native-desktop.txt"
WITNESS = gate.LIVE + "native-witness.txt"
INTEGRATED = gate.TIDE + "verified-integrated-root.txt"


class AttestationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.snapshot = {}
        original = gate._read

        def capture(path):
            data = original(path)
            cls.snapshot[path.relative_to(ROOT).as_posix()] = data
            return data

        with patch.object(gate, "_read", capture):
            cls.report = gate.inspect_attestation(ROOT)
        if not cls.report["ok"]:
            raise AssertionError(cls.report["errors"])

    def test_current_evidence_and_boundaries(self):
        evidence = self.report["evidence"]
        self.assertTrue(evidence["controlled_same_screen_recovery"])
        self.assertTrue(evidence["controlled_exit_clean"])
        self.assertTrue(evidence["offscreen_record_verified"])
        self.assertFalse(evidence["ordinary_double_click_verified"])
        self.assertFalse(evidence["visible_desktop_interaction_verified"])
        self.assertFalse(evidence["live_upgrade_verified"])
        self.assertEqual(evidence["entry_fixture_cases"], 10)
        self.assertEqual(evidence["recovery_fixture_cases"], 22)
        self.assertEqual(evidence["daily_stability_requirement_ms"], 550)
        self.assertEqual(self.report["inputs"], {name: sha256(data).hexdigest().upper()
                                               for name, data in self.snapshot.items()})
        self.assertTrue(all(re.fullmatch(r"[A-Za-z0-9._/-]+", name) and ".." not in name.split("/")
                            and not name.startswith("/") for name in self.report["inputs"]))
        self.assertNotIn("desktop/.cache", json.dumps(self.report))

    def reject(self, name, old, new, *, mirror=False):
        snapshot = self.snapshot.copy()
        self.assertTrue(old in snapshot[name], "The archived test vector changed")
        snapshot[name] = snapshot[name].replace(old, new, 1)
        if mirror:
            snapshot[gate.NEXT + "verified-integrated-root.txt"] = snapshot[name]
        with patch.object(gate, "_read", lambda p: snapshot[p.relative_to(ROOT).as_posix()]):
            result = gate.inspect_attestation(ROOT)
        self.assertFalse(result["ok"])
        self.assertTrue(result["errors"])
        self.assertNotIn("controlled_native_verified", result["evidence"])
        return result

    def test_entry_and_pid(self):
        for name, old, new in (
            (gate.LIVE + "native-entry.txt", b"--verify-native exit=0", b"--verify-native exit=7"),
            (gate.LIVE + "native-entry.txt", b"pending=False", b"pending=True"),
            (NATIVE, b"verify=True", b"verify=False"),
            (NATIVE, b"process=54560", b"process=62884"),
            (WITNESS, b"projectPid=54560", b"projectPid=54561"),
            (WITNESS, b"hostForeground=0", b"hostForeground=1"),
            (gate.TIDE + "product-entry.txt", b"--record-experience", b"--verify-experience"),
        ):
            with self.subTest(name=name, field=old):
                self.reject(name, old, new)

    def test_identity_and_art(self):
        for old, new in ((b"sha256=64984", b"sha256=74984"), (b"sha256=13459", b"sha256=23459"),
                         (b"orbit=v3", b"orbit=v2"), (b"bridge=FFC", b"bridge=ABC"),
                         (b"layout=650", b"layout=750"), (b"bytes=10504166", b"bytes=10504165"),
                         (b"snapshot=4F18", b"snapshot=281D")):
            with self.subTest(field=old):
                self.reject(NATIVE, old, new)
        self.reject(gate.BAKED, self.snapshot[gate.BAKED][:10], b"damaged")
        self.reject(gate.HOST, b"MZ", b"XX")
        self.reject(gate.RECEIPT, b"64984", b"00000")

    def test_recovery_sequence_and_exit(self):
        for old, new in ((b"oldLayer=14420150", b"oldLayer=14748146"),
                         (b"layer=14748146", b"layer=14420150"),
                         (b"servicePid=65912", b"servicePid=65911"),
                         (b"reused=True", b"reused=False"),
                         (b"owned service exit clean=True", b"owned service exit clean=False"),
                         (b"layerGone=True", b"layerGone=False"),
                         (b"PASS same-screen reacquire", b"FAIL same-screen reacquire")):
            with self.subTest(field=old):
                self.reject(NATIVE, old, new)
        self.reject(WITNESS, b"layer=14748146 visible=True webViewVisible=True alpha255=True",
                    b"layer=14748146 visible=True webViewVisible=True alpha255=False")
        self.reject(gate.LIVE + "native-after.txt", b"coldBuildPending=False", b"coldBuildPending=True")

    def test_replayed_or_incomplete_cases(self):
        self.reject(INTEGRATED, b"PASS v3 complete reveal accepted", b"PASS missing optional file falls back", mirror=True)
        self.reject(INTEGRATED, b"PASS commit-detached", b"PASS commit-missing", mirror=True)
        self.reject("launcher-v1/reports/recovery-tests.txt", b"PASS rollback", b"FAIL rollback")
        self.reject("launcher-v1/src/Launcher.cs", b"since >= 550", b"since >= 5")
        self.reject("launcher-v1/tests/StubHost.cs", b"StubHost", b"DifferentStub")
        self.reject(gate.TIDE + "lease-recovery.txt", b"RESULT cases=41 failed=0", b"RESULT cases=41 failed=1")
        self.reject(gate.TIDE + "legacy-focus-fixed.txt", b"gap=0/192", b"gap=1/192")

    def test_no_error_or_log_disclosure(self):
        value = self.reject(NATIVE, b"voice=muted", b"voice=private-sentinel")
        self.assertNotIn("private-sentinel", json.dumps(value))
        with patch.object(gate, "_read", side_effect=PermissionError("sensitive-directory")):
            result = gate.inspect_attestation(ROOT)
        self.assertFalse(result["ok"])
        self.assertNotIn("sensitive-directory", json.dumps(result))


if __name__ == "__main__":
    unittest.main(verbosity=2)
