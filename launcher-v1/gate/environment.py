"""Check the intended installed Windows runtimes, never a bundled interpreter."""
import ctypes
from importlib import metadata, util
import os
from pathlib import Path
import re
import sqlite3
import sys
import winreg

from managed import SDK, checked, require, sha


def webview(root):
    path = checked(root / "desktop/bin/WebView2Loader.dll")
    with path.open("rb") as dll:
        require(sha(dll.read()) == SDK[path.name], "unexpected loader")
        loader = ctypes.WinDLL(str(path), winmode=0x800)
        get = loader.GetAvailableCoreWebView2BrowserVersionString
        get.argtypes = [ctypes.c_void_p, ctypes.POINTER(ctypes.c_void_p)]
        get.restype = ctypes.c_long
        ptr = ctypes.c_void_p()
        try:
            require(get(None, ctypes.byref(ptr)) == 0 and ptr.value, "runtime missing")
            version = ctypes.wstring_at(ptr.value)
            require(re.fullmatch(r"\d+(\.\d+){3}", version), "unsupported runtime")
            return version
        finally:
            if ptr.value:
                ctypes.WinDLL("ole32.dll", winmode=0x800).CoTaskMemFree(ptr)


def framework():
    require(sys.platform == "win32" and sys.getwindowsversion().major >= 10 and
            ctypes.sizeof(ctypes.c_void_p) == 8, "Windows x64 required")
    with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE,
                       r"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full") as key:
        version = winreg.QueryValueEx(key, "Release")[0]
    require(version >= 528040, "needs Framework 4.8")
    return str(version)


def chat():
    # Match the native service's resolution on a new release with no .venv.
    homes = [Path(os.environ["LOCALAPPDATA"]) / "Programs/Python", Path(os.environ["ProgramFiles"])]
    paths = [home / ("Python3" + str(minor)) for home in homes for minor in range(15, 10, -1)]
    for raw in os.environ.get("PATH", "").split(";"):
        value = raw.strip().strip('"')
        if (re.match(r"^[A-Za-z]:\\", value) and ".." not in value and "python" in value.lower()
                and "windowsapps" not in value.lower()):
            paths.append(Path(value))
    chosen = next((p / "python.exe" for p in paths if (p / "python.exe").is_file()), None)
    require(chosen and checked(chosen).samefile(sys.executable) and sys.version_info >= (3, 11),
            "use the same Python 3.11+ as the native service")
    import aiohttp
    from aiohttp import web
    version = metadata.version("aiohttp")
    require(version == aiohttp.__version__ and re.fullmatch(r"3\.\d+\.\d+", version)
            and tuple(map(int, version.split("."))) >= (3, 13, 3)
            and callable(web.Application), "aiohttp dependency")
    return f"Python {sys.version.split()[0]} / aiohttp {version} / SQLite {sqlite3.sqlite_version}"


def optional_asr():
    # Never import any model runtime or inspect microphone contents.
    names = "config.json generation_config.json model.safetensors preprocessor_config.json tokenizer.json " \
            "tokenizer_config.json vocab.json merges.txt"
    base = Path.home() / ".cache/huggingface/hub/models--openai--whisper-small/snapshots"
    require(all(util.find_spec(n) for n in ("numpy", "torch", "transformers", "safetensors"))
            and any(all((p / f).is_file() for f in names.split()) for p in base.iterdir()),
            "manual recognition unavailable")
    return "Whisper-small 文件与依赖可见，未加载模型"


def inspect_environment(root):
    errors, rows = [], []
    for role, probe, required in (("系统与 .NET Framework", framework, True),
                                  ("WebView2 Evergreen", lambda: webview(root), True),
                                  ("本机对话解释器", chat, True),
                                  ("可选手动语音输入", optional_asr, False)):
        row = {"role": role, "required": required, "ok": False}
        try:
            row.update(version=probe(), ok=True)
        except Exception:
            if required:
                errors.append(role + " 不可用或未能验证")
        rows.append(row)
    return {"ok": not errors, "errors": errors, "resources": rows}
