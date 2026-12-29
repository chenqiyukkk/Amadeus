"""Private release regression checks. No desktop runs, real media copies or real ZIPs."""
from __future__ import annotations

import io
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import time
from types import SimpleNamespace
import unittest
from unittest.mock import patch
import warnings
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "gate"))
import managed as m
import package as pkg
import release as r


STAMP = m.sha(b"synthetic input stamp, never a real approval")
OTHER = m.sha(b"synthetic other version")


class FreezeTests(unittest.TestCase):
    def test_requires_full_matching_freeze(self):
        for approval in (None, "", STAMP[:16], STAMP.lower(), OTHER, STAMP + "\n"):
            with self.subTest(approval=approval), self.assertRaises(ValueError):
                pkg.authorize(STAMP, approval, [], STAMP)
            with self.subTest(qa=approval), self.assertRaises(ValueError):
                pkg.authorize(STAMP, STAMP, [], approval)
        with self.assertRaises(ValueError):
            pkg.authorize(STAMP, STAMP, ["stale host"], STAMP)
        with self.assertRaises(ValueError):
            pkg.authorize("bad", "bad", [], "bad")
        pkg.authorize(STAMP, STAMP, [], STAMP)

    def test_no_staging_or_writing_without_approval_even_for_clean_inputs(self):
        with patch.object(r, "stage_sealed") as stage, patch.object(r, "assemble") as build:
            for errors, approval, qa in (([], None, None), ([], OTHER, STAMP), ([], STAMP, None),
                                         ([], None, STAMP), ([], STAMP, OTHER), (["input missing"], STAMP, STAMP)):
                with self.assertRaises(ValueError):
                    r.publish({"stamp": STAMP, "errors": errors}, {}, approval, qa)
            stage.assert_not_called()
            build.assert_not_called()

    def test_change_during_compression_refuses_rename(self):
        # No app or actual ZIP data is used, even if the guard regresses.
        with tempfile.TemporaryDirectory(dir=m.BASE, prefix="gate-test-") as temp:
            base = Path(temp).resolve()
            self.assertEqual(base.parent, m.BASE)
            host = base / m.HOST
            host.parent.mkdir(parents=True)
            host.write_bytes(b"dummy")
            with (patch.object(r, "BASE", base), patch.object(r, "ROOT", base),
                  patch.object(r, "stage_sealed"), patch.object(r, "assemble", return_value=b"dummy"),
                  patch.object(r, "snapshot", return_value=({"stamp": OTHER, "errors": []}, {})),
                  patch.object(r.os, "rename") as move):
                with self.assertRaises(ValueError):
                    r.publish({"stamp": STAMP, "errors": []}, {}, STAMP, STAMP)
                move.assert_not_called()
            self.assertEqual(list(base.glob("*.zip")), [])

    def test_replaced_launcher_or_payload_refused_before_compile(self):
        inputs = {k: m.sha(b"approved") for k in m.LAUNCH_INPUTS}
        state = {"stamp": STAMP, "sections": {"host": {"inputs": inputs},
                                             "inventory": {"payload": {"name": m.sha(b"valid")}}}}
        for source, file in ((b"changed", b"valid"), (b"approved", b"changed")):
            with patch.object(r, "read", return_value=source), patch.object(r, "compile_launcher") as build:
                with self.assertRaises(ValueError):
                    r.stage_sealed(None, {"name": file}, state)
                build.assert_not_called()

    def test_check_only_does_not_publish_or_infer_approval(self):
        state = {"stamp": STAMP, "errors": [], "sections": {}}
        with (patch.object(sys, "argv", ["release.py"]), patch.object(r, "snapshot", return_value=(state, {})),
              patch.object(r, "audit_old", return_value={}), patch.object(r, "publish") as make,
              patch.object(r, "write_report") as report, patch("builtins.print")):
            self.assertEqual(r.main(), 10)
            self.assertEqual(report.call_args.args[0]["status"], "AWAITING_01_AND_QA")
            self.assertFalse(report.call_args.args[0]["package_created"])
            make.assert_not_called()


