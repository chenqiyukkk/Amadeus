"""One approved MiniMax reply segment in, mono PCM16LE out. No disk or playback."""

import asyncio
import binascii
import json
import re

import aiohttp

if __package__:
    from .streaming import unique_fields
else:
    from streaming import unique_fields


ENDPOINT = "https://api.minimax.cn/v1/t2a_v2"
MODEL = "speech-2.8-turbo"
VOICE_ID = "Chinese (Mandarin)_Gentle_Senior"
SAMPLE_RATE = 24000
MAX_CHARS = 480
MAX_SECONDS = 150
_MAX_PCM = SAMPLE_RATE * 2 * MAX_SECONDS
_MAX_BODY = 2 * _MAX_PCM + 65536  # hex and JSON metadata
_ERRORS = {1001: "timeout", 1002: "rate_limit", 1004: "authentication", 1008: "quota",
           1039: "rate_limit", 1041: "rate_limit", 1042: "invalid_text"}


class SpeechError(RuntimeError):
    """Only stable codes may cross the private service boundary."""

    def __init__(self, code):
        self.code = code
        super().__init__(code)


def _decode(raw):
    payload = json.loads(raw, object_pairs_hook=unique_fields)
    status = payload["base_resp"]["status_code"]
    if type(status) is not int:
        raise SpeechError("invalid_audio")
    if status:
        raise SpeechError(_ERRORS.get(status, "rejected"))
    data, info = payload["data"], payload["extra_info"]
    if (data["status"] != 2 or info["audio_format"] != "pcm"
            or info["audio_sample_rate"] != SAMPLE_RATE or info["audio_channel"] != 1):
        raise SpeechError("invalid_audio")
    encoded = data["audio"]
    if type(encoded) is not str or not 0 < len(encoded) <= _MAX_PCM * 2 or len(encoded) % 4:
        raise SpeechError("invalid_audio")
    pcm = binascii.unhexlify(encoded)
    if (info.get("audio_size", len(pcm)) != len(pcm)
            or pcm.startswith((b"RIFF", b"ID3", b"fLaC", b"OggS")) or not any(pcm)):
        raise SpeechError("invalid_audio")
    return pcm


async def _request(text, key):
    body = {
        "model": MODEL, "text": text, "stream": False, "output_format": "hex",
        "voice_setting": {"voice_id": VOICE_ID},
        "audio_setting": {"format": "pcm", "sample_rate": SAMPLE_RATE, "channel": 1},
    }
    headers = {"Authorization": "Bearer " + key, "Accept-Encoding": "identity"}
    # One destination and one attempt. Never follow URLs in a response or retry
    # a chargeable request after a disconnect.
    async with aiohttp.ClientSession(trust_env=False, auto_decompress=False) as client:
        async with client.post(ENDPOINT, json=body, headers=headers, allow_redirects=False) as response:
            if response.status != 200:
                code = {401: "authentication", 403: "authentication", 402: "quota",
                        408: "timeout", 429: "rate_limit"}.get(response.status)
                raise SpeechError(code or ("unavailable" if response.status >= 500 else "rejected"))
            if response.headers.get("Content-Encoding", "identity") != "identity":
                raise SpeechError("invalid_audio")
            raw = bytearray()
            async for chunk in response.content.iter_chunked(65536):
                if len(raw) + len(chunk) > _MAX_BODY:
                    raise SpeechError("invalid_audio")
                raw.extend(chunk)
    return _decode(raw)


async def synthesize(text: str, *, key: str) -> bytes:
    """Caller owns consent, provider selection and budget. Cancel the task to stop."""
    if type(key) is not str or not re.fullmatch(r"[!-~]{1,1024}", key):
        raise SpeechError("authentication")
    if (type(text) is not str or not 0 < len(text) <= MAX_CHARS or not text.strip()
            or any(c in "<>" or not c.isprintable() and c != "\u3000" for c in text)
            or len(key) >= 8 and key in text):
        raise SpeechError("invalid_text")
    try:
        # A short first segment gets 8s, a full-length utterance at most 20s.
        async with asyncio.timeout(8 + len(text) / 40):
            return await _request(text, key)
    except TimeoutError:
        code = "timeout"
    except (aiohttp.ClientError, OSError):
        code = "unavailable"
    except (ValueError, TypeError, KeyError, AttributeError, RecursionError):
        code = "invalid_audio"
    # Discard the original exception, which can carry headers or provider text.
    raise SpeechError(code)
