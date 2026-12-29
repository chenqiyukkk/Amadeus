"""Read-only evidence checks for the 00:23 integrated build and bounded 00:25 run.

No imports from the checkout, no executable probes, no live log, and no paths
obtained from a receipt. The controlled run is *not* the normal startup handshake.
"""
from __future__ import annotations

from hashlib import sha256
import os
from pathlib import Path
import re
import stat


LIVE = "integration/test-output/native-20261227-002508/"
TIDE = "integration/test-output/tide-v3/"
NEXT = "integration/launcher-next/"
ENTRY = "Amadeus.exe"
HOST = "desktop/bin/Amadeus.Desktop.exe"
LIB = "desktop/bin/Amadeus.Actions.dll"
RECEIPT = "desktop/bin/Amadeus.build"
BAKED = "desktop/actor-baked.js"
LOGS = tuple(LIVE + name + ".txt" for name in (
    "native-entry", "native-desktop", "native-witness", "native-after"
)) + tuple(TIDE + name + ".txt" for name in (
    "installed", "product-entry", "native-experience", "verified-integrated-root",
    "lease-recovery", "legacy-focus-fixed"
))
# SHA-256 of the ten concatenated binary digests in LOGS order. These are
# historical records. A replacement run needs separate review and dates.
RECORD_SET = "6514855A19D5750B5A6A9217B598B813378EF8FAAB052A9E4F9D44CE2C611B08"
# These two probes are outside the installation's 162-file source receipt.
ENTRY_PROBE = "D6FF6913615B841EBCE7BFA8B8B740E1272B750300C0EA303DF46EB4CB14269B"
RECOVERY_RUNNER = "8CC79AA2D8A4BCF783BC4097C76F1380D44A9C46A6D29DC8E6A0AB23A4D1819C"
CASES = """after-swap old-moved before-move install-locked rollback-busy rollback-locked
recover-locked foreign-backup mixed-install new-marker rollback restore commit commit-clean
embedded-old commit-raced bad-journal bad-marker missing-journal two-journals commit-missing commit-detached""".split()
STAMP = r"2026-12-27T00:\d\d:\d\d\.\d{7}\+08:00"


class _Mismatch(Exception):
    pass


def _need(condition, label):
    if not condition:
        raise _Mismatch(label)


def _sha(data):
    return sha256(data).hexdigest().upper()


def _read(path):
    for part in (*reversed(path.parents), path):
        s = part.lstat()
        _need(not stat.S_ISLNK(s.st_mode) and not getattr(s, "st_file_attributes", 0) & 0x400,
              "证据路径含链接或重定向")
        if part != path:
            _need(stat.S_ISDIR(s.st_mode), "证据目录类型异常")
    _need(stat.S_ISREG(s.st_mode) and s.st_nlink == 1 and 0 < s.st_size <= 16 << 20, "证据文件类型或长度异常")
    with path.open("rb") as f:
        data = f.read(s.st_size + 1)
        end = os.fstat(f.fileno())
    _need(os.path.samestat(s, end) and len(data) == s.st_size == end.st_size
          and s.st_mtime_ns == end.st_mtime_ns, "读取期间证据发生变化")
    return data


def _ordered(lines, expected, label):
    it = iter(lines)
    for value in expected:
        _need(value in it, label)


def _events(log, lower, upper):
    _need(log.endswith("\n") and " FAIL " not in log and "glass fallback=" not in log, "诊断不完整或报告失败")
    last = lower
    events = []
    for raw in log.splitlines():
        match = re.fullmatch(f"({STAMP}) (.+)", raw)
        if not match:
            # Explorer tree snapshots contain untimestamped continuation lines.
            _need(not raw.startswith(("20", "mode=", "tray=", "revealed ", "attached ", "FAIL ")), "异常会话记录")
            continue
        stamp, event = match.groups()
        _need(last <= stamp <= upper, "事件不在本次运行时间范围内")
        last = stamp
        events.append(event)
    _need(len(events) > 3 and sum(x.startswith("mode=") for x in events) == 1 and
          not any(x.startswith("tray=") for x in events), "受控会话混入日常托盘或其他进程记录")
    return events


