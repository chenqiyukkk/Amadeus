"""Run from a trusted checkout using python -I -B. No live desktop actions."""
from __future__ import annotations
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile

GATE = Path(__file__).resolve().parent
GATE_FILES = ("release.py", "managed.py", "environment.py", "package.py", "visual.py", "voice.py",
              "actor.py", "attestation.py", "offline_assets.py", "LOCAL-README.txt", "approved-runtime.json")
# Don't certify a new on-disk copy of a checker using an older loaded module.
# Recheck against the initial identities again before publishing.
START = {name: hashlib.sha256((GATE.parent.parent / name).read_bytes()).hexdigest().upper()
         for name in ["launcher-v1/gate/" + k for k in GATE_FILES] + ["launcher-v1/Pack-Portable.ps1"]}
sys.path.insert(0, str(GATE))
from managed import (BASE, HOST, LAUNCH_INPUTS, LIB, MARKER, checked, compile_launcher, inspect_managed,
                     inspect_provenance, read, require, sha)
from package import CURRENT, RUNTIME, assemble, audit_old, authorize, encode, inspect_bytes, load_payload
from environment import inspect_environment
from visual import inspect_visual
from voice import inspect_voice
from attestation import inspect_attestation

ROOT = BASE.parent


def run_check(fn, label):
    try:
        return fn()
    except (ValueError, OSError, subprocess.SubprocessError, LookupError, RuntimeError) as exc:
        # Paths and compiler output can contain user-specific information.
        details = type(exc).__name__
        if type(exc) is ValueError:
            if str(exc).startswith("runtime file rejected: "):
                details = "文件缺失、内容变化或含敏感信息，需复查 " + str(exc).split(": ", 1)[1]
            elif str(exc).startswith(("C# compilation failed", "release checker changed",
                                      "incorrect runtime baseline", "invalid WebView2 SDK",
                                      "unreviewed integration", "invalid source manifest",
                                      "expected asInvoker Windows GUI", "invalid embedded Release.txt")):
                details = str(exc)
        return {"ok": False, "errors": [label + " 检查失败，" + details]}
    except Exception:
        return {"ok": False, "errors": [label + " 检查未完成"]}


def snapshot(root):
    sections = {
        "provenance": run_check(lambda: inspect_provenance(root), "00:23 构建源清单"),
        "host": run_check(lambda: inspect_managed(root), "宿主或根入口"),
        "attestation": run_check(lambda: inspect_attestation(root), "受控挂载与恢复证据"),
        "visual": run_check(lambda: inspect_visual(root), "角色、设计或 Orbit"),
        "voice": run_check(lambda: inspect_voice(root), "离线语音"),
        "environment": run_check(lambda: inspect_environment(root), "运行环境"),
    }
    inputs = {}
    issues = [note for item in sections.values() for note in item["errors"]]
    for label, item in sections.items():
        if not item.get("ok") and not item.get("errors"):
            issues.append(label + " 未完成")

    def bind(key, value):
        if inputs.setdefault(key, value) != value:
            issues.append("同一输入在检查过程中发生变化，请重新核验")

    for label in ("provenance", "host", "attestation"):
        for name, digest in sections[label].get("inputs", {}).items():
            if digest is not None:
                bind(name, digest)
    for row in sections["visual"].get("resources", []):
        bind(row["path"], row["sha256"])
    for label in ("voice", "visual"):
        if not set(sections[label].get("payload", [])).issubset(CURRENT):
            issues.append("清单缺少组件运行文件")
    files, audit = {}, []

    def inventory():
        for name, digest in START.items():
            require(sha(read(root / name)) == digest, "release checker changed")
            bind(name, digest)
        payload, source = load_payload(root, audit)
        for name, digest in source.items():
            bind(name, digest)
        payload["README.txt"] = read(GATE / "LOCAL-README.txt")
        inspect_bytes("README.txt", payload["README.txt"])
        require(set(payload) == CURRENT - {"Amadeus.exe", "RELEASE.json"}, "missing mandatory file")
        files.update(payload)
        return {"ok": True, "errors": [], "expected_entries": len(CURRENT),
                "payload": {key: sha(val) for key, val in sorted(payload.items())}}

    sections["inventory"] = run_check(inventory, "发布清单与隐私")
    for item in audit:
        if item.get("source_sha256"):
            bind(item["path"], item["source_sha256"])
    drift = [row["path"] for row in audit if row["baseline"] is False]
    unverified = [row["path"] for row in audit if not row["scanned"]]
    if drift and not unverified and not sections["inventory"]["ok"]:
        sections["inventory"]["errors"] = ["运行文件摘要与已审版本不同，拒绝封包。涉及 " + "、".join(drift)]
    sections["inventory"]["unverified_contents"] = unverified
    sections["inventory"]["version_mismatches"] = drift
    sections["inventory"]["runtime_review"] = audit
    sections["inventory"]["expected_entries"] = len(CURRENT)
    sections["inventory"]["allowed_names"] = sorted(CURRENT)
    issues.extend(sections["inventory"]["errors"])
    # No freeze indicator, paths, audio transcript, cache WAV or timestamps
    # from a user's machine enter the distributed version record.
    stamp = sha(encode({"schema": 2, "inputs": inputs, "entries": sections["inventory"].get("payload"),
                        "voice": [row for row in sections["voice"].get("resources", []) if row["required"]],
                        "environment": sections["environment"].get("resources")}))
    try:
        if any(sha(read(root / name)) != digest for name, digest in inputs.items()):
            issues.append("检查期间有输入被修改，请重跑")
    except (ValueError, OSError):
        issues.append("检查期间有输入被移除、锁定或重定向，请重新核验")
    if os.path.lexists(root / MARKER) and not any("native-rebuild" in e for e in issues):
        issues.append("检查期间出现 native-rebuild，当前构建未冻结")
    return {"sections": sections, "errors": issues, "stamp": stamp}, files


