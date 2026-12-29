"""Exercise the real desktop controller in fresh processes, with no actual desktop or API."""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
HOST = ROOT / "desktop"
BIN = HOST / "bin"
COLD = ROOT / "integration" / "test-output"
DLLS = ("Amadeus.Actions.dll", "Microsoft.Web.WebView2.Core.dll",
        "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll")


def run():
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    receipt = (BIN / "Amadeus.build").read_text("utf-8-sig").splitlines()
    pinned = [receipt[1], "E6C517412C245C0F0D65FC494D4F7BF883EBA3CFD7023C3F66CC1FE774EC0A22",
              "362EDE7ADC427FF631CD313418D6D331C01EB1F7874A5CA54911130739792145",
              "2F965E10AED3B356A408978A0E6D74EB86E3E722DD008FA9AD39F68884479E85"]
    if COLD.resolve() != COLD or not COLD.is_dir():
        raise RuntimeError("A local, unredirected output folder is required")
    with tempfile.TemporaryDirectory(prefix="amadeus-cold-", dir=COLD) as path:
        temp = Path(path)
        stage = temp / "desktop" / "bin"
        stage.mkdir(parents=True)
        (temp / "fixture-only").touch()
        worker = temp / "integration" / "service.py"
        worker.parent.mkdir()
        (worker.parent / "test-output").mkdir()
        (stage.parent / "test-output").mkdir()
        worker.write_text("from pathlib import Path\nimport sys\nsys.path.insert(0, " + repr(str(ROOT))
                          + ")\nfrom conversation.verify_private_ai_host import child_main\n"
                          + "raise SystemExit(child_main(Path(__file__).parent/'profile'))\n", encoding="utf-8")
        for name, expected in zip(DLLS, pinned, strict=True):
            copy = Path(shutil.copyfile(BIN / name, stage / name))
            if hashlib.sha256(copy.read_bytes()).hexdigest().upper() != expected:
                raise RuntimeError("Test assembly changed")
        env = {k: os.environ[k] for k in ("SYSTEMROOT", "WINDIR", "SYSTEMDRIVE", "PATH",
                                         "USERPROFILE", "LOCALAPPDATA") if k in os.environ}
        env.update(TEMP=str(temp), TMP=str(temp), PYTHONNOUSERSITE="1")
        kwargs = dict(cwd=temp, env=env, stdin=subprocess.DEVNULL, capture_output=True,
                      timeout=45, creationflags=subprocess.CREATE_NO_WINDOW)
        exe = stage / "StartupChecks.exe"
        sources = sorted(HOST.glob("*.cs")) + [
            ROOT / "desktop-orbit" / "native" / (name + ".cs")
            for name in ("OrbitCatalog", "OrbitHost", "OrbitPicker")
        ] + [ROOT / "integration" / "CompanionStartupChecks.cs"]
        args = [compiler, "/nologo", "/target:exe", "/platform:x64", "/codepage:65001", "/langversion:5",
                "/optimize+", "/main:Amadeus.ControlWindow", f"/win32manifest:{HOST / 'app.manifest'}",
                f"/out:{exe}", "/r:System.Drawing.dll", "/r:System.Web.Extensions.dll", "/r:Accessibility.dll",
                "/r:System.Windows.Forms.dll", "/r:System.Net.Http.dll", f"/r:LocalActions={stage / DLLS[0]}",
                f"/r:{stage / DLLS[1]}", f"/r:{stage / DLLS[2]}", *sources]
        data = stage.parent / "test-data"
        data.mkdir()
        for phase, command in [("compile", args)] + [(p, [exe, p]) for p in ("authorize", "blocked", "resume", "offline")]:
            if phase == "blocked":
                (data / "memory-enabled").write_text("enabled", encoding="ascii")
                (data / "profile.sqlite3").mkdir()
            if phase == "resume":
                # No existing database is moved or removed by this fixture.
                (data / "profile.sqlite3").rmdir()
            result = subprocess.run(command, **kwargs)
            if result.returncode:
                sys.stderr.write((result.stdout + result.stderr).decode("utf-8", "replace")[:1800])
                raise RuntimeError(f"Desktop cold launch failed during {phase} ({result.returncode})")
            print("PASS isolated full controller", phase, flush=True)
        if (temp / "synthetic-calls").read_bytes() != b"**hwnscr*":
            raise RuntimeError("Unexpected model activity")
        print("PASS provider to desktop gestures, explicit opt-out, missing cue, neutral mood")
        print("PASS local capability list, demonstration, replay and cross-thread isolation")
        print("PASS sequence grammar, unavailable stage, isolated app request and Mandarin trial + follow-up")


if __name__ == "__main__":
    run()
