"""Reproduce the installed managed binaries offline, without running a desktop."""
import hashlib
import os
from pathlib import Path
import re
import stat
import struct
import subprocess
import tempfile
import uuid


BASE = Path(__file__).resolve().parents[1]
HOST = "desktop/bin/Amadeus.Desktop.exe"
LIB = "desktop/bin/Amadeus.Actions.dll"
RECEIPT = "desktop/bin/Amadeus.build"
MARKER = "desktop/.cache/native-rebuild"
SDK = {
    "Microsoft.Web.WebView2.Core.dll": "E6C517412C245C0F0D65FC494D4F7BF883EBA3CFD7023C3F66CC1FE774EC0A22",
    "Microsoft.Web.WebView2.WinForms.dll": "362EDE7ADC427FF631CD313418D6D331C01EB1F7874A5CA54911130739792145",
    "WebView2Loader.dll": "2F965E10AED3B356A408978A0E6D74EB86E3E722DD008FA9AD39F68884479E85",
    "WebView2-LICENSE.txt": "0AF8F1B807512AAE39C2AC1AA4D0CAE65CABECB6FD554B8439A5162A0D6ECA55",
    "WebView2-NOTICE.txt": "106423785C5B7EBA0A8E61D1837F2132E9C828E20AD530F565D981C1DF60DD90",
}
LAUNCHER = ["launcher-v1/src/" + f + ".cs" for f in ("Launcher", "Checks", "Update", "Dialogs")]
ICON, MANIFEST = "launcher-v1/art/Amadeus.ico", "launcher-v1/src/app.manifest"
ADAPTER = "integration/launcher-next/Sync-Launcher.ps1"
ENTRY = "integration/ProductEntry.cs"
LAUNCH_INPUTS = LAUNCHER + [ICON, MANIFEST, ENTRY, ADAPTER]
ADAPTER_PIN = "F8171BF92ED128D3270A3B603857C4315F7A10BD8AC7006AA8FDE7F01BDA0F08"
ENTRY_PIN = "D47E31A04B89735376DFBF841D84C2B0713C318013E4C2952083040EB73821EE"
SOURCES = "integration/test-output/tide-v3/source.sha256"
SOURCES_PIN = "360FF0A9148E5AF222DADB8555E7BF974CF33C7E06A0F44958D357969A3135A8"
BAKED = "desktop/actor-baked.js"
ORIGINAL_ACTOR = "281DEDA7741D929C926DB58B8FFD2A857C2AA9C2370415299BBC63C592821E4C"
BAKED_ACTOR = "4F18371A30030AD0511A4FDAE7C0B681573520A6D8A43B9BFF4C72C4363F0A28"
LIB_SOURCES = ["system-actions/" + f + ".cs" for f in
               "Engine Protocol NativeText Catalog Agenda Devices Files Motion Windows".split()]
ORBIT = ["desktop-orbit/native/" + f + ".cs" for f in ("OrbitCatalog", "OrbitHost", "OrbitPicker")]


def sha(data):
    return hashlib.sha256(data).hexdigest().upper()


def require(ok, message):
    if not ok:
        raise ValueError(message)


def checked(path: Path, directory=False):
    # A hard link could import a different user's file under an approved name.
    for p in [*reversed(path.parents), path]:
        s = p.lstat()
        require(not stat.S_ISLNK(s.st_mode) and not getattr(s, "st_file_attributes", 0) & 0x400,
                "redirected path")
        if directory or p != path:
            require(stat.S_ISDIR(s.st_mode), "unexpected directory")
        else:
            require(stat.S_ISREG(s.st_mode) and s.st_nlink == 1, "unexpected object or hard link")
    return path


def read(path: Path, cap=32 << 20):
    checked(path)
    with path.open("rb") as f:
        before = os.fstat(f.fileno())
        require(0 < before.st_size <= cap, "unexpected file size")
        data = f.read(before.st_size + 1)
        after = os.fstat(f.fileno())
        require(before.st_size == len(data) and before.st_mtime_ns == after.st_mtime_ns, "unstable file")
    return data


