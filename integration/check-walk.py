"""Verify the complete moving torso in every decoded frame, without displaying any video."""
import subprocess
import sys
import json
from pathlib import Path


def main(path,centered=False):
    width, height = 320, 180
    path=str(Path(path).resolve(strict=True))
    probe=json.loads(subprocess.check_output([
        "ffprobe.exe","-v","error","-select_streams","v:0","-show_entries",
        "stream=width,height,nb_frames:packet=pts_time","-of","json",path
    ]))
    stream=probe["streams"][0]
    times=sorted(float(packet["pts_time"]) for packet in probe["packets"])
    uhd=(stream["width"],stream["height"])==(3840,2160)
    expected=int(stream["nb_frames"]) if uhd else 300
    if not times or len(times)!=expected or times[-1]<9.5 or expected<80:
        raise SystemExit("Incomplete walk recording")
    if uhd:
        # Exclude initial and final standby. Inspect actual encoded timestamps,
        # independently of the page's frame counter.
        windows=[("raise_hand",.45,2.34),("collect",3.74,5.45),("wave",8.18,9.82)] if centered else [("walk",.70,6.80)]
        for name,start,stop in windows:
            active=[t for t in times if start<=t<=stop]
            gaps=[(b-a)*1000 for a,b in zip(active,active[1:])]
            if not gaps or max(gaps)>250 or min(gaps)<=0:
                raise SystemExit("UHD video has a capture stall")
            print(f"Active {name} {start:.2f}–{stop:.2f} s: {len(active)} frames, {1000*len(gaps)/sum(gaps):.2f} fps, max gap {max(gaps):.1f} ms")
    # Only the decoded pixel array is reindexed. Never resample or alter the movie.
    data = subprocess.check_output([
        "ffmpeg.exe", "-v", "error", "-nostdin", "-xerror","-threads","3", "-i", path,
        "-an", "-vf", f"scale={width}:{height},settb=1/1000,setpts=N*40", "-fps_mode", "passthrough",
        "-enc_time_base","1:1000","-pix_fmt", "gray", "-f", "rawvideo", "-"
    ])
    step = width * height
    if len(data) != step * expected:
        raise SystemExit("Incomplete pixel array")
    minimum = width
    for start in range(0, len(data), step):
        if centered and uhd:
            # Above the eyes the crown is consistently darker than the
            # blue background (~75). Check both its extent and midpoint.
            row=data[start+width*14:start+width*15]
            hair=[x for x,v in enumerate(row) if v<68]
            if len(hair)<12 or abs(hair[0]+hair[-1]+1-width)>4:
                raise SystemExit(f"Off-center head in frame {start//step}")
        for row in (83, 93, 105, 116, 124):
            line = data[start+width*row:start+width*(row+1)]
            light = sum(c > 145 for c in line)
            # At the waist a side-facing arm occludes part of the coat. The
            # lower hem remains wide even when turning. A missing layer yields 0–5.
            if light < (11 if row==83 else 16):
                raise SystemExit(f"Missing coat in frame {start//step}, row {row} ({light} light pixels)")
            minimum = min(minimum, light)
    print(f"PASS {expected} full-body frames, 5 coat rows each, min={minimum}/320 light pixels")


if __name__ == "__main__":
    main(sys.argv[1], "--centered" in sys.argv[2:])
