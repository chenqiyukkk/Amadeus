"""Read-only comparison of the private review page, annotations and original recordings."""
import csv
import json
import wave
from collections import Counter
from html.parser import HTMLParser

if __package__:
    from .export_dialogue import EMOTIONS, OUTPUT, RATE, REVIEWS, page, read_json, stamp, decode, summarize
else:
    from export_dialogue import EMOTIONS, OUTPUT, RATE, REVIEWS, page, read_json, stamp, decode, summarize


class PageCheck(HTMLParser):
    def __init__(self):
        super().__init__()
        self.files = []
        self.ids = []

    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        if tag == "audio":
            if attrs.get("preload") != "none" or "autoplay" in attrs or "controls" not in attrs:
                raise ValueError("unexpected player settings")
            self.files.append(attrs["src"])
        if tag == "article":
            self.ids.append(attrs["data-id"])


def verify(output=OUTPUT):
    rows = read_json(output/"candidates.json")
    audit = read_json(output/"audit.json")
    report = audit["summary"]
    source = (output/"review.html").read_text(encoding="utf-8")
    p = PageCheck()
    p.feed(source)
    p.close()
    if (not rows or p.ids != [r["id"] for r in rows] or p.files != [r["audio"] for r in rows]
            or len(set(p.ids)) != len(rows) or len(rows) != report["total"]
            or page(rows, report["seconds"]) != source
            or set(p.files) != {f"clips/{f.name}" for f in (output/"clips").glob("*.wav")}):
        raise ValueError("page and manifest disagree")
    if (report != summarize(rows, audit["windows"])
            or p.ids != [r["id"] for r in audit["windows"] if not r["rejected"]]
            or Counter(r["rejected"] for r in audit["windows"] if r["rejected"]) != report["rejected"]):
        raise ValueError("invalid review log")
    with (output/"candidates.csv").open(encoding="utf-8-sig", newline="") as stream:
        table = list(csv.reader(stream))[1:]
    samples = 0
    for r, line in zip(rows, table, strict=True):
        ep, start, end = r["ep"], r["start"], r["end"]
        uid = f"{ep:02d}_{round(start*1000):07d}_{round(end*1000):07d}"
        if (r["id"] != uid or r["audio"] != f"clips/sg{uid}.wav" or not 1 <= end-start <= 9
                or not 0 <= start < end < 1320 or r["listening_review"] not in REVIEWS
                or any(r[k] for k in ("isolated_voice_confirmed", "playback_approved",
                                      "training_approved", "proofread"))):
            raise ValueError(f"unexpected status or source {uid}")
        if line != [str(ep), stamp(start), stamp(end), str(r["seconds"]), r["transcript_ja"],
                    r["subtitle_zh"], EMOTIONS[r["emotion_hint"]], r["evidence"],
                    REVIEWS[r["listening_review"]], r["audio"]]:
            raise ValueError(f"unmatched annotation {uid}")
        with wave.open(str(output/r["audio"])) as f:
            if (f.getframerate() != RATE or f.getnchannels() != 1 or f.getsampwidth() != 2
                    or abs(f.getnframes()/RATE-r["seconds"]) > .0001
                    or f.readframes(f.getnframes()) != decode(ep, start, end, rate=RATE, channels=1)):
                raise ValueError(f"audio mismatch {uid}")
            samples += f.getnframes()
    if abs(samples/RATE - report["seconds"]) > .001:
        raise ValueError("invalid total duration")
    return dict(report, frames=samples, seconds_3_to_9=round(sum(
        r["seconds"] for r in rows if 3 <= r["seconds"] <= 9), 3))


if __name__ == "__main__":
    print(json.dumps(verify(), ensure_ascii=False, indent=2))