def _identity(events, host, actions, scripts, bundle, actor):
    mode = re.fullmatch(r"mode=native verify=True displays=1 process=([1-9]\d*) manager=[1-9]\d*", events[0])
    _need(mode and re.fullmatch(r"host=desktop-local build=\S+ sha256=" + host +
                                r" chat=NativeChat voice=muted", events[1]) and
          events[2] == f"actions-file sha256={actions} ui=desktop-glass orbit=v3",
          "受控宿主 PID、版本或 Actions 不匹配")
    _need(not any(e.startswith(("host=", "actions-file ")) for e in events[3:]), "宿主版本记录重复")
    _ordered(events, ["actor pack=baked snapshot=" + actor, scripts, bundle,
                      "desktop motion=orbit-v3/Tide referenceSeconds=132 dip=68 reduced=False"],
             "角色、注入脚本或缓潮资源不匹配")
    for locale in ("ja-JP", "zh-CN"):
        _need(f"PASS provider=GPT-SoVITS preset=A/v5turbo asset=greeting.{locale}.wav 48000 Hz "
              "matches audition-level PCM, no audio device" in events, "静音双语缓存验证缺失")
    return mode[1]


def _mount(events, scripts, bundle, pid, witness):
    attach = "attached raised=True managedVisible=True target={X=0,Y=0,Width=3200,Height=2000} alpha=0"
    reveals = [e for e in events if e.startswith("revealed ")]
    _need(len(reveals) == 2 and not any(e.startswith(("detached ", "SKIP ")) for e in events),
          "受控挂载或恢复揭层次数异常")
    pairs = [re.fullmatch(r"revealed alpha=255 covered=False service=True animated2D=True preview=False "
                          r"layer=([1-9]\d*) servicePid=([1-9]\d*) foregroundUnchanged=True", e) for e in reveals]
    _need(all(pairs) and pairs[0][1] != pairs[1][1] and pairs[0][2] == pairs[1][2] != pid,
          "重挂未更换自有层，或服务进程发生变化")
    first, second = (p[1] for p in pairs)
    observed = [e for e in events if e.startswith(("attached ", "native session assets=", "injected ", "served ",
                                                   "revealed ", "recover ", "recovered ", "shutdown "))]
    _need(observed == [attach, "native session assets=5 reused=False source=project-only", scripts, bundle,
                       reveals[0], "recover source=test-recreate-owned-layer oldLayer=" + first,
                       attach, "native session assets=5 reused=True source=project-only", scripts, bundle,
                       reveals[1], "recovered same display",
                       "shutdown managerVisible=False layerGone=True serviceDisposed=True"],
          "受控会话的初次挂载、资源复用、重挂或退出顺序不符")
    _ordered(events, [reveals[0], "PASS passive desktop, no preview UI",
                      "PASS pause suspended WebView2 and hid layer",
                      "rate/frame at pause and resume [[0,95],[12,95]]",
                      "PASS zero new render ticks between rate 0 and 12", reveals[1],
                      "PASS same-screen reacquire after releasing own layer",
                      "PASS recovered WebView2 frames 6 -> 12 rate=12", "owned service exit clean=True",
                      "shutdown managerVisible=False layerGone=True serviceDisposed=True",
                      "PASS wallpaper + webview HWNDs destroyed", "PASS same shell hierarchy, tray and foreground",
                      "PASS background slot vacant after exit"], "暂停、重挂、服务退出或系统桌面恢复证据缺失")
    stages = "manager access mount attach reveal after-shelf reattach reveal-again after-release".split()
    _need([e for e in events if e.startswith("focus ")] ==
          [f"focus stage={s} sameAsEntry=True owned=False manager=False managerActivations=0" for s in stages],
          "受控进程前台记录异常")
    samples = witness.splitlines()
    _need(samples[-1] == "count=65 same=65 hostForeground=0" and len(samples) > 2 and
          all(re.match(STAMP + r" t=\d+ projectPid=" + pid + " foregroundSame=True foregroundIsHost=False ", line)
              for line in samples[:-1]), "外部采样与宿主进程或前台状态不符")
    visible = [re.search(r"layer=(\d+) visible=True webViewVisible=True alpha255=True ", line)
               for line in samples if "Live project host verified." in line and "topLevelOrdinary=0" in line]
    layers = [m[1] for m in visible if m]
    _need(set(layers) == {first, second} and layers[0] == first and layers[-1] == second,
          "外部采样未分别确认两次揭层")
    return pairs[0][2], first, second


