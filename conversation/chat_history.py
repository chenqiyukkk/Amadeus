"""Authenticated desktop transcripts, separate from opt-in, cross-thread facts."""
from datetime import datetime, timezone
import json
import re
import secrets

if __package__:
    from .brain import CLOUD_PROVIDERS, CONTEXT_CHARS, CONTEXT_PAIRS, MAX_INPUT, Reply, protected, validate_pair
    from .streaming import unique_fields
else:
    from brain import CLOUD_PROVIDERS, CONTEXT_CHARS, CONTEXT_PAIRS, MAX_INPUT, Reply, protected, validate_pair
    from streaming import unique_fields


MAX_THREADS = 64
MAX_PAIRS = 200
ID = re.compile("[0-9a-f]{32}")
_RECALL = re.compile(
    r"(?:还记得)?(?:我)?(?:刚才|刚刚|上次|之前|上一句|上句)(?:我)?(?:问(?:你)?|说|讲)(?:了|的)?(?:什么|啥)(?:吗)?|"
    r"(?:我(?:们)?|咱们)?(?:刚才|刚刚|上次)?(?:聊|说|讲)到哪(?:儿|里)?(?:了)?|"
    r"(?:我)?上(?:一)?句(?:话)?(?:是|说的是)(?:什么|啥)|さっき(?:私が)?何て言った|どこまで話した")


def local_notice():
    return Reply("这句我只在本机处理，不会放进聊天记录。", "nod", "concerned",
                 speech_ja="この一言はここだけで扱うわ。履歴には残さないからね。",
                 playback_allowed=False, fallback="local_only")


def _summary(ident, turns):
    title = " ".join(turns[0]["user"].split())
    return {"id":ident, "title":title[:32] + ("…" if len(title) > 32 else ""),
            "count":len(turns), "updated_at":turns[-1]["created_at"]}


def _damaged(ident, record):
    try:
        date = datetime.fromtimestamp(record.revision()[0] / 1e9, timezone.utc)
    except Exception:
        date = datetime.fromtimestamp(0, timezone.utc)
    return {"id":ident, "title":"暂时无法读取", "count":0,
            "updated_at":date.isoformat(timespec="microseconds").replace("+00:00", "Z")}


def _take_catalog(record):
    # A clean shutdown may leave an encrypted title cache. Consume it once,
    # before any change, so deletion cannot leave an old title behind.
    try:
        raw = record.read()
        data = json.loads(raw, object_pairs_hook=unique_fields) if raw else {}
        return data if type(data) is dict else {}
    except Exception:
        return {}
    finally:
        record.delete()


def _read(record):
    data = json.loads(record.read(), object_pairs_hook=unique_fields)
    if not isinstance(data, list) or not 1 <= len(data) <= MAX_PAIRS:
        raise ValueError
    for pair in data:
        if (type(pair) is not dict or set(pair) != {"user", "assistant", "japanese", "created_at", "scope", "source"}
                or not all(type(item) is str for item in pair.values())
                or not 0 < len(pair["user"]) <= 2000 or "\0" in pair["user"]
                or pair["source"] not in CLOUD_PROVIDERS | {"mock"}
                or pair["scope"] and (pair["source"] == "mock" or not re.fullmatch("[0-9a-f]{64}", pair["scope"]))
                or not pair["created_at"].endswith("Z") or len(pair["created_at"]) > 32):
            raise ValueError
        datetime.fromisoformat(pair["created_at"])
        pair["user"].encode("utf-8")
        validate_pair(pair["assistant"], pair["japanese"])
    return data