def stage_sealed(folder, files, state):
    """Only after consent. The sealed launcher has two pins and no source-build branch."""
    stamp = state["stamp"]
    frozen = state["sections"]["host"]["inputs"]
    inputs = {k: read(ROOT / k) for k in LAUNCH_INPUTS}
    require(all(sha(data) == frozen.get(k) for k, data in inputs.items()), "launcher changed")
    require({k: sha(v) for k, v in files.items()} == state["sections"]["inventory"]["payload"],
            "payload changed")
    entry = compile_launcher(folder, inputs, [sha(files[HOST]), sha(files[LIB])], False)
    staged = folder / ("Amadeus-" + stamp[:16])
    staged.mkdir()
    files["Amadeus.exe"] = entry
    for name, data in files.items():
        target = staged / name
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
    # Run only the launcher we compiled, in its quiet inspection mode.
    # The desktop executable must never be started by the release tool.
    result = subprocess.run([staged / "Amadeus.exe", "--check"], cwd=folder, capture_output=True,
                            timeout=20, creationflags=subprocess.CREATE_NO_WINDOW)
    require(result.returncode == 0, "sealed launcher preflight failed")


def publish(state, files, approval, qa=None):
    stamp = state["stamp"]
    authorize(stamp, approval, state["errors"], qa)
    final = BASE / ("Amadeus-" + stamp[:16] + ".zip")
    require(not os.path.lexists(final) and not os.path.lexists(final.with_suffix("")), "existing release")
    with tempfile.TemporaryDirectory(dir=BASE, prefix="gate-output-") as tmp:
        folder = Path(tmp).resolve()
        require(folder.parent == BASE, "unexpected stage")
        stage_sealed(folder, files, state)
        blob = assemble(files, stamp, approval, state["errors"], (ROOT / HOST).stat().st_mtime, qa)
        part = folder / "private.zip"
        part.write_bytes(blob)
        require(sha(read(part)) == sha(blob), "archive write mismatch")
        # A marker, changed source, resource, SDK or newly failed prerequisite
        # invalidates the approval, including changes during compression.
        after, _ = snapshot(ROOT)
        authorize(after["stamp"], approval, after["errors"], qa)
        require(not os.path.lexists(ROOT / MARKER), "pending update")
        require(not os.path.lexists(final.with_suffix("")) and sha(read(part)) == sha(blob), "stage changed")
        os.rename(part, final)  # Windows refuses to replace an existing file.
    return {"file": final.name, "sha256": sha(blob), "entries": len(CURRENT)}


