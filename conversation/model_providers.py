"""Provider catalog and wire formats. No network calls and no credential storage."""

from dataclasses import dataclass, asdict
import ipaddress
import json
import re
from urllib.parse import urlsplit


@dataclass(frozen=True)
class Preset:
    id: str
    label: str
    protocol: str
    base_url: str = ""
    model: str = ""
    tokens: int = 1024
    input_usd_m: str | None = None
    output_usd_m: str | None = None


# The private native status frame is the single source for the provider picker.
# An empty base_url requires a user-selected HTTPS endpoint. Model names are
# starting points only. Credentials never travel with these catalog entries.
PRESETS = {item.id: item for item in (
    Preset("openai", "OpenAI", "responses", "https://api.openai.com/v1", "gpt-6-luna", 256),
    Preset("deepseek", "DeepSeek", "chat", "https://api.deepseek.com", "deepseek-flash"),
    # MiniMax China bills this model in CNY. Use its listed international
    # USD rates only as editable estimates for the desktop's USD ledger.
    Preset("minimax", "MiniMax", "chat", "https://api.minimax.cn/v1", "MiniMax-M3.1-Flash",
           2048, input_usd_m="0.15", output_usd_m="0.60"),
    Preset("anthropic", "Anthropic Claude", "messages", "https://api.anthropic.com/v1", "claude-haiku-5-5"),
    Preset("gemini", "Google Gemini", "gemini", "https://generativelanguage.googleapis.com/v1beta", "gemini-3.1-flash-lite"),
    Preset("qwen", "通义千问 · 百炼", "chat", "https://dashscope.aliyuncs.com/compatible-mode/v1", "qwen-plus"),
    Preset("kimi", "Kimi", "chat", "https://api.moonshot.cn/v1", "kimi-k3.1-pro", 2048),
    Preset("glm", "智谱 GLM", "chat", "https://open.bigmodel.cn/api/paas/v4", "glm-5.4"),
    Preset("ark", "豆包 · 火山方舟", "chat", "https://ark.cn-beijing.volces.com/api/v3"),
    Preset("local", "本机 · Ollama / LM Studio", "chat", "http://127.0.0.1:11434/v1"),
    Preset("custom", "自定义 · Chat Completions", "chat"),
    Preset("custom_responses", "自定义 · Responses", "responses"),
    Preset("custom_messages", "自定义 · Messages", "messages"),
    Preset("custom_gemini", "自定义 · Gemini", "gemini"),
)}
CATALOG = [{k: v for k, v in asdict(p).items() if v is not None} for p in PRESETS.values()]
TARGET_FIELDS = {"provider", "base_url", "input_usd_m", "output_usd_m"}


def normalize_base(provider, raw):
    if type(provider) is not str or provider not in PRESETS:
        raise ValueError("unknown provider")
    if (type(raw) is not str or not 1 <= len(raw) <= 384 or not raw.isascii()
            or not raw.isprintable() or any(c in raw for c in " \\?#%@")):
        raise ValueError("invalid endpoint")
    parts = urlsplit(raw)
    host = parts.hostname
    if (not host or len(host) > 253 or parts.netloc.endswith(":")
            or parts.username is not None or parts.password is not None
            or parts.port == 0 or not re.fullmatch(r"(?:/[a-zA-Z0-9._~-]+)*/?", parts.path)
            or set(parts.path.split("/")) & {".", ".."}):
        raise ValueError("invalid endpoint")
    if provider == "local":
        if host not in ("127.0.0.1", "localhost", "::1") or parts.scheme not in ("http", "https"):
            raise ValueError("local endpoint must stay on loopback")
        # Never consult a proxy or a hosts-file entry for a local HTTP target.
        if host == "localhost":
            host = "127.0.0.1"
    else:
        if parts.scheme != "https" or host == "localhost" or host.endswith(".localhost"):
            raise ValueError("HTTPS required")
        try:
            address = ipaddress.ip_address(host)
        except ValueError:
            labels = host.split(".")
            if len(labels) < 2 or not labels[-1].isalpha() or not all(
                    re.fullmatch(r"[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?", label) for label in labels):
                raise ValueError("invalid host") from None
        else:
            if address.is_loopback or address.is_unspecified:
                raise ValueError("select local provider")
    host = f"[{host}]" if ":" in host else host
    if parts.port and parts.port != (443 if parts.scheme == "https" else 80):
        host += f":{parts.port}"
    path = parts.path.rstrip("/")
    if path.endswith(("/chat/completions", "/responses", "/messages", ":generateContent")):
        raise ValueError("provide a base URL, not a method")
    base = f"{parts.scheme}://{host}{path}"
    preset = PRESETS[provider]
    if preset.base_url and provider != "local" and base != preset.base_url:
        if not (provider == "qwen" and re.fullmatch(
                r"https://[a-z0-9-]+\.(?:cn-beijing|us-east-1|ap-southeast-1|ap-northeast-1)"
                r"\.maas\.aliyuncs\.com/compatible-mode/v1", base)):
            raise ValueError("use a custom provider for a different host")
    return base


def check_model(provider, model):
    # Gemini inserts the model into a URL path. All other protocols send it as JSON.
    pattern = (r"[a-zA-Z0-9][a-zA-Z0-9._-]{0,159}" if PRESETS[provider].protocol == "gemini"
               else r"[a-zA-Z0-9][a-zA-Z0-9_./:+@-]{0,159}")
    if type(model) is not str or not re.fullmatch(pattern, model):
        raise ValueError("invalid model ID")


