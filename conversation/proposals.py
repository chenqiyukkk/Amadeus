"""Allowlisted suggestions only. The desktop owns confirmation and all effects."""

import secrets
from collections.abc import Callable
from dataclasses import dataclass
from threading import Lock
from time import monotonic
from typing import Literal, TypedDict, get_args


Kind = Literal["none", "help", "settings.preview"]
Page = Literal["none", "sound", "display"]
TTL_SECONDS = 60
MAX_PENDING = 128


class Intent(TypedDict):
    kind: Kind
    page: Page


class Proposal(TypedDict):
    id: str
    intent: Intent
    requires_confirmation: Literal[True]
    ttl_seconds: int


def empty_intent() -> Intent:
    return {"kind": "none", "page": "none"}


def intent_schema() -> dict:
    """Nested property for Structured Outputs. Validate pairings locally too."""
    return {
        "type": "object",
        "properties": {
            "kind": {"type": "string", "enum": list(get_args(Kind))},
            "page": {"type": "string", "enum": list(get_args(Page))},
        },
        "required": ["kind", "page"],
        "additionalProperties": False,
    }


def parse_intent(value: object) -> Intent:
    if type(value) is not dict or value.keys() != {"kind", "page"}:
        raise ValueError("invalid intent")
    kind, page = value["kind"], value["page"]
    if type(kind) is not str or type(page) is not str:
        raise ValueError("invalid intent")
    if kind in ("none", "help") and page == "none":
        return {"kind": kind, "page": "none"}
    if kind == "settings.preview" and page in ("sound", "display"):
        return {"kind": "settings.preview", "page": page}
    raise ValueError("invalid intent")


def mock_intent(text: str) -> Intent:
    match text.strip():
        case "请显示桌面助手帮助" | "デスクトップのヘルプを表示して":
            return {"kind": "help", "page": "none"}
        case "请预览声音设置" | "サウンド設定をプレビューして":
            return {"kind": "settings.preview", "page": "sound"}
        case "请预览显示设置" | "ディスプレイ設定をプレビューして":
            return {"kind": "settings.preview", "page": "display"}
        case _:
            return empty_intent()


def host_request(intent: Intent) -> dict[str, str]:
    """Translate to the flat Protocol.cs data shape, never call the host."""
    valid = parse_intent(intent)
    if valid["kind"] == "help":
        return {"action": "help"}
    if valid["kind"] == "settings.preview":
        return {"action": "settings.preview", "page": valid["page"]}
    raise ValueError("no proposal")


@dataclass(frozen=True, slots=True)
class _Pending:
    id: str
    kind: Kind
    page: Page
    deadline: float


def _check_session(session: str) -> None:
    if type(session) is not str or not session.strip() or len(session) > 128 or "\0" in session:
        raise ValueError("invalid session")
    session.encode("utf-8")


class ProposalBook:
    """One pending suggestion per session, for this service instance only."""

    def __init__(self, *, clock: Callable[[], float] = monotonic):
        self._clock = clock
        self._lock = Lock()
        self._pending: dict[str, _Pending] = {}

    def issue(self, session_id: str, intent: Intent) -> Proposal | None:
        _check_session(session_id)
        valid = parse_intent(intent)
        with self._lock:
            now = self._clock()
            self._pending = {s: p for s, p in self._pending.items()
                             if s != session_id and now < p.deadline}
            if valid["kind"] == "none":
                return None
            if len(self._pending) >= MAX_PENDING:
                raise ValueError("too many pending proposals")
            token = secrets.token_hex(16)
            self._pending[session_id] = _Pending(
                token, valid["kind"], valid["page"], now + TTL_SECONDS
            )
            return {"id": token, "intent": valid, "requires_confirmation": True,
                    "ttl_seconds": TTL_SECONDS}

    def discard(self, session_id: str) -> bool:
        _check_session(session_id)
        with self._lock:
            return self._pending.pop(session_id, None) is not None

    def clear(self) -> None:
        """Invalidate every pending proposal on mode change or shutdown."""
        with self._lock:
            self._pending.clear()

    def consume(self, session_id: str, proposal_id: str) -> Intent:
        """Redeem once for the original data. This grants no execution permission."""
        _check_session(session_id)
        with self._lock:
            pending = self._pending.get(session_id)
            if pending and self._clock() >= pending.deadline:
                del self._pending[session_id]
                pending = None
            if not pending or type(proposal_id) is not str or proposal_id != pending.id:
                raise ValueError("invalid proposal")
            del self._pending[session_id]
            return {"kind": pending.kind, "page": pending.page}
