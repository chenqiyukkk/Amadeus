"""Native-only AI settings. No HTTP control routes or standalone command port."""

import asyncio
import ctypes
import hashlib
import json
import os
from pathlib import Path
import re
import secrets
import stat
import time

from aiohttp import web

if __package__:
    from . import brain, model_providers as providers, server, reply_speech
    from .budget import Budget, MODELS, WINDOWS, BudgetUnavailable, model_price
    from .chat_history import ChatHistory, ID as THREAD_ID
    from .private_credential import ProfileCredential, CredentialError
    from .streaming import unique_fields
else:
    import brain
    import model_providers as providers
    import server
    import reply_speech
    from budget import Budget, MODELS, WINDOWS, BudgetUnavailable, model_price
    from chat_history import ChatHistory, ID as THREAD_ID
    from private_credential import ProfileCredential, CredentialError
    from streaming import unique_fields


PROBE = "连接测试，请简短回复连接正常，不提出任何操作。"
SETTINGS = {"model", "max_output_tokens", "budget_usd"}
EXTENDED = SETTINGS | providers.TARGET_FIELDS
CONFIRMATION = {"approval", "credits_confirmed", "approved"}
DEFAULTS = {"model": MODELS[0], "max_output_tokens": 256, "budget_usd": "0.020000000"}
MAX_FRAME = 8192
MAX_PROFILES = 16
APPROVAL_SECONDS = 120


def _storage():
    # Resolve the signed-in user's actual LocalAppData folder, not a path
    # supplied via the settings payload, a command line or an inherited env.
    if os.name != "nt":
        raise CredentialError()
    folder = ctypes.create_unicode_buffer(260)
    if ctypes.windll.shell32.SHGetFolderPathW(None, 0x001c, None, 0, folder) != 0:
        raise CredentialError()
    return ProfileCredential(Path(folder.value) / "Amadeus" / "AI" / "openai.v1.dpapi")


def _budget_options(settings):
    native = (settings["provider"] == "openai" and settings["model"] in MODELS
              and settings["input_usd_m"] == settings["output_usd_m"] == "")
    rate = None if native else model_price(settings["input_usd_m"], settings["output_usd_m"],
                                           local=settings["provider"] == "local")
    return {**{k: settings[k] for k in SETTINGS}, "rate": rate}


def _settings(data):
    provider = data.get("provider", "openai")
    base = providers.normalize_base(provider, data.get("base_url", providers.PRESETS["openai"].base_url))
    providers.check_model(provider, data["model"])
    limit = data["budget_usd"]
    if type(limit) is not str or not re.fullmatch(r"(?:0|[1-9]\d{0,5})(?:\.\d{1,9})?", limit, re.ASCII):
        raise ValueError
    normalized = {**{k: data[k] for k in SETTINGS}, "provider":provider, "base_url":base,
                  "input_usd_m":data.get("input_usd_m", ""), "output_usd_m":data.get("output_usd_m", "")}
    normalized["budget_usd"] = Budget(**_budget_options(normalized)).status()["budget_usd"]
    return normalized


def _valid_key(key, provider):
    # Shape validation is not proof of provider authentication.
    if type(key) is not str:
        return False
    if provider == "openai":
        return bool(re.fullmatch(r"sk-[A-Za-z0-9_-]{16,1021}", key))
    return (provider == "local" and key == "") or bool(re.fullmatch(r"[!-~]{1,1024}", key))


def create_private_app(token, **kwargs):
    """Replacement for the production branch of the private desktop child."""
    if not all(stat.S_ISFIFO(os.fstat(fd).st_mode) for fd in (0, 1)):
        raise ValueError("private host required")

    @web.middleware
    async def authenticate(request, handler):
        values = request.headers.getall("X-Amadeus-Session", [])
        if len(values) != 1 or not values[0].isascii() or not secrets.compare_digest(values[0], token):
            if request.path == reply_speech.PATH:
                return reply_speech.error("forbidden")
            return server.error("forbidden", 403)
        response = await handler(request)
        if request.path == reply_speech.PATH and response.status >= 400:
            response.headers.setdefault(reply_speech.ERROR_HEADER,
                                        "forbidden" if response.status == 403 else "invalid_request")
        return response

    app = server.create_app(brain.OpenAIBrain(allow_environment=False), **kwargs)
    app.middlewares.insert(0, authenticate)
    controls = PrivateAI(app[server.SERVICE], token)
    app.router.add_post(reply_speech.PATH, controls.speech.fetch)
    app.on_shutdown.insert(0, controls.shutdown)
    return app, controls


