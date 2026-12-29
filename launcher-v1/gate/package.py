"""Explicit release inventory. No walking of user data and no directory zipping."""
import io
import json
from pathlib import Path
import re
import time
import zipfile

from managed import BAKED, HOST, LIB, SDK, read, require, sha
from offline_assets import transform, _PROJECT_PIN
import visual
import voice


RUNTIME = (
    HOST, LIB, *("desktop/bin/" + key for key in SDK),
    "desktop/DEPENDENCIES.md", "avatar/kurisu2d/DEPENDENCIES.md",
    *visual.PAYLOAD, "integration/service.py", "memory/amadeus_memory.py",
    "integration/manual_speech.py", "integration/local_voice.py",
    *("conversation/" + f for f in (
        "server.py", "brain.py", "budget.py", "clips.py", "fixed_lines.py", "memory_bridge.py",
        "proposals.py", "streaming.py", "private_ai.py", "private_credential.py", "speech_input.py",
        "japanese_tts.py", "japanese_tts.ps1", "phrase_cache.py")),
)
LEGACY = {"Amadeus.exe", "README.txt", *RUNTIME}
CURRENT = LEGACY | set(voice.PAYLOAD) | {BAKED, "RELEASE.json"}
APPROVED = Path(__file__).resolve().with_name("approved-runtime.json")
SNAPSHOT_SHA = "23F524535A3DF5B63F97E4E96912BE0B1EC7475C72F2664185D42AAE2B574795"
OUTPUT = re.compile(r"[0-9A-F]{64}")
DENY = re.compile(
    r"(?i)(?:^|/)(?:\.local|\.cache|\.venv|\.voice_cache|voice_data|test-output|downloads|"
    r"training|dataset|profiles?|history|recordings?|logs?|models?|__pycache__|art-review|\.env)(?:/|\.|$)"
    r"|\.(?:db|sqlite3?|jsonl|log|lnk|wav|mp3|flac|safetensors|ckpt|pth|onnx|dpapi|key|pem|pfx|cmd|bat)$")
SECRETS = re.compile(
    rb"(?:\bsk-(?:proj-|svcacct-)?[A-Za-z0-9_-]{24,}|\bgh[pousr]_[a-zA-Z0-9]{30,}"
    rb"|-----BEGIN (?:[A-Z ]+ )?PRIVATE KEY-----"
    rb"|\b(?:api[_-]?key|token|password|secret|authorization|OPENAI_API_KEY)[\"']?\s*[:=]\s*"
    rb"[\"'](?:bearer )?[a-z0-9_./+=-]{18,}[\"']"
    rb"|(?:[a-z]:[\\/]+users[\\/]+(?!public[\\/]|default[\\/]))"
    rb"|(?:^|\n)(?:Cookie|Set-Cookie):\s*\w+=[^\s;]{12,})", re.I)


def allowed(name, inventory):
    require(name in inventory and not DENY.search(name) and "\\" not in name and ":" not in name and
            not name.startswith("/") and all(p not in ("", ".", "..") and p == p.rstrip(". ")
                                            for p in name.split("/")), "unexpected or sensitive entry")


def inspect_bytes(name, data):
    limit = {visual.BUNDLE: 14259913, BAKED: 10504166}.get(name, 4 << 20)
    require(0 < len(data) <= limit, "unexpected size")
    if name.endswith((".dll", ".exe")):
        # Compare exact SDK bytes and rebuilt CLR executables separately.
        # Also catch accidental ASCII and UTF-16 credential literals.
        if name == HOST:
            # Only the exact negative-test path in OrganizationChecks.cs.
            data = data.replace("D:\\Users\\test".encode("utf-16le") + b"\0", b"\0", 1)
        require(not SECRETS.search(data) and not SECRETS.search(data.replace(b"\0", b"")),
                "potential sensitive binary literal")
        return
    data.decode("utf-8-sig")
    require(b"\0" not in data and not SECRETS.search(data), "possible secret or private location")
    if name.endswith(".py"):
        compile(data, name, "exec")


