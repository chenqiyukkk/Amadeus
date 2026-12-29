"""Offline regression cases. Run from the project root with python -B -m unittest memory.test_memory."""

import json
from pathlib import Path
import sqlite3
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

if __package__:
    from .amadeus_memory import MemoryStore
else:
    from amadeus_memory import MemoryStore


HERE = Path(__file__).resolve().parent
MON = "2026-12-21"
WED = "2026-12-23"
THU = "2026-12-24"
FRI = "2026-12-25"


class MemoryTests(unittest.TestCase):
    def setUp(self):
        self.store = self.enterContext(MemoryStore(":memory:"))

    def say(self, text, day=WED, **kwargs):
        return self.store.add_event("test", "user", text, day + "T12:00:00+08:00", **kwargs)

    def find(self, query, day=WED, **kwargs):
        return self.store.retrieve(query, on_date=day, **kwargs)

    def test_retroactive_correction_and_transaction_time(self):
        first = self.say("周一学习3h", MON)
        old, = self.find("学习", MON)
        second = self.say("周三更正周一学习3h为4h")
        new, = self.find("学习", MON)
        self.assertEqual(old["text"], MON + " 学习 3 小时")
        self.assertEqual(new["text"], MON + " 学习 4 小时")
        self.assertEqual((new["valid_from"], new["valid_until"]), (MON, "2026-12-22"))
        self.assertEqual((old["evidence_ids"], new["evidence_ids"]), ([first], [second]))
        self.assertEqual(new["supersedes_id"], old["id"])
        self.assertEqual(self.find("学习", MON, as_of=old["recorded_at"]), [old])
        self.assertEqual(self.store.retrieve(MON + " 学习"), [new])
        self.assertEqual(self.find("学习"), [])
        data = self.store.export_data()
        self.assertTrue(data["events"][1]["occurred_at"].startswith(WED))
        self.assertEqual(data["memories"][0]["superseded_at"], new["recorded_at"])
        self.assertEqual(data["events"][1]["recorded_at"], new["recorded_at"])
        self.assertEqual(json.loads(json.dumps([new])), [new])

    def test_same_day_negation_inside_correction(self):
        self.say("今天学习3小时")
        self.say("今天不是学习3h，而是4h")
        self.assertEqual([m["text"] for m in self.find("学习")], [WED + " 学习 4 小时"])

    def test_positive_value_before_negative_and_search_synonyms(self):
        self.say("周一学习了3小时", MON)
        self.say("更正，周一实际学了4小时，不是3小时")
        self.assertEqual(self.find("学了多久", MON)[0]["text"], MON + " 学习 4 小时")

    def test_exception_overrides_only_one_day_and_one_topic(self):
        self.say("每天晚上八点提醒我学日语")
        self.say("每天提醒我喝水")
        self.say("明天别提醒我学习日语")
        self.assertEqual(self.find("日语")[0]["kind"], "rule")
        self.assertEqual([m["kind"] for m in self.find("日语", THU)], ["exception"])
        self.assertEqual(self.find("八点", THU), [])
        self.assertEqual(self.find("喝水", THU)[0]["kind"], "rule")
        self.assertEqual(self.find("日语", FRI)[0]["kind"], "rule")

    def test_named_rule_with_explicit_window(self):
        self.say("规则[早读]：每天读两页")
        self.say("例外[早读]：明天休息")
        self.assertEqual(self.find("早读", THU)[0]["text"], THU + "休息")
        self.assertEqual(self.find("早读", FRI)[0]["text"], "每天读两页")

    def test_plan_is_not_reported_as_completed_study(self):
        self.say("我平时每天学习3小时")
        self.say("明天例外，只学1小时")
        self.assertEqual([m["kind"] for m in self.find("学习", THU)], ["exception"])
        self.assertEqual([m["kind"] for m in self.find("学习", FRI)], ["rule"])
        self.assertEqual(self.find("时长", THU), [])

    def test_replay_and_multiple_evidence(self):
        first = self.say("今天学习3h")
        self.assertEqual(self.say("今天学习3h"), first)
        item = self.find("学习")[0]
        other = self.say("今天学习3小时")
        memory, = self.find("学习")
        self.assertEqual(memory["evidence_ids"], [first, other])
        self.assertEqual(self.find("学习", as_of=item["recorded_at"]), [item])
        self.assertEqual(len(self.store.export_data()["events"]), 2)
        self.say("今天学习4h")
        self.assertEqual(self.find("学习"), [memory])

    def test_ambiguous_messages_remain_only_events(self):
        for text in ("我没有学习3h", "我今天学习3h吗？", "明明同学学习3小时", "今天计划学习4小时",
                     "今天学习5h，昨天学习1h", "学习25小时", "2026-02-31学习2h", "周一我不是学习3小时"):
            self.assertIsInstance(self.say(text), int)
        self.store.add_event("demo", "assistant", "我喜欢苹果")
        self.assertEqual(self.store.export_data()["memories"], [])
        self.assertEqual(len(self.store.export_data()["events"]), 9)

    def test_rank_and_short_queries(self):
        self.say("我喜欢学习日语", MON)
        self.say("我喜欢学习英语")
        self.say("我喜欢喝茶")
        self.say("我是大学生")
        self.assertEqual(self.find("日语学习", limit=1)[0]["text"], "我喜欢学习日语")
        self.assertEqual(self.find("茶")[0]["kind"], "preference")
        self.assertEqual(self.find("大学")[0]["kind"], "fact")
        self.assertEqual(self.find("火星"), [])
        self.assertEqual(self.find("  "), [])
        self.assertEqual(self.find("日语", limit=0), [])
        with self.assertRaises(ValueError):
            self.find("日语", limit=-1)
        self.find("') OR 1=1; DROP TABLE events; --")
        self.assertEqual(len(self.store.export_data()["events"]), 4)

    def test_manual_correction_does_not_retain_old_terms(self):
        self.say("我喜欢喝茶")
        old = self.find("喝茶")[0]
        source = self.say("改正一下，是咖啡", extract=False)
        revision = self.store.correct(old["id"], source, "我喜欢喝咖啡")
        self.assertEqual(self.find("喝茶"), [])
        self.assertEqual(self.find("咖啡")[0]["id"], revision)
        with self.assertRaises(ValueError):
            self.store.correct(old["id"], self.say("过期操作"), "不应出现")
        self.assertEqual(self.find("咖啡")[0]["id"], revision)

    def test_manual_source_validation_and_windows(self):
        assistant = self.store.add_event("test", "assistant", "合成回复")
        with self.assertRaises(ValueError):
            self.store.remember(assistant, "fact", "城市", "样例城")
        event = self.say("周四到周五不读书", extract=False)
        for end in (None, THU, MON):
            with self.assertRaises(ValueError):
                self.store.remember(event, "exception", "阅读", "暂停", valid_from=THU, valid_until=end)
        self.store.remember(event, "exception", "阅读", "暂停", valid_from=THU, valid_until="2026-12-26")
        self.assertEqual(self.find("阅读"), [])
        self.assertEqual(self.find("阅读", FRI)[0]["text"], "暂停")
        self.assertEqual(self.find("阅读", "2026-12-26"), [])
        with self.assertRaises(ValueError):
            self.store.remember(event, "fact", "其他", "重复使用")

    def test_timezone_preserves_local_calendar_day(self):
        self.store.add_event("s", "user", "昨天学习1.5h", "2026-12-22T00:01:00+08:00")
        self.assertEqual(self.find("学习", MON)[0]["text"], MON + " 学习 1.5 小时")

    def test_privacy_rejects_before_storage(self):
        samples = ("请勿记录，我今天学习3h", "不许记录这个", "我家的地址是虚构路0号",
                   "别把这句话记下来", "密码是虚构的", "API_KEY=synthetic", "我的ＰＩＮ是0000",
                   "用户@sample.invalid", "令\u200b牌是虚构的", "Bearer placeholder",
                   "我的手机号是 100 0000 0000", "-----BEGIN PRIVATE KEY-----", "我刚刚确诊了某病")
        with patch("socket.socket", side_effect=AssertionError("unexpected network")):
            for sample in samples:
                self.assertIsNone(self.say(sample))
            self.assertEqual(self.store.export_data()["events"], [])
            event = self.say("普通文本")
            with self.assertRaises(ValueError):
                self.store.remember(event, "fact", "主题", "密码是虚构的")
            self.assertEqual(self.find("密码"), [])
            self.assertNotIn("虚构", self.store.export_json(include_text=True))

    def test_default_export_omits_text_topics_session(self):
        self.store.add_event("synthetic-session", "user", "偏好[饮品]：乌龙茶")
        self.store.add_event("synthetic-session", "assistant", "合成回复")
        safe = self.store.export_json()
        self.assertNotIn("饮品", safe)
        self.assertNotIn("乌龙茶", safe)
        self.assertNotIn("合成回复", safe)
        local = self.store.export_json(include_text=True)
        self.assertIn("乌龙茶", local)
        self.assertIn("合成回复", local)
        self.assertNotIn("synthetic-session", local)
        self.assertNotIn("session_hash", local)
        self.assertEqual(len(json.loads(safe)["evidence"]), 1)

    def test_forget_chain_no_resurrection_and_clear(self):
        self.say("学习3h", MON)
        old = self.find("学习", MON)[0]
        source = self.say("更正周一学习3h为4h")
        self.say("我喜欢苹果")
        with self.assertRaises(ValueError):
            self.store.delete_event(source)
        self.assertTrue(self.store.delete(old["id"]))
        self.assertFalse(self.store.delete(old["id"]))
        self.assertEqual(self.find("学习", MON), [])
        self.assertEqual(self.find("学习", MON, as_of=old["recorded_at"]), [])
        self.assertEqual(len(self.store.export_data()["events"]), 1)
        self.assertEqual(self.find("苹果")[0]["kind"], "preference")
        self.assertTrue(self.store.delete_event(self.say("无关说明")))
        self.store.clear()
        self.assertEqual(self.store.export_data(), {"version": 1, "events": [], "memories": [], "evidence": []})
        self.assertFalse(self.find("苹果"))

    def test_file_reopen_indexes_and_cleanup(self):
        with tempfile.TemporaryDirectory(dir=HERE) as folder:
            path = Path(folder) / "test.sqlite3"
            with MemoryStore(path) as writer:
                writer.add_event("s", "user", "我喜欢轻音乐", MON)
            with MemoryStore(path) as reader:
                item, = reader.retrieve("音乐", on_date=MON)
                self.assertTrue(reader.delete(item["id"]))
            with MemoryStore(path) as reopened:
                self.assertFalse(reopened.retrieve("音乐", on_date=MON))
            db = sqlite3.connect(path)
            try:
                for table in ("events", "memories", "evidence", "terms"):
                    self.assertEqual(db.execute(f"SELECT count(*) FROM {table}").fetchone()[0], 0)
                self.assertEqual(db.execute("PRAGMA foreign_key_check").fetchall(), [])
                self.assertEqual(db.execute("PRAGMA integrity_check").fetchone()[0], "ok")
            finally:
                db.close()

    def test_foreign_database_left_untouched(self):
        with tempfile.TemporaryDirectory(dir=HERE) as folder:
            path = Path(folder) / "other.sqlite3"
            db = sqlite3.connect(path)
            db.execute("CREATE TABLE events(id INTEGER PRIMARY KEY)")
            db.close()
            before = path.read_bytes()
            with self.assertRaises(ValueError):
                MemoryStore(path)
            self.assertEqual(path.read_bytes(), before)
            with self.assertRaises(ValueError):
                MemoryStore("//invalid.example/share/db")

    def test_demo_entry_point(self):
        output = subprocess.check_output([sys.executable, "-B", "-X", "utf8", str(HERE / "amadeus_memory.py")])
        demo = json.loads(output)
        self.assertIn("3 小时", demo["before"][0]["text"])
        self.assertIn("4 小时", demo["after"][0]["text"])


if __name__ == "__main__":
    unittest.main()
