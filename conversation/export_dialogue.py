"""Export only a curated list of short dialogue candidates for private human review."""
import csv
import html
import json
import tempfile
import wave
from collections import Counter
from pathlib import Path

import numpy as np

if __package__:
    from .episode_review import WORK, EPS, read_json, write_json, decode, assess
else:
    from episode_review import WORK, EPS, read_json, write_json, decode, assess


RATE = 44100
OUTPUT = WORK / "dialogue"
EMOTIONS = dict(neutral="平静", serious="认真", curious="好奇", amused="调侃",
                embarrassed="不好意思", concerned="担心")
REVIEWS = {"pending": "待听审", "user_kept": "用户确认保留"}


def rejection(stats):
    if max(stats["onset"], stats["offset"]) > -45:
        return "边界不安静"
    if max(stats["low_tone_ms"], stats["side_tone_ms"]) > 200:
        return "持续音调或背景风险"
    if stats["floor"] > -50 or stats["separation"] < 20 or stats["side_db"] > -47.5:
        return "背景或混响偏强"
    return None


def stamp(value):
    return f"{int(value//60):02d}:{value%60:05.2f}"


def card(r):
    interval = f"{stamp(r['start'])} – {stamp(r['end'])}"
    esc = html.escape
    options = "".join(f'<option value="{key}"{" selected" if key==r["emotion_hint"] else ""}>{text}</option>'
                      for key, text in EMOTIONS.items())
    status = "".join(f'<option value="{key}"{" selected" if key==r["listening_review"] else ""}>{text}</option>'
                     for key, text in REVIEWS.items() if key == "pending" or key == r["listening_review"])
    return f"""<article data-id="{r['id']}" data-ep="{r['ep']}">
<div class="top"><b>第 {r['ep']:02d} 集</b>　{interval}　{r['seconds']:.2f} 秒</div>
<div class="line"><div lang="ja">{esc(r['transcript_ja'])}</div><div class="zh">{esc(r['subtitle_zh'])}</div></div>
<audio preload="none" controls src="{r['audio']}"></audio>
<div class="controls"><label>情绪建议 <select class="mood">{options}</select></label>
<label>听审 <select class="status">{status}<option value="clean">单人且干净</option>
<option value="reject">剔除</option><option value="uncertain">存疑</option></select></label></div>
<label>校对日文<input class="ja" lang="ja" maxlength="240" value="{esc(r['transcript_ja'])}"></label>
<label>备注<input class="note" maxlength="240" placeholder="串音、背景音乐、切字或说话人存疑"></label>
</article>"""


def page(rows, seconds):
    template = Path(__file__).with_name("review_template.html").read_text(encoding="utf-8")
    episodes = sorted({row["ep"] for row in rows})
    buttons = "".join(f'<button data-filter="{ep}">第 {ep:02d} 集</button>' for ep in episodes)
    return (template.replace("<!--SUMMARY-->", f"{len(rows)} 段 · {seconds:.2f} 秒")
            .replace("<!--FILTERS-->", buttons)
            .replace("<!--CARDS-->", "\n".join(card(row) for row in rows)))


def summarize(rows, audit):
    return {
        "total": len(rows),
        "seconds": round(sum(r["seconds"] for r in rows), 3),
        "per_episode": {str(ep): {
            "count": sum(r["ep"] == ep for r in rows),
            "seconds": round(sum(r["seconds"] for r in rows if r["ep"] == ep), 3),
        } for ep in EPS},
        "shortlist_3_to_9": sum(3 <= r["seconds"] <= 9 for r in rows),
        "reviews": dict(Counter(r["listening_review"] for r in rows)),
        "rejected": dict(Counter(r["rejected"] for r in audit if r["rejected"])),
    }


def write_review(out, rows, audit):
    report = summarize(rows, audit)
    write_json(out/"candidates.json", rows)
    write_json(out/"audit.json", dict(summary=report, windows=audit))
    with (out/"candidates.csv").open("w", encoding="utf-8-sig", newline="") as f:
        writer = csv.writer(f)
        writer.writerow(["集数", "起始", "结束", "秒数", "日文草稿", "中文意译", "情绪建议", "依据", "听审", "音频"])
        for r in rows:
            writer.writerow([r["ep"], stamp(r["start"]), stamp(r["end"]), r["seconds"], r["transcript_ja"],
                             r["subtitle_zh"], EMOTIONS[r["emotion_hint"]], r["evidence"],
                             REVIEWS[r["listening_review"]], r["audio"]])
    (out/"review.html").write_text(page(rows, report["seconds"]), encoding="utf-8")
    return report


def export():
    if OUTPUT.exists():
        raise FileExistsError("review already exists")
    selection = read_json(WORK/"decisions.json")
    drafts = read_json(WORK/"asr_review.json")
    all_stats = read_json(WORK/"window_stats.json")
    if not drafts or set(drafts) != set(selection) or set(all_stats) != set(selection):
        raise ValueError("incomplete decisions")
    audit, rows = [], []
    previous = {}
    with tempfile.TemporaryDirectory(dir=WORK) as folder:
        out = Path(folder)/"prepared"
        (out/"clips").mkdir(parents=True)
        for uid, draft in sorted(drafts.items()):
            ep, start, end = (draft[k] for k in ("ep", "start", "end"))
            if uid != f"{ep:02d}_{round(start*1000):07d}_{round(end*1000):07d}" or ep not in EPS:
                raise ValueError("bad id")
            pick = selection[uid]
            reason = pick.get("reject") or rejection(all_stats[uid])
            audit.append(dict(id=uid, ep=ep, start=start, end=end, rejected=reason))
            if reason:
                continue
            if (not 1 <= end-start <= 9 or not 0 <= start < end < 1320 or start < previous.get(ep, 0)
                    or pick.get("emotion") not in EMOTIONS or not pick.get("evidence")
                    or not pick.get("ja") or not pick.get("zh")):
                raise ValueError("incomplete approved window")
            if assess(ep, start, end) != all_stats[uid]:
                raise ValueError("source changed")
            previous[ep] = end
            name = f"clips/sg{uid}.wav"
            pcm = decode(ep, start, end, rate=RATE, channels=1)
            samples = np.frombuffer(pcm, "<i2").astype("f4")/32768
            if (abs(len(samples)-round((end-start)*RATE)) > 2 or abs(samples).max() >= .999
                    or samples.std() < .004 or abs(samples.mean()) > .03):
                raise ValueError(f"waveform check failed {uid}")
            with wave.open(str(out/name), "wb") as f:
                f.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
                f.writeframes(pcm)
            with wave.open(str(out/name), "rb") as f:
                assert f.getnchannels()==1 and f.getframerate()==RATE and f.getsampwidth()==2
                if f.readframes(f.getnframes()) != pcm:
                    raise IOError("WAV roundtrip failed")
            rows.append(dict(id=uid, audio=name, ep=ep, start=start, end=end,
                             seconds=round(len(samples)/RATE, 4), transcript_ja=pick["ja"],
                             subtitle_zh=pick["zh"], emotion_hint=pick["emotion"],
                             evidence=pick["evidence"], proofread=False,
                             listening_review=pick.get("listening_review", "pending"),
                             isolated_voice_confirmed=False, playback_approved=False,
                             training_approved=False, stats=all_stats[uid]))
        report = write_review(out, rows, audit)
        out.rename(OUTPUT)
    print(json.dumps(report, ensure_ascii=False))


if __name__ == "__main__":
    export()
