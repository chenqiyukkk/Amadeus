"""Check an extracted release and local chat. No desktop, cloud calls or user profile."""

from __future__ import annotations
from concurrent.futures import ThreadPoolExecutor
import hashlib
import http.client
import json
import os
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
from zipfile import ZipFile


HERE = Path(__file__).resolve().parent
BASE = HERE.parent
ARCHIVE = BASE / "Amadeus-Private-Portable.zip"
results: list[str] = []


def require(ok: bool, condition: str):
    if not ok:
        raise RuntimeError(condition)


def record(text: str):
    results.append(text)
    print(text)


def preflight(root: Path, expected: int):
    process = subprocess.run([root / "Amadeus.exe", "--check"],
                             cwd=HERE, creationflags=subprocess.CREATE_NO_WINDOW, timeout=15)
    require(process.returncode == expected, f"preflight {process.returncode}, expected {expected}")


def verify_chat(root: Path, private: bool):
    # PrivateAI normally opens a per-user credential file. Replace only the
    # in-process storage factory before constructing it. No real approval,
    # account, key, or online provider is accessed.
    child = """
from pathlib import Path
import sys, runpy
sys.path.insert(0, str(Path.cwd()))
if '--private-ai' in sys.argv:
    from conversation import private_ai
    class Empty:
        def read(self):
            return None
        def save(self, value):
            raise AssertionError()
    private_ai._storage = Empty
runpy.run_path('integration/service.py', run_name='__main__')
"""
    command = [sys.executable, "-I", "-B", "-X", "utf8", "-u", "-c", child, "--port", "0"]
    if private:
        command.append("--private-ai")
    environment = {k: v for k, v in os.environ.items()
                   if k.upper() not in {"PYTHONPATH", "PYTHONHOME", "OPENAI_API_KEY"}}
    with subprocess.Popen(command, cwd=root, env=environment, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                          stderr=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW) as service:
        with ThreadPoolExecutor(max_workers=1) as pool:
            try:
                def receive():
                    return json.loads(pool.submit(service.stdout.readline).result(timeout=12))

                hello = receive()
                require(hello["ok"] and hello["memory"] == "off", "service unavailable")
                require(len(hello["token"]) == 64 and 0 < hello["port"] <= 65535, "invalid service response")

                def request(route, payload=None):
                    conn = http.client.HTTPConnection("127.0.0.1", hello["port"], timeout=8)
                    headers = {"X-Amadeus-Session": hello["token"], "Content-Type": "application/json"}
                    try:
                        body = json.dumps(payload).encode() if payload else None
                        conn.request("POST" if body else "GET", route, body=body, headers=headers)
                        reply = conn.getresponse()
                        require(reply.status == 200, f"{route} HTTP {reply.status}")
                        return json.loads(reply.read())
                    finally:
                        conn.close()

                info = request("/health")
                require(info["provider"] == "mock" and info["memory"] == "off", "unexpected mode")
                answer = request("/v1/turn", {"session_id": "synthetic", "text": "你好"})
                require(any("\u4e00" <= c <= "\u9fff" for c in answer["text"]), "no Chinese text")
                if not private:
                    service.stdin.write(b'{"op":"stop"}\n')
                    service.stdin.flush()
                    require(receive()["ok"], "stop failed")
            finally:
                service.stdin.close()
                try:
                    require(service.wait(timeout=8) == 0, "service exit failed")
                except subprocess.TimeoutExpired:
                    service.kill()  # owned test child only
                    raise
    record("PASS authenticated loopback, Chinese reply, memory off, " +
           ("private adapter with empty storage and EOF" if private else "offline service with explicit stop"))


def verify(root: Path):
    with ZipFile(ARCHIVE) as archive:
        names = archive.namelist()
        require(len(names) == len(set(n.casefold() for n in names)) == 44, "unexpected archive entries")
        for name in names:
            target = root / name
            require(target.resolve().is_relative_to(root) and not set(target.parts) &
                    {".cache", "__pycache__", ".local", ".venv", "test-output"}, "unexpected location")
            require(target.suffix.lower() in {".exe", ".dll", ".txt", ".md", ".html", ".py",
                                              ".ps1", ".css", ".js"}, "unexpected file type")
            contents = archive.read(name)
            require(contents == (BASE / "portable" / name).read_bytes(), f"local mismatch {name}")
            target.parent.mkdir(exist_ok=True, parents=True)
            with target.open("xb") as output:
                output.write(contents)
        record(f"PASS {len(names)} extracted files, ZIP SHA256 {hashlib.sha256(ARCHIVE.read_bytes()).hexdigest()}")
    preflight(root, 0)
    verify_chat(root, private=False)
    verify_chat(root, private=True)
    # A portable release never accepts a project-only receipt, even when
    # someone adds a build script or C# file next to the installed binaries.
    binary = root / "desktop" / "bin"
    (root / "desktop" / "Program.cs").write_text("// fixture")
    (root / "desktop" / "build.ps1").write_text("throw 'must never be executed'")
    with (binary / "Amadeus.Desktop.exe").open("ab") as dest:
        dest.write(b"fixture")
    receipt = "\n".join(hashlib.sha256((binary / name).read_bytes()).hexdigest().upper()
                        for name in ("Amadeus.Desktop.exe", "Amadeus.Actions.dll"))
    (binary / "Amadeus.build").write_bytes(receipt.encode("ascii"))
    preflight(root, 5)
    (root / "desktop" / ".cache").mkdir()
    (root / "desktop" / ".cache" / "native-rebuild").touch()
    preflight(root, 4)
    record("PASS preflight in relocated release, modified bin and source rebuild rejected")


if __name__ == "__main__":
    with TemporaryDirectory(prefix="便携 A & B ", dir=HERE) as location:
        base = Path(location).resolve()
        require(base.parent == HERE and base.name.startswith("便携 A & B "), "unexpected fixture")
        verify(base)
    (HERE / "verified-portable.txt").write_text("\n".join(results) + "\n", encoding="utf-8")
