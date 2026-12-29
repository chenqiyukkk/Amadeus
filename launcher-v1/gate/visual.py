"""Read-only visual checks for 01's private Tide build, without invoking generators.

PAYLOAD remains the historical 15-entry inventory. The v3 host also selects
EXTRA_PAYLOAD. Every other path in resources is local source evidence only.
"""
from __future__ import annotations

import ast
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import stat

if __name__ == "__main__":
    import sys
    sys.path.insert(0, str(Path(__file__).absolute().parent))
import actor


AVATAR = "avatar/kurisu2d/"
BUNDLE = AVATAR + "bundle.js"
SYNC = "integration/sync-orbit.py"
OVERLAY = "integration/orbit-lease-fix.py"
DRIFT = "desktop-orbit/orbit-v3/"
V3_UNITS = ("DriftArt", "DriftBar", "DriftGuard", "DriftLabels",
            "DriftLayout", "DriftMotion", "DriftTheme", "HostCover")
REVIEW = "desktop/OrbitReview.cs"
CLEAR = "design-system-v2/native/"
SURFACE = "desktop/DesktopGlass.cs"
CHAT = "desktop/NativeChat.cs"
COPIED = {SURFACE: ("GlassSurface", "ReadingField"),
          CHAT: ("ClearChat", "ClearTranscript", "Glyph")}
ORBIT = "desktop-orbit/orbit-v2/"
UNITS = ("OrbitLayout", "OrbitMotion", "OrbitTheme", "OrbitVisual",
         "OrbitWindow", "ShellCatalog", "WallpaperLease")
MIRROR = "desktop/OrbitV2.g.cs"
ICONS = "design-system-v1/icons.js"
RENDERER = "integration/build-glass-art.cjs"
GLASS = "desktop/GlassArt.g.cs"
TOKENS = "design-system-v1/tokens.css"
SETTINGS = "desktop/DesktopSettings.cs"

# The native shelf still injects the original Orbit scripts, independently of
# the seven v2 units compiled into the host. avatar/index.html is Stage's sentinel.
PAYLOAD = (
    "avatar/index.html", AVATAR + "index.html", AVATAR + "style.css", BUNDLE,
    "desktop/bridge.js", "desktop/NativeLayout.js",
    "desktop/wallpaper/mac/shell.css", "desktop/wallpaper/mac/shell.js",
    "desktop/wallpaper/native-shelf/menu.css", "desktop/wallpaper/native-shelf/index.html",
    "desktop/wallpaper/native-shelf/shelf.js",
    "desktop-orbit/pointers.js", "desktop-orbit/layout.js", "desktop-orbit/orbit.css", "desktop-orbit/orbit.js",
)
EXTRA_PAYLOAD = ("desktop/actor-baked.js",)
CURRENT = PAYLOAD + EXTRA_PAYLOAD

# Reviewed offline output of integration/build-glass-art.cjs (13 RGBA icons,
# 192x192). Its two embedded SHA-256 lines bind it to both inputs. Update this
# pin after inspecting a newly rendered set. This check never runs ImageMagick.
GLASS_SHA = "D853BC536AA08EA6AD195A4980812CD1DCF1CFF82180F5431D0CF666662E32D7"
# 01's tide-v3 00:23 source.sha256, compared as UTF-8 without BOM, CRLF -> LF.
# The local history directory is never needed. The two adapted units include
# the host's own private-canvas sampler and chat adapter, not just copied UI.
PINS = {
    SYNC: "7A59505DA633D637393705FD32DF837C1D9FF121D9355F68FE395CD23FED5B19",
    OVERLAY: "28E7F951278228755CD6E28608AD12040081F7BBC125A66A42A8DC998CCA125C",
    MIRROR: "029BE611060A95B8BAD2CAF3081DF8EF0E3DF754FFB84D947775CEB51B73F885",
    SURFACE: "1CEA434F7F3A76ECA24A7E215ACBA8C5A395C19B18DB905A27EE0284DE4A8A6C",
    CHAT: "A88FD51173EA55F37DAB1438D5C6C89133DA57D8418875E7438473EF13B7165D",
    CLEAR + "GlassSurface.cs": "F369C647E4DAE4EF150C5F4F44616BF8A4478B5A8DD367D3708A96EF256BE381",
}
# The two namespace blocks using 01's overlay have individually reviewed
# outputs. Match their inputs against the pinned overlay's literal PINS.
PATCHED = {
    "OrbitTheme": "452BA813AFDD2A44E7414ABFAA780C62F396680B3A55EDF4172F8898C108B371",
    "WallpaperLease": "DE12A451EFB64765BABD0E50E93416B598CCE0C93E2762AA9B7FC94767465C3F",
}


