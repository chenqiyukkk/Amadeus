"""Offline tests for the per-process cloud budget."""

import json
import unittest
from concurrent.futures import ThreadPoolExecutor

if __package__:
    from .budget import MODELS, Budget, BudgetExceeded
else:
    from budget import MODELS, Budget, BudgetExceeded


class BudgetTests(unittest.TestCase):
    def test_models_and_examples(self):
        self.assertEqual(MODELS, ("gpt-6-luna", "gpt-5.6-luna"))
        budget = Budget()
        self.assertEqual((budget.model, budget.max_output_tokens), ("gpt-6-luna", 256))
        status = json.loads(json.dumps(budget.status()))
        self.assertEqual(status["budget_usd"], "0.020000000")
        self.assertEqual(status["example_usd"], "0.000120000")
        self.assertEqual(status["price"]["cache_write"], "0.250000000")
        alternate = Budget("gpt-5.6-luna")
        self.assertEqual(alternate.status()["example_usd"], "0.000264000")
        alternate.settle(alternate.reserve({}), {"input_tokens": 600, "output_tokens": 120})
        self.assertEqual(alternate.status()["spent_usd"], "0.000264000")

    def test_configuration(self):
        for amount in (0, -1, "NaN", "Infinity", "-Infinity", None, "bad", "0.0000000009"):
            with self.subTest(amount=amount), self.assertRaises(ValueError):
                Budget(budget_usd=amount)
        for cap in (95, 513, 256.0, "256", True):
            with self.subTest(cap=cap), self.assertRaises(ValueError):
                Budget(max_output_tokens=cap)
        for cap in (96, 512):
            self.assertEqual(Budget(max_output_tokens=cap).max_output_tokens, cap)
        with self.assertRaises(ValueError):
            Budget(model="unpriced")
        with self.assertRaises(ValueError):
            Budget().reserve({"model": "gpt-5.6-luna"})
        with self.assertRaises(ValueError):
            Budget().reserve({"max_output_tokens": 512})

    def test_compact_utf8_and_exact_limit(self):
        # {"x":"好"} is 11 UTF-8 bytes. (11 + 256) * 250 + 256 * 500 = 194750.
        body = {"x": "好"}
        with self.assertRaises(BudgetExceeded):
            Budget(budget_usd="0.0001947499").reserve(body)
        budget = Budget(budget_usd="0.000194750")
        ticket = budget.reserve(body)
        self.assertEqual(budget.status()["reserved_usd"], "0.000194750")
        self.assertEqual(budget.status()["remaining_usd"], "0.000000000")
        budget.settle(ticket, {"input_tokens": 200, "output_tokens": 100,
                              "input_tokens_details": {"cached_tokens": 50, "cache_write_tokens": 20},
                              "output_tokens_details": {"reasoning_tokens": 40}})
        self.assertEqual(budget.status()["spent_usd"], "0.000068500")
        self.assertEqual(budget.status()["remaining_usd"], "0.000126250")

    def test_concurrent_reservations_and_one_time_refund(self):
        budget = Budget(budget_usd="0.000192500")  # Exactly one {} request.

        def attempt(_):
            try:
                return budget.reserve({})
            except BudgetExceeded:
                return None

        with ThreadPoolExecutor(max_workers=8) as workers:
            tickets = [ticket for ticket in workers.map(attempt, range(32)) if ticket]
        self.assertEqual(len(tickets), 1)
        budget.settle(tickets[0], {"input_tokens": 0, "output_tokens": 0})
        budget.settle(tickets[0], None)
        self.assertEqual(budget.status()["remaining_usd"], "0.000192500")
        self.assertIsNotNone(budget.reserve({}))

    def test_missing_or_malformed_usage_retains_hold(self):
        for usage in (None, {}, {"input_tokens": 10}, {"input_tokens": -1, "output_tokens": 1},
                      {"input_tokens": True, "output_tokens": 1},
                      {"input_tokens": 1, "output_tokens": 1, "input_tokens_details": {"cached_tokens": 5}}):
            with self.subTest(usage=usage):
                budget = Budget(budget_usd="0.000192500")
                ticket = budget.reserve({})
                budget.settle(ticket, usage)
                budget.settle(ticket, {"input_tokens": 0, "output_tokens": 0})
                status = budget.status()
                self.assertEqual(status["reserved_usd"], "0.000000000")
                self.assertEqual(status["spent_usd"], "0.000192500")
                self.assertEqual(status["unconfirmed_usd"], status["spent_usd"])
                with self.assertRaises(BudgetExceeded):
                    budget.reserve({})

    def test_overrun_stops_even_with_balance_and_other_refunds(self):
        budget = Budget()
        first, second = budget.reserve({}), budget.reserve({})
        budget.settle(first, {"input_tokens": 2000, "output_tokens": 1})
        budget.settle(second, {"input_tokens": 1, "output_tokens": 1})
        self.assertTrue(budget.status()["stopped"])
        self.assertEqual(budget.status()["spent_usd"], "0.000201100")
        with self.assertRaises(BudgetExceeded):
            budget.reserve({})
