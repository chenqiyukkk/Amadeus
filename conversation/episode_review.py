"""Private 2011 SG 02-05 review. Read local sources only. No music or full-track export."""
import argparse
import json
import os
import subprocess
from pathlib import Path

for key in ("OMP_NUM_THREADS", "MKL_NUM_THREADS", "OPENBLAS_NUM_THREADS"):
    os.environ[key] = "2"
os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1",
                  CUDA_VISIBLE_DEVICES="-1")

import numpy as np

HERE = Path(__file__).resolve().parent
SOURCE = HERE.parent / "Downloads" / "命运石之门"
WORK = HERE / "voice_data" / "episode_review"
EPS = (2, 3, 4, 5)
RATE = 16000
FRAME = 320


def file_for(ep):
    if ep not in EPS:
        raise ValueError("unknown source")
    path = SOURCE / f"命运石之门 - 第{ep:02d}集.mp4"
    if not path.is_file() or path.resolve().parent != SOURCE.resolve():
        raise ValueError("no complete local file")
    return path


def decode(ep, start=None, end=None, rate=RATE, channels=2):
    args = ["ffmpeg", "-nostdin", "-hide_banner", "-v", "error", "-xerror", "-threads", "1",
            "-protocol_whitelist", "file", "-f", "mov"]
    if start is not None:
        args.extend(["-ss", f"{start:.6f}"])
    args.extend(["-i", str(file_for(ep)), "-map", "0:a:0", "-vn", "-sn", "-dn"])
    if end is not None:
        args.extend(["-t", f"{end-start:.6f}"])
    args.extend(["-ar", str(rate), "-ac", str(channels), "-f", "s16le", "pipe:1"])
    return subprocess.check_output(args, timeout=90)


