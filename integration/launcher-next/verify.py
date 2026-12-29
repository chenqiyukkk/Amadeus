"""Run with python -IBS integration/launcher-next/verify.py [--integrated [build|root]].

The integrated checks consume integration/ProductEntry.cs and either the staging
artifact or the installed root entry. Never run a product executable or real host.
"""
import argparse
import hashlib
import os
from pathlib import Path
import stat
import struct
import subprocess
import sys
import tempfile
import uuid


HERE = Path(__file__).absolute().parent
ROOT = HERE.parents[1]
SOURCE = ROOT / "launcher-v1"
HOST = ROOT / "desktop"
WINDOWS = Path(os.environ["SystemRoot"])
BUILD = ("Launcher.cs", "Checks.cs", "Update.cs", "Dialogs.cs", "ProductEntry.cs")
TESTS = {
    "Test-Recovery.py": "3964C135907A68DA97190298961DE595E677BFDAA77691FB689FC0468963ED71",
    "StubHost.cs": "16786E717520B677935F5108A75A1B922EBDB80AB2291210AFB180A79313CDD5",
    "RecoveryFixture.cs": "928454B23880F1FDA0739B864AC70CD98D1A9F32E3BEBF41901FFEEFAD58A1C9",
}


def need(condition, msg):
    if not condition:
        raise ValueError(msg)


def read(path):
    for part in (*reversed(path.parents), path):
        s = part.lstat()
        need(not stat.S_ISLNK(s.st_mode) and not getattr(s, "st_file_attributes", 0) & 0x400,
             "redirected input refused")
    need(stat.S_ISREG(s.st_mode) and s.st_nlink == 1, "unexpected input")
    return path.read_bytes()


def sha(data):
    return hashlib.sha256(data).hexdigest().upper()


def run(argv, cwd, **variables):
    env = dict(SystemRoot=str(WINDOWS), WINDIR=str(WINDOWS), TEMP=str(cwd), TMP=str(cwd),
               POWERSHELL_TELEMETRY_OPTOUT="1", PSModuleAnalysisCachePath="NUL", **variables)
    child = subprocess.run(argv, cwd=cwd, env=env, stdin=subprocess.DEVNULL,
                           capture_output=True, timeout=125, creationflags=subprocess.CREATE_NO_WINDOW)
    if child.returncode:
        print((child.stdout + child.stderr).decode("utf-8", "replace")[-1800:])
        raise RuntimeError("isolated helper returned " + str(child.returncode))
    return child.stdout.decode("utf-8", "replace").splitlines()


def verify_binary(target):
    exe = read(target)
    pe = struct.unpack_from("<I", exe, 60)[0]
    need(exe[pe:pe + 6] == b"PE\0\0\x64\x86" and struct.unpack_from("<H", exe, pe + 24 + 68)[0] == 2
         and b'level="asInvoker"' in exe, "GUI manifest or x64 mismatch")
    for text in ("--verify-native", "--record-experience", "--verify-experience",
                 " ui=companion", "desktop\\actor-baked.js",
                 "\\upgrade.pending", "\\upgrade.committed"):
        need(text.encode("utf-16le") in exe, "missing integrated feature: " + text)
    pair = [sha(read(HOST / "bin" / file)) for file in ("Amadeus.Desktop.exe", "Amadeus.Actions.dll")]
    header = ("\r\n".join(pair) + "\r\n").encode("ascii")
    need(exe.count(header) == 1, "old or ambiguous embedded release pair")
    index = exe.index(header)
    need(struct.unpack_from("<I", exe, index - 4)[0] < 65536, "invalid CLR resource length")
    n = struct.unpack_from("<I", exe, index - 4)[0]
    release = exe[index:index + n].decode("ascii").splitlines()
    names = {p.name for p in HOST.glob("*.cs")}
    need(len(names) == len(release) - 2 and set(release[2:]) == names, "desktop source inventory drift")
    need(sha(read(ROOT / "avatar" / "kurisu2d" / "bundle.js")) ==
         "1BD8F55E3020054E3FF3BE82B81BFE1BC00E296E3096619CD788210D45150F40", "original pack changed")
    optional = HOST / "actor-baked.js"
    actor = "original"
    if optional.exists() and sha(read(optional)) == "AE8AD25BF8CE1E24FF55D34FC1DA610AB7D05E4534030CF83BB837F0C75F0998":
        actor = "baked"
    return (["candidate sha256=" + sha(exe), "Release.txt installed host=" + pair[0], "installed actions=" + pair[1],
             "PASS PE x64 GUI asInvoker; matched release pair and %d desktop sources; selected=%s" % (len(names), actor)],
            exe[index:index + n])


