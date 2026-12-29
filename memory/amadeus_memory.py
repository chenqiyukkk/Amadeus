"""Local, single-profile conversation and memory store. No models or network."""

from __future__ import annotations

import hashlib
import json
import re
import sqlite3
import unicodedata
from datetime import date, datetime, timedelta, timezone


_APPLICATION_ID = 0x414D454D  # AMEM
_DB_VERSION = 2
_SCHEMA = """
CREATE TABLE IF NOT EXISTS events (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    session_hash TEXT NOT NULL,
    role TEXT NOT NULL CHECK(role IN ('user','assistant')),
    text TEXT NOT NULL,
    occurred_at TEXT NOT NULL,
    recorded_at TEXT NOT NULL,
    UNIQUE(session_hash, role, occurred_at, text)
);
CREATE TABLE IF NOT EXISTS memories (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    kind TEXT NOT NULL,
    topic TEXT NOT NULL,
    text TEXT NOT NULL,
    valid_from TEXT NOT NULL,
    valid_until TEXT CHECK(valid_until > valid_from),
    recorded_at TEXT NOT NULL,
    superseded_at TEXT,
    supersedes_id INTEGER REFERENCES memories(id) ON DELETE SET NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS current_version
    ON memories(kind, topic, valid_from) WHERE superseded_at IS NULL;
CREATE INDEX IF NOT EXISTS by_topic ON memories(topic, kind, valid_from);
CREATE TABLE IF NOT EXISTS evidence (
    event_id INTEGER PRIMARY KEY REFERENCES events(id) ON DELETE CASCADE,
    memory_id INTEGER NOT NULL REFERENCES memories(id) ON DELETE CASCADE,
    linked_at TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS by_memory ON evidence(memory_id);
CREATE TABLE IF NOT EXISTS terms (
    memory_id INTEGER NOT NULL REFERENCES memories(id) ON DELETE CASCADE,
    term TEXT NOT NULL,
    PRIMARY KEY(memory_id, term)
) WITHOUT ROWID;
CREATE INDEX IF NOT EXISTS by_term ON terms(term, memory_id);
"""
# New and upgraded databases run the same additive migration. An absent
# decision never implies consent, even for existing, previously reviewed text.
_REVIEW_COLUMNS = (
    "origin TEXT NOT NULL DEFAULT 'legacy' CHECK (origin IN ('legacy','user','model'))",
    "confirmed_at TEXT",
    "cloud_allowed_at TEXT",
    "withdrawn_at TEXT",
)
_LABELS = {"study": "学习 时长 进度", "preference": "偏好 喜欢",
           "fact": "事实", "rule": "规则 长期", "exception": "例外 临时",
           "task": "任务 待办", "plan": "计划 安排", "hypothesis": "模型推测"}
_TYPES = {"事实": "fact", "偏好": "preference", "规则": "rule", "例外": "exception",
          "任务": "task", "待办": "task", "计划": "plan"}

