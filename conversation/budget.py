"""Text and speech estimates in billionths of USD. Desktop adds a durable ledger."""

import json
import re
import time
from decimal import Decimal, InvalidOperation, ROUND_DOWN
from threading import Lock
from typing import NamedTuple

if __package__:
    from .private_credential import BudgetBusy
else:
    from private_credential import BudgetBusy


WINDOWS = {"cumulative": 0, "24h": 86400, "30d": 30 * 86400}


class BudgetExceeded(Exception):
    """The local estimate does not allow another request."""


class BudgetUnavailable(BudgetExceeded):
    """A non-sensitive code suitable for a host status, never an OS exception."""


class _Price(NamedTuple):
    input: int
    cached_input: int
    cache_write: int
    output: int


# https://developers.openai.com/api/docs/pricing
# Per token. Reserve at Luna's higher (12h) write rate.
_PRICES = {
    "gpt-6-luna": _Price(100, 10, 250, 500),
    "gpt-5.6-luna": _Price(200, 20, 500, 1200),
}
MODELS = tuple(_PRICES)
_LONG = {
    "gpt-6-luna": _Price(200, 20, 500, 750),
    "gpt-5.6-luna": _Price(400, 40, 1000, 1800),
}
_UNIT = 1_000_000_000


def model_price(input_usd_m, output_usd_m, *, local=False):
    """Convert user-entered USD per million to integral 10^-9 USD per token."""
    if local and input_usd_m == output_usd_m == "0":
        return _Price(0, 0, 0, 0)
    values = []
    for raw in (input_usd_m, output_usd_m):
        if type(raw) is not str or not re.fullmatch(r"(?:0|[1-9]\d{0,4})(?:\.\d{1,3})?", raw, re.ASCII):
            raise ValueError("invalid price")
        value = int(Decimal(raw) * 1000)
        if not value:
            raise ValueError("nonzero price required")
        values.append(value)
    # No guessed cache discount for third-party models.
    return _Price(values[0], values[0], values[0], values[1])


def _usd(value):
    return f"{value // _UNIT}.{value % _UNIT:09d}"


def _limit(value):
    try:
        amount = Decimal(str(value))
        if amount.is_finite() and amount > 0:
            # Never round a user's spending limit upward.
            units = int(amount.quantize(Decimal("0.000000001"), rounding=ROUND_DOWN) * _UNIT)
            if units:
                return units
    except InvalidOperation:
        pass
    raise ValueError("budget_usd must be finite and at least 0.000000001 USD")


