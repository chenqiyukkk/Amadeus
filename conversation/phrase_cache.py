"""Opt-in, local pre-generation of an immutable list of public test lines."""
import argparse
import asyncio
import hashlib
import io
import json
import os
import stat
import sys
import tempfile
import wave
from pathlib import Path

if __package__:
    from .fixed_lines import PHRASES, SPEECH_LANGUAGES, describe
    from .japanese_tts import Audio, TTSUnavailable, synthesize
    from .streaming import unique_fields
else:
    from fixed_lines import PHRASES, SPEECH_LANGUAGES, describe
    from japanese_tts import Audio, TTSUnavailable, synthesize
    from streaming import unique_fields


ROOT = Path(__file__).resolve().parent / ".voice_cache"
PROFILE = "windows-test-v1"


def _plain(path):
    st = path.lstat()
    if path.is_symlink() or getattr(st, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
        raise ValueError("linked cache path")


def _paths(key, language, root):
    meta = describe(key, language)
    _plain(root)
    name = f"{PROFILE}.{language}.{key}"
    return meta, root / (name + ".json"), root / (name + ".wav")


def _read(path, limit):
    _plain(path)
    if not path.is_file() or path.stat().st_size > limit:
        raise ValueError("invalid cache entry")
    return path.read_bytes()


def load(key, language, root=ROOT):
    expected, manifest, wav = _paths(key, language, root)
    record = json.loads(_read(manifest, 8192).decode("utf-8"), object_pairs_hook=unique_fields)
    if (not isinstance(record, dict) or record.get("profile") != PROFILE
            or record.get("line") != expected or not isinstance(record.get("voice"), str)
            or not 1 <= len(record["voice"]) <= 128 or not record["voice"].isprintable()):
        raise ValueError("wrong metadata")
    data = _read(wav, 2 * 1024 * 1024)
    if hashlib.sha256(data).hexdigest() != record.get("sha256"):
        raise ValueError("changed audio")
    with wave.open(io.BytesIO(data)) as src:
        rate, n = src.getframerate(), src.getnframes()
        if (src.getnchannels() != 1 or src.getsampwidth() != 2 or src.getcomptype() != "NONE"
                or not 16000 <= rate <= 48000 or not 0 < n <= rate * 15):
            raise ValueError("unsupported audio")
        pcm = src.readframes(n)
    if len(pcm) != 2 * n or not any(pcm):
        raise ValueError("empty audio")
    return Audio(pcm, rate, record["voice"])


def lookup(key, language, root=ROOT):
    try:
        return load(key, language, root)
    except (ValueError, OSError, EOFError, wave.Error, RecursionError, TypeError):
        return None


def cached_line(reply, root=ROOT):
    """Exact trusted text allowlist, also for the existing one-field desktop pipe."""
    if type(reply) is not dict or len(reply) != 1:
        return None
    field, text = next(iter(reply.items()))
    language = {"speech_zh": "zh-CN", "speech_ja": "ja-JP"}.get(field)
    if language and type(text) is str:
        for key, line in PHRASES.items():
            if line.line(language) == text:
                return lookup(key, language, root)
    return None


def _store(key, language, audio, root):
    meta, manifest, wav = _paths(key, language, root)
    if not 0 < audio.duration <= 15:
        raise ValueError("duration")
    raw = audio.wav()
    data = dict(profile=PROFILE, line=meta, voice=audio.voice, sha256=hashlib.sha256(raw).hexdigest())
    with tempfile.TemporaryDirectory(dir=root) as staging:
        folder = Path(staging)
        (folder / wav.name).write_bytes(raw)
        (folder / manifest.name).write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
        load(key, language, folder)
        for target in (wav, manifest):
            if target.exists() or target.is_symlink():
                _plain(target)
            os.replace(folder / target.name, target)


async def build(root=ROOT, *, keys=None, languages=SPEECH_LANGUAGES, engine=synthesize):
    """Sequential preparation only. No caller-provided text, paths or URLs from HTTP."""
    root.mkdir(exist_ok=True)
    _plain(root)
    made = reused = failed = 0
    for key in PHRASES if keys is None else keys:
        for language in languages:
            phrase = PHRASES[key]
            line = phrase.line(language)
            if lookup(key, language, root):
                reused += 1
                continue
            field = "speech_zh" if language == "zh-CN" else "speech_ja"
            try:
                sample = await engine({field: line}, language=language)
                _store(key, language, sample, root)
                made += 1
            except (TimeoutError, TTSUnavailable, OSError, ValueError):
                failed += 1
    return dict(generated=made, reused=reused, failed=failed)


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--build", action="store_true", help="generate missing local Windows test clips")
    mode.add_argument("--list", action="store_true", help="public fixed bilingual metadata for a native host")
    mode.add_argument("--check", action="store_true", help="validate without writing or playing")
    mode.add_argument("--pipe", action="store_true", help="read one fixed cache_id and speech_language, emit WAV")
    args = parser.parse_args()
    if args.pipe:
        try:
            raw = sys.stdin.buffer.read(513)
            if len(raw) > 512:
                return 2
            obj = json.loads(raw.decode("utf-8-sig"), object_pairs_hook=unique_fields)
            if type(obj) is not dict or obj.keys() != {"cache_id", "speech_language"}:
                return 2
            audio = lookup(obj["cache_id"], obj["speech_language"])
            if audio is None:
                return 3
            sys.stdout.buffer.write(audio.wav())
            return 0
        except (ValueError, OSError, RecursionError):
            return 2
    if args.list:
        print(json.dumps([describe(k, lang) for k in PHRASES for lang in SPEECH_LANGUAGES]))
        return 0
    if args.build:
        try:
            result = asyncio.run(build())
        except (OSError, ValueError):
            return 3
        print(json.dumps(result))
        return int(result["failed"] > 0)
    available = {lang: sum(lookup(k, lang) is not None for k in PHRASES) for lang in SPEECH_LANGUAGES}
    print(json.dumps({"profile": PROFILE, "phrases": len(PHRASES), "ready": available}))
    return int(any(n != len(PHRASES) for n in available.values()))


if __name__ == "__main__":
    raise SystemExit(main())