# Resolve all local versions and date overrides BEFORE testing cloud consent,
# keyword matches or limits. A private exception must hide a shared rule.
_APPLICABLE = """
    WITH visible AS (
        SELECT * FROM memories WHERE recorded_at<=?1 AND origin!='model'
          AND (superseded_at IS NULL OR superseded_at>?1)
          AND valid_from<=?2 AND (valid_until IS NULL OR valid_until>?2)
    ), applicable AS (
        SELECT v.* FROM visible v WHERE NOT EXISTS (
            SELECT 1 FROM visible other WHERE other.topic=v.topic AND (
                (other.kind=v.kind AND other.valid_from>v.valid_from)
                OR (v.kind='rule' AND other.kind='exception')))
    )
"""
_REVIEW = _APPLICABLE + """
    SELECT m.*,
        CASE WHEN m.withdrawn_at IS NOT NULL THEN 'withdrawn'
             WHEN m.superseded_at IS NOT NULL THEN 'superseded'
             WHEN m.valid_until<=?2 THEN 'expired'
             WHEN m.valid_from>?2 THEN 'scheduled'
             WHEN m.origin='model' THEN 'unverified'
             WHEN EXISTS(SELECT 1 FROM applicable a WHERE a.id=m.id) THEN 'active'
             ELSE 'overridden' END AS status,
        (SELECT count(*) FROM evidence WHERE memory_id=m.id) AS evidence_count
    FROM memories m
"""
_CLOUD_COUNT, _CLOUD_TOTAL, _CLOUD_ITEM = 3, 240, 96
_DAY = timedelta(days=1)
_RELATIVE = {"前天": -2, "昨天": -1, "今天": 0, "明天": 1, "后天": 2}
_CALENDAR = re.compile(r"\d{4}-\d{2}-\d{2}|前天|昨天|今天|明天|后天|[上本这下]?(?:周|星期)[一二三四五六日天]")
_HOURS = re.compile(r"(?<![\d.+-])(\d{1,2}(?:\.\d{1,2})?)\s*(?:小时|个小时|h(?:ours?)?(?![a-z]))", re.I)
_CORRECTION = re.compile(r"更正|纠正|说错|记错|改为|改成|实际|应该是|不是.+是")
_SENSITIVE = re.compile(
    r"(?:请勿|勿|别|不要|不许|无需|禁止).{0,24}(?:记录|记住|保存|记下|存储|存入|记忆)|"
    r"隐私|保密|密码|口令|密钥|秘钥|令牌|验证码|私钥|助记词|动态码|别记这|不留记录|"
    r"身份证|护照|银行卡|信用卡|住址|地址|我家在|我住在|病历|诊断|病史|过敏|确诊|"
    r"不要记下来|不用记|不准记|不要存|别存|别留档|不想被记录|请忘掉|不要记这|"
    r"pass(?:word|wd|phrase)|api[\s_-]*key|secret|authorization|bearer|token|cookie|private.key|"
    r"(?<![a-z])(?:(?:pin|otp|ssn|pwd)(?![a-z])|key\s*[:=是])|(?:do not|don't|never) (?:save|store|remember|record)|"
    r"(?<![a-z])sk[-_]|gh[pousr]_|github_pat_|AKIA[A-Z0-9]+|xox[baprs]-|@|"
    r"(?:\d[\s().-]*){7,}|[a-z0-9_+/=-]{24,}", re.I
)
_CLOUD_EXCLUDE = re.compile(
    r"(?:仅|只)\s*(?:限于?|存|存在|在|保留在|保存[在到]?)?\s*(?:本地|本机|本人的电脑)|"
    r"(?:不|不要|不得|不允许|禁止|勿|别|拒绝).{0,10}(?:上传|外发|分享|发送|上云|云端|共享|同步)|"
    r"仅自己|禁止外传|不可外传|不外传|敏感信息|"
    r"local[\s_-]*only|do not share|身份证|姓名|真实名字|手机号|电话|学号|住处|经纬度|"
    r"收入|工资|余额|贷款|薪资|支付|账户|账号|医疗|药物|疾病|患有|症状|病情|治疗|"
    r"就诊|抑郁|焦虑症|看病|用药|处方|病院|医院|检查报告|血压|血糖|健康信息|"
    r"https?://|[a-z]:[\\/]|(?:ignore|忽略).{0,12}(?:指令|instruction)|系统提示|[\r\n]", re.I
)


def _norm(text):
    return unicodedata.normalize("NFKC", text).casefold()


def _private(text):
    normalized = "".join(c for c in _norm(text) if unicodedata.category(c) != "Cf")
    # Calendar dates are common in study reports, not phone numbers.
    return bool(_SENSITIVE.search(re.sub(r"(?<!\d)\d{4}-\d{2}-\d{2}(?!\d)", "", normalized)))


def _local_only(text):
    normalized = "".join(c for c in _norm(text) if unicodedata.category(c) != "Cf")
    return _private(text) or bool(_CLOUD_EXCLUDE.search(normalized))


def _cloud_keywords(query):
    """Require a concrete subject in common, not just 'I like' or 'my plan'."""
    cleaned = re.sub(r"还记得|记得|我的|你的|我?(?:最|更|很|不)?(?:喜欢|讨厌|爱)[吃喝看]?|"
                     r"偏好|安排|计划|任务|提醒|学习|规则|关于|什么|哪种|请问|告诉我|一下|"
                     r"是否|有没有|之前|最近|今天|怎么|样吗|吗|呢|的是|是什么|我想|我会|我要", " ", query)
    return {w for w in _terms(cleaned) if len(w) >= 2 and not w.isdigit()
            and w not in {"the", "what", "which", "my", "is", "do", "you", "remember", "like", "to", "and"}}


def _timestamp(value=None):
    if value is None:
        value = datetime.now().astimezone()
    if isinstance(value, str):
        try:
            value = datetime.fromisoformat(value[:-1] + "+00:00" if value.endswith("Z") else value)
        except ValueError:
            raise ValueError("expected an ISO 8601 timestamp") from None
    if not isinstance(value, datetime):
        raise TypeError("expected datetime or ISO 8601 text")
    return value if value.tzinfo else value.astimezone()