class Budget:
    def __init__(self, model="gpt-6-luna", max_output_tokens=256, budget_usd="0.02", *, rate=None):
        if (rate is None and model not in MODELS) or (rate is not None and type(rate) is not _Price):
            raise ValueError("unsupported model")
        if type(max_output_tokens) is not int or not 96 <= max_output_tokens <= (8192 if rate else 512):
            raise ValueError("invalid output token limit")
        self._model = model
        self._rate = rate
        self._tokens = max_output_tokens
        self._limit = _limit(budget_usd)
        self._lock = Lock()
        self._pending = {}
        self._spent = self._unconfirmed = 0
        self._underestimated = False
        self._book = None
        self._fault = None
        self._window = "process"
        self._start = self._observed = self._seen = 0
        self._clock = time.time

    def attach(self, storage, *, clock=time.time):
        """Attach once, before the host can enable traffic. No in-memory fallback."""
        with self._lock:
            if self._window != "process" or self._pending or self._spent:
                raise RuntimeError("budget already active")
            self._clock = clock
            self._window = "cumulative"
            try:
                self._book = storage.open_budget()
                if self._book.current is not None:
                    self._restore(self._book.current)
                now = self._now()
                if self._book.current is None:
                    self._commit(now)
            except BudgetBusy:
                self._fault = "budget_busy"
            except BudgetUnavailable:
                pass
            except Exception:
                self._fault = "budget_storage"

    def close(self):
        with self._lock:
            if self._book is not None:
                self._book.close()
                self._book = None
                self._fault = "budget_closed"

    def _restore(self, raw):
        data = json.loads(raw)
        if (type(data) is not dict or set(data) != {"v","window","start","seen","spent","unknown","overrun"}
                or data["window"] not in WINDOWS or type(data["overrun"]) is not bool
                or any(type(data[k]) is not int for k in ("v","start","seen","spent","unknown"))
                or data["v"] != 1 or not 0 <= data["start"] <= data["seen"] < 253402300800
                or not 0 <= data["unknown"] <= data["spent"]
                or (data["spent"] and not data["start"])
                or json.dumps(data, sort_keys=True, separators=(",", ":")) != raw):
            raise ValueError("invalid budget record")
        self._window, self._start, self._seen = data["window"], data["start"], data["seen"]
        self._spent, self._unconfirmed = data["spent"], data["unknown"]
        self._underestimated = data["overrun"]

    def _now(self):
        if self._fault:
            raise BudgetUnavailable(self._fault)
        if self._book is None:
            return 0
        try:
            now = int(self._clock())
            if now < max(self._observed, self._seen, 1) or now >= 253402300800:
                raise ValueError
        except Exception:
            self._fault = "budget_clock"
            raise BudgetUnavailable(self._fault) from None
        self._observed = now
        return now

    def _commit(self, now, *, overrun=False):
        if self._book is None:
            return
        # External dispatch is forbidden until the pessimistic total is on
        # disk. An orphaned hold is already included exactly once on restart.
        reserved = sum(self._pending.values())
        data = {"v":1, "window":self._window, "start":self._start, "seen":now,
                "spent":self._spent+reserved, "unknown":self._unconfirmed+reserved,
                "overrun":self._underestimated}
        try:
            self._book.save(json.dumps(data, sort_keys=True, separators=(",", ":")), overrun=overrun)
        except Exception:
            self._fault = "budget_storage"
            raise BudgetUnavailable(self._fault) from None
        self._seen = now

    def _end(self):
        duration = WINDOWS.get(self._window)
        return self._start + duration if self._start and duration else None

    def _advance(self):
        now = self._now()
        end = self._end()
        if end and now >= end and not self._pending:
            # Never refund an old ticket into the next window. Old work must
            # finish before the next window can begin. No background timer.
            self._start = self._spent = self._unconfirmed = 0
            self._underestimated = False
            self._commit(now)
        return now

    def set_window(self, window):
        """Explicit host choice only. Carry all charges into a new policy."""
        with self._lock:
            if type(window) is not str or window not in WINDOWS or self._window == "process":
                raise ValueError("invalid window")
            if self._pending:
                raise RuntimeError("requests pending")
            now = self._now()
            if self._window != window:
                self._window = window
                self._start = now if self._start else 0
                self._commit(now)

    @property
    def model(self):
        return self._model

    @property
    def max_output_tokens(self):
        return self._tokens

    def reconfigure(self, model, max_output_tokens, budget_usd, *, rate=None):
        """Change future rates only once all prior requests have settled."""
        candidate = Budget(model, max_output_tokens, budget_usd, rate=rate)
        with self._lock:
            if self._pending:
                raise RuntimeError("requests pending")
            self._model = candidate.model
            self._tokens = candidate.max_output_tokens
            self._limit = candidate._limit
            self._rate = candidate._rate

    def _cost(self, inputs, outputs, cached=0, written=0):
        price = self._rate or (_LONG if inputs > 272_000 else _PRICES)[self.model]
        return ((inputs - cached - written) * price.input + cached * price.cached_input
                + written * price.cache_write + outputs * price.output)

    def _reservation(self, body):
        if (body.get("model", self.model) != self.model
                or body.get("max_output_tokens", self._tokens) != self._tokens):
            raise ValueError("request does not match budget settings")
        raw = json.dumps(body, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
        inputs = len(raw) + 256
        return self._cost(inputs, self._tokens, written=inputs)

    def quote(self, body: dict) -> str:
        with self._lock:
            return _usd(self._reservation(body))

    def reserve(self, body: dict) -> object:
        with self._lock:
            return self._reserve(self._reservation(body))

    def reserve_speech(self, characters: int) -> object:
        # MiniMax speech-2.8-turbo: 2 CNY/10k, conservatively two billable
        # characters per code point at an estimated USD 0.15 per CNY.
        if type(characters) is not int or characters <= 0:
            raise ValueError("invalid speech length")
        with self._lock:
            return self._reserve(characters * 60_000)

    def _reserve(self, hold):
        now = self._advance()
        if (self._underestimated or (self._end() and now >= self._end())
                or self._spent + sum(self._pending.values()) + hold > self._limit):
            raise BudgetExceeded("local budget exceeded")
        ticket = object()
        self._pending[ticket] = hold
        if not self._start:
            self._start = now
        try:
            self._commit(now)
        except BudgetUnavailable:
            del self._pending[ticket]
            raise
        return ticket

    def _estimate(self, usage):
        if not isinstance(usage, dict):
            return None
        details = usage.get("input_tokens_details", {})
        if not isinstance(details, dict):
            return None
        inputs, outputs = usage.get("input_tokens"), usage.get("output_tokens")
        cached, written = details.get("cached_tokens", 0), details.get("cache_write_tokens", 0)
        if any(type(n) is not int or n < 0 for n in (inputs, outputs, cached, written)):
            return None
        if cached + written > inputs:
            return None
        # output_tokens already includes reasoning. Never charge it twice.
        return self._cost(inputs, outputs, cached, written)

    def settle(self, ticket, usage: dict | None):
        with self._lock:
            hold = self._pending.pop(ticket, None)
            if hold is None:
                return  # Duplicate or foreign ticket.
            cost = self._estimate(usage)
            if cost is None:
                self._unconfirmed += hold
                cost = hold
            if cost > hold:
                self._underestimated = True
            self._spent += cost
            try:
                self._commit(self._now(), overrun=cost > hold)
            except BudgetUnavailable:
                # The old durable record still counts the full hold. Never
                # mask an in-flight CancelledError or a timeout with an I/O error.
                if cost < hold:
                    self._spent += hold - cost
                    self._unconfirmed += hold
                return self._fault

    def status(self) -> dict:
        with self._lock:
            try:
                if self._book is not None and not self._fault:
                    self._book.check()
                self._advance()
            except BudgetUnavailable:
                pass
            except Exception:
                self._fault = "budget_storage"
            reserved = sum(self._pending.values())
            remaining = 0 if self._fault else max(0, self._limit - self._spent - reserved)
            waiting = bool(self._end() and self._observed >= self._end() and self._pending)
            price = self._rate or _PRICES[self.model]
            return {
                "model": self.model, "max_output_tokens": self._tokens,
                "budget_usd": _usd(self._limit), "spent_usd": _usd(self._spent),
                "reserved_usd": _usd(reserved), "remaining_usd": _usd(remaining),
                "unconfirmed_usd": _usd(self._unconfirmed),
                "stopped": bool(self._fault or self._underestimated or waiting or remaining == 0),
                "underestimated": self._underestimated,
                "persistent": self._window != "process",
                "window": self._window, "window_options": list(WINDOWS) if self._book else [],
                "window_start_unix": self._start or None, "window_end_unix": self._end(),
                "rollover_pending": waiting, "storage_error": self._fault,
                "example_usd": _usd(self._cost(600, 120)),
                "price": {"unit": "USD / 1M tokens", **{
                    k: _usd(v * 1_000_000) for k, v in price._asdict().items()
                }},
                "note": ({"process":"仅本次独立进程。", "cumulative":"本机累计，不自动重置。",
                          "24h":"本机每 24 小时一期，重启不重置。", "30d":"本机每 30 天一期，重启不重置。"}
                         [self._window] + "未确认预扣已计入支出。实际费用和赠额以平台账单为准。"),
            }