def inspect_provenance(root):
    # Verify the archived manifest itself before accepting *any* path from it.
    # The audited 162 inputs include build tools, tests and a development SDK.
    # This is NOT a list of runtime files and must never become a ZIP input.
    raw = read(root / SOURCES, 32768)
    if sha(raw) != SOURCES_PIN:
        return {"ok": False, "errors": ["00:23 候选构建的原始清单已变化，需重新审阅"], "inputs": {}}
    inputs = {SOURCES: SOURCES_PIN}
    errors = []
    changes = []
    for line in raw.decode("utf-8-sig").splitlines():
        digest, name = line.split("  ", 1)
        require(re.fullmatch(r"[0-9A-F]{64}", digest) and name not in inputs and
                re.fullmatch(r"[a-zA-Z0-9_./-]+", name) and
                all(k not in ("", ".", "..") for k in name.split("/")), "invalid source manifest")
        try:
            inputs[name] = sha(read(root / name))
            if inputs[name] != digest:
                changes.append({"path": name, "expected": digest, "current": inputs[name]})
                errors.append(name + " 已偏离 00:23 验收版本")
        except (ValueError, OSError):
            inputs[name] = None
            changes.append({"path": name, "expected": digest, "current": None})
            errors.append(name + " 缺失或无法安全核验")
    require(len(inputs) == 163 and {HOST, LIB, RECEIPT, ENTRY, ADAPTER, "Amadeus.exe", BAKED,
            *LAUNCHER}.issubset(inputs), "incomplete source manifest")
    return {"ok": not errors, "errors": errors, "inputs": inputs,
            "evidence": {"source_files": 162, "matched": 162 - len(changes), "changes": changes,
                         "manifest_sha256": SOURCES_PIN, "build": "2026-12-27 00:23"}}


def release(data):
    records = re.findall(rb"(?:[0-9A-F]{64}\r?\n){2}(?:[A-Za-z][A-Za-z0-9_.]*\.cs\r?\n)*", data)
    require(len(records) == 1, "invalid embedded Release.txt")
    return records[0].decode("ascii").splitlines()


def normalized(data, gui):
    """Only omit the COFF build time and the CLR module's generated MVID.

    No method, metadata name, file version, resource or other code may differ.
    Resolve #GUID via the CLR metadata directory, not an arbitrary string scan.
    """
    def u32(n):
        return struct.unpack_from("<I", data, n)[0]

    def u16(n):
        return struct.unpack_from("<H", data, n)[0]

    def physical(rva):
        for k in range(u16(pe + 6)):
            s = opt + u16(pe + 20) + 40 * k
            off = rva - u32(s + 12)
            if 0 <= off < u32(s + 16):
                return u32(s + 20) + off
        raise ValueError("bad PE section")

    pe = u32(60)
    opt = pe + 24
    require(data.startswith(b"MZ") and data[pe:pe+4] == b"PE\0\0" and u16(pe+4) == 0x8664 and
            u16(opt) == 0x20b and u16(pe+6) <= 32, "expected x64 PE")
    require(bool(u16(pe+22) & 0x2000) == (not gui), "incorrect DLL/EXE")
    if gui:
        require(u16(opt+68) == 2 and b'asInvoker' in data, "expected asInvoker Windows GUI")
    cli = physical(u32(opt + 112 + 14*8))
    meta = physical(u32(cli+8))
    require(data[meta:meta+4] == b"BSJB", "CLR metadata missing")
    pos = meta + 16 + u32(meta+12)
    count = u16(pos+2)
    pos += 4
    guids = []
    strings = None
    for _ in range(count):
        addr, size = meta + u32(pos), u32(pos+4)
        end = data.index(b"\0", pos+8, pos+40)
        if data[pos+8:end] == b"#GUID":
            require(size == 16 and addr + size <= len(data), "unexpected CLR GUID stream")
            guids.append(addr)
        if data[pos+8:end] == b"#Strings":
            strings = (addr, addr + size)
        pos = (end + 4) & ~3
    require(len(guids) == 1, "CLR GUID stream missing")
    result = bytearray(data)
    # Framework csc repeats that same module id in the name of its private
    # constant-data container. Match only that full compiler-generated name.
    mvid = str(uuid.UUID(bytes_le=data[guids[0]:guids[0]+16])).upper().encode()
    prefix = b"<PrivateImplementationDetails>{"
    start = data.find(prefix + mvid + b"}\0", *strings)
    if start != -1:
        pos = start + len(prefix)
        result[pos:pos+36] = bytes(36)
    result[pe+8:pe+12] = bytes(4)
    result[guids[0]:guids[0]+16] = bytes(16)
    return sha(result)


