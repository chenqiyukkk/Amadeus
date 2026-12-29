"""Offline integration checks against throwaway Windows DPAPI records only."""
import asyncio
from concurrent.futures import ThreadPoolExecutor
import json
import os
from pathlib import Path
import secrets
import tempfile
import unittest
from unittest.mock import patch

if __package__:
    from . import brain, private_ai, server
    from .budget import Budget, BudgetExceeded, BudgetUnavailable
    from .private_credential import PrivateCredential, ProfileCredential
else:
    import brain, private_ai, server
    from budget import Budget, BudgetExceeded, BudgetUnavailable
    from private_credential import PrivateCredential, ProfileCredential


USAGE = {"input_tokens":600,"output_tokens":120}
START = 1800000000
ZERO = "0.000000000"


@unittest.skipUnless(os.name=="nt", "Windows ledger")
class WindowsLedger(unittest.TestCase):
    def setUp(self):
        self.folder = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.storage = PrivateCredential(self.folder/"fake.dpapi")
        self.record = PrivateCredential(self.folder/"budget.v1.dpapi")
        self.now = START

    def open(self, limit="0.02"):
        b = Budget(budget_usd=limit)
        self.addCleanup(b.close)
        b.attach(self.storage, clock=lambda:self.now)
        return b

    def test_default_never_expires_and_no_user_content_in_summary(self):
        b = self.open()
        ticket = b.reserve({"input":"任意模拟私人信息","metadata":"fake-secret"})
        saved = json.loads(self.record.read())
        self.assertEqual(set(saved), {"v","start","window","seen","spent","unknown","overrun"})
        self.assertEqual(saved["window"],"cumulative")
        self.assertTrue(all(type(v) is int for k,v in saved.items() if k not in ("overrun","window")))
        self.assertEqual(saved["spent"],saved["unknown"])
        self.assertGreater(saved["spent"],0)
        b.settle(ticket, USAGE)
        b.close()
        self.now += 300 * 86400
        state = self.open().status()
        self.assertEqual(state["spent_usd"],"0.000120000")
        self.assertEqual(state["window_start_unix"], START)
        self.assertIsNone(state["window_end_unix"])
        self.assertTrue(state["persistent"])

    def test_policy_change_carries_spent_and_noop_does_not_extend(self):
        b = self.open()
        b.settle(b.reserve({}), USAGE)
        self.now += 40 * 86400
        b.set_window("30d")
        end = self.now + 30 * 86400
        self.now += 1
        b.set_window("30d")
        self.assertEqual(b.status()["window_end_unix"],end)
        b.reconfigure("gpt-5.6-luna", 96, "0.0001")
        self.assertTrue(b.status()["stopped"])
        b.set_window("24h")
        self.assertEqual(b.status()["spent_usd"],"0.000120000")
        self.assertTrue(b.status()["stopped"])
        self.assertEqual(b.status()["window_end_unix"],self.now+86400)
        b.close()
        b = self.open("0.0001")
        self.now += 86399
        self.assertTrue(b.status()["stopped"])
        self.now += 1
        self.assertEqual(b.status()["spent_usd"], ZERO)
        self.assertIsNone(b.status()["window_start_unix"])
        self.assertEqual(b.status()["window"], "24h")
        self.assertEqual(b.status()["budget_usd"],"0.000100000")

    def test_no_refund_across_boundary_or_on_duplicate_ticket(self):
        b = self.open()
        b.set_window("24h")
        self.now += 600
        ticket = b.reserve({})
        self.assertEqual(b.status()["window_start_unix"], self.now)
        self.now += 86400
        self.assertTrue(b.status()["rollover_pending"])
        with self.assertRaises(BudgetExceeded):
            b.reserve({})
        with self.assertRaises(RuntimeError):
            b.set_window("30d")
        b.settle(ticket,None)
        second = b.reserve({})
        b.settle(ticket, USAGE)
        b.settle(second, None)
        state = b.status()
        self.assertEqual(state["window_start_unix"], self.now)
        self.assertEqual(state["spent_usd"],"0.000192500")
        self.assertEqual(state["unconfirmed_usd"],state["spent_usd"])

    def test_clock_backwards_between_starts_blocks_charges(self):
        b = self.open()
        b.set_window("24h")
        b.settle(b.reserve({}), USAGE)
        b.close()
        self.now -= 3600
        b = self.open()
        self.assertEqual(b.status()["storage_error"],"budget_clock")
        with self.assertRaises(BudgetUnavailable):
            b.reserve({})
        b.close()
        self.now = START + 3
        recovered = self.open()
        self.assertEqual(recovered.status()["spent_usd"],"0.000120000")
        self.now -= 1
        self.assertEqual(recovered.status()["storage_error"],"budget_clock")

    def test_contention_and_failed_settlement_keep_full_reservation(self):
        b = self.open("0.000192500")
        def attempt(_):
            try:
                return b.reserve({})
            except BudgetExceeded:
                return None
        with ThreadPoolExecutor(max_workers=6) as pool:
            found = [ticket for ticket in pool.map(attempt,range(20)) if ticket]
        self.assertEqual(len(found),1)
        with patch.object(b._book.record,"save",side_effect=OSError()):
            self.assertEqual(b.settle(found[0],USAGE),"budget_storage")
        self.assertTrue(b.status()["stopped"])
        b.close()
        state = self.open("0.000192500").status()
        self.assertEqual(state["unconfirmed_usd"],"0.000192500")
        self.assertEqual(state["remaining_usd"],ZERO)

    def test_overrun_lockout_and_crash_guard(self):
        b = self.open()
        high = {"input_tokens":3000,"output_tokens":120}
        b.settle(b.reserve({}), high)
        b.close()
        b = self.open()
        self.assertTrue(b.status()["underestimated"])
        with self.assertRaises(BudgetExceeded):
            b.reserve({})
        b.set_window("24h")
        self.now += 86401
        ticket = b.reserve({})
        with patch.object(b._book.record,"save",side_effect=OSError()):
            self.assertEqual(b.settle(ticket,high),"budget_storage")
        b.close()
        self.assertEqual(self.open().status()["storage_error"],"budget_storage")

    def test_corrupt_or_missing_summary_does_not_create_new_allowance(self):
        b = self.open()
        b.settle(b.reserve({}), None)
        b.close()
        for broken in ('{}', '{"v":false}', None):
            if broken is None:
                self.record.delete()
            else:
                self.record.save(broken)
            b = self.open()
            state = b.status()
            self.assertEqual(state["storage_error"],"budget_storage")
            self.assertTrue(state["stopped"])
            self.assertEqual(state["remaining_usd"], ZERO)
            with self.assertRaises(BudgetExceeded):
                b.reserve({})
            b.close()


