"""Check both bilingual endpoints and the optional prebuilt local voice cache without playback."""

import argparse
import asyncio
import json
import re
import time

from aiohttp.test_utils import TestClient, TestServer

if __package__:
    from . import server
    from .japanese_tts import synthesize, TTSUnavailable
    from .speech_input import SpeechError, transcribe_pcm
    from .voice_session import VoiceSession
else:
    import server
    from japanese_tts import synthesize, TTSUnavailable
    from speech_input import SpeechError, transcribe_pcm
    from voice_session import VoiceSession


async def check(*, system_voice=False, recognize=False):
    channel = VoiceSession(system_voice=system_voice)
    expected = ("你好，我是牧濑红莉栖。今天又冒出什么新假设了？",
                "こんにちは、牧瀬紅莉栖よ。今日はどんな仮説を思いついたの？")
    ids, results = set(), []
    async with TestClient(TestServer(server.create_app(), host="127.0.0.1")) as host:
        for text, endpoint, language in (
            ("你好", "/v1/turn", "ja-JP"), ("こんにちは", "/v1/chat/stream", "ja-JP"),
            ("こんにちは", "/v1/turn", "zh-CN"), ("你好", "/v1/chat/stream", "zh-CN"),
        ):
            ticket = channel.reserve()
            response = await host.post(endpoint, json={"text": text, "session_id": "offline-check",
                                                        "speech_language": language})
            response.raise_for_status()
            if endpoint == "/v1/turn":
                reply = await response.json()
            else:
                frames = (await response.text()).strip().split("\n\n")
                if not frames[-1].startswith("event: final\n"):
                    raise RuntimeError("incomplete stream")
                records = [json.loads(f.split("data: ", 1)[1]) for f in frames]
                reply = records.pop()
                if (not records or "".join(r["delta"] for r in records) != reply["text"]
                        or any(r["turn_id"] != reply["turn_id"] or not r["preview"] for r in records)):
                    raise RuntimeError("mixed captions")
            pair = (reply["text"], reply["speech_ja"])
            turn = reply["turn_id"]
            if (pair != expected or turn in ids or reply["source"] != "mock"
                    or reply["speech_zh"] != pair[0] or reply["speech_language"] != language
                    or reply["subtitles"] != dict(zh=pair[0], ja=pair[1]) or reply["cache_id"] != "greeting"):
                raise RuntimeError("unexpected paired reply")
            ids.add(turn)
            info = {"endpoint": endpoint, "language": language, "paired": True, "speaker_open": False}
            audio = await channel.prepare(ticket, reply)
            if system_voice:
                if audio is None:
                    raise RuntimeError("local voice missing, run phrase_cache.py --build first")
                total = len(audio.pcm) // 2
                opened = False
                for position in range(audio.sample_rate // 50, total, audio.sample_rate // 50):
                    frame = channel.frame(turn, position)
                    if (not frame or (frame["text"], frame["speech_ja"]) != expected
                            or frame["speech_language"] != language
                            or channel.display_fields(frame)["subtitles"] != reply["subtitles"]
                            or frame["subtitle_position"] != "bottom" or frame["emotion"] != "curious"):
                        raise RuntimeError("playback cursor mismatch")
                    opened |= frame["mouth_open"] > 0
                    if opened and text == "你好":
                        break
                stopped = channel.interrupt(ticket) if text == "你好" else channel.frame(turn, total)
                if (not opened or not stopped or stopped["mouth_open"] or stopped["text"]
                        or stopped["subtitles"] != {"zh": "", "ja": ""}
                        or channel.frame(turn, total + 1) is not None):
                    raise RuntimeError("incomplete stop")
                info.update(voice=audio.voice, sample_rate=audio.sample_rate,
                            pcm_bytes=len(audio.pcm), stop=stopped["event"])
            elif audio is not None:
                raise RuntimeError("silent mode produced audio")
            results.append(info)
    await channel.aclose()
    if recognize:
        # Separate synthetic test signal. No user recordings, submission or files.
        sample = "朝の空は青いですね。"
        audio = await synthesize({"speech_ja": sample})
        if audio.sample_rate != 16000:
            raise RuntimeError("round trip requires 16000 Hz")
        start = time.monotonic()
        draft = await transcribe_pcm(audio.pcm, language="ja")
        normalized = re.sub(r"[、。！？\s,.!?]", "", draft.text)
        if draft.language != "ja" or normalized != sample[:-1]:
            raise RuntimeError("synthetic Japanese draft differed")
        results.append({"draft_language": "ja", "matched_ignoring_punctuation": True,
                        "recognition_seconds": round(time.monotonic() - start, 2),
                        "microphone_open": False, "submitted": False})
    return results


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--system-voice", action="store_true", help="synthesize locally in memory")
    parser.add_argument("--recognize", action="store_true", help="test local Japanese STT on synthetic PCM")
    try:
        print(json.dumps(asyncio.run(check(**vars(parser.parse_args())))))
    except (SpeechError, TTSUnavailable, TimeoutError):
        parser.exit(1, "Local Japanese speech test unavailable or timed out\n")
    except RuntimeError as exc:
        parser.exit(1, str(exc) + "\n")