def compare_integrated(work, src, target, release):
    # Run only the reviewed, pure byte normalizer from the release gate. Do
    # not invoke the gate's host build, checks of local settings, or packager.
    gate = read(work / "launcher-v1" / "gate" / "managed.py").decode("utf-8-sig").replace("\r\n", "\n")
    helper = gate[gate.index("def normalized("):gate.index("def compile_target(")].strip()
    need(sha(helper.encode()) == "DA376CAE7C0ED1D62063698E4AEE8313327FF70D2ED85F465CFDED0E4FD391F1",
         "review the changed PE normalizer")
    scope = dict(struct=struct, uuid=uuid, sha=sha, require=need)
    exec(helper, scope)
    normalize = scope["normalized"]
    # Rebuild the exact entry independently. The only variable PE fields we
    # ignore are the compiler time and the CLR module ID including its copy.
    out = work / "rebuilt"
    out.mkdir()
    (out / "Release.txt").write_bytes(release)
    (out / "Amadeus.ico").write_bytes(read(SOURCE / "art" / "Amadeus.ico"))
    compiler = WINDOWS / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    run([compiler, "/nologo", "/platform:x64", "/target:winexe", "/main:Amadeus.Entry.Integrated",
         "/langversion:5", "/codepage:65001", "/optimize+", "/warnaserror+", "/r:System.Windows.Forms.dll",
         "/r:System.Drawing.dll", "/r:System.IO.Compression.dll", "/r:System.IO.Compression.FileSystem.dll",
         "/win32icon:Amadeus.ico", "/win32manifest:" + str(src / "app.manifest"),
         "/resource:Release.txt,Release.txt", "/out:Amadeus.exe", *[src / name for name in BUILD]], out)
    expected = normalize(read(out / "Amadeus.exe"), True)
    need(expected == normalize(read(target), True), "integrated executable does not match production source")
    return "PASS production binary matches isolated launcher rebuild; normalized sha256=" + expected