def _identity(raw):
    return hashlib.sha256(raw.encode("ascii")).digest() if raw is not None else None


def _profile_id(settings):
    # Stable even before a legacy record's first write. Never derive a public
    # identifier from a credential or from a one-time approval ticket.
    target = [settings[k] for k in ("provider", "base_url", "model")]
    return hashlib.sha256(json.dumps(target).encode("ascii")).hexdigest()[:32]


def _can_speak(settings):
    return settings["provider"] == "minimax" and settings["base_url"] == reply_speech.BASE


def _exposes_key(profiles, draft=None):
    # Guard against pasting a credential into a visible field on any model.
    visible = list(profiles.values())
    if draft is not None:
        visible.append(draft)
    for item in profiles.values():
        key = item["api_key"]
        if len(key) >= 8 and any(key in p["model"] or key in p["base_url"] for p in visible):
            return True
    return False


def _unpack(raw):
    """Validate the entire encrypted collection before exposing any profile."""
    if raw is None:
        return {}, None, _settings(DEFAULTS)
    record = json.loads(raw, object_pairs_hook=unique_fields)
    if type(record) is not dict:
        raise ValueError
    if record.keys() in (SETTINGS | {"api_key"}, EXTENDED | {"api_key"}):
        # Legacy records carried no durable approval. Upgrade only on write.
        settings = _settings(record)
        if record["api_key"] is None:
            return {}, None, settings
        record = {"version": 2, "profile_id": _profile_id(settings), "draft": None,
                  "profiles": [{**settings, "api_key": record["api_key"],
                                "auto_resume": False, "speech_authorized": False}]}
    if (record.keys() != {"version", "profiles", "profile_id", "draft"}
            or type(record["version"]) is not int or record["version"] != 2
            or type(record["profiles"]) is not list or len(record["profiles"]) > MAX_PROFILES):
        raise ValueError
    profiles = {}
    for item in record["profiles"]:
        if (type(item) is not dict or item.keys() != EXTENDED | {"api_key", "auto_resume", "speech_authorized"}
                or type(item["auto_resume"]) is not bool or type(item["speech_authorized"]) is not bool):
            raise ValueError
        settings = _settings(item)
        ident = _profile_id(settings)
        if (ident in profiles or not _valid_key(item["api_key"], settings["provider"])
                or (item["speech_authorized"] and not (item["auto_resume"] and _can_speak(settings)))):
            raise ValueError
        profiles[ident] = {**item, **settings}
    selected, draft = record["profile_id"], record["draft"]
    if selected is None:
        if type(draft) is not dict or draft.keys() != EXTENDED:
            raise ValueError
        settings = _settings(draft)
        if _profile_id(settings) in profiles:
            raise ValueError
    elif type(selected) is str and selected in profiles and draft is None:
        settings = {k: profiles[selected][k] for k in EXTENDED}
    else:
        raise ValueError
    if _exposes_key(profiles, draft):
        raise ValueError
    return profiles, selected, settings