def _recovery(text, inputs, receipt, exe, host, actions):
    # The standalone launcher and its GUI fixture use v2. Only the synchronized
    # launcher linked with integration/ProductEntry.cs is the v3 root binary.
    _need(receipt == text(NEXT + "verified-integrated-root.txt"), "归档入口检查与集成记录不一致")
    lines = receipt.splitlines()
    _need(lines[:6] == ["target=Amadeus.exe", "entry=integration/ProductEntry.cs", "candidate sha256=" + exe,
                        "Release.txt installed host=" + host, "installed actions=" + actions,
                        "PASS PE x64 GUI asInvoker; matched release pair and 70 desktop sources; selected=baked"],
          "入口检查未绑定当前根程序及两个安装文件")
    for name in ("Checks.cs", "Update.cs", "Dialogs.cs", "ProductEntry.cs"):
        path = ("integration/" if name == "ProductEntry.cs" else "launcher-v1/src/") + name
        text(path)
        _need(name + " sha256=" + inputs[path] in lines, "集成入口检查绑定的源码不一致")
    launcher = text("launcher-v1/src/Launcher.cs")
    sync = text(NEXT + "Sync-Launcher.ps1")
    _need("elapsed.ElapsedMilliseconds - since >= 550" in launcher and
          "ReadyLayer(host.Id, hash, actionsHash, scripts, bundle, minimum) == seen" in launcher and
          "mode=native verify=False" in launcher and "tray=created " in launcher and
          "ui=desktop-glass orbit=v3" in sync and "ExpectedBundle(baked ?? art)" in sync and
          "installedEvidence=native" in text("integration/ProductEntry.cs"),
          "日常揭层、集成素材适配或受控诊断入口与验收不一致")
    # Compare the exact source represented by the handshake probe. Treat the
    # three reviewed substitutions as data; never invoke the PowerShell adapter.
    patched = launcher.replace("\r", "")
    changes = (
        ('" ui=desktop-glass orbit=v2") return null;', '" ui=desktop-glass orbit=v3") return null;'),
        ('using (var art = File.OpenRead(At(Scene))) {',
         'using (var art = File.OpenRead(At(Scene)))\n                using (var baked = LockBaked(art)) {'),
        ('string bundle = "served avatar/kurisu2d/bundle.js bytes=" + art.Length + " sha256=" + Digest(At(Scene));',
         'string bundle = ExpectedBundle(baked ?? art);'),
    )
    for old, new in changes:
        _need(patched.count(old) == 1 and old in sync, "集成入口同步条件已改变")
        patched = patched.replace(old, new)
    _need(lines[6] == "patched Launcher.cs sha256=" + _sha(patched.encode()), "日常揭层逻辑与验证过的集成源码不符")
    _need(re.fullmatch(r"PASS production binary matches isolated launcher rebuild; normalized sha256=[0-9A-F]{64}",
                       lines[11]), "缺失独立重编译比对记录")
    probe = text(NEXT + "EntryFixture.cs")
    cases = lines[12:22]
    _need(len(set(cases)) == 10 and all(e.startswith("PASS ") and '"' + e[5:] + '"' in probe for e in cases)
          and "PASS v3 complete reveal accepted" in cases and
          "PASS v2 wrong pid test-mode and wrong digests rejected" in cases and
          "PASS incomplete detached repeated and oversized sessions rejected" in cases,
          "十项集成入口测试未全部匹配")
    runner = text(NEXT + "verify.py")
    _need(inputs[NEXT + "verify.py"] == RECOVERY_RUNNER and inputs[NEXT + "EntryFixture.cs"] == ENTRY_PROBE,
          "集成入口或恢复探针已变化，需重新复核")
    for name in ("Test-Recovery.py", "StubHost.cs", "RecoveryFixture.cs"):
        path = "launcher-v1/tests/" + name
        text(path)
        _need(f'"{name}": "{inputs[path]}"' in runner, "隔离恢复测试源码与记录不符")
    expected = ["PASS " + case for case in CASES] + ["PASS 22 isolated Windows recovery cases, no application launch"]
    _need(lines[22:] == expected == text("launcher-v1/reports/recovery-tests.txt").splitlines(),
          "22 项独立恢复检查与集成测试不符")
    gui = text("launcher-v1/tests/verified.txt").splitlines()
    _need(all("PASS Handoff case " + case in gui for case in
              ("tray-only", "no-attach", "reveal-exit", "reveal-detached", "wrong-actions", "history")) and
          gui[-1] == "PASS Following ordinary launch retried the update, confirmed stable reveal and cleaned the prior backup.",
          "模拟启动、未提交事务恢复或再次更新记录不完整")


