"""python -I -B launcher-v1/tests/Test-Recovery.py

Windows cold-update fault tests. Each command is a new fixture process. Only
compiler output, synthetic binaries and five pinned SDK files enter the private
tree. No production EXE is copied or run. No real host name or mutex is probed.
"""
from __future__ import annotations

import ast
import ctypes
import hashlib
import os
from pathlib import Path
import stat
import subprocess
import tempfile
import uuid


TESTS = Path(__file__).absolute().parent
BASE = TESTS.parent
HOST, DLL, RECEIPT = "Amadeus.Desktop.exe", "Amadeus.Actions.dll", "Amadeus.build"
# Match Build.ps1. The partial class initializes Components before Files.
PRODUCTION = ("Launcher.cs", "Checks.cs", "Update.cs", "Dialogs.cs")
PENDING = "upgrade.pending"
COMMITTED = "upgrade.committed"


def need(condition, message):
    if not condition:
        raise AssertionError(message)


def read(path):
    for part in (*reversed(path.parents), path):
        info = part.lstat()
        need(not stat.S_ISLNK(info.st_mode) and not getattr(info, "st_file_attributes", 0) & 0x400,
             "redirected input refused")
    need(stat.S_ISREG(info.st_mode) and info.st_nlink == 1, "unexpected input")
    return path.read_bytes()


def digest(data):
    return hashlib.sha256(data).hexdigest().upper()


def sdk():
    # Read the pin table as data. Do not import any release, voice or app module.
    tree = ast.parse(read(BASE / "gate/managed.py"))
    table, = [ast.literal_eval(node.value) for node in tree.body if isinstance(node, ast.Assign)
              and isinstance(node.targets[0], ast.Name) and node.targets[0].id == "SDK"]
    need(set(table) == {"Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll",
                        "WebView2Loader.dll", "WebView2-LICENSE.txt", "WebView2-NOTICE.txt"}, "SDK layout")
    data = {k: read(BASE.parent / "desktop/bin" / k) for k in table}
    need({k: digest(v) for k, v in data.items()} == table, "SDK bytes differ")
    return data


def prepare(work):
    windows = ctypes.create_unicode_buffer(1024)
    need(0 < ctypes.windll.kernel32.GetWindowsDirectoryW(windows, len(windows)) < len(windows), "Windows path")
    compiler = Path(windows.value) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    env = {"SystemRoot": windows.value, "WINDIR": windows.value, "TMP": str(work), "TEMP": str(work)}

    def compile_target(target, name, *args):
        result = subprocess.run([compiler, "/nologo", "/platform:x64", "/langversion:5", "/codepage:65001",
                                 "/utf8output", "/optimize+", "/target:" + target, "/out:" + name, *args],
                                cwd=work, env=env, stdin=subprocess.DEVNULL, capture_output=True,
                                creationflags=subprocess.CREATE_NO_WINDOW, timeout=35)
        need(result.returncode == 0, result.stdout.decode("utf8", "replace") + result.stderr.decode("utf8", "replace"))
        return read(work / name)

    # Keep the real sharing checks, Win32 kernel mutexes and move operations.
    # Replace only the lock namespace and the legacy process-name enumeration.
    prefix = b"Local\\RecoveryTest." + uuid.uuid4().hex.encode() + b"."
    scan = b'Process.GetProcessesByName("Amadeus.Desktop")'
    for name in (*PRODUCTION, "StubHost.cs", "RecoveryFixture.cs"):
        data = read((BASE / "src" if name in PRODUCTION else TESTS) / name)
        if name == "Launcher.cs":
            need(data.count(scan) == 1, "legacy detection changed")
            data = data.replace(scan, b"new Process[0]")
        if name in ("Launcher.cs", "StubHost.cs"):
            data = data.replace(b"Local\\Amadeus.", prefix)
        need(b"Local\\Amadeus" not in data and b"GetProcessesByName" not in data, "test isolation failed")
        (work / name).write_bytes(data)
    pinned = sdk()
    releases = []
    for version in (1, 2):
        (work / "Version.cs").write_text(
            f'[assembly:System.Reflection.AssemblyVersion("{version}.0.0.0")]\n'
            f'internal static class MockActions {{ public const int Revision = {version}; }}', encoding="ascii")
        host = compile_target("winexe", HOST, "StubHost.cs", "Version.cs")
        library = compile_target("library", DLL, "Version.cs")
        receipt = (digest(host) + "\n" + digest(library)).encode("ascii")
        releases.append({HOST: host, DLL: library, RECEIPT: receipt, **pinned})
    old, new = releases
    need(all(old[k] != new[k] for k in (HOST, DLL, RECEIPT)), "mock versions must differ")
    (work / "Release.txt").write_bytes(old[RECEIPT] + b"\nProgram.cs\n")
    (work / "app.manifest").write_bytes(read(BASE / "src/app.manifest"))
    driver = compile_target("exe", "RecoveryFixture.exe", "/main:Amadeus.Entry.RecoveryFixture",
                            "/win32manifest:app.manifest", "/resource:Release.txt,Release.txt",
                            "/r:System.Windows.Forms.dll", "/r:System.Drawing.dll",
                            "/r:System.IO.Compression.dll", "/r:System.IO.Compression.FileSystem.dll",
                            *PRODUCTION, "RecoveryFixture.cs")
    return old, new, driver


