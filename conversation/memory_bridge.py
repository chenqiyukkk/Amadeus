"""Optional single-profile storage, confined to one worker for SQLite affinity."""

import asyncio
import importlib.util
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path


MODULE = Path(__file__).resolve().parent.parent / "memory" / "amadeus_memory.py"


def memory_module():
    # Load the project's file only, never a similarly named installed package.
    spec = importlib.util.spec_from_file_location("amadeus_memory", MODULE)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def open_store(db_path):
    return memory_module().MemoryStore(db_path)


class Memory:
    def __init__(self, db_path=None):
        self.status = "off"
        self._worker = None
        self._store = None
        if db_path is not None:
            self._worker = ThreadPoolExecutor(max_workers=1, thread_name_prefix="memory")
            try:
                self._store = self._worker.submit(open_store, db_path).result()
                self.status = "ready"
            except Exception:
                self.status = "unavailable"

    def _read(self, query, cloud):
        if cloud:
            # Only this API certifies version-specific consent, provenance and
            # relevance. Never substitute local retrieval on an older store.
            retrieve = getattr(self._store, "retrieve_for_cloud", None)
            if not callable(retrieve):
                return []
            rows = retrieve(query, limit=2, max_chars=193)
            if type(rows) is not list:
                return []
            return [s for s in rows[:2] if type(s) is str and s.strip() and len(s) <= 96]
        rows = self._store.retrieve(query, limit=5)
        context = []
        for row in rows:
            if isinstance(row, dict):
                value = row.get("text")
            else:
                value = getattr(row, "text", row)
            if isinstance(value, str) and value.strip():
                context.append(value.strip()[:300])
            if len(context) == 5:
                break
        return context

    async def recall(self, query, *, cloud=False):
        # Longer queries exceed the store's search limit. Do not truncate a
        # privacy qualifier that may occur at the end of a message.
        if self.status != "ready" or len(query) > 256:
            return []
        try:
            async with asyncio.timeout(0.75):
                return await asyncio.get_running_loop().run_in_executor(self._worker, self._read, query, cloud)
        except TimeoutError:
            return []  # A temporarily busy database must not disable the next turn.
        except Exception:
            self.status = "unavailable"
            return []

    def _save(self, session_id, text, answer):
        try:
            if self.status == "ready":
                event_id = self._store.add_event(session_id, "user", text, occurred_at=None)
                # A declined user event also suppresses a potentially echoing answer.
                if event_id is not None:
                    self._store.add_event(session_id, "assistant", answer, occurred_at=None)
        except Exception:
            self.status = "unavailable"

    def record(self, session_id, text, answer):
        # Only called at turn commit. A subsequent recall queues behind this write.
        if self.status == "ready":
            self._worker.submit(self._save, session_id, text, answer)

    def close(self):
        if self._worker is not None:
            close = getattr(self._store, "close", None)
            if close:
                self._worker.submit(close)
            self._worker.shutdown(wait=True)