def _inspect(text, inputs, actor_bytes):
    exe, host, actions, actor = (inputs[name] for name in (ENTRY, HOST, LIB, BAKED))
    records = {name: text(name) for name in LOGS}
    entry, live, witness, after, installed, product, ui, receipt, lease, legacy = records.values()
    _need(text(RECEIPT) == host + "\n" + actions and
          all(inputs[name] + "  " + name in installed.splitlines() for name in (ENTRY, HOST, LIB, RECEIPT)),
          "安装清单或双文件收据与当前磁盘不符")
    native = entry.splitlines()
    _need(len(native) == 9 and native[0] == "entry=" + exe and native[5:] == [
        "Amadeus.Desktop.exe SHA256=" + host, "Amadeus.Actions.dll SHA256=" + actions,
        "pending=False", "after --check exit=0"], "实机诊断入口或安装版本不匹配")
    for line, event in zip(native[1:5], ("--check exit=0", "--check-build exit=0",
                                         "Amadeus.exe --verify-native", "--verify-native exit=0"), strict=True):
        _need(re.fullmatch(STAMP + " " + re.escape(event), line), "实机诊断未按顺序成功退出")
    film = product.splitlines()
    _need(len(film) == 7 and film[1] == "entry=Amadeus.exe SHA256=" + exe and
          film[5:] == ["installed-host-sha256=" + host, "cold-update-pending=False"] and
          all(re.fullmatch(STAMP + " " + command + r" pid=[1-9]\d* exit=0", line)
              for line, command in zip(film[2:5], ("--check", "--check-build", "--record-experience"))),
          "屏外诊断入口或安装版本不匹配")
    times = [s.split()[0] for s in (film[2:5] + native[1:5] + [after.splitlines()[0]])]
    _need(all(re.fullmatch(STAMP, t) for t in times) and times == sorted(times), "入口与退出时间不符")
    scripts = "injected bridge=" + _sha(text("desktop/bridge.js").encode()) + " layout=" + _sha(text("desktop/NativeLayout.js").encode())
    bundle = f"served avatar/kurisu2d/bundle.js bytes={actor_bytes} sha256={actor}"
    real = _events(live, times[5], times[6])
    offscreen = _events(ui, times[1], times[2])
    pid = _identity(real, host, actions, scripts, bundle, actor)
    preview = _identity(offscreen, host, actions, scripts, bundle, actor)
    _need(pid != preview and "order=Progman[DefView>layer>WorkerW]" in live and "defViewListHits=9/9" in live
          and "Probe session=1 coldBuildPending=False" in after and "owner=project" not in after,
          "屏外与实机进程混用、Explorer 层序异常或仍有待更新请求")
    service, first, second = _mount(real, scripts, bundle, pid, witness)
    _ordered(offscreen, [
        "Isolated application-owned Win32 parent. No Explorer mount, audio device, external requests or physical input.",
        "PASS Tide Shell stock icons clear actor, Dock and reserved chat count=14",
        "PASS reduced motion option does not grant icon permissions",
        "PASS disable controls while already hidden keeps the draft",
        "PASS A to failed B to verified A keeps the same private draft and history",
        "PASS fault disposed owned layer and renderer exactly once, preserved offscreen parent",
        "PASS retired lease notification ignored", "PASS isolated native experience"], "屏外恢复及故障处置证据不完整")
    _recovery(text, inputs, receipt, exe, host, actions)
    for name in ("desktop/OrbitV2.g.cs", "desktop/OrbitReview.cs", "integration/LeaseRecoveryFixture.cs"):
        text(name)
        _need(name + " sha256=" + inputs[name].lower() in lease.splitlines(), "图层恢复测试源码不匹配")
    text("desktop/DesktopShortcuts.cs")
    cases = re.findall(r"^PASS ([a-z0-9-]+) events=", lease, re.M)
    _need(len(cases) == len(set(cases)) == 41 and lease.splitlines()[-1] == "RESULT cases=41 failed=0" and
          "PASS v3-hide-failed events=1 queries=6 ops=block>raise>lower>hide>hide>fault" in lease.splitlines()
          and "PASS 1632 synthetic cases" in legacy and "legacy_foreign_down_prompt_gap=0/192 " in legacy
          and "DesktopShortcuts.cs SHA256=" + inputs["desktop/DesktopShortcuts.cs"] in legacy.splitlines(),
          "图层故障或快捷方式回归记录不符")
    doc = text("integration/TIDE.md")
    _need(all(value in doc for value in (pid, preview, first, second, service, "--verify-native",
          "未启动无参数的常驻模式", "未真实触发日常升级", "550 毫秒", exe[:8], host[:8], actions[:8], actor[:8])),
          "TIDE 验收记录未对应受控进程或未保留日常启动边界")
    _need("550 毫秒" in text("launcher-v1/RECOVERY.md"), "揭层稳定时间约定不符")
    _need(_sha(b"".join(bytes.fromhex(inputs[p]) for p in LOGS)) == RECORD_SET, "历史验收记录已变化，需重新复核")


