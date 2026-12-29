"""Offline DriftTheme audit. No HWNDs, display queries, real catalog, or input."""
from datetime import datetime, timezone
import json
from pathlib import Path
import runpy
import subprocess
import sys


HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent / "desktop-orbit/orbit-v3"
HOST = HERE.parent.parent / "desktop"
TOOLS = runpy.run_path(str(HERE / "run.py"))
digest, execute = TOOLS["digest"], TOOLS["execute"]

# Reviewed experimental source, never host code, compiled preview or test assets.
PINS = {
    "DriftLayout": "c053d534f09f38d6fcc120bebc7ead6b4e94afaaaed87d6f9f02131e0825b986",
    "DriftMotion": "625a6834add527f7ee6639be729f14766d8e8fbaced540fa7ce6aca8bad07acd",
    "DriftLabels": "da22d2d97df94c7221f4dbebe8b2c6becb14b085e1b53ec9b0af71f3a0aaa8ac",
    "DriftArt": "4f58baa0a83d081bd1ff1c5e48fe8a9a30103b7cc9e510d7b3a6a0ec3ad7ed24",
    "DriftTheme": "8722caa9e3fbbf906b07b404f553f656eef02098685a5ccb6280da836dedfdef",
}


def snapshot():
    data = {}
    for name in (*PINS, "DesktopChrome", "DesktopOrbit", "OrbitReview", "OrbitV2.g"):
        path = (ROOT if name in PINS else HOST) / (name + ".cs")
        if path.resolve() != path or path.stat().st_size > 256 * 1024:
            raise ValueError("unexpected source")
        data[name] = path.read_bytes()
    return data, {k: digest(v) for k, v in data.items()}


def host_checks(data):
    # Source comparison only. Never compile the full generated mirror or its imports.
    text = {k: "\n".join(v.decode("utf-8-sig").splitlines()) for k, v in data.items()}
    chrome, orbit = text["DesktopChrome"], text["DesktopOrbit"]
    result = {"constructor": "desktopRing=new OrbitV3.DriftTheme(CanUseRing,RingLook," in chrome,
              "configuration": "desktopRing.Configure(68,132);" in chrome and
                               "desktopRing.ConfigureMotion(OrbitV3.CurrentStyle.Tide,still);" in orbit,
              "folded_reservation":
                  "if(reserve.IsEmpty && foldedEntry!=null && foldedEntry.Visible)reserve=foldedEntry.Bounds;" in orbit
                  and "desktopRing.Update(surfaceId,selected.Bounds,work,nativeActor,reserve," in orbit,
              "layered_window_cache":
                  "if (rect.Size != Box.Size || PaintKey != key)" in text["OrbitV2.g"]}
    marker = "namespace Amadeus.OrbitV3\n{\n"
    for name in PINS:
        imports, _, body = text[name].partition(marker)
        retained = "\n".join("    " + line for line in imports.splitlines() if line)
        block = "// Source: desktop-orbit/orbit-v3/" + name + ".cs\n" + marker + retained + "\n\n" + body.rstrip()
        result["mirror_" + name] = bool(body) and text["OrbitReview"].count(block) == 1
    return result


def extract(data):
    rows = {k: v.decode("utf-8-sig").splitlines() for k, v in data.items()}
    pure = []
    for key in ("DriftLayout", "DriftMotion", "DriftLabels", "DriftArt"):
        lines = rows[key]
        if key == "DriftArt":
            # Only tile painting and its in-memory pixel helpers. No label fonts.
            lines = lines[:145] + [
                "internal static Bitmap Nameplate(Size size,string label) { throw new NotSupportedException(); }",
                "}", "}"]
        pure.append("namespace Unit {\n" + "\n".join(lines) + "\n}")
    # Tick, Look, Paint, Leave, Receive, Current, Authorized, OpenFromClick only.
    methods = "\n".join(rows["DriftTheme"][323:504])
    # Same reviewed Interior / ChatSpace / Gap decisions as the legacy probe.
    pins = json.loads((HERE / "reviewed.json").read_text(encoding="utf8"))
    layout = {}
    for key in ("inner", "chat"):
        name, start, end, marker, expected = pins[key]
        loc, = [i for i, line in enumerate(rows[name]) if line.strip() == marker]
        section = "\n".join(rows[name][loc:loc+end-start+1])
        if digest(section.encode()) != expected:
            raise ValueError("host layout changed")
        layout[key] = section
    return ((HERE / "v3.cs.in").read_text(encoding="utf8")
            .replace("@@inner@@", layout["inner"]).replace("@@chat@@", layout["chat"])
            .replace("@@pure@@", "\n".join(pure)).replace("@@methods@@", methods))


def main():
    report = {"run_utc": datetime.now(timezone.utc).isoformat(timespec="seconds"),
              "evidence": "orbit-v3-experimental-source-only",
              "synthetic_clock": True, "measures_live_desktop": False,
              "measures_host": False, "real_windows": False}
    code = 2
    try:
        data, hashes = snapshot()
        report["source_sha256"] = hashes
        report["host_source_only"] = host_checks(data)
        changed = [name for name in PINS if hashes[name] != PINS[name]]
        if changed:
            report.update(status="REVIEW_REQUIRED", changed_sections=changed)
        else:
            source = extract(data)
            report["probe_sha256"] = digest(source.encode())
            checks = report["checks"] = execute(source)
            if "error" in checks:
                report["status"] = "INCOMPLETE"
            elif snapshot()[1] != hashes:
                report["status"] = "SOURCE_CHANGED_DURING_RUN"
            elif checks.get("failed") != 0:
                report["status"], code = "FAILED", 1
            else:
                report["status"], code = "ISOLATED_CHECKS_COMPLETED", 0
                report["findings"] = [k for k, v in checks.items() if k.endswith("_gap") and v]
                if not all(report["host_source_only"].values()):
                    report["findings"].append("host_binding_review_required")
                if "--strict" in sys.argv and report["findings"]:
                    code = 1
    except (OSError, ValueError, KeyError, subprocess.SubprocessError) as exc:
        report.update(status="INCOMPLETE", error=type(exc).__name__)
    print(json.dumps(report, sort_keys=True, indent=2))
    return code


if __name__ == "__main__":
    sys.exit(main())