class InventoryTests(unittest.TestCase):
    def setUp(self):
        self.files = {k: b"# synthetic only\n" for k in pkg.CURRENT - {"RELEASE.json"}}

    def test_exact_manifest_with_version_and_handoff(self):
        blob = pkg.assemble(self.files, STAMP, STAMP, [], time.time(), STAMP)
        with zipfile.ZipFile(io.BytesIO(blob)) as archive:
            self.assertEqual(set(archive.namelist()), pkg.CURRENT)
            self.assertEqual(len(archive.infolist()), 49)
            record = json.loads(archive.read("RELEASE.json"))
            self.assertEqual(record["input_sha256"], STAMP)
            self.assertEqual(record["version"], STAMP[:16])
            self.assertEqual(record["files"], {k: m.sha(v) for k, v in self.files.items()})
            self.assertTrue(record["external_voice"])
            self.assertEqual(record["desktop"], "--local --desktop")
            self.assertEqual(record["entry"], "Amadeus.exe")
            self.assertEqual(record["actor"], "desktop/actor-baked.js")
            self.assertEqual(record["orbit"], "v3")

    def test_private_and_unrelated_paths_are_rejected(self):
        for bad in ("notes.txt", "art-review/a.png", "conversation/.cache/key", ".env", "history/db",
                    "profile/user", "conversation/voice_data/ab/model.bin", "logs/keys.json",
                    "memory/local.sqlite3", "a.jsonl", "voice.wav", "training/prompt.txt", "x.pth",
                    "Amadeus.exe:secret", "../Amadeus.exe", "x/../Amadeus.exe", "/Amadeus.exe",
                    "Amadeus.exe ", r"desktop\bridge.js", "desktop/bin/payload.dll"):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                pkg.assemble(dict(self.files, **{bad: b"private"}), STAMP, STAMP, [], time.time(), STAMP)
        for missing in ("Amadeus.exe", m.HOST, m.LIB, m.BAKED, *pkg.voice.PAYLOAD, *pkg.visual.PAYLOAD):
            partial = {k: v for k, v in self.files.items() if k != missing}
            with self.subTest(missing=missing), self.assertRaises(ValueError):
                pkg.assemble(partial, STAMP, STAMP, [], time.time(), STAMP)

    def test_secrets_and_personal_paths_in_allowed_names(self):
        for sample in (b"sk-" + b"X" * 30, b"token='" + b"x" * 20 + b"'", b"-----BEGIN PRIVATE KEY-----",
                       rb"C:\Users\mock\notes.txt", b"Cookie: user=" + b"x" * 25):
            with self.assertRaises(ValueError):
                pkg.inspect_bytes("README.txt", sample)
            with self.assertRaises(ValueError):
                pkg.inspect_bytes(m.HOST, sample.decode().encode("utf-16le"))

    def test_unknown_content_in_whitelisted_file_refused(self):
        paths = json.loads(m.read(pkg.APPROVED))
        self.assertEqual(len(paths), 39)
        self.assertEqual(paths[m.BAKED], m.BAKED_ACTOR)
        self.assertEqual(paths[pkg.visual.BUNDLE], m.ORIGINAL_ACTOR)
        def read(path, *args):
            if path == r.ROOT / "avatar/index.html":
                return b"<p>unreviewed notes</p>"
            return m.read(path, *args)
        with patch.object(pkg, "read", read), self.assertRaisesRegex(ValueError, "avatar/index.html"):
            pkg.load_payload(r.ROOT)

    def test_in_memory_zip_metadata_and_bytes_cannot_be_changed(self):
        for mode in ("comment", "duplicate", "changed", "redirect", "extra", "other", "suffix", "prefix"):
            stream = io.BytesIO()
            with zipfile.ZipFile(stream, "w") as archive:
                info = zipfile.ZipInfo("README.txt")
                info.compress_type = zipfile.ZIP_DEFLATED
                if mode == "comment":
                    archive.comment = b"private"
                if mode == "redirect":
                    info.external_attr = 0o120777 << 16
                if mode == "extra":
                    info.extra = b"\x01\xab\x00\x00"
                archive.writestr(info, b"changed" if mode == "changed" else b"synthetic")
                if mode in ("duplicate", "other"):
                    with warnings.catch_warnings():
                        warnings.simplefilter("ignore", UserWarning)
                        archive.writestr("README.txt" if mode == "duplicate" else "secret", b"hidden")
            data = stream.getvalue()
            if mode == "prefix":
                data = b"private" + data
            if mode == "suffix":
                data += b"private"
            with self.subTest(mode=mode), self.assertRaises(ValueError):
                pkg.validate_zip(data, {"README.txt": m.sha(b"synthetic")}, {"README.txt"})

    def test_hard_link_cannot_disguise_file(self):
        with tempfile.TemporaryDirectory(dir=m.BASE, prefix="gate-test-") as temp:
            source = Path(temp) / "dummy"
            source.write_bytes(b"synthetic")
            alias = source.with_name("README.txt")
            try:
                alias.hardlink_to(source)
            except PermissionError:
                # Restricted Windows runners may disallow creation of any link.
                # Exercise the actual lstat guard with two-link metadata there.
                original = Path.lstat
                def probe(path):
                    if path == alias:
                        return SimpleNamespace(st_mode=0o100644, st_nlink=2, st_file_attributes=0)
                    return original(path)
                with patch.object(Path, "lstat", probe), self.assertRaisesRegex(ValueError, "hard link"):
                    m.read(alias)
                return
            with self.assertRaises(ValueError):
                m.read(alias)

    def test_historical_zip_is_identified_and_never_upgraded(self):
        old = pkg.audit_old(m.BASE)
        self.assertEqual(old["status"], "historical-only")
        self.assertEqual(old["entries"], 44)
        self.assertEqual(old["sha256"], pkg.SNAPSHOT_SHA)
        self.assertFalse(old["candidate_eligible"])
        self.assertEqual(len(old["missing_runtime"]), 4)
        self.assertIn(m.BAKED, old["missing_runtime"])
        with self.assertRaises(ValueError):
            pkg.assemble({k: self.files[k] for k in pkg.LEGACY}, STAMP, STAMP, [], time.time(), STAMP)


