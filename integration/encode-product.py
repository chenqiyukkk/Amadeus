"""Encode the isolated product run. Preserve capture time, never interpolate."""
import csv
import hashlib
import json
from pathlib import Path
import re
import stat
import subprocess
import tempfile


def require(ok, message):
    if not ok:
        raise ValueError(message)


def checked(path):
    require(not (getattr(path.lstat(), "st_file_attributes", 0)
                 & stat.FILE_ATTRIBUTE_REPARSE_POINT) and not path.is_symlink(), "Redirected input")
    return path


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main():
    root = checked(Path(__file__).resolve().parent / "test-output")
    run = checked(root / "native-experience.txt")
    entry = checked(root / "product-entry.txt")
    text = run.read_text("utf-8-sig")
    require(text.strip().endswith("PASS isolated native experience") and
            re.search(r"--record-experience pid=\d+ exit=0\b", entry.read_text("utf-8-sig")),
            "Unsuccessful recording")
    ids = set(re.findall(r"Product film directory=(product-film-[0-9a-f]{32}) ", text))
    require(len(ids) == 1, "Missing or ambiguous run")
    images = checked(root / ids.pop())
    timing = checked(images / "timing.csv")
    with timing.open(encoding="utf-8-sig", newline="") as f:
        rows = [r for r in csv.DictReader(f) if int(r["start_ms"]) < 10000]
    stamps = [int(r["start_ms"]) for r in rows] + [10000]
    gaps = [b-a for a, b in zip(stamps, stamps[1:])]
    require(stamps[0] == 0 and min(gaps) > 0 and max(gaps) <= 500, "Invalid sampling")
    require({int(r["phase"]) for r in rows} == set(range(10)) and
            all(any(r[key] == "1" for r in rows) for key in ("chat_pending", "speaking", "settings"))
            and "caption=True" in text, "Incomplete sequence")
    # The only filenames the concat demuxer sees are generated from integer times.
    parts = ["ffconcat version 1.0"]
    for row, t, gap in zip(rows, stamps, gaps):
        name = f"frame-{t:06d}.jpg"
        require(name == row["file"] and checked(images / name).is_file(), "Missing capture")
        parts += [f"file '{name}'", "option framerate 1000", f"duration {gap/1000:.3f}"]
    parts += [f"file '{name}'", "option framerate 1000"]
    concat = images / "frames.ffconcat"
    if concat.exists():
        checked(concat)
    concat.write_text("\n".join(parts) + "\n", encoding="ascii")
    tools = Path.home() / "bin"
    output = root / "Amadeus-Desktop-Glass.mp4"
    receipt = root / "product-video.txt"
    for target in (output, receipt):
        if target.exists():
            checked(target)
    with tempfile.TemporaryDirectory(dir=root) as target:
        draft = Path(target) / output.name
        subprocess.run([tools / "ffmpeg.exe", "-hide_banner", "-loglevel", "error", "-nostdin",
                        "-n", "-f", "concat", "-safe", "0", "-i", concat, "-fps_mode", "vfr",
                        "-c:v", "libx264", "-pix_fmt", "yuv420p", "-threads", "4", "-preset", "fast",
                        "-crf", "16", "-bf", "0", "-video_track_timescale", "1000",
                        "-movflags", "+faststart", "-an", "-map_metadata", "-1", draft], check=True)
        probe = json.loads(subprocess.check_output([tools / "ffprobe.exe", "-v", "error",
            "-show_entries", "stream=codec_type,width,height,duration,time_base:frame=pts",
            "-of", "json", draft]))
        stream, = probe["streams"]
        require(stream["codec_type"] == "video" and stream["time_base"] == "1/1000"
                and list(map(lambda f: f["pts"], probe["frames"])) == stamps,
                "Encoded timestamps or tracks differ from the recording")
        require(abs(float(stream["duration"])-10) < 0.005, "Incorrect duration")
        draft.replace(output)
    message = "\n".join([
        "PASS isolated native controls + WebView2; no desktop capture or audio",
        f"folder={images.name} samples={len(rows)} maxGapMs={max(gaps)} endHoldMs={gaps[-1]}",
        f"{stream['width']}x{stream['height']} duration={stream['duration']} VFR",
        "All source PTS matched timing.csv. Final repeated frame marks the 10000 ms end.",
        *[f"{path.name} SHA256={digest(path)}" for path in (entry, run, timing, output)]
    ])
    receipt.write_text(message + "\n", encoding="utf-8")
    print(message)


if __name__ == "__main__":
    main()
