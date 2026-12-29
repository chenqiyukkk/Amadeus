"""Isolated current-user DPAPI tests. Never load real application settings."""

import os
from pathlib import Path
import stat
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

if __package__:
    from . import private_credential as storage
else:
    import private_credential as storage


RECORD = '{"model": "test-only", "budget": "0.02", "key": "synthetic-1234"}'
PREFERENCES = '{"model": "test-only", "budget": "0.02"}'


@unittest.skipUnless(os.name == "nt", "Windows DPAPI required")
class PrivateCredentialTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.file = self.root / "nested" / "settings.bin"
        self.store = storage.PrivateCredential(self.file)

    def rejected(self, call, *args):
        with self.assertRaises(storage.CredentialError) as failure:
            call(*args)
        self.assertEqual(str(failure.exception), str(storage.CredentialError()))
        self.assertTrue(failure.exception.__suppress_context__)
        self.assertIsNone(failure.exception.__cause__)

    def unsafe(self, path):
        store = storage.PrivateCredential(path)
        self.rejected(store.read)
        self.rejected(store.save, RECORD)
        self.rejected(store.delete)

    def test_real_dpapi_record_replacement_and_deletion(self):
        self.assertIsNone(self.store.read())
        self.store.delete()
        self.assertFalse(self.file.parent.exists())
        self.store.save(RECORD)
        first = self.file.read_bytes()
        self.assertNotIn(b"synthetic-1234", first)
        reopened = storage.PrivateCredential(self.file)
        self.assertEqual(reopened.read(), RECORD)
        reopened.save(RECORD)
        self.assertNotEqual(self.file.read_bytes(), first)
        reopened.save(PREFERENCES)
        self.assertEqual(self.store.read(), PREFERENCES)
        self.assertEqual(list(self.file.parent.iterdir()), [self.file])
        self.store.delete()
        reopened.delete()
        self.assertIsNone(reopened.read())
        self.assertFalse(self.file.exists())

    def test_current_user_ui_forbidden(self):
        flags = []

        def observe(function):
            def invoke(*args):
                flags.append((args[3], args[4], args[5]))
                return function(*args)
            return invoke

        for name in ("CryptProtectData", "CryptUnprotectData"):
            self.enterContext(patch.object(storage._crypt, name, observe(getattr(storage._crypt, name))))
        self.store.save(RECORD)
        self.assertEqual(self.store.read(), RECORD)
        self.assertEqual(flags, [(None, None, 1), (None, None, 1)])

    def test_single_line_ascii_and_size_bound(self):
        self.store.save("a" * 4096)
        self.assertEqual(self.store.read(), "a" * 4096)
        original = self.file.read_bytes()
        for invalid in ("", None, 1, b"bytes", "x" * 4097, "换行", "a\nb", "a\rb", "x\0y", "x\x7f"):
            self.rejected(self.store.save, invalid)
            self.assertEqual(self.file.read_bytes(), original)

    def test_corrupt_or_plaintext_is_never_loaded(self):
        self.store.save(RECORD)
        encrypted = self.file.read_bytes()
        altered = bytearray(encrypted)
        altered[-1] ^= 1
        for invalid in (b"", b"not-a-dpapi-blob", encrypted[:32], encrypted + b"extra",
                        altered, bytes(65541)):
            self.file.write_bytes(invalid)
            self.rejected(self.store.read)
        self.store.delete()
        self.assertIsNone(self.store.read())

    def test_atomic_failure_keeps_original_and_removes_ciphertext_temp(self):
        self.store.save(PREFERENCES)
        original = self.file.read_bytes()
        observed = []

        def refuse(source, target):
            observed.append((Path(source).parent, Path(target), Path(source).read_bytes()))
            raise OSError("synthetic detail should never escape")

        with patch.object(storage.os, "replace", refuse):
            self.rejected(self.store.save, RECORD)
        self.assertEqual(len(observed), 1)
        directory, target, temporary = observed[0]
        self.assertEqual((directory, target), (self.file.parent, self.file))
        self.assertNotIn(b"synthetic-1234", temporary)
        self.assertEqual(list(directory.iterdir()), [self.file])
        self.assertEqual(self.file.read_bytes(), original)
        self.assertEqual(self.store.read(), PREFERENCES)

    def test_directory_hardlink_and_unsafe_path_components(self):
        self.store.save(RECORD)
        self.unsafe(self.file.parent)
        self.unsafe(self.file / "child")
        self.unsafe(self.file.with_name("settings.bin:stream"))
        self.unsafe(self.file.with_name("settings.bin."))
        self.unsafe(self.file.parent / ".." / "other.bin")
        link = self.root / "alias.bin"
        try:
            os.link(self.file, link)
        except PermissionError:
            # Some Windows app containers cannot create links even inside TEMP.
            lstat = Path.lstat
            def reported(path):
                if path == self.file:
                    return SimpleNamespace(st_nlink=2, st_mode=stat.S_IFREG, st_file_attributes=0)
                return lstat(path)
            with patch.object(Path, "lstat", reported):
                self.unsafe(self.file)
        else:
            self.unsafe(link)
            self.unsafe(self.file)
            link.unlink()
        self.assertEqual(self.store.read(), RECORD)

    def reparse(self, target):
        attributes = storage._kernel.GetFileAttributesW

        def reported(name):
            if name == str(target):
                return stat.FILE_ATTRIBUTE_REPARSE_POINT
            return attributes(name)

        with patch.object(storage._kernel, "GetFileAttributesW", reported):
            self.unsafe(self.file)

    def test_reparse_file_attributes(self):
        self.store.save(RECORD)
        self.reparse(self.file)
        self.assertEqual(self.store.read(), RECORD)

    def test_junction_is_rejected_as_target_and_ancestor(self):
        import _winapi

        self.store.save(RECORD)
        link = self.root / "junction"
        try:
            _winapi.CreateJunction(str(self.file.parent), str(link))
        except PermissionError:
            self.reparse(self.file.parent)
        else:
            try:
                self.unsafe(link)
                self.unsafe(link / self.file.name)
            finally:
                link.rmdir()
        self.assertEqual(self.store.read(), RECORD)


if __name__ == "__main__":
    unittest.main()
