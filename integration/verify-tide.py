"""Offline receipt for the two 00:23–00:25 runs. No process, Shell or network calls."""
from pathlib import Path
import hashlib
import re
import struct

root = Path(__file__).resolve().parents[1]
out = root / "integration/test-output"
film = out / "tide-v3"
live = out / "native-20261227-002508"


def check(ok, title):
    if not ok:
        raise RuntimeError(title)
    print("PASS", title)


def read(path):
    return path.read_text(encoding="utf-8-sig")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def size(path):
    with path.open("rb") as stream:
        header = stream.read(24)
    return header[:8] == b"\x89PNG\r\n\x1a\n" and struct.unpack(">II", header[16:]) == (3200, 2000)


def main():
    ui = read(film / "native-experience.txt")
    shell = read(live / "native-desktop.txt")
    witness = read(live / "native-witness.txt")
    entry = read(live / "native-entry.txt")
    launch = read(film / "product-entry.txt")
    launcher = read(film / "verified-integrated-root.txt")
    installed = read(film / "installed.txt")
    exe = digest(root / "Amadeus.exe")
    host = digest(root / "desktop/bin/Amadeus.Desktop.exe")
    actions = digest(root / "desktop/bin/Amadeus.Actions.dll")
    check(all(exe in s for s in (launch, entry, installed, launcher)) and
          "Amadeus.exe --verify-native" in entry and "--verify-native exit=0" in entry and
          "after --check exit=0" in entry and re.search(r"--record-experience pid=\d+ exit=0", launch),
          "same root executable for film and temporary native mount")
    check(read(root / "desktop/bin/Amadeus.build") == host + "\n" + actions and
          all(host in s and actions in s for s in (ui, shell, entry, launcher, installed)) and
          "PASS production binary matches isolated launcher rebuild" in launcher and
          "PASS 22 isolated Windows recovery cases" in launcher,
          "installed x64 GUI, host, Actions and independent rebuild receipt")
    check(all(digest(root / p) == h for h, p in
              (s.split("  ", 1) for s in read(film / "source.sha256").splitlines())),
          "recorded project inputs still match")
    actor = digest(root / "desktop/actor-baked.js")
    check(actor == digest(root / "avatar/kurisu2d/perf-lab/dist/baked/bundle.js") and
          actor == "4F18371A30030AD0511A4FDAE7C0B681573520A6D8A43B9BFF4C72C4363F0A28" and
          digest(root / "avatar/kurisu2d/bundle.js") ==
          "281DEDA7741D929C926DB58B8FFD2A857C2AA9C2370415299BBC63C592821E4C",
          "approved hand atlas and unchanged original bundle")
    for log in (ui, shell):
        check("served avatar/kurisu2d/bundle.js bytes=10504166 sha256=" + actor in log and
              "actor pack=baked snapshot=" + actor in log and "ui=desktop-glass orbit=v3" in log and
              "desktop motion=orbit-v3/Tide" in log and "glass source=local-canvases" in log and
              "glass fallback=" not in log and " FAIL " not in log and
              all("asset=greeting." + lang + ".wav 48000 Hz matches audition-level PCM, no audio device" in log
                  for lang in ("ja-JP", "zh-CN")), "served artwork, controls, local texture and silent bilingual PCM")
    pid = re.search(r"process=(\d+) manager=", shell)[1]
    ticks, same, owned = map(int, re.search(r"count=(\d+) same=(\d+) hostForeground=(\d+)", witness).groups())
    check(ticks == same and ticks > 10 and owned == 0 and
          set(re.findall(r"projectPid=(\d+)", witness)) == {pid} and
          shell.count("sameAsEntry=True owned=False manager=False managerActivations=0") == 9 and
          "order=Progman[DefView>layer>WorkerW]" in shell and "defViewListHits=9/9" in shell and
          "Live project host verified" in witness and "alpha255=True" in witness and
          "PASS same-screen reacquire" in shell and "owned service exit clean=True" in shell and
          "PASS same shell hierarchy, tray and foreground" in shell and
          "PASS background slot vacant after exit" in shell, "independent focus witness, Explorer child and release")
    check(all(size(live / name) for name in ("native-attached.png", "native-attached-subtitles.png")),
          "3200x2000 app-only captures from attached WebView")
    check(all(v in ui for v in (
        "PASS Tide Shell stock icons clear actor, Dock and reserved chat count=14",
        "PASS reduced motion option does not grant icon permissions",
        "PASS disable controls while already hidden keeps the draft",
        "PASS A to failed B to verified A keeps the same private draft and history",
        "PASS glass sampled from the restored screen before rebuilding controls",
        "PASS fault disposed owned layer and renderer exactly once",
        "PASS isolated native experience")) and
        "RESULT cases=41 failed=0" in read(film / "lease-recovery.txt") and
        "legacy_foreign_down_prompt_gap=0/192" in read(film / "legacy-focus-fixed.txt"),
        "isolated click, motion, recovery, visual state and failure cases")
    video = read(film / "product-video.txt")
    check(all(digest(film / name) in video for name in (
        "product-entry.txt", "native-experience.txt", "timing.csv", "Amadeus-Tide-Glass.mp4")) and
        "All source PTS matched" in video and "speed=1x desktopCatalog=false" in ui,
        "ten-second variable-frame-rate film and timing provenance")
    print("Excluded: visible desktop interaction, personal shortcuts, speakers, GPU, dual display, unattended startup.")


if __name__ == "__main__":
    main()