def load_payload(root, audit=None):
    require(sha(str(root).lower().encode()).lower() == _PROJECT_PIN,
            "verified local voice root unavailable")
    approved = json.loads(read(APPROVED, 8192))
    names = CURRENT - {"Amadeus.exe", "README.txt", "RELEASE.json"}
    binary = {HOST, LIB, *("desktop/bin/" + key for key in SDK)}
    require(set(approved) == names - binary, "incorrect runtime baseline")
    result, original, rejected = {}, {}, []
    for name in sorted(names):
        allowed(name, CURRENT)
        row = {"path": name, "scanned": False, "baseline": None}
        if audit is not None:
            audit.append(row)
        try:
            data = read(root / name)
            original[name] = sha(data)
            row.update(bytes=len(data), source_sha256=original[name])
            if name in approved:
                row["baseline"] = approved[name] == original[name]
            result[name] = transform(name, data)
            inspect_bytes(name, result[name])
            row.update(scanned=True, output_sha256=sha(result[name]))
            require(row["baseline"] is not False, "unreviewed runtime bytes")
        except (ValueError, SyntaxError, UnicodeError, OSError):
            rejected.append(name)
    if rejected:
        raise ValueError("runtime file rejected: " + ", ".join(rejected))
    return result, original


def validate_zip(blob, expected, inventory):
    require(len(blob) <= 32 << 20 and set(expected) == inventory, "incomplete archive")
    with zipfile.ZipFile(io.BytesIO(blob)) as archive:
        entries = archive.infolist()
        require(not archive.comment and len(entries) == len(inventory) and
                len({entry.filename.casefold() for entry in entries}) == len(entries),
                "duplicate, extra or missing entries")
        require(sum(e.file_size for e in entries) <= 48 << 20, "archive size limit")
        offset = 0
        for item in entries:
            name = item.filename
            allowed(name, inventory)
            require(item.header_offset == offset and item.flag_bits == 0 and
                    item.compress_type == zipfile.ZIP_DEFLATED, "hidden local data or unsupported method")
            offset += 30 + len(name.encode("ascii")) + item.compress_size
            require(name == item.orig_filename and not item.is_dir() and
                    ((item.external_attr >> 16) & 0o170000) in (0, 0o100000) and
                    not item.comment and not item.extra and not item.flag_bits & 1,
                    "redirect, extra field or disguised entry")
            require(0 < item.file_size <= 24 << 20, "entry size limit")
            data = archive.read(item)
            require(sha(data) == expected[name], "changed archive entry")
            inspect_bytes(name, data)
        require(offset == archive.start_dir and
                offset + sum(46 + len(item.filename) for item in entries) + 22 == len(blob),
                "hidden archive bytes")


def audit_old(base):
    archive = read(base / "Amadeus-Private-Portable.zip")
    require(sha(archive) == SNAPSHOT_SHA, "snapshot identity changed")
    expected = {name: sha(read(base / "portable" / name)) for name in LEGACY}
    validate_zip(archive, expected, LEGACY)
    return {"status": "historical-only", "candidate_eligible": False,
            "reason": "22:13 旧宿主与旧入口，缺少新版图集、语音模块和版本记录，拒绝交付。",
            "sha256": sha(archive), "entries": len(expected),
            "missing_runtime": sorted(CURRENT - LEGACY - {"RELEASE.json"}),
            "host": expected[HOST], "avatar": expected[visual.BUNDLE], "bridge": expected["desktop/bridge.js"],
            "privacy": "固定清单与内容核对通过。包含私人角色图像，仅限本机，不得分发。"}


def encode(value):
    return json.dumps(value, sort_keys=True, ensure_ascii=False, separators=(",", ":")).encode()


def authorize(stamp, freeze, issues, qa=None):
    require(not issues, "release checks failed")
    require(isinstance(stamp, str) and OUTPUT.fullmatch(stamp) and stamp == freeze == qa,
            "both 01 and independent QA must freeze this exact candidate")


def assemble(files, stamp, frozen, issues, host_time, qa=None):
    authorize(stamp, frozen, issues, qa)
    require(set(files) == CURRENT - {"RELEASE.json"}, "incomplete package inventory")
    record = {"schema": 2, "input_sha256": stamp, "version": stamp[:16], "scope": "private-local",
              "actor": BAKED, "orbit": "v3", "material": "local-canvases",
              "entry": "Amadeus.exe", "desktop": "--local --desktop", "external_voice": True,
              "files": {k: sha(v) for k, v in sorted(files.items())}}
    data = dict(files, **{"RELEASE.json": encode(record)})
    stream = io.BytesIO()
    with zipfile.ZipFile(stream, "w") as archive:
        for name, contents in sorted(data.items()):
            allowed(name, CURRENT)
            inspect_bytes(name, contents)
            entry = zipfile.ZipInfo(name, time.localtime(host_time if name == HOST else None)[:6])
            entry.compress_type = zipfile.ZIP_DEFLATED
            archive.writestr(entry, contents)
    blob = stream.getvalue()
    validate_zip(blob, {key: sha(val) for key, val in data.items()}, CURRENT)
    return blob