def fixture(work, entry, target, release, integrated):
    # Duplicate only reviewed build/test inputs in our throwaway working directory.
    # No desktop binaries, avatar, application state, profile or release archive is copied.
    base = work / "launcher-v1"
    tests = base / "tests"
    src = base / "src"
    sdk = work / "desktop" / "bin"
    probe = work / "entry-fixture"
    for folder in (tests, src, sdk, base / "gate", probe):
        folder.mkdir(parents=True)
    for name in ("Launcher.cs", "Checks.cs", "Update.cs", "Dialogs.cs", "app.manifest"):
        (src / name).write_bytes(read(SOURCE / "src" / name))
    (src / "ProductEntry.cs").write_bytes(read(entry))
    (base / "gate" / "managed.py").write_bytes(read(SOURCE / "gate" / "managed.py"))
    for name in ("Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll",
                 "WebView2Loader.dll", "WebView2-LICENSE.txt", "WebView2-NOTICE.txt"):
        (sdk / name).write_bytes(read(HOST / "bin" / name))
    for name, expected in TESTS.items():
        data = read(SOURCE / "tests" / name)
        need(sha(data) == expected, "review revised recovery tests before use")
        if name == "Test-Recovery.py":
            old = b'PRODUCTION = ("Launcher.cs", "Checks.cs", "Update.cs", "Dialogs.cs")'
            need(data.count(old) == 1, "unexpected recovery source order")
            data = data.replace(old, old[:-1] + b', "ProductEntry.cs")')
        if name == "StubHost.cs":
            old = b" ui=desktop-glass orbit=v2"
            need(data.count(old) == 1, "unexpected recovery host contract")
            data = data.replace(old, b" ui=companion")
        (tests / name).write_bytes(data)
    adapter = HERE / "Sync-Launcher.ps1"
    read(adapter)
    ps = WINDOWS / "System32/WindowsPowerShell/v1.0/powershell.exe"
    run([ps, "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command",
         "$ErrorActionPreference='Stop'; . $env:NEXT_SCRIPT; "
         "Write-AmadeusLauncherSource -Source $env:NEXT_SOURCE -StagingDirectory $env:NEXT_DIR"],
        work, NEXT_SCRIPT=str(adapter), NEXT_SOURCE=str(src / "Launcher.cs"), NEXT_DIR=str(work))
    (src / "Launcher.cs").write_bytes(read(work / "Launcher.g.cs"))
    detail = ["patched Launcher.cs sha256=" + sha(read(src / "Launcher.cs"))]
    for name in BUILD[1:]:
        detail.append(name + " sha256=" + sha(read(src / name)))
    if integrated:
        detail.append(compare_integrated(work, src, target, release))
    # As in the transaction suite, use private locks and no process discovery.
    launcher = read(src / "Launcher.cs")
    scan = b'Process.GetProcessesByName("Amadeus.Desktop")'
    need(launcher.count(scan) == 1, "unexpected process check")
    launcher = launcher.replace(scan, b"new Process[0]").replace(
        b"Local\\Amadeus.", b"Local\\RecoveryTest." + uuid.uuid4().hex.encode("ascii") + b".")
    need(b"Local\\Amadeus" not in launcher and b"GetProcessesByName" not in launcher, "probe isolation")
    (probe / "Launcher.cs").write_bytes(launcher)
    (probe / "Release.txt").write_text("absent\nabsent\nProgram.cs\n", encoding="ascii")
    compiler = WINDOWS / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    run([compiler, "/nologo", "/utf8output", "/platform:x64", "/langversion:5", "/codepage:65001",
         "/target:exe", "/main:Amadeus.Entry.ProductProbe", "/out:Probe.exe",
         "/win32manifest:" + str(src / "app.manifest"), "/resource:Release.txt,Release.txt",
         "/r:System.Windows.Forms.dll", "/r:System.Drawing.dll", "/r:System.IO.Compression.dll",
         "/r:System.IO.Compression.FileSystem.dll", "Launcher.cs", *[src / n for n in BUILD[1:]],
         HERE / "EntryFixture.cs"], probe)
    checks = run([probe / "Probe.exe"], probe)
    need(len(checks) == 10 and all(line.startswith("PASS ") for line in checks), "expected all 10 entry checks")
    detail += checks
    detail += run([sys.executable, "-IBS", "-X", "utf8", tests / "Test-Recovery.py"], work)
    need(detail[-1].startswith("PASS 22 isolated"), "expected all recovery cases")
    need(read(src / "ProductEntry.cs") == read(entry), "adapter changed during verification")
    return detail


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--integrated", nargs="?", const="build", choices=("build", "root"),
                        help="check integration/ProductEntry.cs against the build output (default) or root EXE")
    mode = parser.parse_args().integrated
    need(os.name == "nt" and HERE.name == "launcher-next" and HERE.resolve() == HERE, "wrong fixture location")
    target = {None: HERE / "Amadeus.exe",
              "build": HERE.parent / "test-output" / "launcher-build" / "Amadeus.exe",
              "root": ROOT / "Amadeus.exe"}[mode]
    entry = (HERE.parent if mode else HERE) / "ProductEntry.cs"
    report_path = HERE / (f"verified-integrated-{mode}.txt" if mode else "verified.txt")
    summary, release = verify_binary(target)
    with tempfile.TemporaryDirectory(dir=HERE, prefix="check-") as directory:
        info = fixture(Path(directory), entry, target, release, mode)
    need(verify_binary(target) == (summary, release), "candidate or installed pair changed during tests")
    if mode:
        summary = ["target=" + target.relative_to(ROOT).as_posix(), "entry=integration/ProductEntry.cs"] + summary
    if report_path.exists():
        read(report_path)
    elif report_path.is_symlink():
        raise ValueError("redirected output")
    report = "\n".join(summary + info) + "\n"
    report_path.write_text(report, encoding="utf-8")
    print(report, end="")


if __name__ == "__main__":
    main()
