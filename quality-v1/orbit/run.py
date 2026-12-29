"""Isolated Windows native geometry and click checks, no user desktop APIs."""
from __future__ import annotations

import hashlib
import json
import os
from datetime import datetime, timezone
from pathlib import Path
import re
import subprocess
import sys
import tempfile


HERE = Path(__file__).resolve().parent
DESKTOP = HERE.parent.parent / "desktop"
FILES = {"DesktopShortcuts", "DesktopBar", "DesktopChrome", "DesktopVisibility",
         "DesktopOrbit", "OrbitWindow"}
V2 = HERE.parent.parent / "desktop-orbit/orbit-v2"
# Entire pure classes reviewed. No OrbitTheme, native window, or Shell code.
PURE = {
    "OrbitLayout": "6c6ecb3d44d04506f37aa5d8e4d0f4de94c6038b64979b72b206822c7256e841",
    "OrbitMotion": "140f15d6dcce5d900290510a71b6d469fb2ccea94022b657a7262b3918bd0cdd",
}


def source_path(name):
    return (V2 if name in PURE or name == "OrbitWindow" else DESKTOP) / (name + ".cs")


def digest(data):
    return hashlib.sha256(data).hexdigest()


def extract():
    """Only include reviewed source, never compile the host or run its tests."""
    pins = json.loads((HERE / "reviewed.json").read_text(encoding="utf8"))
    rows, hashes, sections, changed = {}, {}, {}, []
    for name in sorted(FILES | PURE.keys()):
        path = source_path(name)
        if path.resolve() != path or path.stat().st_size > 256 * 1024:
            raise ValueError("unexpected source")
        data = path.read_bytes()
        rows[name] = data.decode("utf-8-sig").splitlines()
        hashes[name] = digest(data)
        if name in PURE:
            if hashes[name] != PURE[name]:
                changed.append(name)
            else:
                sections[name] = "\n".join(rows[name])
    for key, (name, start, end, marker, expected) in pins.items():
        lines = rows[name]
        found = [i for i, line in enumerate(lines) if line.strip() == marker]
        if len(found) != 1:
            changed.append(key)
            continue
        body = "\n".join(lines[found[0]:found[0] + end - start + 1])
        if digest(body.encode()) != expected:
            changed.append(key)
            continue
        sections[key] = body
    # Ensure a complete one-to-one set of captions without compiling any free-form UI text.
    captions = [line.strip() for line in rows["DesktopBar"] if "string[] DockLabels" in line]
    if len(captions) != 1 or not re.fullmatch(
            r'static readonly string\[\] DockLabels\s*=\s*\{\s*"[^"\\]+"(?:\s*,\s*"[^"\\]+"){4}\s*\};',
            captions[0]):
        changed.append("dock_caption_count")
    if changed:
        return None, hashes, changed
    harness = (HERE / "probe.cs.in").read_text(encoding="utf8")
    if set(re.findall(r"@@(\w+)@@", harness)) != set(sections):
        raise ValueError("source layout changed")
    return re.sub(r"@@(\w+)@@", lambda m: sections[m[1]], harness), hashes, []


def execute(source):
    framework = Path(os.environ["SystemRoot"]) / "Microsoft.NET/Framework64/v4.0.30319"
    csc = framework / "csc.exe"
    with tempfile.TemporaryDirectory(prefix="fixture-", dir=HERE) as folder:
        root = Path(folder)
        cs, exe = root / "probe.cs", root / "probe.exe"
        cs.write_text(source, encoding="utf-8-sig")
        env = {"SystemRoot": os.environ["SystemRoot"], "WINDIR": os.environ["SystemRoot"],
               "TMP": folder, "TEMP": folder, "PATH": str(framework)}
        # Do not load compiler response files, host DLLs or the user's compiler options.
        command = [str(csc), "/nologo", "/noconfig", "/platform:x64", "/target:exe",
                   "/r:System.dll,System.Core.dll,System.Drawing.dll", "/out:" + str(exe), str(cs)]
        options = dict(env=env, cwd=root, capture_output=True, timeout=20,
                       creationflags=subprocess.CREATE_NO_WINDOW, stdin=subprocess.DEVNULL)
        build = subprocess.run(command, **options)
        if build.returncode:
            return {"error": "compiler", "codes": sorted(set(re.findall(
                r"CS\d{4}", build.stdout.decode("utf8", "replace"))))}
        run = subprocess.run([str(exe)], **options)
        if run.returncode:
            return {"error": "isolated probe failed", "code": run.returncode}
        result = {}
        for line in run.stdout.decode("ascii").splitlines():
            key, _, value = line.partition("=")
            if not re.fullmatch("[a-z_][a-z0-9_]*", key) or not value.isdigit() or key in result:
                raise ValueError("invalid isolated result")
            result[key] = int(value)
        if not result.get("assertions"):
            raise ValueError("empty isolated result")
        return result


def main():
    report = {"evidence": "isolated-native-geometry", "measures_live_desktop": False,
              "measures_orbit_speed": False, "speed_scope": "v2_synthetic_clock_only",
              "run_utc": datetime.now(timezone.utc).isoformat(timespec="seconds")}
    code = 2
    try:
        source, hashes, changed = extract()
        report["source_sha256"] = hashes
        if changed:
            report.update(status="REVIEW_REQUIRED", changed_sections=changed)
        else:
            report["probe_sha256"] = digest(source.encode())
            result = execute(source)
            report["checks"] = result
            if "error" in result:
                report["status"] = "INCOMPLETE"
            elif any(digest(source_path(k).read_bytes()) != v
                     for k, v in hashes.items()):
                report["status"] = "SOURCE_CHANGED_DURING_RUN"
            elif result["failed"]:
                report["status"], code = "FAILED", 1
            else:
                report["status"], code = "ISOLATED_CHECKS_COMPLETED", 0
                report["findings"] = [k for k, v in result.items() if k.endswith("_gap") and v]
                if "--strict" in sys.argv and report["findings"]:
                    code = 1
    except (KeyError, OSError, ValueError, subprocess.SubprocessError) as exc:
        report.update(status="INCOMPLETE", error=type(exc).__name__)
    print(json.dumps(report, ensure_ascii=True, sort_keys=True, indent=2))
    return code


if __name__ == "__main__":
    sys.exit(main())