def _inputs():
    for path in PAYLOAD:
        # actor already reads both large JS bundles and verifies their sources.
        if path != BUNDLE:
            yield path, "runtime"
    for path in (ICONS, TOKENS, RENDERER):
        yield path, "glass-source"
    yield GLASS, "glass-generated"
    for host, units in COPIED.items():
        for unit in units:
            yield CLEAR + unit + ".cs", "clear-source"
        yield host, "clear-adapted"
    yield SYNC, "orbit-generator"
    yield OVERLAY, "orbit-safety"
    for folder, names in ((ORBIT, UNITS), (DRIFT, V3_UNITS)):
        for name in names:
            yield folder + name + ".cs", "orbit-source"
    yield MIRROR, "orbit-generated"
    yield REVIEW, "orbit-generated"
    for name in ("Stage", "NativeShelf", "OrbitBridge", "DesktopBar", "DesktopChrome", "DesktopSettings"):
        yield f"desktop/{name}.cs", "native-consumer"


def _plain(path: Path):
    meta = path.lstat()
    if stat.S_ISLNK(meta.st_mode) or getattr(meta, "st_file_attributes", 0) & 0x400:
        raise ValueError
    return meta


def _stamp(info):
    return info.st_dev, info.st_ino, info.st_size, info.st_mtime_ns


def _read(root: Path, rel: str):
    # rel is exclusively from _inputs(), never taken from an asset or manifest.
    path = root / rel
    for parent in reversed(path.relative_to(root).parents):
        if not stat.S_ISDIR(_plain(root / parent).st_mode):
            raise ValueError
    before = _plain(path)
    limit = 2 << 20
    if not stat.S_ISREG(before.st_mode) or before.st_nlink != 1 or not 0 < before.st_size <= limit:
        raise ValueError
    with path.open("rb") as stream:
        if _stamp(os.fstat(stream.fileno())) != _stamp(before):
            raise ValueError
        raw = stream.read(before.st_size + 1)
    if len(raw) != before.st_size or _stamp(_plain(path)) != _stamp(before):
        raise ValueError
    return raw, _stamp(before)


def _text(data):
    return data.decode("utf-8-sig").replace("\r\n", "\n")


def _digest(data):
    return sha256(data).hexdigest().upper()


def _check(test):
    if not test:
        raise ValueError


def _constant(files, script, name):
    # Read literals only from the two approved, fixed scripts. Even a changed
    # path in their manifests can never become a filesystem input here.
    text = _text(files[script])
    _check(_digest(text.encode()) == PINS[script])
    values = [node.value for node in ast.parse(text).body if isinstance(node, ast.Assign)
              and len(node.targets) == 1 and isinstance(node.targets[0], ast.Name)
              and node.targets[0].id == name]
    _check(len(values) == 1)
    return ast.literal_eval(values[0])


