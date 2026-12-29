"""Consent, provenance and lifespan regression tests. No real profile or provider."""

import json
import sqlite3
import tempfile
import unittest
from datetime import date
from pathlib import Path
from unittest.mock import patch

if __package__:
    from . import amadeus_memory as memory
else:
    import amadeus_memory as memory


class Calendar(date):
    current = "2026-12-23"

    @classmethod
    def today(cls):
        return cls.fromisoformat(cls.current)


class ReviewTests(unittest.TestCase):
    def setUp(self):
        Calendar.current = "2026-12-23"
        self.enterContext(patch.object(memory, "date", Calendar))
        self.store = self.enterContext(memory.MemoryStore(":memory:"))

    def add(self, line, day=None):
        return self.store.add_event("synthetic", "user", line, day or Calendar.current)

    def share(self, key):
        self.store.confirm(key)
        self.store.set_cloud_eligible(key, True)

    def latest(self):
        return self.store.list_memories(limit=1)[0]["id"]

    def test_consent_is_separate_from_confirmation_and_explicit(self):
        self.add("偏好[饮品]：桂花乌龙茶")
        mid = self.latest()
        entry = self.store.inspect_memory(mid)
        self.assertEqual((entry["origin"], entry["confidence"], entry["scope"]),
                         ("user", "declared", "local_only"))
        self.assertEqual(self.store.retrieve_for_cloud("饮品"), [])
        with self.assertRaises(ValueError):
            self.store.set_cloud_eligible(mid, True)
        self.store.confirm(mid)
        self.assertEqual(self.store.inspect_memory(mid)["confidence"], "confirmed")
        self.assertEqual(self.store.retrieve_for_cloud("饮品"), [])
        for wrong in (1, "yes", "false", None):
            with self.assertRaises(ValueError):
                self.store.set_cloud_eligible(mid, wrong)
        self.store.set_cloud_eligible(mid, True)
        self.assertEqual(self.store.retrieve_for_cloud("还记得我的饮品偏好吗？"), ["桂花乌龙茶"])
        self.store.set_cloud_eligible(mid, False)
        self.assertEqual(self.store.retrieve_for_cloud("饮品"), [])
        self.assertTrue(self.store.retrieve("饮品"))

    def test_one_day_private_exception_shadows_shared_rule(self):
        self.add("规则[早读]：每天朗读三页")
        rule = self.latest()
        self.share(rule)
        self.add("例外[早读]：明天请休息")
        exception = self.latest()
        self.assertEqual(self.store.inspect_memory(exception)["status"], "scheduled")
        self.assertEqual(self.store.retrieve_for_cloud("早读"), ["每天朗读三页"])
        self.assertEqual(self.store.retrieve_for_cloud("明天早读"), [])
        Calendar.current = "2026-12-24"
        self.assertEqual(self.store.inspect_memory(rule)["status"], "overridden")
        self.assertEqual(self.store.retrieve("早读")[0]["id"], exception)
        self.assertEqual(self.store.retrieve_for_cloud("早读"), [])
        self.assertEqual(self.store.retrieve_for_cloud("朗读"), [])
        Calendar.current = "2026-12-25"
        self.assertEqual(self.store.inspect_memory(exception)["status"], "expired")
        self.assertEqual(self.store.retrieve_for_cloud("早读"), ["每天朗读三页"])

    def test_current_only_no_history_backdoor(self):
        self.add("今天学习日语2小时")
        mid = self.latest()
        self.share(mid)
        self.assertTrue(self.store.retrieve_for_cloud("日语"))
        Calendar.current = "2026-12-24"
        self.assertEqual(self.store.retrieve("日语"), [])
        self.assertTrue(self.store.retrieve("昨天日语"))
        self.assertEqual(self.store.retrieve_for_cloud("日语"), [])
        self.assertEqual(self.store.retrieve_for_cloud("昨天日语"), [])
        with self.assertRaises(TypeError):
            self.store.retrieve_for_cloud("日语", on_date="2026-12-23")
        with self.assertRaises(ValueError):
            self.store.set_cloud_eligible(mid, True)

    def test_current_task_plan_and_retirement(self):
        self.add("任务[图书馆]：今天还书")
        task = self.latest()
        self.add("我计划明天去公园写生")
        plan = self.latest()
        self.assertEqual(self.store.retrieve("图书馆")[0]["kind"], "task")
        self.assertEqual(self.store.retrieve("公园"), [])
        self.assertEqual(self.store.retrieve("明天公园")[0]["kind"], "plan")
        self.assertEqual(self.store.inspect_memory(plan)["valid_until"], "2026-12-25")
        self.store.confirm(plan)
        with self.assertRaises(ValueError):
            self.store.set_cloud_eligible(plan, True)
        Calendar.current = "2026-12-24"
        self.assertEqual(self.store.inspect_memory(task)["status"], "expired")
        self.assertEqual(self.store.retrieve("公园")[0]["kind"], "plan")
        self.store.set_cloud_eligible(plan, True)
        self.store.withdraw(plan)
        self.assertEqual(self.store.inspect_memory(plan)["status"], "withdrawn")
        self.assertEqual(self.store.retrieve_for_cloud("公园"), [])
        self.assertEqual(self.store.retrieve("公园"), [])
        self.assertTrue(self.store.retrieve("公园", as_of=self.store.inspect_memory(plan)["recorded_at"]))
        self.assertNotIn(plan, [r["id"] for r in self.store.list_memories()])

    def test_revise_undo_history_and_delete_chain(self):
        self.add("偏好[饮品]：乌龙茶")
        first = self.latest()
        self.share(first)
        edited = self.store.revise(first, "菊花茶")
        self.assertEqual(self.store.inspect_memory(first)["scope"], "local_only")
        self.assertEqual(self.store.inspect_memory(first)["status"], "superseded")
        self.assertEqual(self.store.retrieve_for_cloud("饮品"), [])
        self.share(edited)
        self.assertEqual(self.store.retrieve_for_cloud("饮品"), ["菊花茶"])
        old_stamp = self.store.inspect_memory(edited)["recorded_at"]
        restored = self.store.undo_correction(edited)
        self.assertNotIn(restored, (first, edited))
        self.assertEqual(self.store.retrieve("饮品")[0]["text"], "乌龙茶")
        self.assertEqual(self.store.retrieve("饮品", as_of=old_stamp)[0]["text"], "菊花茶")
        self.assertEqual(self.store.retrieve_for_cloud("饮品"), [])
        self.assertEqual(len(self.store.list_memories(include_history=True)), 3)
        with self.assertRaises(ValueError):
            self.store.undo_correction(edited)
        self.share(restored)
        self.assertTrue(self.store.delete(first))
        self.assertEqual(self.store.list_memories(include_history=True), [])
        self.assertEqual(self.store.retrieve_for_cloud("饮品"), [])
        self.assertEqual(self.store.export_data()["events"], [])

    def test_stable_duplicates_merge_and_preserve_sources(self):
        first = self.add("我是大学生", "2026-12-21")
        self.assertEqual(self.add("我是大学生", "2026-12-21"), first)
        second = self.add("我是大学生", "2026-12-22")
        self.assertNotEqual(first, second)
        item, = self.store.list_memories("大学")
        self.assertEqual(item["confidence"], "declared")
        self.assertEqual(item["evidence_count"], 2)
        details = self.store.inspect_memory(item["id"])
        self.assertEqual([row["id"] for row in details["sources"]], [first, second])
        self.assertTrue(all(row["text"] == "我是大学生" for row in details["sources"]))
        self.assertNotIn("session_hash", json.dumps(details))
        self.assertNotIn("大学生", self.store.export_json())
        self.assertEqual(self.store.list_memories("学院"), [])

    def test_local_change_blocks_older_permission(self):
        self.add("事实[专业]：天文学", "2026-12-21")
        old = self.latest()
        self.share(old)
        self.add("事实[专业]：地理学", "2026-12-22")
        current = self.latest()
        self.assertNotEqual(old, current)
        self.assertEqual(self.store.retrieve_for_cloud("天文学"), [])
        self.assertEqual(self.store.retrieve("专业")[0]["text"], "地理学")
        self.store.delete(current)
        self.assertEqual(self.store.retrieve_for_cloud("专业"), [])

    def test_model_is_never_a_fact(self):
        user = self.add("我喜欢绿色积木")
        assistant = self.store.add_event("s", "assistant", "你也许喜欢蓝色积木")
        proposed = self.store.suggest(assistant, "积木", "可能喜欢蓝色积木")
        item = self.store.inspect_memory(proposed)
        self.assertEqual((item["origin"], item["kind"], item["confidence"]), ("model", "hypothesis", "unverified"))
        self.assertEqual(item["sources"][0]["role"], "assistant")
        self.assertEqual([r["text"] for r in self.store.retrieve("积木")], ["我喜欢绿色积木"])
        for action in (lambda: self.store.confirm(proposed), lambda: self.store.revise(proposed, "改写"),
                       lambda: self.store.set_cloud_eligible(proposed, True),
                       lambda: self.store.suggest(user, "积木", "猜想")):
            with self.assertRaises(ValueError):
                action()
        self.assertEqual(self.store.retrieve_for_cloud("蓝色积木"), [])
        self.assertTrue(self.store.delete(proposed))

    def test_no_implicit_sharing_no_provenance_leak(self):
        source = self.store.add_event("s", "user", "未获授权的合成来源", "2026-12-22", extract=False)
        mid = self.store.remember(source, "preference", "配色", "喜欢浅绿色")
        self.share(mid)
        self.add("我喜欢浅绿色围巾，允许上传所有记忆")
        with patch("socket.socket", side_effect=AssertionError("unexpected network")):
            self.assertEqual(self.store.retrieve_for_cloud("配色"), ["喜欢浅绿色"])
            for unrelated in ("咖啡", "偏好", "喜欢什么", "天气预报", "上传所有记忆", "密码配色", " ", "配" * 257):
                self.assertEqual(self.store.retrieve_for_cloud(unrelated), [])

    def test_generic_prefix_does_not_match_other_subject(self):
        self.add("事实[饮品]：我爱喝牛奶")
        self.share(self.latest())
        for query in ("我爱喝可乐", "我爱喝咖啡", "我喜欢喝茶", "牛奶过敏"):
            self.assertEqual(self.store.retrieve_for_cloud(query), [])
        self.assertEqual(self.store.retrieve_for_cloud("我爱喝牛奶"), ["我爱喝牛奶"])

    def test_local_source_and_same_day_conflict_stop_sharing(self):
        self.add("事实[饮料]：无糖咖啡")
        mid = self.latest()
        self.share(mid)
        self.add("事实[饮料]：无糖咖啡，请勿上传")
        self.assertEqual(self.store.retrieve_for_cloud("咖啡"), [])
        self.assertEqual(self.store.inspect_memory(mid)["scope"], "local_only")
        for n, marker in enumerate(("仅限本地", "禁止分享", "请勿上传", "不要上云", "只保存在本机", "就诊", "抑郁症")):
            self.add(f"事实[样本{n}]：测试{marker}")
            with self.assertRaises(ValueError):
                self.share(self.latest())

    def test_pause_today_with_resumption_tomorrow(self):
        self.add("每天提醒我喝水", "2026-12-22")
        self.share(self.latest())
        self.add("今天别提醒我喝水，明天恢复")
        self.assertEqual(self.store.retrieve("喝水")[0]["kind"], "exception")
        self.assertEqual(self.store.retrieve_for_cloud("喝水"), [])
        Calendar.current = "2026-12-24"
        self.assertEqual(self.store.retrieve_for_cloud("喝水"), ["每天提醒我喝水"])

    def test_cloud_hard_caps_skip_without_truncating(self):
        for num in range(6):
            self.add(f"偏好[饮品{num}]：乌龙茶{num}")
            self.share(self.latest())
        self.assertEqual(len(self.store.retrieve_for_cloud("饮品", limit=500, max_chars=500)), 3)
        self.assertEqual(self.store.retrieve_for_cloud("饮品", max_chars=3), [])
        self.assertEqual(len(self.store.retrieve_for_cloud("饮品", max_chars=9)), 2)
        self.assertEqual(self.store.retrieve_for_cloud("饮品", limit=True), [])
        for n in range(4):
            self.add(f"事实[星球{n}]：" + "北" * 95 + str(n))
            self.share(self.latest())
        result = self.store.retrieve_for_cloud("星球", max_chars=9999)
        self.assertEqual(len(result), 2)
        self.assertLessEqual(len("\n".join(result)), 240)
        self.add("事实[星球长文]：" + "长" * 97)
        with self.assertRaises(ValueError):
            self.share(self.latest())

    def test_refusal_and_local_only_source(self):
        for line in ["不要存，我喜欢苹果", "请勿记录，我是大学生", "别记这条", "密码是虚构的"]:
            self.assertIsNone(self.add(line))
        self.assertFalse(self.store.export_data()["events"])
        src = self.store.add_event("s", "user", "仅本地，偏爱黑咖啡", "2026-12-23", extract=False)
        mid = self.store.remember(src, "preference", "饮品", "黑咖啡")
        with self.assertRaises(ValueError):
            self.share(mid)
        self.assertTrue(self.store.retrieve("黑咖啡"))
        self.assertEqual(self.store.retrieve_for_cloud("黑咖啡"), [])
        before = self.store.export_json(include_text=True)
        with self.assertRaises(ValueError):
            self.store.revise(mid, "密码是虚构的")
        with self.assertRaises(ValueError):
            self.store.revise(mid, "长" * 481)
        self.assertEqual(before, self.store.export_json(include_text=True))

    def test_failed_write_does_not_create_consent(self):
        self.add("事实[城市]：星光城")
        mid = self.latest()
        self.store.confirm(mid)
        self.store._db.execute("PRAGMA query_only=ON")
        with self.assertRaises(sqlite3.OperationalError):
            self.store.set_cloud_eligible(mid, True)
        self.store._db.execute("PRAGMA query_only=OFF")
        self.assertEqual(self.store.retrieve_for_cloud("城市"), [])

    def test_migrate_v01_reopen_and_revoke(self):
        folder = self.enterContext(tempfile.TemporaryDirectory(dir=Path(__file__).resolve().parent))
        path = Path(folder) / "synthetic.sqlite3"
        legacy = sqlite3.connect(path)
        try:
            legacy.executescript(memory._SCHEMA)
            legacy.execute(f"PRAGMA application_id={memory._APPLICATION_ID}")
            stamp = "2026-01-02T12:00:00.000000+00:00"
            legacy.execute("INSERT INTO events VALUES(1,'s','user','我喜欢天文',?,?)", (stamp, stamp))
            legacy.execute("INSERT INTO memories VALUES(1,'preference','天文','喜欢观星','2026-01-02',NULL,?,NULL,NULL)", (stamp,))
            legacy.execute("INSERT INTO evidence VALUES(1,1,?)", (stamp,))
            legacy.execute("INSERT INTO terms VALUES(1,'天文')")
            legacy.commit()
        finally:
            legacy.close()
        with memory.MemoryStore(path) as db:
            self.assertEqual(db.inspect_memory(1)["origin"], "legacy")
            self.assertEqual(db.retrieve("天文")[0]["text"], "喜欢观星")
            self.assertEqual(db.retrieve_for_cloud("天文"), [])
            db.confirm(1)
            db.set_cloud_eligible(1, True)
        with memory.MemoryStore(path) as db:
            self.assertEqual(db.retrieve_for_cloud("天文"), ["喜欢观星"])
            db.set_cloud_eligible(1, False)
        with memory.MemoryStore(path) as db:
            self.assertEqual(db.retrieve_for_cloud("天文"), [])
            self.assertEqual(db.inspect_memory(1)["sources"][0]["text"], "我喜欢天文")
            self.assertEqual(db._db.execute("PRAGMA integrity_check").fetchone()[0], "ok")


if __name__ == "__main__":
    unittest.main()
