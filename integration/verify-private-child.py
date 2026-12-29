"""Isolated native host test. No user credential store and no outbound socket."""
from pathlib import Path
import sys
import tempfile
from unittest.mock import patch
import socket
import aiohttp

if __name__ != "__main__" or sys.argv[1:] != ["--port", "0", "--private-ai"]:
    raise SystemExit(2)

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from conversation import private_ai, private_credential
from integration import service


class VolatileStore:
    value = None

    def __init__(self, folder):
        self.folder = folder

    def open_history(self):
        # This instance is never pointed at the signed-in user's AI profile.
        return private_credential.HistoryFiles(self.folder / "chat")

    def read(self):
        return self.value

    def save(self, value):
        self.value = value

    def delete(self):
        self.value = None


def blocked(*args, **kwargs):
    raise AssertionError("Outbound connections and credential access are disabled")


def loopback_only(event, args):
    if event in {"socket.connect", "socket.getaddrinfo"}:
        # Windows' asyncio proactor builds a loopback socket pair at startup.
        host = args[1][0] if event == "socket.connect" else args[0]
        if host not in ("127.0.0.1", "::1"):
            blocked()


sys.addaudithook(loopback_only)
with (tempfile.TemporaryDirectory(prefix="amadeus-fixture-") as scratch,
      patch.object(private_ai, "_storage", return_value=VolatileStore(Path(scratch))),
      patch.object(private_ai, "ProfileCredential", blocked),
      patch.object(aiohttp.ClientSession, "_request", blocked)):
    raise SystemExit(service.main())