def _orbit(files, hashes):
    _check(_constant(files, SYNC, "FILES") == tuple(n + ".cs" for n in UNITS))
    approved = _constant(files, OVERLAY, "PINS")
    _check(set(approved) == {n + ".cs" for n in PATCHED})
    mirror = _text(files[MIRROR]).split("\n\n// Source: desktop-orbit/orbit-v2/")
    _check(len(mirror) == 8 and mirror[0] ==
           "// <auto-generated> Compilation only. Run integration/sync-orbit.py to regenerate.\n"
           "// Source: desktop-orbit/orbit-v2/ (project sources only).\n"
           "// Pinned safety fixes: integration/orbit-lease-fix.py. </auto-generated>")
    ns = "namespace Amadeus.OrbitV2\n{\n"
    for i, name in enumerate(UNITS):
        unit = _text(files[ORBIT + name + ".cs"])
        if name in PATCHED:
            _check(_digest(unit.encode()) == approved[name + ".cs"].upper())
            _check(_digest(mirror[i + 1].encode()) == PATCHED[name])
            continue
        imports, separator, body = unit.partition("\n\n" + ns)
        _check(separator and body.rstrip().endswith("\n}") and
               all(re.fullmatch(r"using [\w.]+;", line) for line in imports.splitlines()))
        local = "\n".join("    " + line for line in imports.splitlines())
        expected = name + ".cs\n" + ns + local + "\n\n" + body.rstrip()
        _check(mirror[i + 1] == expected + ("\n" if i == len(UNITS) - 1 else ""))


def _tide(files, hashes):
    begin, end = "// <orbit-v3-generated>", "// </orbit-v3-generated>"
    pins = _constant(files, SYNC, "DRIFT_PINS")
    names = tuple(n + ".cs" for n in V3_UNITS)
    _check(tuple(pins) == names)
    blocks = [begin + "\n// Generated by integration/sync-orbit.py from the frozen v3 units."]
    for name in names:
        text = _text(files[DRIFT + name])
        _check(_digest(text.encode()) == pins[name].upper())
        # The cover extends the patched v2 lease as well as the v3 theme.
        pieces = re.split(r"(?m)^namespace Amadeus\.(OrbitV[23])\n\{\n", text)
        namespaces = ["OrbitV2", "OrbitV3"] if name == "HostCover.cs" else ["OrbitV3"]
        _check(pieces[1::2] == namespaces and re.fullmatch(r"(?:using [\w.]+;\n|\n)+", pieces[0]))
        imports = "\n".join("    " + line for line in pieces[0].splitlines() if line)
        parts = ["// Source: " + DRIFT + name]
        for ns, body in zip(namespaces, pieces[2::2]):
            parts.append("namespace Amadeus." + ns + "\n{\n" + imports + "\n\n" + body.rstrip())
        blocks.append("\n".join(parts))
    expected = "\n\n".join(blocks) + "\n" + end + "\n"
    prefix, marker, tail = files[REVIEW].partition(begin.encode())
    _check(end.encode() not in prefix and prefix.endswith(b"\n") and prefix.rstrip().endswith(b"}"))
    if prefix.endswith(b"\r\n"):
        expected = expected.replace("\n", "\r\n")
    _check(marker + tail == expected.encode())
    chrome = _text(files["desktop/DesktopChrome.cs"])
    _check("desktopRing=new OrbitV3.DriftTheme(CanUseRing,RingLook," in chrome and
           "desktopRing.Configure(68,132);" in chrome and "CurrentStyle style=CurrentStyle.Tide;" in expected)