class CandidateTests(unittest.TestCase):
    def test_unreviewed_manifest_cannot_redirect_reads(self):
        with patch.object(m, "read", return_value=b"0" * 64 + b"  ../private.txt\n") as reader:
            result = m.inspect_provenance(r.ROOT)
        self.assertFalse(result["ok"])
        reader.assert_called_once_with(r.ROOT / m.SOURCES, 32768)

    def test_digest_drift_rejected_even_when_installed_host_matches(self):
        original = m.read
        def read(path, *args):
            if path == r.ROOT / "conversation/brain.py":
                return b"# synthetic change\n"
            return original(path, *args)
        with patch.object(m, "read", read):
            result = m.inspect_provenance(r.ROOT)
        self.assertFalse(result["ok"])
        self.assertEqual(result["evidence"]["source_files"], 162)
        self.assertIn("conversation/brain.py", {item["path"] for item in result["evidence"]["changes"]})
        self.assertFalse(set(pkg.CURRENT).intersection({"Start-Amadeus.cmd", m.SOURCES, "memory/review.py",
                                                       "conversation/export_dialogue.py", m.ADAPTER}))

    def test_adapter_and_anchors_fail_closed(self):
        inputs = {k: m.read(r.ROOT / k) for k in (m.ENTRY, m.ADAPTER, m.LAUNCHER[0])}
        adjusted = m.adapt_launcher(inputs)
        self.assertIn(b"ui=desktop-glass orbit=v3", adjusted)
        self.assertIn(b"ExpectedBundle(baked ?? art)", adjusted)
        self.assertIn(b"LockBaked(art)", adjusted)
        self.assertNotIn(b"orbit=v2", adjusted)
        for name, value in inputs.items():
            with self.subTest(name=name), self.assertRaises(ValueError):
                m.adapt_launcher({**inputs, name: value + value})