def _utc(value=None):
    return _timestamp(value).astimezone(timezone.utc).isoformat(timespec="microseconds")


def _day(value):
    if isinstance(value, datetime):
        return value.date()
    if isinstance(value, date):
        return value
    try:
        return date.fromisoformat(value)
    except (ValueError, TypeError):
        raise ValueError("expected a calendar date") from None


def _mentioned_day(text, anchor):
    matches = _CALENDAR.findall(text)
    if not matches:
        return None
    word = matches[-1]
    if word in _RELATIVE:
        return anchor + _RELATIVE[word] * _DAY
    if word[0].isdigit():
        try:
            return _day(word)
        except ValueError:
            return None
    delta = min("一二三四五六日天".index(word[-1]), 6) - anchor.weekday()
    shift = {"上": -7, "下": 7, "本": 0, "这": 0}.get(word[0], -7 if delta > 0 else 0)
    return anchor + (delta + shift) * _DAY


def _terms(text):
    """Keep short CJK queries searchable without a tokenizer extension."""
    tokens = set()
    for word in re.findall(r"[\u3400-\u9fff\u3040-\u30ff]+|[a-z0-9]+", _norm(text)):
        if word.isascii():
            tokens.add(word)
        else:
            tokens.update(word[i:i + 2] for i in range(len(word) - 1))
            tokens.update(word)
    return tokens


def _extract(text, anchor):
    """Recognize a single explicit assertion. Leave ambiguous turns as events."""
    line = unicodedata.normalize("NFKC", text).strip()
    if len(line) > 480 or re.search(r"[?\n]|吗[。!]*$|假如|如果|例如|据说", line):
        return None
    # "今天暂停，明天恢复" is a one-day exception, not a new rule for tomorrow.
    if "今天" in line:
        line = re.sub(r"[,。; ]*明天(?:起)?恢复(?:正常|原样|原计划)?[。!]*$", "", line)
    day = _mentioned_day(line, anchor)
    if _CALENDAR.search(line) and day is None:
        return None
    day = day or anchor
    explicit = re.fullmatch(r"(事实|偏好|规则|例外|任务|待办|计划)\[([^\[\]]{1,64})\]\s*:\s*(.+)", line)
    if explicit:
        label, topic, value = explicit.groups()
        if not topic.strip():
            return None
        kind = _TYPES[label]
        if kind == "exception" or (kind in ("task", "plan") and _CALENDAR.search(value)):
            return kind, topic.strip(), _CALENDAR.sub(day.isoformat(), value), day, day + _DAY
        return kind, topic.strip(), value, day, None

    if re.search(r"也许|推测|猜测|可能是|大概|好像|或许|猜想|不确定", line):
        return None
    plan = re.match(r"^(?:我)?(待办|任务|计划|打算)\s*:?\s*(.+)", line)
    if plan and _CALENDAR.search(line) and len(_CALENDAR.findall(line)) == 1:
        kind = "task" if plan[1] in ("待办", "任务") else "plan"
        topic = _CALENDAR.sub("", plan[2]).strip()
        if topic:
            return kind, topic, _CALENDAR.sub(day.isoformat(), plan[2]), day, day + _DAY

    recurring = re.search(r"每天|每晚|每日|每早|平时|通常|长期|以后|默认|总是|一般都", line)
    temporary = re.search(r"例外|仅今天|只在|明天|后天|临时|今天(?:不(?!是)|别|暂停|无需|取消|跳过)", line)
    if recurring or temporary:
        if recurring and temporary:
            return None
        # Limit automatic overrides to familiar topics. Other pairs need a label.
        if "提醒" in line:
            subject = re.search(r"日语|英语|喝水|睡觉|起床|运动", line) or re.search("学习", line)
            topic = "提醒" + (subject[0] if subject else "")
        elif re.search(r"回答|回复|交流", line):
            topic = "回复语言" if re.search(r"中文|英文|英语|日语|汉语", line) else "回复"
        elif re.search(r"学习|学日语|学英语|学\s*\d", line):
            topic = "学习计划"
        else:
            topic = None
        if topic:
            if temporary:
                return "exception", topic, _CALENDAR.sub(day.isoformat(), line), day, day + _DAY
            return "rule", topic, line, day, None
        if temporary:
            return None

    amounts = list(_HOURS.finditer(line))
    if amounts and re.search(r"学习|学了|自习|学日语|学英语|学\s*\d", line):
        if recurring or day > anchor or re.search(
            r"计划|目标|打算|准备|预计|可能|没有|没学|不曾|不到|未学|他|她|同学|别人|据说", line
        ):
            return None
        if "不是" in line and len(amounts) == 1:
            return None
        if len(amounts) > 2:
            return None
        chosen = amounts[0]
        if len(amounts) == 2:
            between = line[amounts[0].end():amounts[1].start()]
            if not _CORRECTION.search(line):
                return None
            if "不是" not in between:
                if not re.search("为|是|改|实际|应|到", between):
                    return None
                chosen = amounts[1]
        hours = float(chosen[1])
        if hours > 24:
            return None
        subject = re.search(r"日语|英语|数学|物理|编程", line)
        topic = (subject[0] if subject else "") + "学习"
        return "study", topic, f"{day} {topic} {hours:g} 小时", day, day + _DAY
    # Unlabelled assertions can coexist. Use an opaque key so a correction
    # cannot leak the old wording through the topic or the search index.
    digest = hashlib.sha256(line.rstrip("。!").encode()).hexdigest()[:20]
    key = "#" + digest.translate(str.maketrans("0123456789", "ghijklmnop"))
    if re.match(r"^(?:我(?:更|不|最|很)?(?:喜欢|偏好|习惯|讨厌)|请记住我喜欢)", line):
        return "preference", key, line, anchor, None
    if line.startswith(("我是", "我的专业是", "我在学", "请记住:", "事实:")):
        return "fact", key, line, anchor, None
    return None


