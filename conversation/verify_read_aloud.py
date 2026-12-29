"""Silent local HTTP check. --model also uses the installed, private A model."""
import argparse
import base64
import hashlib
from http.client import HTTPConnection
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import time
from urllib.parse import urlsplit
import wave

HERE = Path(__file__).resolve().parent


def verify(data):
    with wave.open(io.BytesIO(data)) as w:
        assert (w.getframerate(), w.getnchannels(), w.getsampwidth()) == (48000, 1, 2)
        pcm = w.readframes(w.getnframes())
    assert any(pcm) and len(pcm) > 8000
    return pcm


def check(port, model):
    from gsv_cache import PHRASES
    from read_aloud import NAME, segments
    def request(path, body=None):
        conn = HTTPConnection("127.0.0.1", port, timeout=200)
        try:
            raw = None if body is None else json.dumps(body, ensure_ascii=False).encode()
            conn.request("GET" if body is None else "POST", path, raw, {"Content-Type":"application/json"})
            response = conn.getresponse()
            if response.status != 200:
                raise AssertionError((response.status, response.read(100)))
            assert response.getheader("Cache-Control") == "no-store"
            return response.read()
        finally:
            conn.close()

    assert json.loads(request("/health"))["service"] == NAME
    assert b"/v1/audio/speech" in request("/")
    if model:
        started = time.monotonic()
        state = json.loads(request("/v1/audio/warm", {}))["model"]
        assert state in ("loading", "ready"), state
        print("Warm request", state, round(time.monotonic()-started,3), flush=True)
    for language, digest in [
        ("zh-CN", "6f6f18b11bd1abd00d8b7607728de35fe0560553a520c62f5f7d9d8e0805a509"),
        ("ja-JP", "8e35251229f782091936b0eeeba36c9f525c56751dd304717252586dcf09d199"),
    ]:
        t = time.monotonic()
        clip = verify(request("/v1/audio/speech", {"text": PHRASES["greeting"].line(language)}))
        assert hashlib.sha256(clip).hexdigest() == digest
        print("A greeting matches desktop", language, round(time.monotonic()-t,3), flush=True)
    if not model:
        return
    while state=="loading" and time.monotonic()-started < 185:
        time.sleep(.2)
        state = json.loads(request("/health"))["model"]
    assert state=="ready", state
    print("Warm ready in",round(time.monotonic()-started,3),"s",flush=True)
    for lang, phrase in (("zh-CN", "我们先把窗户打开吧。今天的天气很适合一起到外面散散步。"),
                         ("ja-JP", "もう少し、ここで休みましょう。"), ("ja-JP", "東京駅")):
        expected = len(segments(phrase, lang))
        chunks = []
        print("Private model", lang, "parts", expected, flush=True)
        t = time.monotonic()
        conn = HTTPConnection("127.0.0.1", port, timeout=210)
        try:
            conn.request("POST", "/v1/audio/speech",
                         json.dumps({"text":phrase,"language":lang,"stream":True}).encode(),
                         {"Content-Type":"application/json"})
            response = conn.getresponse()
            if response.status!=200:
                raise AssertionError((response.status, response.read(100)))
            for index in range(expected):
                packet = json.loads(response.readline())
                assert packet["type"]=="audio" and packet["index"]==index and packet["language"]==lang
                audio = verify(base64.b64decode(packet["audio"],validate=True))
                chunks.append(audio)
                print("ready", index, round(time.monotonic()-t,3), "s  WAV", len(audio)/96000, "s", flush=True)
            assert json.loads(response.readline())=={"type":"done"}
        finally:
            conn.close()
        t = time.monotonic()
        replay = verify(request("/v1/audio/speech", {"text":phrase, "language":lang}))
        assert replay == b"".join(chunks)
        print("Repeat, identical PCM", round(time.monotonic()-t,3), "s", flush=True)
    assert not json.loads(request("/health"))["busy"]


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--model", action="store_true")
    parser.add_argument("--port",type=int)
    args = parser.parse_args()
    if args.port:
        check(args.port, args.model)
    else:
        env = {k: os.environ[k] for k in ("USERPROFILE","SYSTEMROOT","SYSTEMDRIVE","TEMP","TMP",
                                         "WINDIR","LOCALAPPDATA","PATH") if k in os.environ}
        with subprocess.Popen([sys.executable, "-B", "-u", "-X", "utf8", str(HERE/"read_aloud.py"),
                               "--port", "0", "--idle-exit", "190" if args.model else "10"], env=env, stdout=subprocess.PIPE,
                              creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0)) as child:
            try:
                url = urlsplit(child.stdout.readline().decode().strip())
                assert url.hostname == "127.0.0.1" and url.port
                check(url.port, args.model)
            finally:
                # Allow the local service's own cleanup to retire the voice child.
                if args.model and child.poll() is None:
                    conn = HTTPConnection("127.0.0.1", url.port, timeout=10)
                    try:
                        conn.request("POST","/v1/audio/pause",b"{}",{"Content-Type":"application/json"})
                        assert json.loads(conn.getresponse().read())["model"]=="paused"
                    finally:
                        conn.close()
                        child.terminate()
                try:
                    child.wait(timeout=20)
                except subprocess.TimeoutExpired:
                    child.terminate()
                    raise
