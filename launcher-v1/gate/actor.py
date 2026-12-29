"""Read-only provenance checks for the two private character scripts.

Only FILES is new in the v3 release. Neither the perf-lab experiment nor its
standalone pages, loose PNGs, test results or build utilities ship. No JS runs.
"""
from __future__ import annotations

from base64 import b64decode
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import stat


AVATAR = "avatar/kurisu2d/"
ART = "art-review/Kurisu-2D/"
HANDS = "art-review/Kurisu-2D-Hands/"
LAB = AVATAR + "perf-lab/"
PROOF = LAB + "dist/baked/bundle.js"
BUNDLE = AVATAR + "bundle.js"
BAKED = "desktop/actor-baked.js"
FILES = (BAKED,)
HTML, CSS = AVATAR + "index.html", AVATAR + "style.css"
BASE = {"front": "portrait/front.png", "folded": "portrait/folded-arms.png",
        "uniform": "references/tv/tv-02-lab-front.png", "mouth": "art/mouth.png"}
CLIPS = tuple(k + "_" + d for k in ("point", "offer", "wave") for d in ("up", "down"))
SCRIPTS = ("face", "hands", "character", "motion", "attention", "stage")
SIZES = [[1532, 2047], [1535, 1980], [1317, 742]]

# Selected raw hashes from 01's 2026-12-27 00:23 tide-v3 source.sha256
# (360FF0A9148E5AF222DADB8555E7BF974CF33C7E06A0F44958D357969A3135A8).
# The archived receipt is not a runtime dependency or a source of input paths.
# The managed gate independently checks the installed binary/launcher pair.
RUNTIME = {
    "avatar/index.html": "2FACF6E06115135F666CE0C7D248AF90624C5E0AE09E1DE127D14B680A87DCA8",
    HTML: "2F9AE39A83A00C22B13573E116D2AF8EA1D2B1118427DE3B8618F5E1782977C4",
    CSS: "DC936D04C26DADF8BB282994CF3E96C6A32AA07107B6920CB14A4D16844EFCBB",
    BUNDLE: "281DEDA7741D929C926DB58B8FFD2A857C2AA9C2370415299BBC63C592821E4C",
    "desktop/bridge.js": "FFC134987EC8EF3B5F0264A561B13B0A27E8F6E845A98E9BAB9C82E1EEF4FFE7",
    "desktop/NativeLayout.js": "650725C70E45DFEC25F2BF9740876DA7BA422148DBA7E1BA7EAD86BAE5CE6700",
    BAKED: "4F18371A30030AD0511A4FDAE7C0B681573520A6D8A43B9BFF4C72C4363F0A28",
}
CONSUMERS = {
    "desktop/Stage.cs": "737E9139E55ECE5C98A96D4FFAAD482E8EAF6E1410B50EB4E2E9D28C738308A4",
    "integration/ProductEntry.cs": "D47E31A04B89735376DFBF841D84C2B0713C318013E4C2952083040EB73821EE",
    "integration/launcher-next/Sync-Launcher.ps1": "F8171BF92ED128D3270A3B603857C4315F7A10BD8AC7006AA8FDE7F01BDA0F08",
}
RECIPES = {  # LF-normalized for build tools only.
    AVATAR + "build.cjs": "A46D3BC5B70046B6C691AEA5FAA28C964DD7B9534C374EA6213CBFD8C00A0DFC",
    AVATAR + "hand-pack.cjs": "DD3792784CAFF3CB0FB5968D23FB0C8431DF7884F7A9CC151728099B159861C8",
    LAB + "variants.cjs": "8CEE13CD8DD727F24E5D6E6BDD6E04B244B0B0AC2A01D448448C130A78652C4B",
}
ATLASES = {
    "wristAtlas0": "CF835BD926633B2119297765CE1A9171878A089EC17A465CAE86036ED922EA86",
    "wristAtlas1": "5F6891BEEE8D391B64FBFE2C3F963EF1512D07FD0424B0EA15A60E7B74E26E05",
    "wristAtlas2": "70F47610912AC0D1103C436B3F386220BDFA5B6254C267FAEA5CDFEB762B1D0F",
}


def _inputs():
    for name in RUNTIME:
        yield name, "runtime"
    for name in CONSUMERS:
        yield name, "native-consumer"
    for name in RECIPES:
        yield name, "avatar-recipe"
    for name in (AVATAR + "DEPENDENCIES.md", "desktop/DEPENDENCIES.md"):
        yield name, "private-use-notice"
    for name in (ART + "manifest.json", HANDS + "manifest.json", AVATAR + "hand-frames.json",
                 LAB + "variants.json"):
        yield name, "art-manifest"
    for name in SCRIPTS:
        yield AVATAR + name + ".js", "avatar-source"
    yield PROOF, "atlas-source"
    for name in BASE.values():
        yield ART + name, "art-source"
    for clip in CLIPS:
        for i in range(12):
            yield HANDS + f"{clip}/{i:02}.png", "art-source"


def _check(ok):
    if not ok:
        raise ValueError