class Case:
    def __init__(self, work, versions, name):
        self.old, self.new, self.driver = versions
        self.id = uuid.uuid4().hex
        self.work = work
        self.home = work / name
        self.home.mkdir()
        self.bin = self.home / "desktop/bin"
        self.stage = self.home / "desktop" / (".amadeus-" + self.id)
        self.backup, self.output = self.stage / "previous", self.stage / "new"
        self.marker = self.home / "desktop/.cache/native-rebuild"
        self.marker.parent.mkdir(parents=True)
        self.marker.write_bytes(b"")
        (self.home / "recovery-test-id.txt").write_text(self.id, encoding="ascii")
        (self.home / "RecoveryFixture.exe").write_bytes(self.driver)
        (self.home / "desktop/Program.cs").write_bytes(read(work / "StubHost.cs"))
        (self.home / "desktop/build.ps1").write_bytes(b"throw 'fixture must not run PowerShell'")
        for folder, version in ((self.bin, self.old), (self.output, self.new)):
            folder.mkdir(parents=True)
            for key, value in version.items():
                (folder / key).write_bytes(value)

    def move(self, src, dst):
        for path in (src, dst):
            need(path.resolve().is_relative_to(self.home) and self.home.parent == self.work,
                 "move outside fixture")
        need(not os.path.lexists(dst), "unexpected target")
        src.rename(dst)

    def run(self, operation, codes=(0,), expected=None):
        exe = self.home / "RecoveryFixture.exe"
        need(read(exe) == self.driver, "driver changed")
        proc = subprocess.run([exe, operation, self.id], cwd=self.work, stdin=subprocess.DEVNULL,
                              timeout=18, capture_output=True, creationflags=subprocess.CREATE_NO_WINDOW)
        line = proc.stdout.decode("ascii", "replace").strip()
        need(proc.returncode in codes and (expected is None or line == expected),
             f"{self.home.name}/{operation}: exit={proc.returncode}, result={line!r}, expected {codes}, {expected}")
        need(not (self.home / "observed.txt").exists(), "unexpected host invocation")

    @staticmethod
    def verify(folder, version):
        need(folder.is_dir(), "expected directory missing: " + folder.name)
        need({p.name: read(p) for p in folder.iterdir()} == version, "wrong files in " + folder.name)

    def swapped(self, command="swap"):
        self.run(command)
        self.verify(self.bin, self.new)
        self.verify(self.backup, self.old)
        need((self.stage / PENDING).is_file() and not self.marker.exists()
             and read(self.stage / "marker") == b"", "uncommitted state not durable")

    def restored(self, marker=b"", restart=True):
        if restart:
            self.run("recover", expected="RECOVERED")
        for _ in range(2):
            self.verify(self.bin, self.old)
            need(not self.stage.exists(), "uncommitted stage not cleared")
            need(read(self.marker) == marker, "lost or replaced pending marker")
            self.run("recover", expected="NONE")

    def exercise(self, case):
        if case in ("rollback", "restore"):
            self.run(case)
            self.restored(restart=False)
        elif case == "embedded-old":
            # The installed pre-receipt release has its hashes in Release.txt.
            self.old = {k: v for k, v in self.old.items() if k != RECEIPT}
            (self.bin / RECEIPT).unlink()
            self.swapped()
            self.restored()
        elif case in ("commit-raced", "commit-detached", "commit-missing"):
            self.run(case, (6,))
            self.verify(self.bin, self.new)
            self.verify(self.backup, self.old)
            need((self.stage / PENDING).exists(), "failed commit lost journal")
            self.restored(b"another update" if case == "commit-raced" else b"")
        elif case in ("commit", "commit-clean"):
            self.run(case)
            self.run("recover", expected="NONE")
            self.verify(self.bin, self.new)
            need(not self.marker.exists() and not (self.stage / PENDING).exists(), "committed update retried")
            if case == "commit":
                need((self.stage / COMMITTED).is_file(), "missing durable commit")
                self.verify(self.backup, self.old)
            else:
                need(not self.stage.exists(), "committed update not cleaned")
        elif case == "install-locked":
            self.run(case, (6, 70))
            self.verify(self.bin, self.old)
            need(self.marker.exists() and not self.backup.exists(), "locked old install overwritten")
        elif case in ("rollback-busy", "rollback-locked"):
            self.run(case, (3, 6))
            self.verify(self.bin, self.new)
            self.verify(self.backup, self.old)
            need((self.stage / PENDING).exists(), "deferred rollback lost journal")
            need(read(self.marker) == b"", "deferred rollback lost retry marker")
            self.restored()
        else:
            self.swapped()
            marker = b""
            if case in ("old-moved", "before-move"):
                self.move(self.stage / "marker", self.marker)
                self.move(self.bin, self.output)
                if case == "before-move":
                    self.move(self.backup, self.bin)
            elif case == "new-marker":
                marker = b"another update"
                self.marker.write_bytes(marker)
            elif case in ("bad-journal", "bad-marker", "missing-journal", "two-journals"):
                fault = self.stage / ("marker" if case == "bad-marker" else PENDING)
                original = read(fault)
                if case == "two-journals":
                    second = self.stage.parent / (".amadeus-" + uuid.uuid4().hex)
                    second.mkdir()
                    fault = second / PENDING
                    fault.write_bytes(original)
                elif case == "missing-journal":
                    fault.unlink()
                else:
                    fault.write_bytes(original + b"x")
                self.run("recover", (6,))
                self.verify(self.bin, self.new)
                self.verify(self.backup, self.old)
                if case == "two-journals":
                    need(read(fault) == original, "second journal touched")
                    fault.unlink()
                    second.rmdir()
                else:
                    fault.write_bytes(original)
            elif case == "recover-locked":
                self.run(case, (3, 6))
                self.verify(self.bin, self.new)
                self.verify(self.backup, self.old)
                need((self.stage / PENDING).exists(), "locked recovery lost journal")
            elif case in ("foreign-backup", "mixed-install"):
                target = self.backup if case == "foreign-backup" else self.bin
                before = self.old if target == self.backup else self.new
                mixed = dict(before)
                mixed[DLL] = (self.new if target == self.backup else self.old)[DLL]
                # A self-consistent receipt for a different pair is still invalid.
                mixed[RECEIPT] = (digest(mixed[HOST]) + "\n" + digest(mixed[DLL])).encode("ascii")
                for key in (DLL, RECEIPT):
                    (target / key).write_bytes(mixed[key])
                self.run("recover", (6,))
                self.verify(target, mixed)
                self.verify(self.bin if target == self.backup else self.backup,
                            self.new if target == self.backup else self.old)
                need((self.stage / PENDING).exists(), "rejected recovery lost journal")
                for key in (DLL, RECEIPT):
                    (target / key).write_bytes(before[key])
            else:
                need(case == "after-swap", "unknown case")
            self.restored(marker)


def main():
    need(os.name == "nt" and BASE.name == "launcher-v1" and BASE.resolve() == BASE, "Windows checkout required")
    cases = ("after-swap", "old-moved", "before-move", "install-locked", "rollback-busy", "rollback-locked",
             "recover-locked", "foreign-backup", "mixed-install", "new-marker", "rollback", "restore",
             "commit", "commit-clean", "embedded-old", "commit-raced", "bad-journal", "bad-marker",
             "missing-journal", "two-journals", "commit-missing", "commit-detached")
    failures = []
    with tempfile.TemporaryDirectory(prefix="recovery-test-", suffix=" 中文 & space", dir=BASE) as path:
        work = Path(path).resolve()
        need(work.parent == BASE and work.name.startswith("recovery-test-"), "unexpected test path")
        versions = prepare(work)
        for name in cases:
            try:
                Case(work, versions, name).exercise(name)
                print("PASS", name, flush=True)
            except (AssertionError, OSError) as error:
                print("FAIL", name, error, flush=True)
                failures.append(name)
    need(not failures, "failed recovery cases: " + ", ".join(failures))
    print(f"PASS {len(cases)} isolated Windows recovery cases, no application launch")


if __name__ == "__main__":
    main()