def compile_target(work, files, options):
    windows = Path(os.environ["SystemRoot"])
    csc = windows / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    args = [str(csc), "/nologo", "/utf8output", "/platform:x64", "/langversion:5",
            "/codepage:65001", "/optimize+", *["/" + opt[1:].replace("/", "\\") for opt in options],
            *[str(work / name) for name in files]]
    env = dict(SystemRoot=str(windows), WINDIR=str(windows), TMP=str(work), TEMP=str(work))
    result = subprocess.run(args, cwd=work, env=env, capture_output=True, stdin=subprocess.DEVNULL,
                            creationflags=subprocess.CREATE_NO_WINDOW, timeout=65)
    codes = re.findall(rb"\bCS[0-9]{4}\b", result.stdout + result.stderr)
    require(result.returncode == 0, "C# compilation failed " + " ".join(x.decode() for x in codes[:4]))


def adapt_launcher(inputs):
    """Reproduce the three reviewed substitutions without executing PowerShell."""
    require(sha(inputs[ADAPTER]) == ADAPTER_PIN and sha(inputs[ENTRY]) == ENTRY_PIN,
            "unreviewed integration adapter")
    source = inputs[LAUNCHER[0]].decode("utf-8-sig").replace("\r", "")
    for old, new in (
        ('" ui=desktop-glass orbit=v2") return null;', '" ui=desktop-glass orbit=v3") return null;'),
        ('using (var art = File.OpenRead(At(Scene))) {',
         'using (var art = File.OpenRead(At(Scene)))\n                using (var baked = LockBaked(art)) {'),
        ('string bundle = "served avatar/kurisu2d/bundle.js bytes=" + art.Length + " sha256=" + Digest(At(Scene));',
         'string bundle = ExpectedBundle(baked ?? art);'),
    ):
        require(source.count(old) == 1, "unreviewed integration anchor")
        source = source.replace(old, new, 1)
    return source.encode()


def compile_launcher(work, inputs, pins, integrated):
    for name in LAUNCH_INPUTS:
        dst = work / name
        dst.parent.mkdir(parents=True, exist_ok=True)
        dst.write_bytes(inputs[name])
    (work / "Release.txt").write_bytes(("\r\n".join(pins) + "\r\n").encode("ascii"))
    (work / "Launcher.g.cs").write_bytes(adapt_launcher(inputs))
    # Use the same ready/atlas checks even in the future sealed variant. Its
    # two-hash entry dispatches only Project.Main, never 01's test switches.
    main = ["/main:Amadeus.Entry." + ("Integrated" if integrated else "Project")]
    files = ["Launcher.g.cs", *LAUNCHER[1:], ENTRY]
    compile_target(work, files, [
        "/target:winexe", *main, "/warnaserror+", "/r:System.Windows.Forms.dll", "/r:System.Drawing.dll",
        "/r:System.IO.Compression.dll", "/r:System.IO.Compression.FileSystem.dll",
        "/win32icon:" + ICON, "/win32manifest:" + MANIFEST, "/resource:Release.txt,Release.txt",
        "/out:Amadeus.exe"])
    result = read(work / "Amadeus.exe")
    require(release(result) == pins and all(s.encode("utf-16le") in result for s in
            ("--local --desktop", "ui=desktop-glass orbit=v3", ORIGINAL_ACTOR, BAKED_ACTOR, r"desktop\actor-baked.js")),
            "launcher argument or release mismatch")
    normalized(result, True)
    return result


