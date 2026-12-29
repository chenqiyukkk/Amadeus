"""The portable implementation of conversation.speech_input. No file or network input."""
import asyncio
from dataclasses import dataclass, field
import hashlib
import os
from pathlib import Path
import stat
import subprocess
import sys

RATE = 16000
ENGINE_SHA256 = '@ENGINE@'
MODEL_SHA256 = '@MODEL@'
BASE = Path(__file__).absolute().parent/'asr'


class SpeechError(Exception):
    """Error codes only. Neither PCM nor draft text is logged."""


@dataclass(frozen=True)
class SpeechDraft:
    language: str
    text: str = field(repr=False)


def manual_ready():
    try:
        for p in (BASE.parent, BASE, BASE/'Recognize.exe', BASE/'whisper.bin'):
            if p.lstat().st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT:
                return False
        for name, digest in (('Recognize.exe', ENGINE_SHA256), ('whisper.bin', MODEL_SHA256)):
            with (BASE/name).open('rb') as f:
                if hashlib.file_digest(f, 'sha256').hexdigest().upper() != digest:
                    return False
        return sys.platform == 'win32'
    except OSError:
        return False


async def transcribe_pcm(pcm: bytes, language='zh') -> SpeechDraft:
    if language not in ('zh', 'ja'):
        raise SpeechError('invalid_language')
    if type(pcm) is not bytes or len(pcm) != 2*5*RATE:
        raise SpeechError('invalid_pcm')
    if not any(abs(v) >= 300 for v in memoryview(pcm).cast('h')):
        raise SpeechError('too_quiet')
    if not manual_ready():
        raise SpeechError('missing_local_components')
    env = {k: os.environ[k] for k in ('SYSTEMROOT','SYSTEMDRIVE','WINDIR','TEMP','TMP') if k in os.environ}
    try:
        child = await asyncio.create_subprocess_exec(
            str(BASE/'Recognize.exe'), language, cwd=BASE, env=env, creationflags=subprocess.CREATE_NO_WINDOW,
            stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
        try:
            async with asyncio.timeout(85):
                raw, _ = await child.communicate(pcm)
        finally:
            if child.returncode is None:
                try:
                    child.kill()
                except ProcessLookupError:
                    pass
                await child.wait()
        if child.returncode:
            raise SpeechError('decode_failed')
        text = raw.decode('utf-8', errors='strict').strip()
    except TimeoutError:
        raise SpeechError('decode_timeout') from None
    except (OSError, UnicodeError):
        raise SpeechError('decode_failed') from None
    if not text or len(text)>2000 or any(not c.isprintable() and c!='　' for c in text):
        raise SpeechError('invalid_draft')
    return SpeechDraft(language, text)
