"""Prepare screened local speech. Optional offline transcript drafts, no training."""

import argparse
import asyncio
import hashlib
import json
import math
import re
import sys
import tempfile
import wave
from array import array
from collections import Counter
from pathlib import Path

if __package__:
    from . import speech_input
    from .brain import ACTIONS, EMOTIONS, validate_pair
    from .clips import check_local, load_catalog
    from .streaming import unique_fields
else:
    import speech_input
    from brain import ACTIONS, EMOTIONS, validate_pair
    from clips import check_local, load_catalog
    from streaming import unique_fields


DATA = Path(__file__).resolve().parent / "voice_data"
KANA = re.compile(r"[ぁ-ゖァ-ヺｦ-ﾝ]")


def _name(value):
    if (not isinstance(value, str) or not re.fullmatch(r"[A-Za-z0-9_-]{1,64}", value)
            or re.fullmatch(r"CON|NUL|AUX|PRN|LPT[0-9]|COM[0-9]", value, re.I)):
        raise ValueError("invalid local identifier")
    return value


def _label(x):
    return (isinstance(x, str) and 0 < len(x) <= 240 and x == x.strip()
            and all(c not in "<>" and (c.isprintable() or c == "\u3000") for c in x))


def _allowed(rights):
    return (isinstance(rights, dict) and rights.get("confirmed") is True
            and rights.get("prepare") is True
            and type(rights.get("training")) is bool and type(rights.get("playback")) is bool
            and (rights["training"] or rights["playback"])
            and _label(rights.get("reference"))
            and re.fullmatch(r"AUTH-[A-Za-z0-9_-]{1,56}", rights["reference"]) is not None)


def _screen(row, speaker):
    if row.get("speaker") != speaker or row.get("speaker_checked") is not True:
        return "unverified_speaker"
    if row.get("overlap") is not False or row.get("music") is not False or row.get("clean") is not True:
        return "not_isolated"
    if row.get("language") != "ja-JP":
        return "unverified_japanese"
    start, end = row.get("start_ms"), row.get("end_ms")
    if (type(start) is not int or type(end) is not int
            or start < 0 or not 500 <= end - start <= 15000):
        return "invalid_interval"


def _review(row, speaker):
    reason = _screen(row, speaker)
    if reason:
        return reason
    transcript = row.get("transcript")
    if row.get("proofread") is not True or not _label(transcript) or not KANA.search(transcript):
        return "unverified_japanese"
    if row.get("emotion") not in EMOTIONS:
        return "invalid_emotion"
    clip = row.get("clip")
    if clip is not None:
        if (not isinstance(clip, dict) or set(clip) != {"trigger", "text", "action"}
                or clip["action"] not in ACTIONS or not _label(clip["trigger"])
                or not _label(clip["text"])):
            return "invalid_caption_or_action"
        try:
            validate_pair(clip["text"], transcript)
        except ValueError:
            return "invalid_caption_or_action"
    return None


def _cut(path, row):
    check_local(path.parent)
    check_local(path)
    if not path.is_file():
        raise ValueError("source missing")
    with wave.open(str(path), "rb") as wav:
        rate = wav.getframerate()
        if (wav.getnchannels() != 1 or wav.getsampwidth() != 2
                or wav.getcomptype() != "NONE" or not 16000 <= rate <= 48000):
            raise ValueError("unsupported format")
        start = row["start_ms"] * rate // 1000
        end = row["end_ms"] * rate // 1000
        if end > wav.getnframes():
            raise ValueError("past end")
        wav.setpos(start)
        pcm = wav.readframes(end - start)
        if len(pcm) != 2 * (end - start):
            raise ValueError("truncated")
    return rate, pcm


def _quality(rate, pcm):
    samples = array("h", pcm)
    if sys.byteorder != "little":
        samples.byteswap()
    n = len(samples)
    rms = math.sqrt(sum(x * x for x in samples) / n) / 32768
    peak = max(map(abs, samples)) / 32768
    clipped = sum(abs(x) >= 32760 for x in samples) / n
    dc = abs(sum(samples)) / n / 32768
    step = rate // 50
    quiet = sum(max(map(abs, samples[i:i + step])) < 328 for i in range(0, n, step))
    quiet /= math.ceil(n / step)

    def db(value):
        return round(20 * math.log10(max(value, 1e-6)), 2)

    stats = dict(seconds=round(n / rate, 3), rate=rate, rms_dbfs=db(rms), peak_dbfs=db(peak),
                 clipped_fraction=round(clipped, 6), quiet_fraction=round(quiet, 4), dc=round(dc, 5))
    reason = None
    if rms < 0.005 or quiet > 0.70:
        reason = "too_quiet"
    elif clipped >= 0.001:
        reason = "clipping"
    elif dc > 0.03:
        reason = "dc_offset"
    return stats, reason


