"""Private fixed-phrase cache. Checking or reading it never imports the engine."""

import argparse
import hashlib
import json
import os
import stat
import struct
import sys
import tempfile
from pathlib import Path

if __package__:
    from .fixed_lines import OFFLINE_PHRASES, PHRASES as FIXED
else:
    from fixed_lines import OFFLINE_PHRASES, PHRASES as FIXED


ROOT = Path(__file__).absolute().parent / ".voice_cache"
VERSION = "gsv-v5turbo-v1"
RATE = 48000
MAX_PCM = RATE * 2 * 15
PHRASES = {**FIXED, **OFFLINE_PHRASES}
_LINES = {(PHRASES[key].line(locale), locale): key
          for key in PHRASES for locale in ("ja-JP", "zh-CN")}
if len(_LINES) != 2 * len(PHRASES):
    raise ValueError("fixed phrases must be distinct within each language")


def _safe(path, *, folder=False):
    try:
        info = path.lstat()
    except FileNotFoundError:
        return False
    if (stat.S_ISLNK(info.st_mode)
            or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT
            or (not stat.S_ISDIR(info.st_mode) if folder else
                not stat.S_ISREG(info.st_mode) or info.st_nlink != 1)):
        raise ValueError("unsafe cache path")
    return True


def _folder(create=False):
    for part in (ROOT.parent, ROOT, ROOT / VERSION):
        if not _safe(part, folder=True):
            if not create or part == ROOT.parent:
                return None
            part.mkdir(exist_ok=True)
            if not _safe(part, folder=True):
                raise ValueError("missing cache directory")
    return ROOT / VERSION


def _wave(line, locale, pcm, *, catalog=_LINES):
    if (not isinstance(pcm, bytes) or not 0 < len(pcm) <= MAX_PCM or len(pcm) % 2
            or (pcm[:4] == b"RIFF" and pcm[8:12] == b"WAVE")):
        raise ValueError("expected raw 48 kHz mono PCM16LE, up to 15 seconds")
    # A trailing RIFF chunk keeps the metadata and samples in one atomic file.
    meta = json.dumps({"id": catalog[line, locale], "text": line, "locale": locale,
                       "model": VERSION, "sha256": hashlib.sha256(pcm).hexdigest()},
                      ensure_ascii=False, sort_keys=True, separators=(",", ":")).encode()
    extra = struct.pack("<4sI", b"amds", len(meta)) + meta + bytes(len(meta) % 2)
    header = struct.pack("<4sI4s4sIHHIIHH4sI", b"RIFF", 36 + len(pcm) + len(extra),
                         b"WAVE", b"fmt ", 16, 1, 1, RATE, 2 * RATE, 2, 16, b"data", len(pcm))
    return header + pcm + extra


def _read(line, locale, *, catalog=_LINES):
    key = catalog[line, locale]
    directory = _folder()
    if directory is None:
        return None
    path = directory / f"{key}.{locale}.wav"
    if not _safe(path):
        return None
    with path.open("rb") as stream:
        raw = stream.read(MAX_PCM + 4097)
    if not 44 < len(raw) <= MAX_PCM + 4096:
        return None
    length = struct.unpack_from("<I", raw, 40)[0]
    if length == 0 or length % 2 or length > MAX_PCM or len(raw) < 44 + length:
        return None
    pcm = raw[44:44 + length]
    # Canonical round trip authenticates the expected format and fixed metadata
    # against the current phrase table. SHA-256 detects accidental PCM damage.
    try:
        return pcm if raw == _wave(line, locale, pcm, catalog=catalog) else None
    except ValueError:
        return None


def read_fixed(line: str, locale: str) -> bytes | None:
    """Exact allowlist match only. Return headerless PCM bytes, or a cache miss."""
    if type(line) is not str or type(locale) is not str or (line, locale) not in _LINES:
        return None
    try:
        return _read(line, locale)
    except (OSError, ValueError):
        return None


def _write(line, locale, pcm, *, catalog=_LINES):
    raw = _wave(line, locale, pcm, catalog=catalog)
    directory = _folder(create=True)
    dest = directory / f"{catalog[line, locale]}.{locale}.wav"
    _safe(dest)
    with tempfile.NamedTemporaryFile(dir=directory, delete=False) as temp:
        staging = Path(temp.name)
        try:
            temp.write(raw)
            temp.flush()
            os.fsync(temp.fileno())
            temp.close()
            if _folder() != directory or not _safe(staging):
                raise ValueError("cache directory changed")
            _safe(dest)
            os.replace(staging, dest)
        finally:
            temp.close()
            if _folder() == directory:
                staging.unlink(missing_ok=True)


def _engine():
    if __package__:
        from .gsv_engine import GsvEngine
    else:
        from gsv_engine import GsvEngine
    return GsvEngine()


def _render_fixed(engine, line, locale, *, catalog=_LINES):
    """Use the selected take when repairing an allowlisted phrase."""
    key = catalog[line, locale]
    if __package__:
        from .fixed_takes import PROFILES, TAKES
    else:
        from fixed_takes import PROFILES, TAKES
    seed = TAKES.get((key, locale))
    if seed is None:
        return engine.synthesize(line, locale)
    profile = PROFILES.get((key, locale))
    if profile is not None:
        return engine.synthesize(line, locale, seed=seed, profile=profile)
    return engine.synthesize(line, locale, seed=seed)


def check_or_build(build=False):
    missing = [(line, locale) for line, locale in _LINES if _read(line, locale) is None]
    built = 0
    if build and missing:
        _folder(create=True)
        engine = _engine()
        for line, locale in missing:
            pcm = _render_fixed(engine, line, locale)
            _write(line, locale, pcm)
            if _read(line, locale) != pcm:
                raise ValueError("cache verification failed")
            built += 1
            print(f"cached {built}/{len(missing)}", file=sys.stderr, flush=True)
    left = len(missing) - built
    return {"version": VERSION, "total": len(_LINES), "ready": len(_LINES) - left,
            "missing": left, "built": built}


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--check", action="store_true", help="verify only (default)")
    mode.add_argument("--build", action="store_true", help="synthesize missing or invalid fixed phrases")
    args = parser.parse_args()
    try:
        summary = check_or_build(args.build)
    except Exception:
        print(json.dumps({"error": "cache_build_failed" if args.build else "cache_check_failed"}))
        return 1
    print(json.dumps(summary))
    return int(summary["missing"] != 0)


if __name__ == "__main__":
    raise SystemExit(main())