class ColdBuildTests(unittest.TestCase):
    def test_sealed_gui_check_with_synthetic_assets_and_stub_only(self):
        # Same two-hash launcher and --check used by the future build. Everything
        # except the launcher and fixed SDK is synthetic. No archive is written.
        with tempfile.TemporaryDirectory(dir=m.BASE, prefix="gate-test-私有 [试用] & ") as temp:
            work = Path(temp).resolve()
            self.assertEqual(work.parent, m.BASE)
            (work / "desktop/bin").mkdir(parents=True)
            (work / "StubHost.cs").write_bytes(m.read(m.BASE / "tests/StubHost.cs"))
            (work / "Actions.cs").write_bytes(b"internal sealed class TestActions {}")
            (work / "app.manifest").write_bytes(m.read(r.ROOT / m.MANIFEST))
            m.compile_target(work, ["Actions.cs"], ["/target:library", "/out:" + m.LIB])
            m.compile_target(work, ["StubHost.cs"], ["/target:winexe", "/out:" + m.HOST,
                                                     "/win32manifest:app.manifest"])
            files = {k: b"# synthetic fixture\n" for k in pkg.CURRENT - {"Amadeus.exe", "RELEASE.json"}}
            for k in m.SDK:
                name = "desktop/bin/" + k
                files[name] = m.read(r.ROOT / name)
                self.assertEqual(m.sha(files[name]), m.SDK[k])
            for name in (m.HOST, m.LIB):
                files[name] = m.read(work / name)
            launch = {k: m.sha(m.read(r.ROOT / k)) for k in m.LAUNCH_INPUTS}
            payload = {k: m.sha(v) for k, v in files.items()}
            state = {"stamp": STAMP, "sections": {"host": {"inputs": launch},
                                                 "inventory": {"payload": payload}}}
            r.stage_sealed(work, files, state)
            stage = work / ("Amadeus-" + STAMP[:16])
            exe = stage / "Amadeus.exe"
            self.assertEqual(m.release(m.read(exe)), [payload[m.HOST], payload[m.LIB]])
            (stage / "desktop/bridge.js").unlink()
            result = subprocess.run([exe, "--check"], cwd=m.BASE, capture_output=True, timeout=20,
                                    creationflags=subprocess.CREATE_NO_WINDOW)
            self.assertEqual(result.returncode, 4)
            self.assertFalse((stage / "observed.txt").exists())
            self.assertFalse(list(work.glob("*.zip")))

    def test_isolated_real_compile_and_stale_inputs(self):
        # Build a throwaway fixture from sources + SDK. Never invoke any output.
        root = m.BASE.parent
        files = sorted((p.name for p in (root / "desktop").glob("*.cs")), key=str.casefold)
        sources = ["desktop/" + name for name in files]
        other = ["desktop/app.manifest", "desktop/build.ps1", "integration/build-product.ps1",
                 *["desktop/bin/" + name for name in m.SDK]]
        inputs = {name: m.read(root / name) for name in
                  [*sources, *m.LAUNCH_INPUTS, *m.ORBIT, *m.LIB_SOURCES, *other]}
        with tempfile.TemporaryDirectory(dir=m.BASE, prefix="gate-test-中文 路径 ") as temp:
            work = Path(temp).resolve()
            self.assertEqual(work.parent, m.BASE)
            m.compile_host(work, inputs, sources)
            for name in other:
                dest = work / name
                dest.parent.mkdir(parents=True, exist_ok=True)
                dest.write_bytes(inputs[name])
            pins = [m.sha(m.read(work / name)) for name in (m.HOST, m.LIB)]
            (work / m.RECEIPT).write_bytes("\n".join(pins).encode("ascii"))
            m.compile_launcher(work, inputs, [*pins, *files], True)
            for name in (m.HOST, m.LIB, "Amadeus.exe"):
                pkg.inspect_bytes(name, m.read(work / name))
            result = m.inspect_managed(work)
            self.assertTrue(result["ok"], result["errors"])
            # A vanished native-rebuild marker alone must never certify an
            # installed pair before the launcher confirms desktop readiness.
            transaction = work / "desktop" / (".amadeus-" + "a" * 32) / "upgrade.pending"
            transaction.parent.mkdir()
            transaction.write_bytes(b"unconfirmed")
            awaiting = m.inspect_managed(work)
            self.assertFalse(awaiting["ok"])
            self.assertTrue(any("未完成升级" in e for e in awaiting["errors"]))
            transaction.unlink()
            binary = m.read(work / m.HOST)
            changed = binary.replace("tray=created".encode("utf-16le"), "tray=spoofed".encode("utf-16le"), 1)
            self.assertNotEqual(m.normalized(binary, True), m.normalized(changed, True))
            (work / m.HOST).write_bytes(changed)
            (work / m.MARKER).parent.mkdir()
            (work / m.MARKER).write_bytes(b"pending")
            stale = m.inspect_managed(work)
            self.assertFalse(stale["ok"])
            for msg in ("native-rebuild", "Amadeus.build", "托盘", "重编译", "根入口"):
                self.assertTrue(any(msg in e for e in stale["errors"]), stale["errors"])
            (work / "desktop/Program.cs").unlink()
            unsynced = m.inspect_managed(work)
            self.assertFalse(unsynced["ok"])
            self.assertTrue(any("源码清单" in e for e in unsynced["errors"]))


if __name__ == "__main__":
    unittest.main()