def inspect_attestation(root: Path) -> dict:
    inputs, errors = {}, []
    evidence = {"ordinary_double_click_verified": False, "live_upgrade_verified": False,
                "visible_desktop_interaction_verified": False}

    def read(name):
        raw = _read(root / name)
        digest = _sha(raw)
        _need(inputs.setdefault(name, digest) == digest, "验收检查期间文件已变化")
        return raw

    try:
        root = Path(root).absolute()
        _need(".." not in root.parts and not root.drive.startswith("\\\\"), "需要本地项目目录")
        if os.name == "nt":
            import ctypes
            _need(ctypes.windll.kernel32.GetDriveTypeW(root.anchor) in (2, 3, 6), "需要本地项目目录")
        for name in (ENTRY, HOST, LIB):
            read(name)
        _inspect(lambda name: read(name).decode("utf-8-sig"), inputs, len(read(BAKED)))
        evidence.update(controlled_native_verified=True, controlled_exit_clean=True,
                        controlled_same_screen_recovery=True, offscreen_record_verified=True,
                        same_host_and_actions=True, foreground_samples=65, host_foreground_samples=0,
                        entry_fixture_cases=10, recovery_fixture_cases=22, lease_fixture_cases=41,
                        shortcut_fixture_cases=1632, daily_stability_requirement_ms=550)
    except _Mismatch as exc:
        errors.append(str(exc))
    except (OSError, ValueError, IndexError, KeyError, OverflowError):
        errors.append("无法读取受控验收记录或格式不符")
    return {"ok": not errors, "errors": errors, "inputs": inputs, "evidence": evidence}