@unittest.skipUnless(os.name=="nt", "Windows ledger")
class ControllerLedger(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        folder = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.cred = ProfileCredential(folder/"fake.dpapi")
        self.ticket = secrets.token_hex(32)
        self.start()
        self.no_network = self.enterContext(patch.object(brain.aiohttp,"ClientSession",
                                                       side_effect=AssertionError("network forbidden")))
        self.addCleanup(lambda: self.no_network.assert_not_called())

    def start(self):
        adapter = brain.OpenAIBrain(allow_environment=False)
        self.service = server.create_app(adapter)[server.SERVICE]
        self.ai = private_ai.PrivateAI(self.service,self.ticket,storage=self.cred)
        self.addAsyncCleanup(self.ai.shutdown)

    async def call(self, action, **fields):
        data = {"op":"ai."+action,"session":self.ticket,**fields}
        return await self.ai.handle(json.dumps(data).encode()+b"\n")

    async def save(self, model="gpt-6-luna"):
        return await self.call("save",model=model,budget_usd="0.007",max_output_tokens=256,
                               api_key="sk-"+secrets.token_hex(24))

    async def grant(self, state, **extra):
        result = await self.call("enable", approval=state["approval"], approved=True,
                                 credits_confirmed=True, **extra)
        self.assertTrue(result["ok"], result.get("error"))
        return result["ai"]

    async def restart(self):
        await self.ai.shutdown()
        self.start()
        self.assertEqual(self.service.host_status()["mode"], "offline")
        return await self.call("resume")

    async def test_resume_waits_for_previous_child_and_uses_its_final_balance(self):
        active = await self.grant((await self.save())["ai"])
        old = self.ai
        budget = old.adapter.budget
        hold = budget.reserve({})
        self.start()
        self.assertEqual((await self.call("status"))["ai"]["reason"], "budget_busy")

        async def finish_exit():
            await asyncio.sleep(.08)
            budget.settle(hold, USAGE)
            await old.shutdown()

        _, result = await asyncio.gather(finish_exit(), self.call("resume"))
        self.assertTrue(result["ok"], result.get("error"))
        restored = result["ai"]
        self.assertTrue(restored["enabled"])
        self.assertEqual(restored["profile_id"], active["profile_id"])
        self.assertEqual(restored["budget"]["spent_usd"], "0.000120000")
        self.assertEqual(restored["budget"]["reserved_usd"], ZERO)

    async def test_resume_never_takes_the_lock_from_a_running_child(self):
        await self.grant((await self.save())["ai"])
        old = self.ai
        self.start()
        result = await self.call("resume")
        self.assertFalse(result["ok"] or result["ai"]["enabled"])
        self.assertEqual(result["error"], "budget_busy")
        self.assertFalse(old.adapter.budget.status()["storage_error"])

    async def test_resume_uses_final_authorization_from_the_releasing_child(self):
        await self.grant((await self.save())["ai"])
        old = self.ai
        self.start()
        self.assertEqual((await self.call("status"))["ai"]["reason"], "budget_busy")
        data = {"op":"ai.disable", "session":self.ticket}
        self.assertTrue((await old.handle(json.dumps(data).encode()))["ok"])
        await old.shutdown()
        result = await self.call("resume")
        self.assertTrue(result["ok"], result.get("error"))
        self.assertFalse(result["ai"]["enabled"] or result["ai"]["auto_resume"])
        self.assertTrue(result["ai"]["has_key"])

    async def test_select_speech_restart_disable_and_delete_keep_other_profiles_and_spending(self):
        a = await self.grant((await self.save())["ai"])
        budget = self.ai.adapter.budget
        budget.settle(budget.reserve({}), USAGE)
        b = (await self.call("save", provider="minimax", model="MiniMax-M3.1-Flash",
                            base_url="https://api.minimax.cn/v1", max_output_tokens=2048,
                            input_usd_m="0.15", output_usd_m="0.60", budget_usd="0.01",
                            api_key="only-a-test-secret"))["ai"]
        self.assertFalse(b["enabled"] or b["auto_resume"])
        self.assertTrue((await self.grant(b, speech=True))["speech_enabled"])
        self.assertNotIn(b"only-a-test-secret", self.cred._path.read_bytes())
        for ident, speech in ((a["profile_id"], False), (b["profile_id"], True)):
            switched = (await self.call("select", profile_id=ident))["ai"]
            self.assertEqual(switched["speech_enabled"], speech)
            restored = (await self.restart())["ai"]
            self.assertEqual(restored["profile_id"], ident)
            self.assertTrue(restored["enabled"] and restored["auto_resume"])
            self.assertEqual(restored["speech_enabled"], speech)
            self.assertEqual(restored["budget"]["spent_usd"], "0.000120000")
            self.assertNotIn("only-a-test-secret", json.dumps(restored))
            self.assertNotIn("api_key", json.dumps(restored))
        await self.call("disable")
        disabled = (await self.restart())["ai"]
        self.assertFalse(disabled["enabled"] or disabled["auto_resume"] or disabled["speech_authorized"])
        await self.call("delete")
        deleted = (await self.restart())["ai"]
        self.assertIsNone(deleted["profile_id"])
        self.assertFalse(deleted["enabled"] or deleted["saved"])
        self.assertNotIn("only-a-test-secret", self.cred.read())
        self.assertEqual([p["id"] for p in deleted["profiles"]], [a["profile_id"]])
        again = (await self.call("select", profile_id=a["profile_id"]))["ai"]
        self.assertTrue(again["enabled"])
        self.assertEqual(again["budget"]["spent_usd"], "0.000120000")

    async def test_collection_limit_keeps_existing_targets_editable_and_restartable(self):
        key = "test-key".ljust(1024, '"')
        fields = dict(provider="custom", base_url="https://gateway.example.org/".ljust(384, "x"),
                      max_output_tokens=8192, input_usd_m="1", output_usd_m="5",
                      budget_usd="1", api_key=key)
        for i in range(private_ai.MAX_PROFILES):
            fields["model"] = str(i).ljust(160, "x")
            self.assertTrue((await self.call("save", **fields))["ok"])
        original = self.cred.read()
        self.assertGreater(len(original), 4096)
        self.assertEqual((await self.call("save", **dict(fields, model="extra")))["error"], "profile_limit")
        self.assertEqual(self.cred.read(), original)
        edited = (await self.call("save", **dict(fields, max_output_tokens=777)))["ai"]
        self.assertEqual(len(edited["profiles"]), private_ai.MAX_PROFILES)
        self.assertEqual((await self.restart())["ai"]["max_output_tokens"], 777)

    async def test_resume_cannot_override_exhausted_shared_budget(self):
        await self.grant((await self.save())["ai"])
        ledger = self.ai.adapter.budget
        ledger.settle(ledger.reserve({}), {"input_tokens": 70000, "output_tokens": 0})
        result = await self.restart()
        self.assertEqual(result["error"], "budget")
        self.assertFalse(result["ai"]["enabled"])
        self.assertTrue(result["ai"]["budget"]["stopped"])

    async def test_model_key_history_and_fresh_controller_keep_spending(self):
        saved = (await self.save())["ai"]
        new = (await self.call("window",window="30d"))["ai"]
        self.assertNotEqual(new["approval"],saved["approval"])
        self.assertFalse((await self.call("window",window="reset"))["ok"])
        self.assertFalse((await self.call("window",window="24h",budget_usd="2"))["ok"])
        budget = self.ai.adapter.budget
        budget.settle(budget.reserve({}),USAGE)
        self.service.reset_session("synthetic")
        self.service.clear_history()
        self.assertFalse((await self.call("delete"))["ai"]["has_key"])
        await self.save("gpt-5.6-luna")
        await self.ai.shutdown()
        self.start()
        after = (await self.call("status"))["ai"]
        self.assertFalse(after["enabled"])
        self.assertEqual(after["model"],"gpt-5.6-luna")
        self.assertEqual(after["budget"]["window"],"30d")
        self.assertEqual(after["budget_usd"],"0.007000000")
        self.assertEqual(after["budget"]["remaining_usd"],"0.006880000")

    async def test_precommit_failure_prevents_transport_and_disarms(self):
        view = (await self.save())["ai"]
        enabled = await self.call("enable",approval=view["approval"],approved=True,credits_confirmed=True)
        self.assertTrue(enabled["ai"]["enabled"])
        adapter = self.ai.adapter
        with patch.object(adapter.budget._book.record,"save",side_effect=OSError()):
            result = await adapter.reply("解释一下网络延迟。",[])
        self.assertEqual(result.fallback,"budget_storage")
        state = (await self.call("status"))["ai"]
        self.assertFalse(state["enabled"])
        self.assertIsNone(state["approval"])
        self.assertEqual(state["reason"],"budget_storage")
        self.assertEqual((await adapter.reply("你好",[])).source,"mock")

    async def test_missing_record_preserves_desktop_offline_handshake(self):
        await self.save()
        budget = self.ai.adapter.budget
        budget.settle(budget.reserve({}), USAGE)
        budget._book.record.delete()
        await self.ai.shutdown()
        self.start()
        host = self.service.host_status()
        self.assertEqual((host["provider"],host["mode"],host["reason"]),("mock","offline","disabled"))
        status = (await self.call("status"))["ai"]
        self.assertEqual(status["reason"],"budget_storage")
        self.assertTrue(status["budget"]["stopped"])
        self.assertIsNone(status["approval"])
        self.assertFalse((await self.save())["ok"])
        self.assertEqual((await self.ai.adapter.reply("你好",[])).source, "mock")

    async def test_timeout_and_cancel_preserve_reservations(self):
        self.no_network.side_effect = None
        for error in (TimeoutError(), asyncio.CancelledError()):
            saved = (await self.save())["ai"]
            await self.call("enable",approval=saved["approval"],approved=True,credits_confirmed=True)
            self.no_network.side_effect = error
            with self.assertRaises(type(error)):
                await self.ai.adapter.reply("请解释延迟。",[])
            self.no_network.assert_called_once()
            self.no_network.reset_mock()
        before = self.ai.adapter.budget.status()
        self.assertGreater(float(before["unconfirmed_usd"]),0)
        await self.ai.shutdown()
        self.start()
        after = self.ai.adapter.budget.status()
        self.assertEqual(after["spent_usd"],before["spent_usd"])
        self.assertEqual(after["unconfirmed_usd"],after["spent_usd"])


if __name__=="__main__":
    unittest.main()
