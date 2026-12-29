"""Crash recovery and single-writer tests against a disposable Windows ledger."""

import multiprocessing
import os
from pathlib import Path
import tempfile
import unittest

if __package__:
    from .budget import Budget, BudgetExceeded
    from .private_credential import PrivateCredential
else:
    from budget import Budget, BudgetExceeded
    from private_credential import PrivateCredential


LIMIT = "0.000192500"  # Exactly one reservation for {}.
ZERO = "0.000000000"
CRASH = 23


def _open_budget(path):
    budget = Budget(budget_usd=LIMIT)
    budget.attach(PrivateCredential(path))
    return budget


def _worker(path, action, result):
    budget = _open_budget(path)
    try:
        if action == "contend":
            error = budget.status()["storage_error"]
            try:
                budget.reserve({})
            except BudgetExceeded:
                result.send((error, True))
            else:
                result.send((error, False))
            return

        ticket = budget.reserve({})
        if action == "crash":
            os._exit(CRASH)  # No settle, finally, close or interpreter shutdown.
        budget.settle(ticket, {"input_tokens": 600, "output_tokens": 120})
        if action == "crash_after_settle":
            os._exit(CRASH)
    finally:
        budget.close()
        result.close()


@unittest.skipUnless(os.name == "nt", "Requires Windows DPAPI and process locks")
class BudgetRestartTests(unittest.TestCase):
    def setUp(self):
        self.path = Path(self.enterContext(tempfile.TemporaryDirectory())) / "synthetic.dpapi"
        self.credential = PrivateCredential(self.path)

    def child(self, action):
        ctx = multiprocessing.get_context("spawn")
        incoming, outgoing = ctx.Pipe(duplex=False)
        with incoming, outgoing:
            process = ctx.Process(target=_worker, args=(self.path, action, outgoing))
            process.start()
            outgoing.close()
            try:
                process.join(20)
                self.assertFalse(process.is_alive(), "Budget child stalled")
                expected = CRASH if action in ("crash", "crash_after_settle") else 0
                self.assertEqual(process.exitcode, expected)
                if action == "contend":
                    return incoming.recv()
            finally:
                if process.is_alive():
                    process.kill()
                    process.join()
                process.close()

    def assert_recovered(self, spent, unconfirmed, remaining):
        budget = _open_budget(self.path)
        try:
            state = budget.status()
            self.assertFalse(state["storage_error"])
            self.assertEqual(state["spent_usd"], spent)
            self.assertEqual(state["unconfirmed_usd"], unconfirmed)
            self.assertEqual(state["remaining_usd"], remaining)
            self.assertEqual(state["reserved_usd"], ZERO)
            with self.assertRaises(BudgetExceeded):
                budget.reserve({})
        finally:
            budget.close()

    def test_other_process_cannot_spend_even_when_entire_limit_is_available(self):
        owner = _open_budget(self.path)
        try:
            self.assertFalse(owner.status()["storage_error"])
            self.assertEqual(owner.status()["remaining_usd"], LIMIT)
            error, refused = self.child("contend")
            self.assertIsInstance(error, str)
            self.assertTrue(error)
            self.assertTrue(refused)
            self.assertEqual(owner.status()["remaining_usd"], LIMIT)
        finally:
            owner.close()
        # A fresh child must acquire the lock as soon as the owner closes.
        self.child("settle")
        self.assert_recovered("0.000120000", ZERO, "0.000072500")

    def test_abrupt_exit_leaves_one_unconfirmed_charge_across_restarts(self):
        self.child("crash")
        self.assert_recovered(LIMIT, LIMIT, ZERO)
        self.assert_recovered(LIMIT, LIMIT, ZERO)

    def test_settlement_survives_exit_before_close(self):
        self.child("crash_after_settle")
        self.assert_recovered("0.000120000", ZERO, "0.000072500")

    def test_deleting_and_replacing_credential_preserves_settled_spending(self):
        self.credential.save('{"api_key":"synthetic-first"}')
        self.child("settle")
        self.assert_recovered("0.000120000", ZERO, "0.000072500")
        self.credential.delete()
        self.assertIsNone(self.credential.read())
        self.assert_recovered("0.000120000", ZERO, "0.000072500")
        self.credential.save('{"api_key":"synthetic-replacement"}')
        self.assert_recovered("0.000120000", ZERO, "0.000072500")


if __name__ == "__main__":
    unittest.main()
