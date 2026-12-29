"""Optional real conversation adapter smoke test. No server or model is started."""
import asyncio
from pathlib import Path
import tempfile
import unittest

if __package__:
    from .amadeus_memory import MemoryStore
else:
    from amadeus_memory import MemoryStore


HERE = Path(__file__).resolve().parent


@unittest.skipUnless((HERE.parent / "conversation/memory_bridge.py").is_file(), "standalone memory module")
class BridgeTests(unittest.TestCase):
    def test_live_review_consent_from_second_connection(self):
        from conversation.memory_bridge import Memory

        async def run(path):
            bridge = Memory(path)
            try:
                self.assertEqual(bridge.status, "ready")
                bridge.record("sample", "偏好[饮品]：桂花乌龙茶", "合成回答")
                bridge.record("sample", "请勿记录，我喜欢苹果", "苹果")
                self.assertEqual(await bridge.recall("饮品"), ["桂花乌龙茶"])
                self.assertEqual(await bridge.recall("饮品", cloud=True), [])
                with MemoryStore(path) as reviewer:
                    self.assertNotIn("苹果", reviewer.export_json(include_text=True))
                    entry, = reviewer.list_memories()
                    reviewer.confirm(entry["id"])
                    self.assertEqual(await bridge.recall("饮品", cloud=True), [])
                    reviewer.set_cloud_eligible(entry["id"], True)
                    self.assertEqual(await bridge.recall("饮品", cloud=True), ["桂花乌龙茶"])
                    self.assertEqual(await bridge.recall("音乐", cloud=True), [])
                    reviewer.set_cloud_eligible(entry["id"], False)
                    self.assertEqual(await bridge.recall("饮品", cloud=True), [])
                    self.assertEqual(await bridge.recall("饮品"), ["桂花乌龙茶"])
                    self.assertEqual(bridge.status, "ready")
            finally:
                bridge.close()

        with tempfile.TemporaryDirectory(dir=HERE) as folder:
            asyncio.run(run(Path(folder) / "synthetic.sqlite3"))