def scan_audio(ep):
    """Keep only time intervals and aggregate screening statistics, never raw tracks."""
    raw = np.frombuffer(decode(ep), dtype="<i2")
    samples = raw[:(len(raw) // (FRAME * 2)) * FRAME * 2].reshape(-1, FRAME, 2)
    count = len(samples)
    mid_db, side_db, pitches, scores = np.empty((4, count))
    for i in range(0, count-1, 512):
        buf = samples[i:i+513].astype("f4") / 32768
        mid = .5 * (buf[:, :, 0] + buf[:, :, 1])
        side = .5 * (buf[:, :, 0] - buf[:, :, 1])
        x = np.lib.stride_tricks.sliding_window_view(mid.ravel(), 640)[::FRAME]
        if not len(x):
            continue
        ix = slice(i, i+len(x))
        mid_db[ix] = 10*np.log10(1e-12+np.mean(mid[:len(x)]**2, axis=1))
        side_db[ix] = 10*np.log10(1e-12+np.mean(side[:len(x)]**2, axis=1))
        x = x - x.mean(axis=1, keepdims=True)
        ac = np.fft.irfft(abs(np.fft.rfft(x, n=1024))**2, n=1024)[:, :201]
        ac = ac / np.maximum(1e-6, ac[:, :1])
        peaks = (ac[:, 1:-1] > ac[:, :-2]) & (ac[:, 1:-1] >= ac[:, 2:])
        ac[:, 1:-1] *= peaks
        lag = np.argmax(ac[:, 32:199], axis=1) + 32
        pitches[ix] = RATE / lag
        scores[ix] = ac[np.arange(len(lag)), lag]
    del samples, raw
    for arr in (mid_db, side_db, pitches, scores):
        arr[-1] = arr[-2]
    active = np.flatnonzero((mid_db > -39) & (mid_db - side_db > 9))
    groups = np.split(active, np.where(np.diff(active) > 11)[0]+1)
    result = []
    for group in groups:
        if len(group) < 10:
            continue
        start, end = group[0], group[-1]+1
        if end-start < 36 or end-start > 600:
            continue
        lo = max(0, int(start)-5)
        hi = min(count, int(end)+6)
        idx = slice(lo, hi)
        voiced = pitches[group][scores[group] >= .43]
        if not len(voiced):
            continue
        floor = np.percentile(mid_db[idx], 8)
        p25, pitch, p90 = np.percentile(voiced, [25,50,90])
        median, side95 = np.percentile(side_db[idx], [50,95])
        core = np.median(mid_db[group])
        gap = np.median((mid_db-side_db)[group])
        quality = (min(0, -49 - median) + min(0, -40 - side95) + min(0, -45 - floor)
                   + min(0, gap - 24) - 40 * np.mean(voiced < 162))
        reject = None
        if start/50 > 1320:
            reject = "credits_or_preview"
        elif median > -44 or side95 > -34 or gap < 17:
            reject = "wide_or_loud_background"
        elif pitch < 177 or p25 < 150 or np.mean(voiced < 160) > .23:
            reject = "pitch_or_speaker_change"
        elif len(voiced) < 15 or len(voiced)/(end-start) < .30:
            reject = "low_voicing"
        elif floor > -36:
            reject = "no_quiet_gap"
        row = {"id":f"sg{ep:02d}_{lo:05d}", "ep":ep, "start":lo/50, "end":hi/50,
               "reason":reject}
        row.update({k:round(float(v),1) for k,v in dict(f0=pitch, p25=p25, p90=p90,
                    low=100*np.mean(voiced<162), db=core, floor=floor, side=median,
                    side95=side95, gap=gap, quality=quality).items()})
        result.append(row)
    return result


def write_json(path, content):
    path.write_text(json.dumps(content, ensure_ascii=False, indent=2), encoding="utf-8")


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8"))


def _decibels(x):
    return 10 * np.log10(np.mean(x**2, axis=-1) + 1e-12)


def _persistence(x, low_bins_only):
    """Estimate sustained tonal interference. Discard spectra immediately."""
    frames = np.lib.stride_tricks.sliding_window_view(x, 2048)[::320]
    win = np.hanning(2048)
    power = np.abs(np.fft.rfft(frames * win, axis=1)) ** 2 * 2 / win.sum()**2
    stop = 22 if low_bins_only else 400
    core = power[:, 7:stop]
    present = (core > 10**(-57/10)) & (core > 9*(power[:, 4:stop-3]+power[:, 10:stop+3]))
    run, longest = np.zeros(core.shape[1], int), 0
    for row in present:
        run = (run+1)*row
        longest = max(longest, int(run.max()))
    return longest*20


def assess(ep, start, end):
    if not 0 <= start < end < 1320 or not .6 <= end-start <= 10.5:
        raise ValueError("invalid review window")
    raw = np.frombuffer(decode(ep, start, end), "<i2")
    stereo = raw[:len(raw)//640 * 640].reshape(-1, 2).astype("f4")/32768
    mid = stereo.mean(axis=1)
    side = (stereo[:, 0]-stereo[:, 1])/2
    m, s = (_decibels(x.reshape(-1, FRAME)) for x in (mid, side))
    values = dict(mid_db=_decibels(mid), side_db=_decibels(side), separation=_decibels(mid)-_decibels(side),
                  side95=np.percentile(s,95), floor=np.percentile(m,10),
                  onset=m[:3].min(), offset=m[-3:].min(), peak=20*np.log10(max(1e-8,abs(mid).max())))
    results = {k: round(float(v), 1) for k, v in values.items()}
    results.update(low_tone_ms=_persistence(mid, True), side_tone_ms=_persistence(side, False))
    return results


def screen():
    path = WORK / "window_stats.json"
    stats = read_json(path) if path.exists() else {}
    for ep, start, end in read_json(WORK / "windows.json"):
        uid = f"{ep:02d}_{round(start*1000):07d}_{round(end*1000):07d}"
        if uid not in stats:
            stats[uid] = assess(ep, start, end)
            write_json(path, stats)
    print("Audited:", len(stats))


def analyze():
    for ep in EPS:
        rows = scan_audio(ep)
        write_json(WORK/f"acoustic_{ep:02d}.json", rows)
        good = [r for r in rows if not r["reason"]]
        print(ep, len(rows), len(good), round(sum(r["end"]-r["start"] for r in good),2), flush=True)


def transcribe():
    """Offline ASR on short, already screened windows; no microphone or audio exports."""
    from transformers import WhisperProcessor, WhisperForConditionalGeneration
    import torch
    if __package__:
        from .speech_input import _snapshot
    else:
        from speech_input import _snapshot
    snapshot = _snapshot()
    if not snapshot:
        raise ValueError("local small model unavailable")
    processor = WhisperProcessor.from_pretrained(str(snapshot), local_files_only=True)
    model = WhisperForConditionalGeneration.from_pretrained(
        str(snapshot), local_files_only=True, use_safetensors=True).eval()
    path = WORK / "asr_review.json"
    results = read_json(path) if path.exists() else {}
    for ep, start, end in read_json(WORK / "windows.json"):
        if ep not in EPS or not (0 <= start < end < 1320 and .6 <= end-start <= 10.5):
            raise ValueError("invalid screening window")
        uid = f"{ep:02d}_{round(start*1000):07d}_{round(end*1000):07d}"
        if uid in results:
            continue
        pcm = decode(ep, start, end, channels=1)
        signal = np.frombuffer(pcm, dtype="<i2").astype("f4")/32768
        inputs = processor(signal, sampling_rate=RATE, return_tensors="pt", return_attention_mask=True)
        with torch.inference_mode():
            tokens = model.generate(inputs.input_features, attention_mask=inputs.attention_mask,
                                    language="ja", task="transcribe", max_new_tokens=84, do_sample=False)
        text = processor.batch_decode(tokens, skip_special_tokens=True)[0].strip()
        results[uid] = dict(ep=ep, start=start, end=end, transcript_draft=text, proofread=False)
        write_json(path, results)
        print("Local drafts:", len(results), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--draft", action="store_true")
    mode.add_argument("--screen", action="store_true")
    args = parser.parse_args()
    WORK.mkdir(parents=True, exist_ok=True)
    if args.draft:
        transcribe()
    elif args.screen:
        screen()
    else:
        analyze()