def brief(report):
    sections = report["sections"]
    tests = sections["attestation"].get("evidence", {})
    source = sections["provenance"].get("evidence", {})
    host = sections["host"].get("evidence", {})
    rows = sections["inventory"].get("runtime_review", [])
    when = datetime.fromisoformat(report["inspected_utc"]).astimezone().isoformat(timespec="seconds")
    lines = ["# Amadeus · 00:23 缓潮版候选审计", "", "**" + report["status"] + "**　" + when, "",
             "已生成本机包。" if report["package_created"] else "此次没有生成包。旧 ZIP 一律拒绝交付。", ""]
    if report["errors"]:
        lines.extend(["## 阻断原因", "", *["- " + msg for msg in report["errors"]], ""])
    else:
        lines.extend(["完整候选版本戳", "", "    " + report["stamp"], ""])
    lines.extend(["## 现场文件和历史证据", "", "| 分项 | 结论 |", "| --- | --- |"])
    for name, title in (("provenance", "源码与构建记录"), ("host", "入口、宿主与操作库"),
                        ("attestation", "受控挂载与恢复记录"), ("visual", "清透材质、Orbit 和角色"),
                        ("voice", "离线声音"), ("environment", "本机运行环境"), ("inventory", "便携清单与隐私")):
        lines.append(f"| {title} | " + ("通过" if sections[name].get("ok") else "阻断") + " |")
    lines.append("")
    for name in ("Amadeus.exe", HOST, LIB):
        if name in host:
            entry = host[name]
            verdict = "与隔离编译一致" if entry["matches"] else "与隔离编译不一致"
            lines.append(f"- {name}　{verdict}　" + entry["sha256"][:12] + "…")
    if source:
        lines.append(f"- 验收清单共 {source['source_files']} 项，当前匹配 {source['matched']} 项。")
    if tests.get("controlled_native_verified"):
        lines.append("- 已比对 00:25 的受控单内屏挂载、同屏重挂、退出和前台记录。"
                     "本轮未运行桌面，未验证日常双击、真实升级、鼠标命中或可见首帧。")
    if rows:
        count = sum(row["scanned"] for row in rows)
        lines.append(f"- 清单固定 {len(CURRENT)} 项，{count}/{len(rows)} 项运行输入完成内容扫描。"
                     "其余为受限入口、包内说明和版本记录。内容扫描与版本匹配分别判断。")
    decision = ("须先复验所有变化，再由 01 与独立 QA 分别确认同一版本。" if report["errors"]
                else "等待 01 与独立 QA 分别确认同一版本。输入变更须重新审计。")
    lines.extend(["", decision if not report["package_created"] else "仅限原项目本机私人使用。",
                  "", "[详细摘要及差异](release-gate.json) · [检查步骤](../RELEASE.md)", ""])
    return "\n".join(lines)


def write_file(directory, name, data):
    dest = directory / name
    if os.path.lexists(dest):
        checked(dest)
    with tempfile.NamedTemporaryFile(dir=directory, delete=False) as f:
        f.write(data)
    try:
        os.replace(f.name, dest)
    finally:
        Path(f.name).unlink(missing_ok=True)


def write_report(report):
    checked(BASE, True)
    (BASE / "reports").mkdir(exist_ok=True)
    directory = checked(BASE / "reports", True)
    write_file(directory, "release-gate.json", json.dumps(report, ensure_ascii=False, indent=2).encode("utf-8"))
    write_file(directory, "CANDIDATE.md", brief(report).encode("utf-8"))


def main():
    parser = argparse.ArgumentParser(allow_abbrev=False)
    parser.add_argument("--freeze-01", default=None)
    parser.add_argument("--freeze-qa", default=None)
    parser.add_argument("--list-inputs", action="store_true")
    args = parser.parse_args()
    requested = args.freeze_01 is not None or args.freeze_qa is not None
    if args.list_inputs:
        if requested:
            parser.error("read-only inventory cannot carry approval")
        # Existing fixture harness reads these sources. Never include generated
        # files, a live .cache, user voice files or a previous extraction.
        print("\n".join(RUNTIME))
        return 0
    checked(BASE, True)
    state, files = snapshot(ROOT)
    report = dict(schema=2, inspected_utc=datetime.now(timezone.utc).isoformat(), status="BLOCKED",
                  freeze_required=["01", "independent QA"], package_created=False,
                  stamp=state["stamp"], errors=state["errors"], sections=state["sections"])
    report["historical_audit"] = run_check(lambda: audit_old(BASE), "旧版样本")
    if not state["errors"]:
        report["status"] = "AWAITING_01_AND_QA"
    if requested:
        try:
            report["archive"] = publish(state, files, args.freeze_01, args.freeze_qa)
            report["package_created"] = True
            report["status"] = "PRIVATE_LOCAL_PACKAGE"
        except Exception:
            report["status"] = "BLOCKED"
            report["errors"].append("未生成最终包。请复核阻断项、01 与独立 QA 各自确认的完整版本戳和目标目录。")
    write_report(report)
    for key, item in report["sections"].items():
        print(key, "PASS" if item.get("ok") else "BLOCK")
    print(report["status"], report["stamp"])
    for note in report["errors"]:
        print("-", note)
    print("history:", report["historical_audit"].get("status", "not verified"))
    return {"BLOCKED": 1, "AWAITING_01_AND_QA": 10, "PRIVATE_LOCAL_PACKAGE": 0}[report["status"]]


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as exc:
        print("BLOCKED", type(exc).__name__, "检查未完成，禁止使用旧报告作为发布凭据")
        sys.exit(2)