class ChatHistory:
    """One selected transcript per child. Only the active one stays in RAM."""

    def __init__(self, storage):
        self.files = None
        self.thread_id = secrets.token_hex(16)
        self.temporary = True
        self.catalog = {}
        self.revisions = {}
        self.turns = []
        try:
            self.files = storage.open_history()
            cached = _take_catalog(self.files.catalog)
            try:
                selection = self.files.selection.read()
            except Exception:
                # Recover in temporary mode until explicitly choosing a chat.
                selection = "temporary"
            if selection is None:
                selection = self.thread_id
                self.files.selection.save(selection)
            self.temporary = not ID.fullmatch(selection)
            if not self.temporary:
                self.thread_id = selection
            ids = self.files.ids()
            if len(ids) > MAX_THREADS:
                raise ValueError
            for ident in ids:
                record = self.files.thread(ident)
                version = self.revisions[ident] = record.revision()
                entry = cached.get(ident)
                if (ident != self.thread_id and version and type(entry) is list and len(entry) == 2
                        and entry[0] == version and type(entry[1]) is dict and entry[1].get("id") == ident):
                    self.catalog[ident] = entry[1]
                    continue
                try:
                    pairs = _read(record)
                except Exception:
                    self.catalog[ident] = _damaged(ident, record)
                    if ident == self.thread_id:
                        self.temporary = True
                        self.thread_id = secrets.token_hex(16)
                    continue
                self.catalog[ident] = _summary(ident, pairs)
                if ident == self.thread_id and not self.temporary:
                    self.turns = pairs
        except Exception:
            self.close()

    def close(self, *, clean=False):
        if self.files is not None:
            if clean and len(self.catalog) > 1:
                try:
                    cache = {ident:[self.revisions[ident], row] for ident,row in self.catalog.items()
                             if self.revisions.get(ident) and row["count"]}
                    self.files.catalog.save(json.dumps(cache, separators=(",", ":")))
                except Exception:
                    pass  # A cold scan is always sufficient.
            self.files.close()
            self.files = None
        self.temporary = True
        self.catalog.clear()
        self.revisions.clear()
        self.turns = []

    def snapshot(self):
        # The private scope never goes to the desktop, let alone the provider.
        return {"thread_id":self.thread_id, "temporary":self.temporary, "stored":self.files is not None,
                "threads":sorted(self.catalog.values(), key=lambda row:row["updated_at"], reverse=True),
                "turns":[{k:v for k,v in pair.items() if k != "scope"} for pair in self.turns]}

    def _select(self, ident=None, *, temporary=False):
        pairs = []
        if ident:
            record = self.files.thread(ident)
            self.revisions[ident] = record.revision()
            try:
                pairs = _read(record)
            except Exception:
                self.catalog[ident] = _damaged(ident, record)
                return False
        ident = ident or secrets.token_hex(16)
        self.files.selection.save("temporary" if temporary else ident)
        self.thread_id, self.temporary, self.turns = ident, temporary, pairs
        return True

    def command(self, op, ident=None):
        if op == "list":
            return {"ok":True, "chat":self.snapshot()}
        if op in ("select", "delete") and ident not in self.catalog:
            return {"ok":False, "error":"thread_not_found"}
        if op == "new" and len(self.catalog) >= MAX_THREADS:
            return {"ok":False, "error":"history_full"}
        try:
            if op == "clear" and self.temporary:
                self.turns = []
                self.thread_id = secrets.token_hex(16)
            elif op == "temporary" and self.temporary:
                pass
            elif self.files is None:
                return {"ok":False, "error":"history_storage", "chat":self.snapshot()}
            elif op in ("new", "select", "temporary"):
                if not self._select(ident, temporary=op == "temporary"):
                    return {"ok":False, "error":"history_storage", "chat":self.snapshot()}
                if ident:
                    self.catalog[ident] = _summary(ident, self.turns)
            elif op in ("clear", "delete"):
                target = ident or self.thread_id
                if target == self.thread_id:
                    # Never silently direct the next message to some other topic.
                    self._select()
                self.files.thread(target).delete()
                self.catalog.pop(target, None)
                self.revisions.pop(target, None)
            else:
                return {"ok":False, "error":"invalid_request"}
        except Exception:
            self.close()
            return {"ok":False, "error":"history_storage", "chat":self.snapshot()}
        return {"ok":True, "chat":self.snapshot()}

    def context(self, scope):
        if not scope:
            return []
        result, remaining = [], CONTEXT_CHARS
        for pair in reversed(self.turns):
            if pair["scope"] != scope or len(pair["user"]) > MAX_INPUT:
                continue
            if protected(pair["user"]):
                continue
            remaining -= len(pair["user"]) + len(pair["assistant"])
            if remaining < 0:
                break
            result.append({"user":pair["user"], "assistant":pair["assistant"]})
            if len(result) == CONTEXT_PAIRS:
                break
        return result[::-1]

    def local_recall(self, text):
        if not _RECALL.fullmatch(text.rstrip("？。?!！. ")):
            return None
        zh, ja = "这段对话还是空白的。你想从哪儿开始？", "この会話にはまだ前の発言がないわ。何から話す？"
        if self.turns:
            original = " ".join(self.turns[-1]["user"].split())
            if protected(original) or not original.isprintable() or re.search(r"[<>ぁ-ゖァ-ヺｦ-ﾝ]", original):
                zh, ja = "你可以在当前会话里往前翻一条。", "今の会話を一つ前に戻してみて。"
            else:
                quote = original[:100] + ("…" if len(original) > 100 else "")
                zh, ja = f"你刚才说的是「{quote}」。要接着聊吗？", "さっきのあなたの言葉を表示したわ。続きを話す？"
        # Never speak a quote or let this reply become the next quote.
        return Reply(zh, "nod", "curious", speech_ja=ja, playback_allowed=False, fallback="offline_recall")

    def append(self, text, reply, scope):
        if (reply.intent["kind"] != "none" or not reply.playback_allowed
                or reply.fallback not in (None, "disabled", "offline_rule", "offline_only")
                or protected(text)):
            return "skipped"
        if reply.source not in CLOUD_PROVIDERS:
            scope = ""
        entry = {"user":text, "assistant":reply.text, "japanese":reply.speech_ja, "source":reply.source,
                 "created_at":datetime.now(timezone.utc).isoformat(timespec="microseconds").replace("+00:00", "Z"),
                 "scope":scope}
        if self.temporary:
            self.turns = (self.turns + [entry])[-MAX_PAIRS:]
            return "temporary" if self.files else "storage_error"
        if (len(self.turns) >= MAX_PAIRS or
                self.thread_id not in self.catalog and len(self.catalog) >= MAX_THREADS):
            return "full"
        pairs = self.turns + [entry]
        try:
            record = self.files.thread(self.thread_id)
            record.save(json.dumps(pairs, ensure_ascii=True, separators=(",", ":")))
            self.revisions[self.thread_id] = record.revision()
        except Exception:
            self.close()
            self.turns = [entry]
            return "storage_error"
        self.turns = pairs
        self.catalog[self.thread_id] = _summary(self.thread_id, pairs)
        return "saved"