class PrivateAI:
    """One instance per child. Serialize configuration with the memory pipe."""

    def __init__(self, service, token, *, storage=None):
        if (type(token) is not str or not re.fullmatch("[0-9a-f]{64}", token)
                or type(service.brain) is not brain.OpenAIBrain or service.brain.allow_environment
                or service.brain.name != "mock"):
            raise ValueError("offline private adapter required")
        self.service = service
        self.adapter = service.brain
        self.speech = service.reply_speech = reply_speech.ReplySpeech(service)
        self.ticket = token
        self.storage = storage
        self.settings = _settings(DEFAULTS)
        self.profiles = {}
        self.profile_id = None
        self.revision = object()
        self.starting = True
        self.storage_error = False
        self.approval = None
        self.lock = asyncio.Lock()
        self.test_job = None
        self.test_state, self.test_error = "none", None
        self.closed = False
        self.service.on_activity_change = self._activity_changed
        try:
            if self.storage is None:
                self.storage = _storage()
            # Real desktop storage always provides a sibling ledger. The
            # isolated host doubles intentionally have no paths or disk I/O.
            if hasattr(self.storage, "open_budget"):
                self.adapter.budget.attach(self.storage)
            raw = self.storage.read()
            self._remember(raw, *_unpack(raw))
        except Exception:
            self.storage_error = True
        self._apply(self.adapter)

    def _apply(self, adapter):
        adapter.set_target(self.settings["provider"], self.settings["base_url"], **_budget_options(self.settings))

    @property
    def has_key(self):
        # A keyless loopback model also has a usable saved credential.
        return self.profile_id is not None and not self.storage_error

    def _remember(self, raw, profiles, selected, settings):
        # The idle controller retains only public fields and a change detector.
        self.profiles = {
            ident: {"id": ident, **{k: item[k] for k in EXTENDED}, "has_key": bool(item["api_key"]),
                    "auto_resume": item["auto_resume"], "speech_authorized": item["speech_authorized"]}
            for ident, item in profiles.items()
        }
        self.revision = _identity(raw)
        self.profile_id = selected
        self.settings = settings
        self.storage_error = False

    def _read(self):
        # Refuse to use or replace any profile if the collection changed
        # since the last accepted status, even when the current key matches.
        raw = self.storage.read()
        if _identity(raw) != self.revision:
            raise CredentialError()
        return _unpack(raw)[0]

    def _write(self, profiles, selected):
        settings = self.settings if selected is None else {k: profiles[selected][k] for k in EXTENDED}
        if not profiles and settings == _settings(DEFAULTS):
            self.storage.delete()
            raw = None
        else:
            record = {"version": 2, "profiles": list(profiles.values()), "profile_id": selected,
                      "draft": settings if selected is None else None}
            raw = json.dumps(record, separators=(",", ":"))
            self.storage.save(raw)
        self._remember(raw, profiles, selected, settings)
        self._apply(self.adapter)

    def _revoke(self):
        if self.profile_id is not None:
            profiles = self._read()
            if profiles[self.profile_id]["auto_resume"]:
                profiles[self.profile_id].update(auto_resume=False, speech_authorized=False)
                self._write(profiles, self.profile_id)

    def _activate(self, profile):
        if profile and profile["auto_resume"]:
            if self.service.activity != "active":
                return self._reply("paused")
            cost = self.adapter.budget.status()
            if cost["stopped"]:
                return self._reply(cost["storage_error"] or "budget")
            self.service.stop_all()
            self.adapter.configure(True, credits_confirmed=True, credential=profile["api_key"])
            self.speech.authorized = profile["speech_authorized"]
        return self._reply()

    def _activity_changed(self, mode):
        self.starting = False
        self.approval = None
        if mode != "active":
            self._cancel_probe()
            self.adapter.configure(False)

    def _cancel_probe(self):
        job = self.test_job
        if job is not None and not job.done():
            # A task cancelled before its first instruction won't enter _probe.
            self.test_state, self.test_error = "cancelled", None
            job.cancel()
        return job

    async def _disable(self):
        self.approval = None
        self.adapter.configure(False)
        jobs = list(self.service.active.values()) + list(self.speech.jobs)
        self.service.stop_all()
        probe = self._cancel_probe()
        if probe is not None:
            jobs.append(probe)
            self.test_job = None
        if jobs:
            await asyncio.gather(*jobs, return_exceptions=True)
        self.service.stop_all()
        self.adapter.configure(False)

    async def shutdown(self, app=None):
        async with self.lock:
            self.closed = True
            try:
                await self._disable()
            finally:
                if self.service.history is not None:
                    self.service.history.close(clean=True)
                    self.service.history = None
                self.adapter.budget.close()

    def _status(self):
        info = self.service.host_status()
        current = self.profiles[self.profile_id] if self.has_key else {}
        budget = self.adapter.budget
        cost = budget.status()
        _, sample = self.adapter.request(PROBE, [], "zh")
        cost["test_hold_usd"] = budget.quote(sample)
        reason = cost["storage_error"] or ("storage_error" if self.storage_error else
                  "key_unavailable" if not self.has_key else info["reason"])
        possible = (not self.closed and self.has_key and not self.storage_error
                    and self.service.activity == "active" and self.adapter.name == "mock"
                    and not cost["stopped"] and self.test_state != "running")
        if not possible:
            self.approval = None
        elif self.approval is None or self.approval[1] <= time.monotonic():
            self.approval = (secrets.token_hex(16), time.monotonic() + APPROVAL_SECONDS)
        return {
            "version": 1, "providers": providers.CATALOG, **self.settings,
            "profile_id": current.get("id"),
            "profiles": list(self.profiles.values()) if not self.storage_error else [],
            "auto_resume": current.get("auto_resume", False),
            "speech_authorized": current.get("speech_authorized", False),
            "models": list(MODELS) if self.settings["provider"] == "openai" and budget.model in MODELS else [budget.model],
            "enabled": self.adapter.name != "mock", "saved": self.has_key,
            "speech_enabled": self.speech.enabled,
            "has_key": current.get("has_key", False),
            "mode": info["mode"], "activity": info["activity"], "reason": reason,
            "verified": self.adapter.verified, "last_error": info["last_error"],
            "credits_confirmed": info["credits_confirmed"], "budget": cost,
            "test": self.test_state, "test_error": self.test_error,
            "approval": self.approval[0] if self.approval else None,
        }

    def _reply(self, error=None):
        result = {"ok": error is None, "ai": self._status()}
        if error:
            result["error"] = error
        return result

    async def _probe(self, key):
        # A test shares the budget but never arms the live conversation. No
        # history, user text, audio, callbacks, player or tools enter this path.
        test = brain.OpenAIBrain(allow_environment=False)
        self._apply(test)
        test.budget = self.adapter.budget
        test.configure(True, credits_confirmed=True, credential=key)
        try:
            async with asyncio.timeout(self.service.timeout):
                result = await test.reply(PROBE, [])
            fault = test.budget.status()["storage_error"]
            if fault:
                self.test_state, self.test_error = "failed", fault
            elif result.source == self.settings["provider"] and test.verified:
                self.test_state, self.test_error = "passed", None
            else:
                self.test_state, self.test_error = "failed", result.fallback or "provider_error"
        except asyncio.CancelledError:
            self.test_state, self.test_error = "cancelled", None
            raise
        except TimeoutError:
            self.test_state, self.test_error = "failed", "timeout"
        except Exception:
            self.test_state, self.test_error = "failed", "provider_error"
        finally:
            test.configure(False)
            self.test_job = None

    async def _execute(self, op, fields):
        # A just-closed desktop may still be settling its final reservation.
        # Only wait for exclusive ownership on initial restore. Re-read the
        # persisted ledger rather than ever charging against an empty one.
        if op == "ai.resume" and not fields and self.starting and not self.service.chat_started:
            for delay in (.04, .08, .16, .32, .5, .75):
                if self.adapter.budget.status()["storage_error"] != "budget_busy":
                    break
                await asyncio.sleep(delay)
                if not self.starting or self.service.chat_started:
                    break
                ledger = Budget(**_budget_options(self.settings))
                ledger.attach(self.storage)
                self.adapter.budget = ledger
                if not ledger.status()["storage_error"]:
                    # The previous owner may have saved, switched or revoked
                    # its profile just before releasing the writer handle.
                    self.approval = None
                    raw = self.storage.read()
                    self._remember(raw, *_unpack(raw))
                    self._apply(self.adapter)
                    break
        startup = self.starting
        if op != "ai.status":
            self.starting = False
        if self.storage_error and op in ("ai.select", "ai.resume"):
            return self._reply("storage_error")
        if op in ("ai.save", "ai.window", "ai.enable", "ai.test", "ai.delete",
                  "ai.disable", "ai.select", "ai.resume"):
            fault = self.adapter.budget.status()["storage_error"]
            if fault and (op not in ("ai.delete", "ai.disable") or fault == "budget_busy"):
                await self._disable()
                return self._reply(fault)
        if op == "ai.resume" and not fields:
            # Native startup first verifies the offline handshake. Never
            # probe the provider or re-arm a dropped/paused live session.
            if not startup or self.service.chat_started:
                return self._reply()
            return self._activate(self._read().get(self.profile_id))
        if op == "ai.cancel_test" and not fields:
            # A connection failure can disarm an approved model for this run.
            # Dismissing a later probe must not revoke its saved startup grant
            # or interrupt an unrelated conversation that has since started.
            if self.adapter.name != "mock":
                return self._reply("busy")
            probe = self._cancel_probe()
            if probe is not None:
                await asyncio.gather(probe, return_exceptions=True)
                self.test_job = None
            return self._reply()
        if op == "ai.select" and fields.keys() == {"profile_id"}:
            selected = fields["profile_id"]
            if type(selected) is not str or not re.fullmatch("[0-9a-f]{32}", selected):
                return {"ok": False, "error": "invalid_request"}
            if selected not in self.profiles:
                return self._reply("profile_not_found")
            await self._disable()
            self.test_state, self.test_error = "none", None
            profiles = self._read()
            if selected != self.profile_id:
                self._write(profiles, selected)
            return self._activate(profiles[selected])
        if op == "ai.window" and fields.keys() == {"window"}:
            window = fields["window"]
            if (type(window) is not str or window not in WINDOWS
                    or not self.adapter.budget.status()["persistent"]):
                return self._reply("invalid_settings")
            await self._disable()
            self._revoke()
            self.test_state, self.test_error = "none", None
            self.adapter.budget.set_window(window)
            return self._reply()
        if op in ("ai.status", "ai.disable", "ai.delete") and not fields:
            if op != "ai.status":
                await self._disable()
            if op == "ai.disable":
                self._revoke()
            elif op == "ai.delete":
                self.test_state, self.test_error = "none", None
                profiles = self._read()
                if self.profile_id is not None:
                    del profiles[self.profile_id]
                    self._write(profiles, None)
            return self._reply()
        if op == "ai.save" and (fields.keys() - {"api_key"}) in (SETTINGS, EXTENDED):
            try:
                settings = _settings(fields)
            except ValueError:
                return self._reply("invalid_settings")
            if "api_key" in fields and not _valid_key(fields["api_key"], settings["provider"]):
                return self._reply("invalid_key")
            # A missing key or full list must not disconnect the working
            # profile while the user is still editing the new entry.
            self.approval = None
            profiles = self._read()
            selected = _profile_id(settings)
            if selected not in profiles and len(profiles) >= MAX_PROFILES:
                return self._reply("profile_limit")
            key = fields.get("api_key")
            previous = profiles.get(selected) or profiles.get(self.profile_id)
            if key is None and previous and all(settings[k] == previous[k] for k in ("provider", "base_url")):
                key = previous["api_key"]
            if key is None and settings["provider"] == "local":
                key = ""  # Explicit keyless loopback, distinct from a deleted profile.
            if key is None:
                return self._reply("new_key_required")
            # Saving preferences or rotating credentials never grants consent.
            profiles[selected] = {**settings, "api_key": key, "auto_resume": False, "speech_authorized": False}
            if _exposes_key(profiles):
                return self._reply("invalid_settings")
            await self._disable()
            self.test_state, self.test_error = "none", None
            if _identity(self.storage.read()) != self.revision:
                raise CredentialError()
            self._write(profiles, selected)
            return self._reply()
        speech = op == "ai.enable" and fields.keys() == CONFIRMATION | {"speech"}
        if speech and (fields["speech"] is not True or not _can_speak(self.settings)):
            return {"ok": False, "error": "invalid_request"}
        if op in ("ai.enable", "ai.test") and (fields.keys() == CONFIRMATION or speech):
            token, self.approval = self.approval, None
            if self.service.activity != "active":
                return self._reply("paused")
            if self.test_state == "running" or self.adapter.name != "mock":
                return self._reply("busy")
            if self.storage_error or not self.has_key:
                return self._reply("storage_error" if self.storage_error else "key_unavailable")
            if fields["credits_confirmed"] is not True or fields["approved"] is not True:
                return self._reply("approval_required")
            if self.adapter.budget.status()["stopped"]:
                return self._reply("budget")
            supplied = fields["approval"]
            if (not token or token[1] <= time.monotonic() or type(supplied) is not str
                    or not supplied.isascii() or not secrets.compare_digest(token[0], supplied)):
                return self._reply("stale_approval")
            profiles = self._read()
            current = profiles[self.profile_id]
            if op == "ai.test":
                self.test_state, self.test_error = "running", None
                self.test_job = asyncio.create_task(self._probe(current["api_key"]))
            else:
                current.update(auto_resume=True, speech_authorized=speech)
                self._write(profiles, self.profile_id)
                return self._activate(current)
            return self._reply()
        return {"ok": False, "error": "invalid_request"}

    def _chat(self, op, fields):
        if op in ("select", "delete"):
            if (fields.keys() != {"thread_id"} or type(fields["thread_id"]) is not str
                    or not THREAD_ID.fullmatch(fields["thread_id"])):
                return {"ok":False, "error":"invalid_request"}
        elif op not in ("list", "new", "temporary", "clear") or fields:
            return {"ok":False, "error":"invalid_request"}
        if op != "list" and (self.service.active or self.service.reading or self.speech.jobs):
            return {"ok":False, "error":"busy"}
        # The legacy API and simulated workers never touch history. Only a
        # ticketed request on this private pipe can open the profile's files.
        if self.service.history is None:
            self.service.history = ChatHistory(self.storage)
        result = self.service.history.command(op, fields.get("thread_id"))
        if op != "list" and result["ok"]:
            self.service.proposals.clear()
            self.service.turn_ids.clear()
            self.speech.clear()
        return result

    async def handle(self, raw):
        """One private UTF-8 JSON line. Return None for the existing memory/stop dispatcher."""
        if not isinstance(raw, bytes) or len(raw) > MAX_FRAME:
            return {"ok": False, "error": "invalid_request"}
        if raw.strip() == b"stop":
            return None
        try:
            value = json.loads(raw.decode("utf-8-sig"), object_pairs_hook=unique_fields)
        except (ValueError, RecursionError):
            return {"ok": False, "error": "invalid_request"}
        if type(value) is not dict or not isinstance(value.get("op"), str):
            return {"ok": False, "error": "invalid_request"}
        op = value.pop("op")
        if not op.startswith(("ai.", "chat.")):
            return None
        ticket = value.pop("session", None)
        if type(ticket) is not str or not ticket.isascii() or not secrets.compare_digest(ticket, self.ticket):
            return {"ok": False, "error": "forbidden"}
        async with self.lock:
            if self.closed:
                return {"ok": False, "error": "closed"}
            if op.startswith("chat."):
                # Failure to access a transcript must never detach a usable
                # model or overwrite a credential, and vice versa.
                try:
                    return self._chat(op[5:], value)
                except Exception:
                    return {"ok":False, "error":"history_storage"}
            try:
                return await self._execute(op, value)
            except BudgetUnavailable as exc:
                await self._disable()
                return self._reply(str(exc))
            except Exception:
                await self._disable()
                self.storage_error = True
                return self._reply("storage_error")
