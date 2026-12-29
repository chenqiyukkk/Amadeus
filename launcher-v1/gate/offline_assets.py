"""In-memory path adaptation for the local, private, versioned release only.

The generated modules do not use the working directory, environment variables,
configuration files, directory searches or a fallback copy of the voice assets.
"""
from hashlib import sha256


# SHA-256 of the lowercase absolute Windows project directory (no trailing
# separator). A similarly named project elsewhere is deliberately not trusted.
_PROJECT_PIN = "f043a99fdd6f1355a62dc79f157c7a7885897f75e42fa619e696c82d0ca25a2e"

# Reviewed LF-normalized source bytes. Re-review both the path contract and
# safety checks before accepting a different upstream revision.
_INPUTS = {
    "conversation/gsv_engine.py": (
        "26d7c2a6888a54047b37ebf28fd2402ac9c4e76e998c3d25dbb01eae02c52261",
        b'_DATA = Path(__file__).resolve().parent / "voice_data"',
        "voice_data",
    ),
    "conversation/gsv_cache.py": (
        "a5d4a4c76dd014f8180d05c3a5cc4e9814fc5c82609077b0651f6fee0a04307a",
        b'ROOT = Path(__file__).absolute().parent / ".voice_cache"',
        ".voice_cache",
    ),
}


def _helper(filename: str, resource: str) -> str:
    return f'''def _release_resource():
    import re, stat
    src = Path(__file__)
    if not src.is_absolute() or len(src.parents) < 4 or ".." in src.parts:
        raise ValueError("unexpected offline release path")
    package, project = src.parents[1], src.parents[3]
    if (src.name != "{filename}" or src.parent.name != "conversation"
            or not re.fullmatch(r"Amadeus-[A-F0-9]{{16}}", package.name)
            or package.parent.name != "launcher-v1"
            or hashlib.sha256(str(project).lower().encode()).hexdigest() != "{_PROJECT_PIN}"):
        raise ValueError("untrusted offline release")
    base = project / "conversation"
    asset = base / "{resource}"
    # Inspect ancestors first. Never resolve through a redirected directory.
    for path in (*reversed(src.parents), src, base, asset):
        try:
            info = path.lstat()
        except FileNotFoundError:
            if path == asset and asset.name == ".voice_cache":
                break  # Keep the original cache-miss path to dynamic speech.
            raise
        if (getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT
                or (not stat.S_ISREG(info.st_mode) or info.st_nlink != 1
                    if path == src else not stat.S_ISDIR(info.st_mode))):
            raise ValueError("unsafe offline resource path")
    return asset


'''


def transform(name: str, data: bytes) -> bytes:
    """Transform only the two exact ZIP names. No filesystem IO or imports of GSV."""
    if name not in _INPUTS:
        return data
    digest, assignment, resource = _INPUTS[name]
    canonical = data.replace(b"\r\n", b"\n")
    if data.count(assignment) != 1 or sha256(canonical).hexdigest() != digest:
        raise ValueError(f"unexpected offline speech source: {name}")
    newline = b"\r\n" if b"\r\n" in data else b"\n"
    guard = _helper(name.split("/")[1], resource).encode("ascii").replace(b"\n", newline)
    replacement = guard + assignment.split(b" = ")[0] + b" = _release_resource()"
    return data.replace(assignment, replacement, 1)
