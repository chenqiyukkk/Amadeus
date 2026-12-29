"""python -I -B launcher-v1/tests/test_actor_gate.py

Read the reviewed project inputs only. All faults are synthetic in-memory
changes. No script execution, model loading, images written, or file links.
"""
import importlib.util
import json
from pathlib import Path
from types import SimpleNamespace
import unittest
from unittest.mock import patch


ROOT = Path(__file__).absolute().parents[2]
SPEC = importlib.util.spec_from_file_location("actor", ROOT / "launcher-v1/gate/actor.py")
actor = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(actor)


class ActorGate(unittest.TestCase):
    def test_real_inputs_and_private_delivery_scope(self):
        report = actor.inspect_actor(ROOT)
        self.assertTrue(report["ok"], report["errors"])
        inventory = {row["path"]: row for row in report["resources"]}
        self.assertEqual(len(inventory), len(report["resources"]))
        self.assertEqual(actor.FILES, ("desktop/actor-baked.js",))
        self.assertEqual(report["payload"], [k for k, row in inventory.items() if row["role"] == "runtime"])
        self.assertEqual(set(report["payload"]), {
            "avatar/index.html", "avatar/kurisu2d/index.html", "avatar/kurisu2d/style.css",
            "avatar/kurisu2d/bundle.js", "desktop/actor-baked.js", "desktop/bridge.js", "desktop/NativeLayout.js",
        })
        self.assertNotIn(actor.PROOF, report["payload"])
        self.assertEqual(inventory[actor.BUNDLE]["bytes"], 14259913)
        self.assertEqual(inventory[actor.BAKED]["bytes"], 10504166)
        self.assertEqual(inventory[actor.BAKED]["sha256"], inventory[actor.PROOF]["sha256"])
        self.assertEqual(inventory[actor.BAKED]["sha256"],
                         "4F18371A30030AD0511A4FDAE7C0B681573520A6D8A43B9BFF4C72C4363F0A28")
        self.assertEqual(inventory[actor.BUNDLE]["sha256"],
                         "281DEDA7741D929C926DB58B8FFD2A857C2AA9C2370415299BBC63C592821E4C")
        self.assertEqual(sum(k.endswith(".png") for k in inventory), 76)
        for row in inventory.values():
            self.assertEqual(set(row), {"path", "role", "sha256", "bytes"})
            self.assertRegex(row["sha256"], r"^[A-F0-9]{64}$")
            self.assertNotRegex(row["path"], r"^/|\\|:|\.\.|\.cache/|test-output/|Downloads/|/preview/|/lean/")
        self.assertNotIn("data:image", json.dumps(report))

    def fault(self, name, transform=None, label=None):
        read = actor._read

        def inject(root, path):
            if path != name:
                return read(root, path)
            if transform is None:
                raise FileNotFoundError("sensitive path omitted")
            raw, stamp = read(root, path)
            changed = transform(raw)
            self.assertNotEqual(raw, changed, "fixture target changed")
            return changed, stamp

        with patch.object(actor, "_read", inject):
            result = actor.inspect_actor(ROOT)
        self.assertFalse(result["ok"])
        self.assertTrue(any((label or name) in error for error in result["errors"]), result["errors"])
        self.assertNotIn(str(ROOT), str(result))
        self.assertNotIn("sensitive path omitted", str(result))

    def test_missing_atlas_does_not_silently_certify_fallback(self):
        self.fault(actor.BAKED)

    def test_comparison_build_does_not_match_runtime(self):
        self.fault(actor.PROOF, lambda raw: raw[:-1], actor.BAKED)

    def test_script_injection_and_same_length_corruption(self):
        self.fault(actor.BAKED, lambda raw: raw + b"\nfetch('/outside')")
        self.fault(actor.BUNDLE, lambda raw: raw.replace(b"iVBOR", b"AAAAR", 1))
        self.fault(actor.BAKED, lambda raw: raw.replace(b"wristAtlas2", b"wristAtlas3", 1))

    def test_degraded_entry_and_missing_private_license(self):
        self.fault(actor.HTML, lambda raw: raw.replace(b"connect-src 'none'", b"connect-src *"))
        self.fault(actor.CSS, lambda raw: raw + b"@import url(other.css);")
        self.fault(actor.AVATAR + "DEPENDENCIES.md")
        self.fault("desktop/DEPENDENCIES.md", lambda raw: raw.replace(b"actor-baked.js", b"other.js"), actor.HTML)

    def test_manifests_checked_against_actual_images_and_source(self):
        self.fault(actor.HANDS + "offer_down/05.png", lambda _: b"unapproved", actor.BUNDLE)
        self.fault(actor.ART + "portrait/front.png", lambda _: b"unapproved", actor.BUNDLE)
        self.fault(actor.AVATAR + "motion.js", lambda raw: raw + b"\n", actor.BUNDLE)
        self.fault(actor.AVATAR + "hand-frames.json",
                   lambda raw: raw.replace(b'"durationMs": 75', b'"durationMs": 73', 1), actor.BUNDLE)
        self.fault(actor.LAB + "variants.json",
                   lambda raw: raw.replace(b'"pngs":66', b'"pngs":66,"pngs":66'), actor.BAKED)

    def test_source_selection_and_recipe_versions(self):
        self.fault(actor.LAB + "variants.cjs", lambda raw: raw + b"\n// unreviewed")
        self.fault("desktop/Stage.cs", lambda raw: raw.replace(b"10504166", b"10504165"))
        self.fault("integration/ProductEntry.cs", lambda raw: raw.replace(b"&& candidate==", b"|| candidate=="))
        self.fault("integration/launcher-next/Sync-Launcher.ps1",
                   lambda raw: raw.replace(b"baked ?? art", b"art"))

    def test_layout_rejects_bad_anchor_overlap_page_and_gutter(self):
        # Exercise the structural check separately from the whole-file pins.
        body = actor._read(ROOT, actor.BAKED)[0].split(b";\nconst handCels=", 1)[1]
        actor._layout(body)
        for old, new in ((b'"sx":84', b'"sx":257'), (b'"x":413', b'"x":410'),
                         (b'"page":0', b'"page":3'), (b'"x":3,', b'"x":2,'),
                         (b'1532,2047', b'1532,2046')):
            with self.subTest(field=old):
                with self.assertRaises(ValueError):
                    actor._layout(body.replace(old, new, 1))

    def test_redirected_folders_and_hard_links_refused_before_open(self):
        real = Path.lstat
        for path, attr in ((ROOT / "desktop", 0x400), (ROOT / actor.BAKED, 0x400), (ROOT / actor.BAKED, 0)):
            def metadata(target):
                item = real(target)
                if target != path:
                    return item
                return SimpleNamespace(st_mode=item.st_mode, st_file_attributes=attr, st_nlink=2)

            with patch.object(Path, "lstat", metadata), patch.object(Path, "open", side_effect=AssertionError):
                with self.assertRaises(ValueError):
                    actor._read(ROOT, actor.BAKED)

    def test_changed_identity_during_check(self):
        read = actor._read

        def change_stamp(root, path):
            raw, stamp = read(root, path)
            return raw, (() if path == actor.BAKED else stamp)

        with patch.object(actor, "_read", change_stamp):
            result = actor.inspect_actor(ROOT)
        self.assertFalse(result["ok"])
        self.assertIn(actor.BAKED, str(result["errors"]))


if __name__ == "__main__":
    unittest.main()