def _digest(raw):
    return sha256(raw).hexdigest().upper()


def _stamp(info):
    return info.st_dev, info.st_ino, info.st_size, info.st_mtime_ns


def _plain(path, directory=False):
    meta = path.lstat()
    _check(not getattr(meta, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT)
    _check(stat.S_ISDIR(meta.st_mode) if directory else stat.S_ISREG(meta.st_mode) and meta.st_nlink == 1)
    return meta


def _read(root, rel):
    # Only fixed names from _inputs(), never filenames from JSON or a report.
    path = root / rel
    for folder in reversed(path.parents):
        _plain(folder, True)
    before = _plain(path)
    cap = 16 if rel in (BUNDLE, BAKED, PROOF) else 8 if rel.endswith(".png") else 2
    _check(0 < before.st_size <= cap << 20)
    identity = _stamp(before)
    with path.open("rb") as stream:
        _check(_stamp(os.fstat(stream.fileno())) == identity)
        raw = stream.read(before.st_size + 1)
        _check(_stamp(os.fstat(stream.fileno())) == identity and len(raw) == before.st_size)
    _check(_stamp(_plain(path)) == identity)
    return raw, identity


def _unique(pairs):
    obj = dict(pairs)
    _check(len(obj) == len(pairs))
    return obj


def _json(raw):
    return json.loads(raw.decode("utf-8-sig"), object_pairs_hook=_unique)


def _original(files, hashes):
    source = _json(files[ART + "manifest.json"])["sha256"]
    images = {}
    for key, filename in BASE.items():
        images[key] = hashes[ART + filename]
        _check(images[key] == source[filename].upper())
    hands = _json(files[HANDS + "manifest.json"])
    lock = _json(files[AVATAR + "hand-frames.json"])
    _check((hands["width"], hands["height"], hands["anchor"], hands["localDirection"])
           == (512, 512, [256, 420], "fingers-up") and len(lock) == 72)
    wrists, clips = {}, {}
    for key in CLIPS:
        clip = hands["clips"][key]
        total = clip["durationMs"]
        _check(len(clip["frames"]) == 12 and type(total) is int and total > 0)
        elapsed, steps = 0, []
        for i, frame in enumerate(clip["frames"]):
            filename = f"{key}/{i:02}.png"
            duration = frame["durationMs"]
            _check(frame["file"] == filename and type(duration) is int and duration > 0)
            digest = hashes[HANDS + filename]
            _check(lock[filename] == {"durationMs": duration, "sha256": digest.lower()})
            image = wrists.setdefault(digest, "wrist" + str(len(wrists)))
            images[image] = digest
            elapsed += duration
            steps.append({"name": image, "end": 1 if elapsed == total else elapsed / total})
        _check(elapsed == total and len({s["name"] for s in steps}) == 12)
        clips[key] = steps
    _check(len(wrists) == 62)
    for action in ("point", "wave", "offer"):
        up, down = clips[action + "_up"], clips[action + "_down"]
        _check(up[0]["name"] == down[-1]["name"] == clips["point_up"][0]["name"])
        _check(up[-1]["name"] == down[0]["name"])
        _check(any(d["name"] != u["name"] for u, d in zip(reversed(up), down)))
    return images, json.dumps(clips, separators=(",", ":")).encode()


def _script(raw, images, clips):
    # Consume the existing bytes. Do not reconstruct, write or execute either script.
    prefix = b"'use strict';\n(() => {;\nconst sourceImages={"
    _check(raw.startswith(prefix))
    pos = len(prefix)
    for i, (key, digest) in enumerate(images.items()):
        tag = (("," if i else "") + '"' + key + '":"data:image/png;base64,').encode()
        _check(raw.startswith(tag, pos))
        pos += len(tag)
        end = raw.index(b'"', pos)
        png = b64decode(memoryview(raw)[pos:end], validate=True)
        _check(png.startswith(b"\x89PNG\r\n\x1a\n") and _digest(png) == digest)
        if key in ATLASES:
            _check([int.from_bytes(png[j:j+4], "big") for j in (16, 20)] == SIZES[i - 4])
        pos = end + 1
    tail = b"};\nconst handCels=" + clips + b";\n"
    _check(raw.startswith(tail, pos))
    return raw[pos + len(tail):]


def _layout(body):
    rects, = re.findall(rb"^    const layout=(\{[^\n]+\});$", body, re.M)
    pages, = re.findall(rb"^    const pages=(\[\[.+?\]\])\.map", body, re.M)
    _check(_json(pages) == SIZES)
    layout = _json(rects)
    _check(set(layout) == {f"wrist{i}" for i in range(62)})
    boxes = [[], [], []]
    for rect in layout.values():
        _check(set(rect) == {"page", "x", "y", "sx", "sy", "w", "h"}
               and all(type(n) is int for n in rect.values()))
        page, x, y, sx, sy, w, h = (rect[k] for k in ("page", "x", "y", "sx", "sy", "w", "h"))
        _check(0 <= page < len(SIZES))
        width, height = SIZES[page]
        _check(0 <= sx <= 256 < sx + w <= 512 and 0 <= sy <= 420 < sy + h == 434)
        _check(3 <= x and 3 <= y and x + w + 3 <= width and y + h + 3 <= height)
        for left, top, right, bottom in boxes[page]:
            _check(x + w + 6 <= left or right + 6 <= x or y + h + 6 <= top or bottom + 6 <= y)
        boxes[page].append((x, y, x + w, y + h))
    _check(all(boxes))


def _pair(files, hashes):
    images, clips = _original(files, hashes)
    _check(len(files[BUNDLE]) == 14259913 and len(files[BAKED]) == 10504166)
    _check(files[PROOF] == files[BAKED])
    manifest = _json(files[LAB + "variants.json"])
    _check(manifest["baselineSha256"].upper() == hashes[BUNDLE] and manifest["pngs"] == 66
           and manifest["sizes"] == SIZES and manifest["packedPixels"] == sum(w*h for w, h in SIZES)
           and manifest["bytes"]["baseline"] == len(files[BUNDLE])
           and manifest["bytes"]["baked"] == len(files[BAKED]))
    original = _script(files[BUNDLE], images, clips)
    _check(original == b";\n".join(files[AVATAR + n + ".js"] for n in SCRIPTS) + b";\n})()")
    baked = _script(files[BAKED], {**{k: images[k] for k in BASE}, **ATLASES}, clips)
    _layout(baked)
    # Pin the reviewed JS body as well as the full file. A new disallowed call
    # or external URL cannot slip in through a permissive JS substring scan.
    _check(_digest(baked) == "0A319F3EA544524D5C4E32F69832694076DD594EA4B8B2E7DD18D58EF19E4F9F")
    offset = original.index(b"function makePresence(")
    _check(baked.endswith(original[offset:]))


def _entry(files):
    doc = files[HTML].decode("utf-8")
    _check(re.findall(r'\b(?:href|src)="([^"]*)"', doc) == ["data:,", "./style.css", "./bundle.js"])
    _check(all(doc.count(f'id="{name}"') == 1 for name in ("field", "actor", "caption")))
    _check("default-src 'none'; script-src 'self';" in doc and "connect-src 'none'" in doc)
    _check(not re.search(rb"@import\b|url\s*\(", files[CSS], re.I))
    _check("仅供用户本地私人测试" in files[AVATAR + "DEPENDENCIES.md"].decode("utf-8"))
    notice = files["desktop/DEPENDENCIES.md"].decode("utf-8")
    _check("限本地私人使用" in notice and "actor-baked.js" in notice)
    # The host must select the exact reviewed pair while keeping bundle.js as
    # the only virtual script. The launcher must expect the selected digest.
    stage = files["desktop/Stage.cs"]
    entry = files["integration/ProductEntry.cs"]
    for path in (BUNDLE, BAKED):
        pin = RUNTIME[path].encode()
        _check(pin in stage and pin in entry)
    _check(b'if (Animated2D) return name=="bundle.js" || name=="style.css" ?' in stage)
    _check(b"ExpectedBundle(baked ?? art)" in files["integration/launcher-next/Sync-Launcher.ps1"])


def inspect_actor(root: Path) -> dict:
    """Check only fixed local inputs. No file contents or OS paths in diagnostics."""
    report = {"ok": False, "errors": [], "resources": [], "payload": list(RUNTIME)}
    errors = report["errors"]
    root = Path(root).absolute()
    if (".." in root.parts or str(root).startswith(("\\\\", "//"))):
        errors.append("人物资源只允许受信任的本地目录。")
        return report
    if os.name == "nt":
        import ctypes
        if ctypes.windll.kernel32.GetDriveTypeW(root.anchor) not in (2, 3, 6):
            errors.append("人物资源只允许本地磁盘。")
            return report
    files, hashes, stamps = {}, {}, {}
    for path, role in _inputs():
        try:
            raw, stamps[path] = _read(root, path)
            hashes[path] = _digest(raw)
            if role != "art-source":
                files[path] = raw
            report["resources"].append({"path": path, "role": role, "sha256": hashes[path], "bytes": len(raw)})
            if path in RECIPES:
                _check(_digest(raw.replace(b"\r\n", b"\n")) == RECIPES[path])
            elif path in RUNTIME or path in CONSUMERS:
                _check(hashes[path] == (RUNTIME.get(path) or CONSUMERS[path]))
        except (OSError, ValueError):
            errors.append(path + " 与已审版本不符、缺失或路径不安全。")
    for label, verify in ((BUNDLE + " / " + BAKED, lambda: _pair(files, hashes)), (HTML, lambda: _entry(files))):
        try:
            verify()
        except (ArithmeticError, AttributeError, LookupError, RecursionError, TypeError, ValueError):
            errors.append(label + " 的素材来源、布局、脚本或许可校验失败。")
    for path, stamp in stamps.items():
        try:
            _check(_stamp(_plain(root / path)) == stamp)
        except (OSError, ValueError):
            errors.append(path + " 在检查期间发生变化。")
    report["ok"] = not errors
    return report
