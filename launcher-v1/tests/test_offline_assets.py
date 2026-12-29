"""Run with python -I -B test_offline_assets.py. No models, credentials or disk fixtures."""
import ast
import hashlib
import importlib.util
from pathlib import Path, PureWindowsPath
import stat
from types import SimpleNamespace
import unittest


HERE = Path(__file__).absolute().parent
spec = importlib.util.spec_from_file_location("offline_assets", HERE.parent / "gate/offline_assets.py")
gate = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gate)

MODULES = {
    "conversation/gsv_engine.py": ("_DATA", "voice_data"),
    "conversation/gsv_cache.py": ("ROOT", ".voice_cache"),
}
# Read only the two Python sources as bytes. The test never imports either one.
SOURCE = {key: (HERE.parent.parent / key).read_bytes() for key in MODULES}
PROJECT = PureWindowsPath(HERE.parent.parent)
RELEASE = PROJECT / "launcher-v1" / "Amadeus-0123456789ABCDEF"


def parts(key, data):
    tree = ast.parse(data)
    helper, path, other = [], [], []
    for node in tree.body:
        if isinstance(node, ast.FunctionDef) and node.name == "_release_resource":
            helper.append(node)
        elif isinstance(node, ast.Assign) and node.targets[0].id == MODULES[key][0]:
            path.append(node)
        else:
            other.append(ast.dump(node))
    assert len(path) == 1
    return helper + path, other


def directory(mode=stat.S_IFDIR, attributes=0, links=1):
    return SimpleNamespace(st_mode=mode, st_file_attributes=attributes, st_nlink=links)


class OfflineAssets(unittest.TestCase):
    def setUp(self):
        self.files = {}
        self.lookups = []
        for key, (_, leaf) in MODULES.items():
            src = RELEASE / key
            for parent in src.parents:
                self.files[parent] = directory()
            self.files[src] = directory(stat.S_IFREG)
            self.files[PROJECT / "conversation"] = directory()
            self.files[PROJECT / "conversation" / leaf] = directory()

    def evaluate(self, key, src=None):
        class VirtualPath(PureWindowsPath):
            # PureWindowsPath has no real open, mkdir, resolve or write methods.
            def lstat(path):
                self.lookups.append(path)
                if path not in self.files:
                    raise FileNotFoundError()
                return self.files[path]

        body, _ = parts(key, gate.transform(key, SOURCE[key]))
        scope = {"Path": VirtualPath, "__file__": str(src or RELEASE / key), "hashlib": hashlib}
        # Execute only the inserted helper and the new assignment. Other code,
        # including application imports, device checks and cache IO, is absent.
        exec(compile(ast.Module(body, []), "<virtual>", "exec"), scope)
        return scope[MODULES[key][0]]

    def test_only_resource_assignment_changes(self):
        for key, data in SOURCE.items():
            for eol in (b"\n", b"\r\n"):
                raw = data.replace(b"\r\n", b"\n").replace(b"\n", eol)
                patched = gate.transform(key, raw)
                self.assertEqual(patched, gate.transform(key, raw))
                self.assertFalse(b"\n" in patched.replace(eol, b""))
                self.assertNotIn(str(PROJECT).encode(), patched)
                self.assertEqual(parts(key, raw)[1], parts(key, patched)[1])
                self.assertEqual(len(parts(key, patched)[0]), 2)
                compile(patched, key, "exec")
            for alias in (key.upper(), "./" + key, key.replace("/", "\\"), "other/" + key,
                          "conversation/gsv_worker.py", "conversation/phrase_cache.py"):
                self.assertIs(gate.transform(alias, data), data)

    def test_unknown_or_ambiguous_sources_rejected(self):
        for key, data in SOURCE.items():
            line = next(x for x in data.splitlines() if x.startswith(MODULES[key][0].encode() + b" = "))
            for changed in (b"", data.replace(line, b""), data + line,
                            data.replace(b"hashlib.sha256", b"hashlib.sha1"),
                            gate.transform(key, data)):
                with self.assertRaises(ValueError):
                    gate.transform(key, changed)

    def test_registered_location_only(self):
        for key, (_, leaf) in MODULES.items():
            self.assertEqual(self.evaluate(key), PROJECT / "conversation" / leaf)
            self.assertEqual(self.lookups[-1], PROJECT / "conversation" / leaf)
            self.assertNotIn(RELEASE / "conversation" / leaf, self.lookups)

    def test_bad_layout_rejected_before_any_resource_lookup(self):
        for key in MODULES:
            for src in (RELEASE.parent / RELEASE.name.lower() / key,
                        RELEASE.parent / "Amadeus-0123456789abcdef" / key,
                        RELEASE.parent / "Amadeus-0123456789ABCDE" / key,
                        RELEASE.parent / (RELEASE.name + "0") / key,
                        PROJECT / "another" / RELEASE.name / key,
                        PROJECT / "copy" / "launcher-v1" / RELEASE.name / key,
                        RELEASE / "extra" / key, RELEASE / "conversation" / "alias.py",
                        RELEASE / "other" / ".." / key, PureWindowsPath(key)):
                with self.assertRaises(ValueError):
                    self.evaluate(key, src)
        self.assertEqual(self.lookups, [])

    def test_reparse_links_and_unexpected_file_types(self):
        for key, (_, leaf) in MODULES.items():
            src = RELEASE / key
            for path in (*src.parents, src, PROJECT / "conversation", PROJECT / "conversation" / leaf):
                old = self.files[path]
                for bad in (directory(old.st_mode, stat.FILE_ATTRIBUTE_REPARSE_POINT),
                            directory(stat.S_IFLNK), directory(stat.S_IFREG, links=2)):
                    self.files[path] = bad
                    with self.assertRaises(ValueError):
                        self.evaluate(key)
                    self.assertEqual(self.lookups[-1], path)
                self.files[path] = old

    def test_no_cache_creation_or_fallback_search(self):
        base = PROJECT / "conversation"
        del self.files[base / ".voice_cache"]
        self.assertEqual(self.evaluate("conversation/gsv_cache.py"), base / ".voice_cache")
        self.assertNotIn(base / ".voice_cache", self.files)
        del self.files[base / "voice_data"]
        with self.assertRaises(FileNotFoundError):
            self.evaluate("conversation/gsv_engine.py")
        del self.files[base]
        with self.assertRaises(FileNotFoundError):
            self.evaluate("conversation/gsv_cache.py")


if __name__ == "__main__":
    unittest.main()