def _clear(files, hashes):
    # These are literal project-source inclusions. Only the radius parameter
    # for non-chat panes and the host's shared cursor differ from upstream.
    for host, units in COPIED.items():
        main, *copies = _text(files[host]).split("// Project source: ")
        _check(len(copies) == len(units))
        for unit, copied in zip(units, copies):
            path = CLEAR + unit + ".cs"
            header, _, actual = copied.partition("\n")
            _check(header == path + ". Kept in the existing launcher unit.")
            imports, namespace, body = _text(files[path]).partition("namespace Amadeus.ClearUI\n")
            _check(namespace and all(re.fullmatch(r"using [\w.]+;", s) and s in main.splitlines()
                                     for s in imports.splitlines() if s))
            if unit == "GlassSurface":
                for before, after in (
                        ("bool preblurred=false)", "bool preblurred=false,float radiusDip=Corner)"),
                        ("Math.Min(Corner*.72", "Math.Min(radiusDip*.72"),
                        ("DrawRim(g,card.Size,Scale,Style);", "DrawRim(g,card.Size,Scale,Style,radiusDip);"),
                        ("Size size,float k,GlassStyle style) {", "Size size,float k,GlassStyle style,float radiusDip=Corner) {"),
                        ("Rounded(bounds,Corner*k-m", "Rounded(bounds,radiusDip*k-m")):
                    _check(before in body)
                    body = body.replace(before, after)
            if unit == "ClearChat":
                _check(body.count("Cursor=Cursors.Hand;") == 1)
                body = body.replace("Cursor=Cursors.Hand;", "Cursor=DesktopChrome.Pointer;")
            _check(actual.rstrip() == (namespace + body).rstrip())
    # The reviewed sampler caps the larger dimension at 640, not a fixed size.
    surface = _text(files[SURFACE])
    _check(re.findall(r"document.getElementById\('([^']+)'\)", surface) == ["field", "actor"])
    _check("640/Math.max(f.width,f.height)" in surface and "player.Core.Source!=player.Url" in surface)
    _check("new GlassSurface(texture,screen,bounds,k,style,true,radius)" in surface)
    chat = _text(files[CHAT])
    _check("DesktopGlass.ClearScene" in chat and "DesktopGlass.Revision, next, preblurred: true" in chat)
    _check("pane.Get(box,s,radius)" in _text(files["desktop/DesktopBar.cs"]))
    _check("pane.Get(Bounds,scale,26)" in _text(files[SETTINGS]))


def _glass(files, hashes):
    glass = _text(files[GLASS])
    for path in (ICONS, RENDERER):
        _check(f"// {path} SHA256 {hashes[path]}\n" in glass)
    _check(_digest(glass.encode()) == GLASS_SHA)
    icons = set(re.findall(r'case "([\w-]+)": return', glass))
    _check(len(icons) == 13 and {"play", "brand"} <= icons)
    native = _text(files[SETTINGS])
    bar = _text(files["desktop/DesktopBar.cs"])
    _check('GlassArt.Get("white-"+glyphs[n])' in native and 'GlassArt.Get("brand")' in native)
    _check('GlassArt.Get("brand")' in _text(files["desktop/DesktopChrome.cs"]))
    _check('cell.Key=="screens"?"screen":cell.Key=="pause"&&paused?"play":cell.Key' in bar)
    for contents, key, prefix in ((native, "glyphs", "white-"), (bar, "DockKeys", "")):
        names = re.search(key + r"\s*=\s*\{([^}]+)\}", contents)
        _check(names)
        expected = [prefix + ("screen" if name == "screens" else name)
                    for name in re.findall(r'"([\w-]+)"', names[1])]
        _check(len(set(expected)) == len(expected) and set(expected) <= icons)
        icons -= set(expected)
    _check(icons == {"play", "brand"})

    # Only these three v1 literals are still used. Ink is now read against
    # the glass field, and the paper tile is a translucent native overlay.
    css = _text(files[TOKENS]).split("@media", 1)[0]
    for token, field in (("muted", "soft"), ("blue", "blue"), ("ruby", "ruby")):
        paint = re.findall(r"--am-" + token + r":\s*#([0-9a-fA-F]{6});", css)
        color = re.search(r"\b" + field + r"\s*=\s*Color\.FromArgb\(([^)]+)\)", native)
        _check(len(paint) == 1 and color)
        _check(list(bytes.fromhex(paint[0])) == [int(x) for x in color[1].split(",")])
    _check("surface.ReadInk(g,Point.Empty,run,color==soft)" in native)
    _check("paper=Color.FromArgb(18,9,26,42)" in native)


def _runtime(files, hashes):
    stage = _text(files["desktop/Stage.cs"])
    shelf = _text(files["desktop/NativeShelf.cs"])
    orbit = _text(files["desktop/OrbitBridge.cs"])
    for rel in CURRENT:
        if rel.startswith("desktop-orbit/"):
            _check(rel.split("/")[-1] in orbit)
        elif rel.startswith("desktop/wallpaper/"):
            _check(rel.removeprefix("desktop/wallpaper/").replace("/", "\\") in shelf)
        else:
            _check(rel.split("/")[-1] in stage)
        if rel != BUNDLE and rel not in EXTRA_PAYLOAD:
            text = _text(files[rel])
            _check(text.strip() and "\0" not in text)
            if rel.endswith(".css"):
                _check(not re.search(r"@import\b|url\s*\(", text, re.I))
    _check("Stage.ShelfOrbitScript()" in shelf)


