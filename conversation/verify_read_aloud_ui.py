"""Local, muted Chrome smoke test. Real A greetings only. No model or user profile."""
import asyncio
from pathlib import Path
import os
import subprocess
import tempfile

from aiohttp import web
import read_aloud as src
from gsv_cache import read_fixed


SCRIPT = """
<script>
(async()=>{
 const byId = id => document.getElementById(id);
 async function waitFor(predicate) {
   for (let i=0; i<160; i++) {
     if (predicate()) return;
     await new Promise(resolve => setTimeout(resolve,65));
   }
   throw Error("state timeout");
 }
 const state = key => waitFor(()=>byId("model").dataset.state === key);
 const message = key => waitFor(()=>byId("status").textContent === key);
 const report = event => fetch("/test", {method:"POST", body:JSON.stringify(event)});
 try {
  await state("ready");
  await report("warm");
  byId("zh").click(); byId("play").click(); await message("正在朗读");
  byId("stop").click(); await message("已停止"); await report("stop");
  byId("zh").click(); byId("play").click(); await message("正在朗读");
  byId("pause").click(); await state("paused");
  if (!byId("play").disabled || byId("resume").hidden || !byId("replay").disabled) throw Error("pause");
  await report("paused");
  byId("resume").click(); await state("ready"); await report("resumed");
  byId("ja").click(); byId("play").click(); await message("正在朗读");
  await message("朗读完成"); await report("done");
  byId("replay").click(); await message("正在重播"); await report("replay");
  byId("clear").click(); await message("等待输入");
  await report("pass");
 } catch(e) {await report("error");}
})();
</script>
"""


class Fixed:
    state = "cold"

    def warm(self):
        self.state = "ready"

    async def render(self, text, locale):
        data = read_fixed(text, locale)
        if not data:
            raise ValueError("only cached greetings allowed")
        return src.audition_level(data, locale)

    async def close(self):
        self.state = "cold"


async def main():
    done = asyncio.Event()
    results = []

    @web.middleware
    async def inject(request, handler):
        response = await handler(request)
        if request.path == "/":
            response.text = response.text.replace("</body>", SCRIPT + "</body>")
        return response

    async def report(request):
        value = await request.json()
        results.append(value)
        if value in ("pass", "error"):
            done.set()
        return web.Response(text="ok")

    app = src.create_app(Fixed())
    app.middlewares.append(inject)
    app.router.add_post("/test", report)
    runner = web.AppRunner(app, handler_cancellation=True, access_log=None)
    await runner.setup()
    try:
        site = web.TCPSite(runner, "127.0.0.1", 0)
        await site.start()
        port = runner.addresses[0][1]
        root = Path(__file__).resolve().parent / "voice_data"
        chrome = Path(os.environ["PROGRAMFILES"]) / "Google/Chrome/Application/chrome.exe"
        with tempfile.TemporaryDirectory(dir=root, prefix="reader-ui-", ignore_cleanup_errors=True) as folder:
            assert Path(folder).resolve().parent == root
            with subprocess.Popen(
                [str(chrome), "--headless=new", "--mute-audio", "--disable-background-networking",
                 "--no-first-run", "--no-default-browser-check", "--disable-sync", "--disable-extensions",
                 "--disable-component-update", "--disable-gpu", "--disable-features=Translate",
                 "--autoplay-policy=no-user-gesture-required", "--no-proxy-server",
                 "--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE 127.0.0.1",
                 "--user-data-dir="+folder, f"http://127.0.0.1:{port}/"],
                stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                creationflags=subprocess.CREATE_NO_WINDOW,
            ) as proc:
                try:
                    for _ in range(200):
                        if done.is_set() or proc.poll() is not None:
                            break
                        await asyncio.sleep(.15)
                finally:
                    if proc.poll() is None:
                        proc.terminate()
                    proc.wait(timeout=5)
                    await asyncio.sleep(1)
        print(results)
        assert results == ["warm", "stop", "paused", "resumed", "done", "replay", "pass"]
    finally:
        await runner.cleanup()


if __name__ == "__main__":
    asyncio.run(main())