def _save_wav(path, rate, pcm):
    path.parent.mkdir(exist_ok=True)
    with wave.open(str(path), "wb") as wav:
        wav.setparams((1, 2, rate, 0, "NONE", ""))
        wav.writeframes(pcm)


def _write_json(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def _scan(root, manifest):
    speaker = _name(manifest["target_speaker"])
    if not isinstance(manifest["sources"], list) or not manifest["sources"]:
        raise ValueError("missing sources")
    names, files, digests, cuts = set(), set(), {}, set()
    rows, approved = [], []
    for source in manifest["sources"]:
        group, file = _name(source["group"]).lower(), source["file"]
        if not isinstance(file, str) or not file.endswith(".wav"):
            raise ValueError("invalid file")
        path = root / "source_audio" / (_name(file[:-4]) + ".wav")
        if file.lower() in files:
            raise ValueError("source declared twice")
        files.add(file.lower())
        if not isinstance(source["segments"], list) or not source["segments"]:
            raise ValueError("missing segments")
        rights = source.get("rights")
        hashed = False
        for row in source["segments"]:
            uid = _name(row["id"])
            if uid.lower() in names:
                raise ValueError("duplicate id")
            names.add(uid.lower())
            item = {"id": uid, "group": group}
            rows.append(item)
            if not _allowed(rights):
                item["reason"] = "missing_permission"
                continue
            reason = _review(row, speaker)
            if reason:
                item["reason"] = reason
                continue
            # Neither open nor copy recordings until permissions and human
            # screening have passed. Never use playback-only data for training.
            try:
                rate, pcm = _cut(path, row)
                if not hashed and rights["training"]:
                    with path.open("rb") as handle:
                        digest = hashlib.file_digest(handle, "sha256").digest()
                    hashed = True
                    if digests.setdefault(digest, group) != group:
                        raise RuntimeError("duplicate recording in two groups")
            except (ValueError, OSError, EOFError, wave.Error):
                item["reason"] = "invalid_audio"
                continue
            fingerprint = hashlib.sha256(pcm).digest()
            metrics, reason = _quality(rate, pcm)
            item.update(metrics)
            if reason or fingerprint in cuts:
                item["reason"] = reason or "duplicate_audio"
                continue
            cuts.add(fingerprint)
            item.update(training=rights["training"], clip=bool(rights["playback"] and row.get("clip")),
                        proofread=row["proofread"], start_ms=row["start_ms"], end_ms=row["end_ms"])
            approved.append((item, path, row, fingerprint))
    return rows, approved


def _partition(approved):
    groups = {item["group"] for item, *_ in approved if item["training"]}
    ordered = sorted(groups, key=lambda name: hashlib.sha256(name.encode()).digest())
    held = set(ordered[:max(1, round(len(groups) * 0.2))]) if len(groups) >= 2 else set()
    for item, *_ in approved:
        if item["training"]:
            item["split"] = ("unsplit" if not held else
                             "validation" if item["group"] in held else "train")
        else:
            item["split"] = "playback_only"


def _export(directory, approved, report, clips):
    catalog, indexes = [], {}
    for item, path, row, fingerprint in approved:
        if not item["training"] and not (item["clip"] and clips):
            continue
        rate, pcm = _cut(path, row)
        if rate != item["rate"] or hashlib.sha256(pcm).digest() != fingerprint:
            raise ValueError("recording changed")
        filename = item["id"] + ".wav"
        if item["training"]:
            split = item["split"]
            relative = f"{split}/{filename}"
            _save_wav(directory / relative, rate, pcm)
            indexes.setdefault(split, []).append(dict(audio=relative, group=item["group"],
                                                       text=row["transcript"], language="ja-JP",
                                                       emotion=row["emotion"], proofread=row["proofread"]))
        if item["clip"] and clips:
            _save_wav(directory / "clips" / filename, rate, pcm)
            catalog.append(dict(**row["clip"], file=filename, language="ja-JP",
                                transcript=row["transcript"], emotion=row["emotion"]))
    for split, entries in indexes.items():
        _write_json(directory / (split + ".json"), entries)
    if catalog:
        _write_json(directory / "clips" / "catalog.json", catalog)
        load_catalog(directory / "clips")  # Validate against the real playback interface.
    _write_json(directory / "review.json", report)


def _manifest(root):
    check_local(root)
    source = root / "manifest.json"
    check_local(source)
    if not source.is_file() or source.stat().st_size > 4 * 1024 * 1024:
        raise ValueError("invalid manifest")
    return json.loads(source.read_text(encoding="utf-8-sig"), object_pairs_hook=unique_fields)


def _emotion_hint(text):
    # Only a reviewer hint based on wording. No inference about the actor.
    for pattern, emotion in (("心配|大丈夫|無理しない", "concerned"),
                             ("恥ずかし|照れ", "embarrassed"), ("ふふ|あはは", "amused"),
                             ("真剣|本気で|慎重に", "serious"), ("[？?]|どうして|なぜ", "curious")):
        if re.search(pattern, text):
            return emotion
    return None


async def draft_segment(uid, root=DATA):
    """One explicitly requested, human-screened segment. Never edit the manifest."""
    _name(uid)
    manifest = _manifest(root)
    matches = [(s, r) for s in manifest["sources"] for r in s["segments"]
               if _name(r["id"]).casefold() == uid.casefold()]
    if len(matches) != 1:
        raise ValueError("ambiguous segment")
    source, row = matches[0]
    if not _allowed(source.get("rights")) or _screen(row, _name(manifest["target_speaker"])):
        raise ValueError("unreviewed")
    filename = source["file"]
    if not isinstance(filename, str) or not filename.endswith(".wav"):
        raise ValueError("invalid name")
    path = root / "source_audio" / (_name(filename[:-4]) + ".wav")
    directory = root / "drafts"
    directory.mkdir(exist_ok=True)
    check_local(directory)
    output = directory / (row["id"] + ".json")
    if output.exists() or output.is_symlink():
        raise FileExistsError("draft exists")
    rate, pcm = _cut(path, row)
    metrics, reason = _quality(rate, pcm)
    if reason:
        raise ValueError("poor quality")
    text = (await speech_input.transcribe_sample(pcm, rate, language="ja")).text
    if not _label(text):
        raise ValueError("invalid draft")
    result = dict(id=row["id"], start_ms=row["start_ms"], end_ms=row["end_ms"],
                  language="ja-JP", transcript=text, proofread=False, emotion=None,
                  emotion_hint=_emotion_hint(text), metrics=metrics)
    with output.open("x", encoding="utf-8") as handle:
        json.dump(result, handle, ensure_ascii=False, indent=2)
    return {"drafts": 1, "requires_review": True}


def prepare(root=DATA, *, batch=None, clips=False):
    manifest = _manifest(root)
    rows, approved = _scan(root, manifest)
    _partition(approved)
    short = [item for item, *_ in approved if item["split"] in ("train", "unsplit")
             and 3 <= item["seconds"] <= 10]
    short.sort(key=lambda item: (item["clipped_fraction"], item["quiet_fraction"],
                                 abs(item["rms_dbfs"] + 20), item["id"]))
    summary = {"approved": len(approved), "rejected": len(rows) - len(approved),
               "issues": dict(Counter(x["reason"] for x in rows if "reason" in x)),
               "splits": dict(Counter(x["split"] for x, *_ in approved)),
               "clip_candidates": sum(x["clip"] for x, *_ in approved), "short_candidates": len(short)}
    report = {"summary": summary, "shortlist": short[:5], "rows": rows}
    if batch is not None:
        dest = root / "exports" / _name(batch)
        dest.parent.mkdir(exist_ok=True)
        check_local(dest.parent)
        if dest.exists() or dest.is_symlink():
            raise FileExistsError("batch exists")
        with tempfile.TemporaryDirectory(dir=dest.parent) as staging:
            ready = Path(staging) / "ready"
            ready.mkdir()
            _export(ready, approved, report, clips)
            ready.rename(dest)
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--check", action="store_true", help="inspect manifest and audio without writing (default)")
    mode.add_argument("--build", metavar="NEW_BATCH", help="create a new private review batch")
    mode.add_argument("--draft", metavar="ID", help="transcribe one screened sample locally into drafts/")
    parser.add_argument("--clips", action="store_true", help="also stage playback-authorized clips")
    args = parser.parse_args()
    if args.clips and not args.build:
        parser.error("--clips requires --build")
    try:
        if args.draft is not None:
            print(json.dumps(asyncio.run(draft_segment(args.draft))))
            return 0
        result = prepare(batch=args.build, clips=args.clips)["summary"]
    except FileExistsError:
        parser.exit(1, "Output exists. Keep existing results and choose a new ID or batch.\n")
    except speech_input.SpeechError:
        parser.exit(1, "Offline transcription unavailable. Review samples manually.\n")
    except (OSError, ValueError, KeyError, TypeError, RuntimeError, EOFError, wave.Error):
        parser.exit(1, "Check local manifest, source grouping, permissions, audio and clip mappings.\n")
    print(json.dumps(result))
    return 0 if result["approved"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