def compile_host(work, inputs, names):
    for name in names + ORBIT + LIB_SOURCES + ["desktop/app.manifest"] + [
            f"desktop/bin/{f}" for f in list(SDK)[:2]]:
        dst = work / name
        dst.parent.mkdir(parents=True, exist_ok=True)
        dst.write_bytes(inputs[name])
    original = inputs["desktop/Organization.cs"]
    key = b"internal sealed class Organization : IDisposable"
    require(original.count(key) == 1, "Actions adapter changed")
    (work / "Organization.g.cs").write_bytes(original.replace(key, key.replace(b"class", b"partial class")))
    refs = ["/r:System.Drawing.dll", "/r:System.Web.Extensions.dll"]
    meta = Path(os.environ["SystemRoot"]) / "System32/WinMetadata"
    compile_target(work, ["Organization.g.cs", "desktop/SystemRequests.cs", "desktop/ShellItems.cs"] +
                   LIB_SOURCES, [*refs, "/target:library", "/out:" + LIB,
                   "/r:System.Management.dll", "/r:System.Runtime.dll", "/r:System.Security.dll",
                   "/r:" + str(meta / "Windows.Foundation.winmd"), "/r:" + str(meta / "Windows.Media.winmd")])
    compile_target(work, names + ORBIT, [*refs, "/target:winexe", "/win32manifest:desktop/app.manifest",
                   "/out:" + HOST, "/r:Accessibility.dll", "/r:System.Windows.Forms.dll",
                   "/r:System.Net.Http.dll", "/r:LocalActions=" + LIB,
                   *["/r:desktop/bin/" + f for f in list(SDK)[:2]]])
    return {name: normalized(read(work / name), name == HOST) for name in (HOST, LIB)}