def prepare(provider, base, body, *, native_url):
    """Translate one already privacy-filtered request without adding tools or history."""
    protocol = PRESETS[provider].protocol
    model, cap = body["model"], body["max_output_tokens"]
    if protocol == "responses":
        if provider == "openai":
            url = native_url
        else:
            url = base + "/responses"
        return url, body
    schema = body["text"]["format"]["schema"]
    example = {"text":"好啊。", "speech_ja":"いいよ。", "action":"none", "emotion":"neutral",
               "intent":{"kind":"none","page":"none"}}
    if "next_topic" in schema["properties"]:
        example["next_topic"] = ""
    prompt = (body["instructions"] + "仅输出一个符合下例结构的 JSON 对象，不附带代码块或其他文字。"
              + json.dumps(example, ensure_ascii=False, separators=(",", ":"))
              + " action 只能是 " + "/".join(schema["properties"]["action"]["enum"])
              + "，emotion 只能是 " + "/".join(schema["properties"]["emotion"]["enum"]) + "。")
    user = {"role":"user", "content":body["input"]}
    if protocol == "messages":
        return base + "/messages", {"model":model, "system":prompt, "messages":[user], "max_tokens":cap}
    if protocol == "gemini":
        return base + f"/models/{model}:generateContent", {
            "systemInstruction":{"parts":[{"text":prompt}]},
            "contents":[{"role":"user","parts":[{"text":body["input"]}]}],
            "generationConfig":{"maxOutputTokens":cap, "responseMimeType":"application/json"},
        }
    payload = {"model":model, "messages":[{"role":"system","content":prompt}, user]}
    if base == PRESETS["openai"].base_url:
        payload.update(max_completion_tokens=cap, store=False)
    elif provider == "minimax":
        # Includes thinking tokens. M3.1 Flash and M4 cannot disable
        # adaptive thinking and default to the slowest effort level.
        payload["max_completion_tokens"] = cap
        if model in ("MiniMax-M3.1-Flash", "MiniMax-M4", "MiniMax-M4-Highspeed"):
            payload["reasoning_effort"] = "low"
    else:
        payload["max_tokens"] = cap
    if provider in ("deepseek", "glm"):
        payload["thinking"] = {"type":"disabled"}
    elif provider == "qwen":
        payload["enable_thinking"] = False
    elif provider == "kimi" and model.startswith("kimi-k3.1-"):
        payload["reasoning_effort"] = "low"
    return base + "/chat/completions", payload


def auth_headers(provider, key):
    if provider == "local" and key == "":
        return {}
    protocol = PRESETS[provider].protocol
    if protocol == "messages":
        return {"x-api-key": key, "anthropic-version": "2023-06-01"}
    if protocol == "gemini":
        return {"x-goog-api-key": key}
    return {"Authorization": "Bearer " + key}


def usage_of(provider, data):
    """Resolve billable tokens. Missing or malformed usage retains the full hold."""
    kind = PRESETS[provider].protocol
    if kind == "responses":
        return data.get("usage")
    counts = data.get("usageMetadata" if kind == "gemini" else "usage")
    if not isinstance(counts, dict):
        return None
    if kind == "messages":
        inputs = [counts.get("input_tokens"), counts.get("cache_creation_input_tokens", 0),
                  counts.get("cache_read_input_tokens", 0)]
        if not all(type(n) is int and n >= 0 for n in inputs):
            return None
        return {"input_tokens": sum(inputs), "output_tokens": counts.get("output_tokens")}
    if kind == "gemini":
        total, prompt = counts.get("totalTokenCount"), counts.get("promptTokenCount")
        if type(total) is not int or type(prompt) is not int:
            return None
        return {"input_tokens": prompt, "output_tokens": total - prompt}
    return {"input_tokens": counts.get("prompt_tokens"), "output_tokens": counts.get("completion_tokens")}


def output_of(provider, data):
    """Require a completed text response. No tool calls or implicit actions."""
    kind = PRESETS[provider].protocol
    if kind == "messages":
        if data.get("role") != "assistant" or data.get("stop_reason") not in ("end_turn", "stop_sequence"):
            raise ValueError("incomplete message")
        blocks = data["content"]
        if not all(b["type"] in ("text", "thinking", "redacted_thinking") for b in blocks):
            raise ValueError("unexpected message block")
        raw = "".join(b["text"] for b in blocks if b["type"] == "text")
    elif kind == "gemini":
        candidate, = data["candidates"]
        if candidate.get("finishReason") != "STOP" or candidate["content"].get("role") != "model":
            raise ValueError("incomplete candidate")
        parts = candidate["content"]["parts"]
        if any(part.keys() - {"text","thought","thoughtSignature"} for part in parts):
            raise ValueError("unexpected response part")
        raw = "".join(p["text"] for p in parts if not p.get("thought"))
    elif kind == "chat":
        choice, = data["choices"]
        msg = choice["message"]
        if (choice["finish_reason"] != "stop" or msg["role"] != "assistant"
                or msg.get("tool_calls") or msg.get("function_call") or msg.get("refusal")):
            raise ValueError("unexpected completion")
        raw = msg["content"]
    else:
        raise ValueError("invalid protocol")
    raw = raw.strip()
    marker = chr(96) * 3
    if raw.startswith(marker) and raw.endswith(marker):
        first, _, rest = raw.partition("\n")
        if first.strip() in (marker, marker + "json"):
            raw = rest[:-3].strip()
    return raw
