"""Responses and Chat Completions SSE. Only provisional captions leave this parser."""

import json
import re


def unique_fields(items):
    data = dict(items)
    if len(items) != len(data):
        raise ValueError("duplicate key")
    return data


def caption_prefix(raw: str, secret: str) -> str:
    # The schema places text first. For any other order, wait for the final.
    start = re.match(r'^\s*\{\s*"text"\s*:\s*"', raw)
    if not start:
        return ""
    match = re.match(r'(?:[^"\\]|\\(?:["\\/bfnrt]|u[0-9a-fA-F]{4}))*', raw[start.end():])
    prefix = json.loads('"' + match.group() + '"')
    if prefix and 0xD800 <= ord(prefix[-1]) <= 0xDBFF:
        prefix = prefix[:-1]
    prefix.encode("utf-8")
    if "\0" in prefix or len(prefix) > 240 or secret in prefix:
        raise ValueError("unsafe partial caption")
    # Avoid displaying a credential split across two provider deltas.
    for n in range(min(len(prefix), len(secret) - 1), 0, -1):
        if prefix.endswith(secret[:n]):
            return prefix[:-n]
    return prefix


async def _events(content):
    size = 0
    lines = []
    async for line in content:
        size += len(line)
        if size > 2_000_000:
            raise ValueError("oversized event stream")
        line = line.rstrip(b"\r\n")
        if line.startswith(b"data:"):
            lines.append(line[5:].lstrip(b" "))
        if line or not lines:
            continue
        yield b"\n".join(lines)
        lines.clear()


async def _caption(raw, shown, secret, emit):
    if len(raw) > 8192:
        raise ValueError("oversized reply")
    prefix = caption_prefix(raw, secret)
    if not prefix.startswith(shown) or "<" in prefix or ">" in prefix:
        raise ValueError("invalid prefix")
    if prefix != shown:
        await emit(prefix[len(shown):])
    return prefix


async def read_stream(content, secret, emit):
    raw = shown = ""
    async for payload in _events(content):
        event = json.loads(payload, object_pairs_hook=unique_fields)
        kind = event["type"]
        if kind == "response.output_text.delta":
            raw += event["delta"]
            shown = await _caption(raw, shown, secret, emit)
        elif kind == "response.completed":
            return event["response"], shown
        elif kind in ("error", "response.failed", "response.incomplete", "response.refusal.delta"):
            raise ValueError("incomplete response")
    raise ValueError("missing final event")


async def read_chat_stream(content, secret, emit):
    """Reassemble one assistant message for the same validation as a normal reply."""
    raw = shown = ""
    stopped = False
    usage = None
    async for payload in _events(content):
        if payload.strip() == b"[DONE]":
            if not stopped:
                raise ValueError("missing stop")
            message = {"role": "assistant", "content": raw}
            return {"choices": [{"message": message, "finish_reason": "stop"}], "usage": usage}, shown
        chunk = json.loads(payload, object_pairs_hook=unique_fields)
        if chunk.get("error"):
            raise ValueError("provider stream error")
        if chunk.get("usage") is not None:
            usage = chunk["usage"]
        # include_usage may send a separate empty-choices frame after stop.
        if chunk["choices"] == [] and stopped and chunk.get("usage") is not None:
            continue
        choice, = chunk["choices"]
        reason = choice.get("finish_reason")
        if stopped or choice.get("index", 0) != 0 or reason not in (None, "stop"):
            raise ValueError("unexpected completion")
        delta = choice["delta"]
        if (delta.get("role", "assistant") != "assistant" or delta.get("tool_calls")
                or delta.get("function_call") or delta.get("refusal")):
            raise ValueError("unexpected delta")
        # MiniMax sends thinking in reasoning_content. Never concatenate it
        # with content, even when both happen to be in the same delta.
        if delta.get("content") is not None:
            raw += delta["content"]
            shown = await _caption(raw, shown, secret, emit)
        stopped = reason == "stop"
    raise ValueError("truncated chat stream")
