"""No devices, playback, networking, subprocesses or model loading."""

import ctypes as ct
import unittest
from unittest.mock import AsyncMock, patch

from integration import manual_speech as worker


class SyntheticInput:
    def __init__(self):
        self.events = []
        self.fail = False
        self.stall = False
        self.quiet = False

    def waveInOpen(self, handle, device, fmt, callback, instance, flags):
        self.events.append("open")
        if (device.value, flags, fmt._obj.rate, fmt._obj.bits, fmt._obj.channels) != (
                0xffffffff, 16, 16000, 16, 1):
            raise AssertionError("unexpected device or capture format")
        handle._obj.value = 123
        return 0

    def waveInPrepareHeader(self, *args):
        self.events.append("prepare")
        return 0

    def waveInAddBuffer(self, handle, header, size):
        self.events.append("buffer")
        self.header = header._obj
        if self.header.length != 160000 or size != ct.sizeof(worker.Header):
            raise AssertionError("unexpected capture buffer")
        return 0

    def waveInStart(self, handle):
        self.events.append("start")
        if self.fail:
            return 1
        if not self.stall:
            if not self.quiet:
                ct.memset(self.header.data, 4, self.header.length)
            self.header.recorded = self.header.length
            self.header.flags = 1
        return 0

    def waveInReset(self, handle):
        self.events.append("stop")
        return 0

    def waveInUnprepareHeader(self, *args):
        self.events.append("release")
        return 0

    def waveInClose(self, handle):
        self.events.append("close")
        return 0


class SpeechChecks(unittest.TestCase):
    def setUp(self):
        self.device = SyntheticInput()
        self.output = []
        self.dll = self.enterContext(patch.object(worker.ct, "WinDLL", return_value=self.device, create=True))
        self.job = self.enterContext(patch.object(worker, "join_job", return_value=True))
        self.model = self.enterContext(patch.object(worker.speech, "_snapshot", return_value="fake"))
        self.runtime = self.enterContext(patch.object(worker.speech, "_runtime_found", return_value=True))
        self.modules = self.enterContext(patch.object(worker.importlib.util, "find_spec", return_value=True))
        self.decode = self.enterContext(patch.object(worker.speech, "_run", new_callable=AsyncMock))
        self.decode.return_value = "合成草稿".encode()

    def run_request(self, first="check mock", second="record-once-zh-5"):
        lines = iter([first, second])

        def report(stage, **fields):
            if stage == "transcribing":
                self.assertEqual(self.device.events[-1], "close")
            self.output.append((stage, fields))

        worker.run_pipe(lambda: next(lines), report)

    def test_no_mic_without_both_permissions_and_own_job(self):
        for first, second in (("", ""), ("record-once-zh-5", ""), ("check mock", ""),
                              ("check mock", "start"), ("check mock", "record-once-zh-50")):
            with self.assertRaises(worker.speech.SpeechError):
                self.run_request(first, second)
        self.job.return_value = False
        with self.assertRaisesRegex(worker.speech.SpeechError, "isolation_failed"):
            self.run_request()
        self.dll.assert_not_called()
        self.decode.assert_not_awaited()

    def test_dependencies_are_required_before_open(self):
        for model, runtime, modules in ((None, True, True), ("fake", False, True), ("fake", True, None)):
            self.model.return_value = model
            self.runtime.return_value = runtime
            self.modules.return_value = modules
            with self.assertRaisesRegex(worker.speech.SpeechError, "missing_local_components"):
                self.run_request()
        self.dll.assert_not_called()
        self.assertEqual(self.output, [])

    def test_synthetic_pcm_only_yields_a_draft(self):
        self.run_request()
        self.assertEqual(self.device.events, ["open", "prepare", "buffer", "start", "stop", "release", "close"])
        self.assertEqual([stage for stage, _ in self.output], ["ready", "recording", "transcribing", "draft"])
        self.assertEqual(self.output[-1][1], {"language": "zh", "text": "合成草稿", "requires_confirmation": True})
        self.decode.assert_awaited_once()
        self.assertEqual(self.decode.await_args.args[0][-2:], ["--_decode", "zh"])
        self.assertEqual(len(self.decode.await_args.kwargs["payload"]), worker.CAPACITY)

    def test_japanese_is_requested_once_and_only_yields_an_editable_draft(self):
        self.decode.return_value = "こんにちは。".encode()
        self.run_request(second="record-once-ja-5")
        self.assertEqual(self.device.events.count("open"), 1)
        self.assertEqual(self.device.events[-1], "close")
        self.decode.assert_awaited_once()
        self.assertEqual(self.decode.await_args.args[0][-2:], ["--_decode", "ja"])
        self.assertEqual(self.output[-1], ("draft", {
            "language": "ja", "text": "こんにちは。", "requires_confirmation": True}))

    def test_unsupported_language_or_duration_never_opens_input(self):
        for invalid in ("record-once-auto-5", "record-once-en-5", "record-once-ja-15", "record-once-ja-5 "):
            with self.assertRaisesRegex(worker.speech.SpeechError, "confirmation_required"):
                self.run_request(second=invalid)
        self.dll.assert_not_called()
        self.decode.assert_not_awaited()

    def test_silence_is_not_transcribed(self):
        self.device.quiet = True
        with self.assertRaisesRegex(worker.speech.SpeechError, "too_quiet"):
            self.run_request()
        self.decode.assert_not_awaited()
        self.assertEqual(self.device.events[-1], "close")

    def test_capture_error_stops_without_retry(self):
        self.device.fail = True
        with self.assertRaisesRegex(worker.speech.SpeechError, "capture_failed"):
            self.run_request()
        self.assertEqual(self.device.events.count("open"), 1)
        self.assertEqual(self.device.events[-3:], ["stop", "release", "close"])
        self.decode.assert_not_awaited()

    def test_deadline_releases_input(self):
        self.device.stall = True
        with patch.object(worker.time, "monotonic", side_effect=[0, 6]):
            with self.assertRaisesRegex(worker.speech.SpeechError, "capture_timeout"):
                self.run_request()
        self.assertEqual(self.device.events[-3:], ["stop", "release", "close"])
        self.decode.assert_not_awaited()


if __name__ == "__main__":
    unittest.main()