def inspect_managed(root):
    errors = []
    inputs, evidence = {}, {}
    try:
        checked(root / "desktop/.cache", True)
        (root / MARKER).lstat()
        errors.append("存在 native-rebuild，当前 bin 仍待更新")
    except FileNotFoundError:
        pass
    checked(root / "desktop", True)
    for stage in (root / "desktop").glob(".amadeus-*"):
        if not re.fullmatch(r"\.amadeus-[0-9a-f]{32}", stage.name, re.I):
            continue
        checked(stage, True)
        if (os.path.lexists(stage / "upgrade.pending") or
                (not os.path.lexists(stage / "upgrade.committed") and
                 not os.path.lexists(stage / "upgrade.restored") and
                 (os.path.lexists(stage / "marker") or os.path.lexists(stage / "previous")))):
            errors.append("发现未完成升级或无法确认的备份，请在宿主正常退出后由项目入口恢复")
            break
    checked(root / "desktop/bin", True)
    expected = {Path(p).name for p in (HOST, LIB, RECEIPT)} | set(SDK)
    if {p.name for p in (root / "desktop/bin").iterdir()} - expected:
        errors.append("宿主 bin 含额外条目，拒绝混入运行目录")
    fixed = ["Amadeus.exe", HOST, LIB, *LAUNCH_INPUTS, *ORBIT, *LIB_SOURCES,
             "desktop/app.manifest", "desktop/build.ps1", "integration/build-product.ps1",
             *["desktop/bin/" + f for f in SDK]]
    for name in fixed:
        try:
            inputs[name] = read(root / name)
        except (OSError, ValueError):
            errors.append(name + " 缺失、无法读取或文件位置异常")
    if len(inputs) != len(fixed):
        return {"ok": False, "errors": errors, "evidence": evidence,
                "inputs": {name: sha(data) for name, data in inputs.items()}}
    for name, digest in SDK.items():
        require(sha(inputs["desktop/bin/" + name]) == digest, "invalid WebView2 SDK 1.0.3537.50")
    pins = [sha(inputs[HOST]), sha(inputs[LIB])]
    try:
        inputs[RECEIPT] = read(root / RECEIPT, 160)
        require(inputs[RECEIPT] == "\n".join(pins).encode("ascii"), "stale build receipt")
    except (OSError, ValueError):
        errors.append("缺少或不匹配的 Amadeus.build 双组件收据")
    if pins[0] == "B603CB9E1BEEA2EC9EFD16B9233BC74AAF9D08DDAB646008B6D46A20E2BF5B82":
        errors.append("仍为 22:13 旧宿主，拒绝发布")
    embedded = release(inputs["Amadeus.exe"])
    files = embedded[2:]
    actual = {f.name for f in (root / "desktop").glob("*.cs")}
    required = {"Program.cs", "GlassArt.g.cs", "OrbitV2.g.cs", "OrbitReview.cs", "DesktopSettings.cs",
                "NativeDesktop.cs", "DesktopOrbit.cs", "Preferences.cs", "GsvPipe.cs", "LocalService.cs"}
    if len(files) != len(actual) or set(files) != actual or not required <= actual:
        errors.append("根入口内嵌的桌面源码清单与当前必需文件不一致，请由 01 重新集成")
        return {"ok": False, "errors": errors, "evidence": {"desktop_source_count": len(actual),
                "registered_source_count": len(files), "installed_host": pins[0]},
                "inputs": {name: sha(data) for name, data in inputs.items()}}
    if embedded[:2] != pins:
        errors.append("根入口固定的两项摘要与当前宿主不同，冻结前请由 01 重新集成入口")
    names = ["desktop/" + file for file in files]
    for name in names:
        inputs[name] = read(root / name)
    if (not all(s in inputs[LAUNCHER[0]] for s in
                (b'Process.Start(Child(path, "--local --desktop"))', b"WorkingDirectory = root",
                 b"UseShellExecute = false", b"CreateNoWindow = true", b"ReadyLayer(host.Id, hash, actionsHash",
                 b"app.Recover()", b"Commit();"))
            or not all(s in inputs[LAUNCHER[2]] for s in
                       (b"upgrade.pending", b"upgrade.committed", b"canCommit()", b"file.Flush(true)"))
            or b"return Main(args);" not in inputs["integration/ProductEntry.cs"]
            or b'args.Contains("--desktop")' not in inputs["desktop/Program.cs"]
            or b'args.Contains("--local")' not in inputs["desktop/Program.cs"]):
        errors.append("无参数双击入口、无控制台启动或托盘交接约定有变化")
    if (b'conversation\\gsv_worker.py' not in inputs.get("desktop/JapaneseSource.cs", b"") or
            b'vibevoice_env\\Scripts\\python.exe' not in inputs.get("desktop/JapaneseSource.cs", b"")):
        errors.append("离线朗读启动路径已变更，请复核语音资源清单")
    if not all(value.encode("utf-16le") in inputs[HOST] for value in
               ("--desktop", "--private-ai", "tray=created", "native-desktop.txt", "actions-file sha256=",
                "injected bridge=", "served avatar/kurisu2d/bundle.js bytes=", "revealed alpha=255",
                "ui=desktop-glass orbit=v3", ORIGINAL_ACTOR, BAKED_ACTOR)):
        errors.append("宿主缺少新版设置、原生入口、托盘或揭层握手标识")
    evidence["desktop_source_count"] = len(names)
    evidence["adapted_launcher_sha256"] = sha(adapt_launcher(inputs))
    evidence["handoff"] = "Amadeus.exe → desktop/bin/Amadeus.Desktop.exe --local --desktop"
    with tempfile.TemporaryDirectory(dir=BASE, prefix="gate-compile-") as tmp:
        folder = Path(tmp).resolve()
        require(folder.parent == BASE, "unexpected workspace")
        fresh = compile_launcher(folder, inputs, embedded, True)
        regenerated = {"Amadeus.exe": normalized(fresh, True), **compile_host(folder, inputs, names)}
    for name, digest in regenerated.items():
        current = normalized(inputs[name], name != LIB)
        evidence[name] = {"sha256": sha(inputs[name]), "normalized": current, "rebuilt": digest,
                          "matches": current == digest}
        if current != digest:
            errors.append(name + " 与当前源码重编译结果不一致")
    return {"ok": not errors, "errors": errors, "evidence": evidence,
            "inputs": {name: sha(data) for name, data in inputs.items()}}