def _merge_actor(result, report):
    # Only fixed project names may feed the package freeze. No extra keys,
    # arbitrary caller paths or duplicate (possibly conflicting) file records.
    _check(actor.FILES == EXTRA_PAYLOAD and report["payload"] == list(PAYLOAD[:6] + EXTRA_PAYLOAD))
    if report["errors"]:
        result["errors"].extend(report["errors"])
    _check(report["ok"] is True and not report["errors"])
    rows = {r["path"]: r for r in result["resources"]}
    seen = set()
    for row in report["resources"]:
        path = row["path"]
        _check(set(row) == {"path", "role", "bytes", "sha256"} and
               re.fullmatch(r"[\w-]+(?:/[\w.-]+)*", path) and ".." not in path and
               row["bytes"] > 0 and re.fullmatch(r"[A-F0-9]{64}", row["sha256"]))
        _check(path not in seen and (row["role"] == "runtime") == (path in report["payload"]))
        if path in rows:
            _check(rows[path] == row)
        rows[path] = row
        seen.add(path)
    _check(set(report["payload"]) <= seen)
    _check({p for p, row in rows.items() if row["role"] == "runtime"} == set(CURRENT))
    result["resources"] = [rows.pop(path) for path in CURRENT] + list(rows.values())


def inspect_visual(root: Path) -> dict:
    """Inspect a trusted project checkout. Reports contain only fixed relative names."""
    result = {"ok": False, "errors": [], "resources": [], "payload": list(CURRENT)}
    errors = result["errors"]
    files, hashes, stamps = {}, {}, {}
    try:
        root = Path(root).absolute()
        _check(".." not in root.parts and not str(root).startswith(("\\\\", "//")))
        if os.name == "nt":
            import ctypes
            _check(ctypes.windll.kernel32.GetDriveTypeW(root.anchor) in (2, 3, 6))
        for folder in reversed(root.parents):
            _check(stat.S_ISDIR(_plain(folder).st_mode))
        _check(stat.S_ISDIR(_plain(root).st_mode))
    except (OSError, ValueError):
        errors.append("无法确认视觉资源的本地项目目录。")
        return result

    for rel, role in _inputs():
        try:
            data, stamps[rel] = _read(root, rel)
            files[rel] = data
            hashes[rel] = _digest(data)
            result["resources"].append({"path": rel, "role": role, "sha256": hashes[rel], "bytes": len(data)})
            if rel in PINS and _digest(_text(data).encode()) != PINS[rel]:
                errors.append(rel + " 的版本已变化，请复核对应的源文件及适配。")
        except (OSError, ValueError):
            errors.append(rel + " 缺失、为空、超限、已重定向或读取时发生变化。")
    for label, verify in (("桌面视觉依赖", _runtime), (GLASS + " / " + TOKENS, _glass),
                          (SURFACE + " / " + CHAT, _clear), (MIRROR, _orbit), (REVIEW, _tide)):
        try:
            verify(files, hashes)
        except (ArithmeticError, AttributeError, LookupError, RecursionError, SyntaxError, TypeError, ValueError):
            errors.append(label + " 不完整或与当前源文件不一致。")
    try:
        _merge_actor(result, actor.inspect_actor(root))
    except (AttributeError, LookupError, OSError, TypeError, ValueError):
        errors.append("人物资源或清单与桌面依赖不一致。")
    for rel, stamp in stamps.items():
        try:
            _check(stamp == _stamp(_plain(root / rel)))
        except (OSError, ValueError):
            errors.append(rel + " 在检查期间发生变化。")
    result["ok"] = not errors
    return result


if __name__ == "__main__":
    report = inspect_visual(Path(__file__).absolute().parents[2])
    print(json.dumps(report, ensure_ascii=True))
    raise SystemExit(0 if report["ok"] else 1)
