"""Hidden Tk checks. No visible windows, keystrokes, real profiles or external services."""

from pathlib import Path
import tempfile
import tkinter as tk
import unittest
from unittest.mock import patch

if __package__:
    from . import review
else:
    import review


class PathTests(unittest.TestCase):
    def test_entry_point_with_demo_and_existing_synthetic_store(self):
        with tempfile.TemporaryDirectory(dir=Path(__file__).resolve().parent) as folder:
            db = Path(folder) / "合成测试.sqlite3"
            with review.MemoryStore(db) as store:
                store.add_event("sample", "user", "事实[课程]：美术")
            for args in ([], ["--db", str(db)]):
                seen = []

                def inspect_hidden(root):
                    root.update_idletasks()
                    self.assertEqual(root.state(), "withdrawn")
                    seen.append(root.title())
                    root.destroy()

                with patch.object(review.sys, "argv", ["review.py", *args]), \
                        patch.object(tk.Tk, "deiconify", return_value=None), \
                        patch.object(tk.Tk, "mainloop", inspect_hidden):
                    self.assertEqual(review.main(), 0)
                self.assertEqual(len(seen), 1)
                self.assertEqual("演示" in seen[0], not args)
            with review.MemoryStore(db) as store:
                item, = store.list_memories()
                self.assertEqual(item["text"], "美术")

    def test_reject_new_unrelated_and_network_files(self):
        with tempfile.TemporaryDirectory(dir=Path(__file__).resolve().parent) as folder:
            db = Path(folder) / "synthetic.sqlite3"
            for value in ("", ":memory:", "file:foo", "//example.invalid/share", str(db)):
                with self.assertRaises((ValueError, OSError)):
                    review.checked_path(value)
            self.assertFalse(db.exists())
            db.write_bytes(b"synthetic")
            with self.assertRaises(ValueError):
                review.checked_path(str(db))
            self.assertEqual(db.read_bytes(), b"synthetic")


class ReviewTests(unittest.TestCase):
    def setUp(self):
        self.root = tk.Tk()
        self.root.withdraw()
        self.addCleanup(self.root.destroy)
        self.store = self.enterContext(review.MemoryStore(":memory:"))
        self.dialog = self.enterContext(patch.object(review.messagebox, "askyesno", return_value=False))
        self.edit = self.enterContext(patch.object(review, "EditDialog"))

    def window(self):
        self.panel = review.Review(self.root, self.store, demo=True)
        self.root.update_idletasks()
        self.assertEqual(self.root.state(), "withdrawn")
        return self.panel

    def test_demo_sources_search_and_model_controls(self):
        review.seed_demo(self.store)
        ui = self.window()
        ui.query.set("颜色")
        ui.search()
        self.assertEqual(ui.selected["kind"], "hypothesis")
        self.assertIn("也许你喜欢蓝色", ui.detail.get("1.0", "end"))
        for key in ("share", "confirm", "revise", "undo", "withdraw"):
            self.assertTrue(ui.buttons[key].instate(["disabled"]))
        ui.query.set("桂花")
        ui.search()
        self.assertIn("偏好[饮品]", ui.detail.get("1.0", "end"))
        self.assertEqual(ui.selected["scope"], "local_only")
        self.assertTrue(ui.buttons["share"].instate(["disabled"]))
        ui.query.set("不存在的样本")
        ui.search()
        self.assertIsNone(ui.selected)
        self.assertNotIn("桂花", ui.detail.get("1.0", "end"))

    def test_review_consent_and_cancelled_delete(self):
        self.store.add_event("demo", "user", "偏好[饮品]：我喜欢桂花乌龙茶")
        ui = self.window()
        ui.act("delete")
        self.assertEqual(self.dialog.call_args.kwargs["default"], "no")
        self.assertTrue(self.store.list_memories())
        self.dialog.return_value = True
        ui.act("confirm")
        self.assertEqual(ui.selected["confidence"], "confirmed")
        self.assertEqual(ui.selected["scope"], "local_only")
        ui.act("share")
        self.assertEqual(ui.selected["scope"], "cloud_eligible")
        ui.act("share")
        self.assertEqual(ui.selected["scope"], "local_only")
        ui.act("delete")
        self.assertIsNone(ui.selected)
        self.assertEqual(self.store.list_memories(include_history=True), [])

    def test_revision_history_and_withdrawal(self):
        self.store.add_event("demo", "user", "事实[专业]：科学")
        ui = self.window()
        self.dialog.return_value = True
        original = ui.selected["text"]
        self.edit.return_value.result = "计算机科学"
        ui.act("revise")
        self.assertEqual(ui.selected["text"], "计算机科学")
        ui.act("undo")
        self.assertEqual(ui.selected["text"], original)
        ui.act("withdraw")
        self.assertIsNone(ui.selected)
        ui.history.set(True)
        ui.search()
        self.assertEqual(len(ui.tree.get_children()), 3)
        self.assertTrue(ui.buttons["confirm"].instate(["disabled"]))

    def test_stale_selection_does_not_grant_permission(self):
        self.store.add_event("demo", "user", "我喜欢喝茶")
        ui = self.window()
        self.dialog.return_value = True
        ui.act("confirm")
        self.store.withdraw(ui.selected["id"])
        ui.act("share")
        self.assertIsNone(ui.selected)
        self.assertEqual(self.store.list_memories(include_history=True)[0]["scope"], "local_only")

    def test_paging(self):
        for n in range(review.PAGE + 1):
            self.store.add_event("demo", "user", f"事实[样本{n}]：书页{n}")
        ui = self.window()
        self.assertEqual(len(ui.tree.get_children()), review.PAGE)
        ui.move(1)
        self.assertEqual(len(ui.tree.get_children()), 1)
        self.assertTrue(ui.next.instate(["disabled"]))
        ui.reset()
        self.assertEqual(ui.offset, 0)


if __name__ == "__main__":
    unittest.main()