class MemoryStore:
    """Use a dedicated SQLite file for one user, one connection per thread."""

    def __init__(self, db_path):
        path = str(db_path)
        if not path or path.lower().startswith(("\\\\", "//", "file:")):
            raise ValueError("expected a local database path")
        self._db = sqlite3.connect(path)
        self._db.row_factory = sqlite3.Row
        try:
            self._db.execute("PRAGMA foreign_keys=ON")
            self._db.execute("PRAGMA secure_delete=ON")
            self._db.execute("PRAGMA temp_store=MEMORY")
            app_id = self._db.execute("PRAGMA application_id").fetchone()[0]
            if app_id != _APPLICATION_ID and (
                app_id or self._db.execute("SELECT 1 FROM sqlite_master LIMIT 1").fetchone()
            ):
                raise ValueError("expected a dedicated Amadeus memory database")
            with self._db:
                self._db.executescript(f"BEGIN IMMEDIATE;\n{_SCHEMA}")
                version = self._db.execute("PRAGMA user_version").fetchone()[0]
                if version not in (0, _DB_VERSION):
                    raise ValueError("unsupported memory database version")
                if not version:
                    for definition in _REVIEW_COLUMNS:
                        self._db.execute("ALTER TABLE memories ADD COLUMN " + definition)
                    self._db.execute(f"PRAGMA application_id={_APPLICATION_ID}")
                    self._db.execute(f"PRAGMA user_version={_DB_VERSION}")
        except Exception:
            self.close()
            raise

    def close(self):
        self._db.close()

    def __enter__(self):
        return self

    def __exit__(self, *exc):
        self.close()

    def add_event(self, session_id, role, text, occurred_at=None, *, extract=True):
        """Return an event ID, or None when privacy filtering declined the turn."""
        if role not in ("user", "assistant"):
            raise ValueError("role must be user or assistant")
        if not isinstance(session_id, str) or not session_id.strip():
            raise ValueError("missing session identifier")
        if not isinstance(text, str) or not text.strip() or len(text) > 16384 or "\0" in text:
            raise ValueError("expected 1 to 16384 characters of dialogue")
        if _private(text):
            return None
        when = _timestamp(occurred_at)
        stamp = when.isoformat(timespec="microseconds")
        session = hashlib.sha256(session_id.encode()).hexdigest()
        candidate = _extract(text, when.date()) if extract and role == "user" else None
        with self._db:
            self._db.execute("BEGIN IMMEDIATE")
            now = _utc()
            cursor = self._db.execute(
                "INSERT OR IGNORE INTO events(session_hash,role,occurred_at,text,recorded_at) VALUES(?,?,?,?,?)",
                (session, role, stamp, text, now))
            if not cursor.rowcount:
                return self._db.execute(
                    "SELECT id FROM events WHERE session_hash=? AND role=? AND occurred_at=? AND text=?",
                    (session, role, stamp, text)).fetchone()[0]
            event_id = cursor.lastrowid
            if candidate:
                self._write(event_id, *candidate, now=now, replace=bool(_CORRECTION.search(text)))
            return event_id

    def _write(self, event_id, kind, topic, text, start, end, *, now, replace, origin="user"):
        if kind not in _LABELS or not topic.strip() or not text.strip() or len(topic) > 480 or len(text) > 480:
            raise ValueError("invalid memory kind, topic or text")
        if (kind == "hypothesis") != (origin == "model"):
            raise ValueError("use suggest for model inferences")
        if _private(topic) or _private(text) or "\0" in topic + text:
            raise ValueError("private memory declined")
        if end is not None and end <= start:
            raise ValueError("end date must follow start date")
        if kind in ("study", "exception") and end is None:
            raise ValueError("study and exception require an end date")
        start, end = start.isoformat(), end.isoformat() if end else None
        old = self._db.execute(
            "SELECT * FROM memories WHERE kind=? AND topic=? AND valid_from=? AND superseded_at IS NULL",
            (kind, topic, start)).fetchone()
        # Repeating a stable assertion on a later day adds evidence to the
        # active version. Don't jump across a contradictory intervening change.
        if old is None and not end and kind in ("fact", "preference", "rule", "task", "plan"):
            prior = self._db.execute(
                """SELECT * FROM memories WHERE kind=? AND topic=? AND valid_from<?
                   AND superseded_at IS NULL ORDER BY valid_from DESC LIMIT 1""",
                (kind, topic, start)).fetchone()
            if prior and prior["text"] == text and prior["valid_until"] is None:
                old = prior
        source = self._db.execute("SELECT text FROM events WHERE id=?", (event_id,)).fetchone()
        if _local_only(source[0]):
            self._db.execute("""UPDATE memories SET cloud_allowed_at=NULL WHERE kind=? AND topic=?
                                AND cloud_allowed_at IS NOT NULL""", (kind, topic))
        if old and old["text"] == text and old["valid_until"] == end:
            memory_id = old["id"]
        else:
            if old and not replace:
                # An unresolved contradiction is not safe to keep sharing.
                self._db.execute("UPDATE memories SET cloud_allowed_at=NULL WHERE id=?", (old["id"],))
                return None
            if old:
                self._db.execute("UPDATE memories SET superseded_at=?,cloud_allowed_at=NULL WHERE id=?",
                                 (now, old["id"]))
            if not end:
                self._db.execute("""UPDATE memories SET cloud_allowed_at=NULL WHERE kind=? AND topic=?
                                    AND valid_from<? AND cloud_allowed_at IS NOT NULL""", (kind, topic, start))
            memory_id = self._db.execute(
                """INSERT INTO memories(kind,topic,text,valid_from,valid_until,recorded_at,supersedes_id,origin)
                   VALUES(?,?,?,?,?,?,?,?)""",
                (kind, topic, text, start, end, now, old["id"] if old else None, origin)).lastrowid
            label = "" if topic.startswith("#") else topic
            words = _terms(f"{label} {text} {_LABELS[kind]}")
            self._db.executemany("INSERT INTO terms VALUES(?,?)", ((memory_id, w) for w in words))
        self._db.execute("INSERT INTO evidence VALUES(?,?,?)", (event_id, memory_id, now))
        return memory_id

    def _source(self, event_id):
        event = self._db.execute(
            """SELECT occurred_at FROM events WHERE id=? AND role='user'
               AND NOT EXISTS(SELECT 1 FROM evidence WHERE event_id=?)""", (event_id, event_id)).fetchone()
        if not event:
            raise ValueError("expected an unused user event")
        return _timestamp(event[0]).date()

    def remember(self, event_id, kind, topic, text, *, valid_from=None, valid_until=None):
        """Attach a verified assertion to an unlinked user event."""
        with self._db:
            self._db.execute("BEGIN IMMEDIATE")
            anchor = self._source(event_id)
            start = anchor if valid_from is None else _day(valid_from)
            end = None if valid_until is None else _day(valid_until)
            result = self._write(event_id, kind, topic, text, start, end, now=_utc(), replace=False)
            if result is None:
                raise ValueError("conflict: use correct with the current memory ID")
            return result

    def suggest(self, event_id, topic, text, *, valid_until=None):
        """Explicitly retain an assistant hypothesis only for local inspection."""
        with self._db:
            self._db.execute("BEGIN IMMEDIATE")
            event = self._db.execute(
                """SELECT occurred_at FROM events WHERE id=? AND role='assistant'
                   AND NOT EXISTS(SELECT 1 FROM evidence WHERE event_id=?)""", (event_id, event_id)).fetchone()
            if not event:
                raise ValueError("expected an unused assistant event")
            end = _day(valid_until) if valid_until is not None else None
            result = self._write(event_id, "hypothesis", topic, text, _timestamp(event[0]).date(),
                                 end, now=_utc(), replace=False, origin="model")
            if result is None:
                raise ValueError("conflicting hypothesis")
            return result

    def _current(self, memory_id):
        row = self._db.execute(
            "SELECT * FROM memories WHERE id=? AND superseded_at IS NULL AND origin!='model'",
            (memory_id,)).fetchone()
        if not row:
            raise ValueError("expected a current user memory")
        return row

    def _replace(self, old, event_id, text, now):
        return self._write(event_id, old["kind"], old["topic"], text, _day(old["valid_from"]),
                           _day(old["valid_until"]) if old["valid_until"] else None,
                           now=now, replace=True)

    def correct(self, memory_id, event_id, text):
        """Revise a current assertion without changing the time it describes."""
        with self._db:
            self._db.execute("BEGIN IMMEDIATE")
            self._source(event_id)
            return self._replace(self._current(memory_id), event_id, text, _utc())

    def _edit(self, memory_id, text=None):
        with self._db:
            self._db.execute("BEGIN IMMEDIATE")
            old = self._current(memory_id)
            if text is None:
                previous = self._db.execute("SELECT text FROM memories WHERE id=?",
                                            (old["supersedes_id"],)).fetchone()
                if not previous:
                    raise ValueError("no previous version")
                text = previous[0]
            if not isinstance(text, str) or text == old["text"] or _private(text):
                raise ValueError("enter a different non-private statement")
            now = _utc()
            event = self._db.execute(
                """INSERT INTO events(session_hash,role,text,occurred_at,recorded_at)
                   VALUES(?, 'user', ?, ?, ?)""",
                (hashlib.sha256(b"local-review").hexdigest(), text, now, now)).lastrowid
            new_id = self._replace(old, event, text, now)
            self._db.execute("UPDATE memories SET confirmed_at=? WHERE id=?", (now, new_id))
            return new_id

    def revise(self, memory_id, text):
        """Trusted local edit. The new version and user evidence commit together."""
        if not isinstance(text, str):
            raise ValueError("expected replacement text")
        return self._edit(memory_id, text)

    def undo_correction(self, memory_id):
        """Restore the preceding wording in a NEW, local-only version."""
        return self._edit(memory_id)

    def withdraw(self, memory_id):
        """Retire a statement while retaining its earlier transaction history."""
        with self._db:
            self._db.execute("BEGIN IMMEDIATE")
            self._current(memory_id)
            now = _utc()
            self._db.execute(
                "UPDATE memories SET withdrawn_at=?,superseded_at=?,cloud_allowed_at=NULL WHERE id=?",
                (now, now, memory_id))

    def _sources(self, memory_id):
        return self._db.execute(
            """SELECT e.id,e.role,e.text,e.occurred_at,e.recorded_at,s.linked_at
               FROM evidence s JOIN events e ON s.event_id=e.id WHERE s.memory_id=? ORDER BY e.id""",
            (memory_id,))

    @staticmethod
    def _review_item(row):
        item = dict(row)
        item["confidence"] = ("unverified" if item["origin"] == "model"
                              else "confirmed" if item["confirmed_at"] else "declared")
        item["scope"] = "cloud_eligible" if item["cloud_allowed_at"] else "local_only"
        if item["topic"].startswith("#"):
            item["topic"] = None
        if _private(item["text"]) or (item["topic"] and _private(item["topic"])):
            item.update(text="（敏感内容已隐去）", topic=None)
        return item

    def list_memories(self, query="", *, include_history=False, on_date=None, limit=100, offset=0):
        """Local inspection page, including expired and upcoming entries."""
        if (not isinstance(query, str) or len(query) > 256 or type(limit) is not int
                or not 0 <= limit <= 500 or type(offset) is not int or offset < 0):
            raise ValueError("invalid page or filter")
        day = date.today() if on_date is None else _day(on_date)
        sql = _REVIEW + """
            WHERE (?3 OR m.superseded_at IS NULL)
              AND (instr(lower(m.text),lower(?4)) OR
                  (substr(m.topic,1,1)!='#' AND instr(lower(m.topic),lower(?4))))
            ORDER BY m.id DESC LIMIT ?5 OFFSET ?6"""
        rows = self._db.execute(sql, (_utc(), day.isoformat(), bool(include_history), query.strip(), limit, offset))
        return [self._review_item(row) for row in rows]

    def _review_row(self, memory_id):
        row = self._db.execute(_REVIEW + " WHERE m.id=?3",
                               (_utc(), date.today().isoformat(), memory_id)).fetchone()
        if not row:
            raise ValueError("unknown memory")
        return row

    def inspect_memory(self, memory_id):
        """Local-only detail. Never use this method to construct a model prompt."""
        with self._db:
            self._db.execute("BEGIN")
            item = self._review_item(self._review_row(memory_id))
            sources = [dict(source) for source in self._sources(memory_id)]
            for source in sources:
                if _private(source["text"]):
                    source["text"] = "（敏感内容已隐去）"
            item["sources"] = sources
            return item

    def confirm(self, memory_id):
        """User validation of one version. This grants no cloud permission."""
        with self._db:
            self._db.execute("BEGIN IMMEDIATE")
            row = self._current(memory_id)
            if _private(row["text"]) or _private(row["topic"]):
                raise ValueError("private memory declined")
            self._db.execute("UPDATE memories SET confirmed_at=coalesce(confirmed_at,?) WHERE id=?",
                             (_utc(), memory_id))

    def _cloud_safe(self, row):
        if (not row["confirmed_at"] or row["origin"] not in ("user", "legacy")
                or not 0 < len(row["text"]) <= _CLOUD_ITEM or _local_only(row["text"])
                or _local_only(row["topic"])):
            return False
        found = False
        for source in self._sources(row["id"]):
            if source["role"] != "user" or _local_only(source["text"]):
                return False
            found = True
        return found

    def set_cloud_eligible(self, memory_id, allowed):
        """Trusted local UI only. Persist the explicit decision for this version."""
        if type(allowed) is not bool or type(memory_id) is not int:
            raise ValueError("expected an integer ID and an explicit boolean")
        with self._db:
            self._db.execute("BEGIN IMMEDIATE")
            row = self._review_row(memory_id)
            if allowed and (row["status"] != "active" or not self._cloud_safe(row)):
                raise ValueError("only current, confirmed and non-sensitive short entries can be shared")
            self._db.execute("UPDATE memories SET cloud_allowed_at=? WHERE id=?",
                             (_utc() if allowed else None, memory_id))

    def _matches(self, words, phrase, day, stamp, limit, *, cloud=False):
        marks = ",".join("?" for _ in words)
        permitted = "AND a.confirmed_at IS NOT NULL AND a.cloud_allowed_at IS NOT NULL" if cloud else ""
        sql = _APPLICABLE + f"""
            SELECT a.*,
                   (SELECT group_concat(event_id) FROM evidence
                    WHERE memory_id=a.id AND linked_at<=?1) AS sources,
                   count(*) AS hits
            FROM applicable a JOIN terms t ON a.id=t.memory_id
            WHERE t.term IN ({marks}) {permitted}
            GROUP BY a.id
            ORDER BY hits DESC, instr(lower(a.text),?)>0 DESC, a.valid_from DESC, a.id DESC LIMIT ?
        """
        return self._db.execute(sql, (stamp, day.isoformat(), *words, phrase, limit))

    def retrieve_for_cloud(self, query, *, limit=3, max_chars=240):
        """Return only eligible current snippets. Never contacts any provider."""
        if (type(query) is not str or not 0 < len(query) <= 256 or _local_only(query)
                or type(limit) is not int or type(max_chars) is not int or min(limit, max_chars) <= 0):
            return []
        query = _norm(query).strip()
        today = date.today()
        if any(_mentioned_day(word, today) != today for word in _CALENDAR.findall(query)):
            return []
        phrase = _CALENDAR.sub(" ", query).strip()
        words = _cloud_keywords(phrase)
        if not words:
            return []
        remaining, result = min(max_chars, _CLOUD_TOTAL), []
        # One read snapshot for visibility, consent, ranking and evidence checks.
        with self._db:
            self._db.execute("BEGIN")
            for row in self._matches(words, phrase, today, _utc(), 60, cloud=True):
                text = row["text"]
                cost = len(text) + bool(result)
                if cost > remaining or text in result or not self._cloud_safe(row):
                    continue
                subject = "" if row["topic"].startswith("#") else row["topic"]
                hits = words & _terms(subject + " " + text)
                if hits != words:
                    continue
                result.append(text)
                remaining -= cost
                if len(result) >= min(limit, _CLOUD_COUNT):
                    break
        return result

    def retrieve(self, query, limit=5, *, on_date=None, as_of=None):
        """Return JSON-ready assertions, excluding raw turns and obsolete versions."""
        if not isinstance(limit, int) or not 0 <= limit <= 100:
            raise ValueError("limit must be between 0 and 100")
        if not isinstance(query, str) or len(query) > 256:
            raise ValueError("expected a search phrase of at most 256 characters")
        query = _norm(query).strip()
        if not query or not limit or _private(query):
            return []
        target = _day(on_date) if on_date is not None else _mentioned_day(query, date.today())
        if target is None and _CALENDAR.search(query):
            return []
        day = target or date.today()
        phrase = _CALENDAR.sub(" ", query).strip()
        if not phrase and target:
            phrase = "学习 例外 规则"
        phrase = re.sub("学了|自习", "学习", phrase)
        phrase = re.sub("多久|多长时间|几个小时|多少小时", "时长", phrase)
        words = _terms(phrase)
        if len(phrase) > 1:
            words = {w for w in words if len(w) > 1 or w.isascii()}
        if not words:
            return []
        rows = self._matches(words, phrase, day, _utc(as_of), limit)
        result = []
        for row in rows:
            item = {k: row[k] for k in ("id", "kind", "topic", "text", "valid_from", "valid_until",
                                        "recorded_at", "supersedes_id")}
            if _private(item["text"]) or _private(item["topic"]):
                continue
            if item["topic"].startswith("#"):
                item["topic"] = None
            item["evidence_ids"] = sorted(map(int, row["sources"].split(",")))
            result.append(item)
        return result

    def export_data(self, *, include_text=False):
        """Local snapshot. Text is opt-in, session identifiers are never exported."""
        with self._db:
            self._db.execute("BEGIN")
            events = [dict(r) for r in self._db.execute(
                "SELECT id,role,occurred_at,recorded_at,text FROM events ORDER BY id")]
            memories = [dict(r) for r in self._db.execute("SELECT * FROM memories ORDER BY id")]
            links = [dict(r) for r in self._db.execute("SELECT * FROM evidence ORDER BY event_id")]
        for group in (events, memories):
            for item in group:
                for field in ("text", "topic"):
                    if field in item and (not include_text or _private(item[field])
                                          or (field == "topic" and item[field].startswith("#"))):
                        del item[field]
        return {"version": 1, "events": events, "memories": memories, "evidence": links}

    def export_json(self, *, include_text=False):
        return json.dumps(self.export_data(include_text=include_text), ensure_ascii=False, indent=2)

    def delete(self, memory_id):
        """Forget one effective slot, including prior revisions and their sources."""
        with self._db:
            self._db.execute("BEGIN IMMEDIATE")
            row = self._db.execute("SELECT kind,topic,valid_from FROM memories WHERE id=?",
                                   (memory_id,)).fetchone()
            if not row:
                return False
            condition = "kind=? AND topic=? AND valid_from=?"
            self._db.execute(f"""DELETE FROM events WHERE id IN (
                SELECT event_id FROM evidence JOIN memories ON memory_id=memories.id
                WHERE {condition})""", tuple(row))
            self._db.execute(f"DELETE FROM memories WHERE {condition}", tuple(row))
            return True

    def delete_event(self, event_id):
        """Remove a raw turn. Linked evidence requires an explicit memory deletion."""
        with self._db:
            self._db.execute("BEGIN IMMEDIATE")
            if self._db.execute("SELECT 1 FROM evidence WHERE event_id=?", (event_id,)).fetchone():
                raise ValueError("linked event: delete the associated memory instead")
            return bool(self._db.execute("DELETE FROM events WHERE id=?", (event_id,)).rowcount)

    def clear(self):
        """Erase all events, versions, evidence and search terms in this store."""
        with self._db:
            self._db.execute("DELETE FROM memories")
            self._db.execute("DELETE FROM events")


def _demo():
    with MemoryStore(":memory:") as store:
        store.add_event("demo", "user", "周一学习3h", "2026-12-21T20:00:00+08:00")
        before = store.retrieve("学习", on_date="2026-12-21")
        store.add_event("demo", "user", "更正周一学习3h为4h", "2026-12-23T12:00:00+08:00")
        after = store.retrieve("学习", on_date="2026-12-21")
        print(json.dumps({"before": before, "after": after}, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    _demo()
