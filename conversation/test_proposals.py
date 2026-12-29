"""Deterministic protocol tests. No server, host, models or desktop required."""

import itertools
import unittest
from concurrent.futures import ThreadPoolExecutor
from unittest.mock import patch

if __package__:
    from . import proposals as p
else:
    import proposals as p


class IntentTests(unittest.TestCase):
    def test_schema_and_all_accepted_pairs(self):
        schema = p.intent_schema()
        self.assertIs(schema["additionalProperties"], False)
        self.assertCountEqual(schema["required"], ["kind", "page"])
        kinds = schema["properties"]["kind"]["enum"]
        pages = schema["properties"]["page"]["enum"]
        self.assertEqual(kinds, ["none", "help", "settings.preview"])
        self.assertEqual(pages, ["none", "sound", "display"])
        pairs = {("none", "none"), ("help", "none"),
                 ("settings.preview", "sound"), ("settings.preview", "display")}
        for kind, page in itertools.product(kinds, pages):
            value = {"kind": kind, "page": page}
            if (kind, page) in pairs:
                self.assertEqual(p.parse_intent(value), value)
            else:
                with self.assertRaises(ValueError):
                    p.parse_intent(value)

    def test_strict_fields_and_no_free_arguments(self):
        invalid = [
            None, True, "help", [], {}, {"kind": "help"}, {"page": "none"},
            {"kind": "help", "page": "none", "confirmed": True},
            {"kind": "help", "page": "none", "path": "example"},
            {"kind": "system.shutdown", "page": "none"},
            {"kind": "settings.preview", "page": "power"},
            {"kind": "settings.preview", "page": "sound "},
            {"kind": "settings.preview", "page": ["sound"]},
            {"kind": {"name": "help"}, "page": "none"},
            {"kind": "help", "page": False},
        ]
        for value in invalid:
            with self.subTest(value=value):
                for check in (p.parse_intent, p.host_request):
                    with self.assertRaises(ValueError):
                        check(value)

    def test_trigger_to_flat_protocol(self):
        for text, expected in (
            ("请显示桌面助手帮助", {"action": "help"}),
            ("请预览声音设置", {"action": "settings.preview", "page": "sound"}),
            ("请预览显示设置", {"action": "settings.preview", "page": "display"}),
        ):
            self.assertEqual(p.host_request(p.mock_intent(" " + text + " ")), expected)
        for text in ("你好", "请预览显示设置并关机", "不要请预览声音设置", "settings.preview"):
            self.assertEqual(p.mock_intent(text), p.empty_intent())
        with self.assertRaises(ValueError):
            p.host_request(p.empty_intent())


class ProposalTests(unittest.TestCase):
    def setUp(self):
        ids = itertools.count(1)
        self.enterContext(patch.object(p.secrets, "token_hex",
                                       side_effect=lambda n: next(ids).to_bytes(n).hex()))
        self.now = 100.0
        self.book = p.ProposalBook(clock=lambda: self.now)
        self.intent = p.mock_intent("请预览声音设置")

    def test_no_extra_data_and_mutation_does_not_change_original(self):
        original = self.intent.copy()
        proposal = self.book.issue("session", self.intent)
        self.assertEqual(proposal, {"id": "0" * 31 + "1", "intent": original,
                                    "requires_confirmation": True, "ttl_seconds": 60})
        self.assertIs(proposal["requires_confirmation"], True)
        self.intent["page"] = "display"
        proposal["intent"]["kind"] = "help"
        proposal["requires_confirmation"] = False
        self.assertEqual(self.book.consume("session", proposal["id"]), original)

    def test_unknown_replay_wrong_session_and_restart(self):
        token = self.book.issue("a", self.intent)["id"]
        for session, candidate in (("b", token), ("a", ""), ("a", "0" * 32),
                                   ("a", {"id": token}), ("a", True)):
            with self.assertRaises(ValueError):
                self.book.consume(session, candidate)
        with self.assertRaises(ValueError):
            p.ProposalBook().consume("a", token)
        self.assertEqual(self.book.consume("a", token), self.intent)
        with self.assertRaises(ValueError):
            self.book.consume("a", token)

    def test_expiry_at_exact_deadline(self):
        first = self.book.issue("a", self.intent)["id"]
        second = self.book.issue("b", self.intent)["id"]
        self.now += 59.99
        self.assertEqual(self.book.consume("a", first), self.intent)
        self.now = 160.0
        with self.assertRaises(ValueError):
            self.book.consume("b", second)
        self.assertFalse(self.book.discard("b"))

    def test_supersede_cancel_and_empty_turn(self):
        first = self.book.issue("a", self.intent)["id"]
        second = self.book.issue("a", self.intent)["id"]
        with self.assertRaises(ValueError):
            self.book.consume("a", first)
        self.assertTrue(self.book.discard("a"))
        self.assertFalse(self.book.discard("a"))
        third = self.book.issue("a", self.intent)["id"]
        self.assertIsNone(self.book.issue("a", p.empty_intent()))
        for token in (second, third):
            with self.assertRaises(ValueError):
                self.book.consume("a", token)

    def test_reject_invalid_request(self):
        for session in (" ", None, "a" * 129, "a\x00", "\ud800"):
            with self.assertRaises(ValueError):
                self.book.issue(session, self.intent)
        with self.assertRaises(ValueError):
            self.book.issue("a", {"kind": "file.move", "page": "none"})

    def test_mode_switch_invalidates_every_session(self):
        old = {s: self.book.issue(s, self.intent)["id"] for s in ("a", "b")}
        self.book.clear()
        self.book.clear()
        for session, token in old.items():
            with self.assertRaises(ValueError):
                self.book.consume(session, token)
        new = self.book.issue("a", self.intent)
        self.assertEqual(self.book.consume("a", new["id"]), self.intent)

    def test_bounded_pending_and_expired_slots_reused(self):
        with patch.object(p, "MAX_PENDING", 1):
            self.book.issue("a", self.intent)
            self.book.issue("a", self.intent)
            with self.assertRaises(ValueError):
                self.book.issue("b", self.intent)
            self.now += 60
            self.assertIsNotNone(self.book.issue("b", self.intent))

    def test_single_consumer_even_when_requests_overlap(self):
        token = self.book.issue("a", self.intent)["id"]

        def redeem(_):
            try:
                return self.book.consume("a", token)
            except ValueError:
                return None

        with ThreadPoolExecutor(max_workers=4) as pool:
            results = list(pool.map(redeem, range(8)))
        self.assertEqual(results.count(self.intent), 1)
        self.assertEqual(results.count(None), 7)


if __name__ == "__main__":
    unittest.main()
