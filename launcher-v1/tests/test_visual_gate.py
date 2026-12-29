"""Run with python -I -B launcher-v1/tests/test_visual_gate.py.

Read the current checkout as the integration fixture. Inject faults in memory
only. Never build, extract or write media, open a browser or start the host.
"""
from copy import deepcopy
import sys
import json
from pathlib import Path
from types import SimpleNamespace
import unittest
from unittest.mock import patch


ROOT = Path(__file__).absolute().parents[2]
sys.path.insert(0, str(ROOT / "launcher-v1/gate"))
import visual


class VisualGateTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        # Only repeat the expensive independent actor check in its own suite.
        # Fault tests below reuse this immutable real result.
        cls.actor = visual.actor.inspect_actor(ROOT)
        cls.base = visual.inspect_visual(ROOT)

    def test_real_checkout_and_private_inventory(self):
        report = self.base
        self.assertTrue(report["ok"], report["errors"])
        paths = [row["path"] for row in report["resources"]]
        self.assertEqual(len(paths), len(set(paths)))
        for item in report["resources"]:
            self.assertEqual(set(item), {"role", "path", "bytes", "sha256"})
            self.assertRegex(item["sha256"], "^[0-9A-F]{64}$")
            self.assertGreater(item["bytes"], 0)
            self.assertNotRegex(item["path"], r"^/|[:\\]|\.\.|/proof/|/preview/|/out/|/tests/|/\.|^Downloads/")
        self.assertEqual([p for p in paths if "/dist/" in p], ["avatar/kurisu2d/perf-lab/dist/baked/bundle.js"])
        self.assertEqual(len(visual.PAYLOAD), 15)
        self.assertEqual(visual.EXTRA_PAYLOAD, ("desktop/actor-baked.js",))
        self.assertEqual(report["payload"], list(visual.PAYLOAD + visual.EXTRA_PAYLOAD))
        self.assertEqual(report["payload"], [r["path"] for r in report["resources"] if r["role"] == "runtime"])
        self.assertIn(visual.BUNDLE, report["payload"])
        self.assertIn("desktop-orbit/orbit.js", report["payload"])
        self.assertEqual(sum(p.startswith(visual.DRIFT) for p in paths), 8)
        self.assertEqual(sum(p.startswith(visual.ORBIT) for p in paths), 7)
        self.assertEqual(sum(p.startswith(visual.CLEAR) for p in paths), 5)
        for rel in report["payload"]:
            self.assertNotRegex(rel, r"art-review|design-system|orbit-v[23]|perf-lab|\.cs$|\.png$|\.json$")
        self.assertNotIn("data:image", json.dumps(report))
        self.assertNotIn(str(ROOT), str(report))

    def changed(self, rel, mutate):
        read = visual._read

        def replace(root, requested):
            if requested != rel:
                return read(root, requested)
            if mutate is None:
                raise FileNotFoundError("PRIVATE_PATH")
            raw, stamp = read(root, requested)
            changed = mutate(raw)
            self.assertNotEqual(changed, raw, rel)
            return changed, stamp

        with patch.object(visual, "_read", replace), patch.object(visual.actor, "inspect_actor", return_value=self.actor):
            return visual.inspect_visual(ROOT)

    def fault(self, rel, mutate=None, label=None):
        report = self.changed(rel, mutate)
        self.assertFalse(report["ok"])
        self.assertTrue(any((label or rel) in error for error in report["errors"]), report["errors"])
        self.assertNotIn("PRIVATE_PATH", json.dumps(report))
        self.assertNotIn(str(ROOT), str(report))

    def test_missing_native_shelf_dependency(self):
        self.fault("desktop-orbit/pointers.js")

    def test_failed_actor_gate_or_mixed_revisions_cannot_pass(self):
        for issue in ("failed", "missing", "conflict", "unexpected", "unsafe"):
            with self.subTest(issue=issue):
                report = deepcopy(self.actor)
                rows = report["resources"]
                if issue == "failed":
                    report["ok"] = False
                elif issue == "missing":
                    rows[:] = [r for r in rows if r["path"] not in visual.EXTRA_PAYLOAD]
                elif issue == "conflict":
                    next(r for r in rows if r["path"] == "desktop/Stage.cs")["sha256"] = "0" * 64
                elif issue == "unexpected":
                    report["payload"].append("proof/preview.html")
                elif issue == "unsafe":
                    rows[-1]["path"] = "../PRIVATE_PATH"
                with patch.object(visual.actor, "inspect_actor", return_value=report):
                    result = visual.inspect_visual(ROOT)
                self.assertFalse(result["ok"])
                self.assertNotIn("PRIVATE_PATH", json.dumps(result))

    def test_unknown_glass_pixels_with_original_header(self):
        self.fault(visual.GLASS, lambda raw: raw.replace(b"iVBOR", b"AAAAR", 1))

    def test_stale_glass_input(self):
        self.fault(visual.ICONS, lambda raw: raw + b"\n", visual.GLASS)

    def test_stale_native_color(self):
        self.fault(visual.TOKENS, lambda raw: raw.replace(b"#425c73", b"#425c74", 1))
        self.fault(visual.SETTINGS, lambda raw: raw.replace(b"18,9,26,42", b"19,9,26,42", 1), visual.GLASS)

    def test_unused_v1_design_does_not_block(self):
        result = self.changed(visual.TOKENS, lambda raw: raw.replace(b"#172b40", b"#172b41", 1))
        self.assertTrue(result["ok"], result["errors"])

    def test_clear_source_or_embedded_revision_drift(self):
        for unit in ("GlassSurface", "ReadingField", "ClearChat", "ClearTranscript", "Glyph"):
            with self.subTest(unit=unit):
                self.fault(visual.CLEAR + unit + ".cs", lambda raw: raw + b"// drift", visual.SURFACE)
        self.fault(visual.CHAT, lambda raw: raw.replace(b"DesktopChrome.Pointer", b"Cursors.Hand", 1))
        self.fault(visual.SURFACE, lambda raw: raw.replace(b"radiusDip*.72", b"radiusDip*.73", 1))

    def test_sampler_or_pane_consumer_changed(self):
        self.fault(visual.SURFACE, lambda raw: raw.replace(b"640/Math.max(", b"960/Math.max(", 1))
        self.fault("desktop/DesktopBar.cs", lambda raw: raw.replace(b"pane.Get(", b"pane2.Get(", 1), visual.SURFACE)

    def test_unknown_dock_artwork(self):
        self.fault("desktop/DesktopBar.cs", lambda raw: raw.replace(b'"chat","voice"', b'"chat","other","voice"', 1),
                   visual.GLASS)

    def test_orbit_import_drift(self):
        self.fault(visual.ORBIT + "OrbitLayout.cs", lambda raw: b"using System.Text;\n" + raw, visual.MIRROR)

    def test_orbit_mirror_drift(self):
        self.fault(visual.MIRROR, lambda raw: raw + b"// stale")

    def test_unreviewed_overlay(self):
        self.fault("integration/orbit-lease-fix.py", lambda raw: raw + b"\n# new recipe")

    def test_overlay_source_and_output_are_independently_bound(self):
        self.fault(visual.ORBIT + "OrbitTheme.cs", lambda raw: raw + b"// drift", visual.MIRROR)
        self.fault(visual.MIRROR, lambda raw: raw.replace(b"lease.ConfirmInput()", b"true", 1))

    def test_v3_pinned_inputs_and_recipe(self):
        self.fault(visual.SYNC, lambda raw: raw + b"raise RuntimeError()")
        for name in visual.V3_UNITS:
            with self.subTest(name=name):
                self.fault(visual.DRIFT + name + ".cs", lambda raw: raw + b"// drift", visual.REVIEW)

    def test_v3_both_host_cover_namespaces_and_markers(self):
        start = b"// Source: desktop-orbit/orbit-v3/HostCover.cs"
        for token in (b"namespace Amadeus.OrbitV2", b"namespace Amadeus.OrbitV3"):
            def tamper(raw):
                prefix, separator, tail = raw.partition(start)
                return prefix + separator + tail.replace(token, token + b"Extra", 1)

            self.fault(visual.REVIEW, tamper)
        self.fault(visual.REVIEW, lambda raw: b"// </orbit-v3-generated>\n" + raw)
        self.fault(visual.REVIEW, lambda raw: raw + b"// <orbit-v3-generated>\n")

    def test_v3_dip_seconds_and_theme(self):
        self.fault("desktop/DesktopChrome.cs", lambda raw: raw.replace(b"Configure(68,132)", b"Configure(68,32)", 1),
                   visual.REVIEW)
        self.fault(visual.REVIEW, lambda raw: raw.replace(b"style=CurrentStyle.Tide", b"style=CurrentStyle.Quiet", 1))

    def test_v3_reviewed_line_endings(self):
        def convert(raw):
            return raw.replace(b"\r\n", b"\n") if b"\r\n" in raw else raw.replace(b"\n", b"\r\n")

        for rel in (visual.DRIFT + "DriftTheme.cs", visual.REVIEW):
            result = self.changed(rel, convert)
            self.assertTrue(result["ok"], result["errors"])

    def test_junction_and_hardlink_rejected_before_open(self):
        original = Path.lstat
        for target, attributes in ((ROOT / "avatar", 0x400), (ROOT / "avatar/index.html", 0)):
            def meta(path):
                info = original(path)
                if path != target:
                    return info
                return SimpleNamespace(st_mode=info.st_mode, st_file_attributes=attributes, st_nlink=2)

            with patch.object(Path, "lstat", meta), patch.object(Path, "open", side_effect=AssertionError):
                with self.assertRaises(ValueError):
                    visual._read(ROOT, "avatar/index.html")


if __name__ == "__main__":
    unittest.main()
