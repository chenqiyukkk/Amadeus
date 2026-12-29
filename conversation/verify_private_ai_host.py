"""Native child black-box test. Temporary DPAPI record, fake secret, loopback only."""
import json
from contextlib import nullcontext
import os
from pathlib import Path
import secrets
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from integration import test_service_host as host

MINIMAX_LINES = ("先从第一段开始说起吧。", "这就是第二段，也应该跟着字幕一起播放。")

# Only the cold-start fixture uses this custom provider. It goes through the
# normal chat/completions adapter, including the final bilingual validator.
# The fourth reply deliberately omits a requested gesture. The third
# contradicts the user's instruction and also tempts a mood-based fallback.
GESTURE_TURNS = {
    "边叉腰边解释一下惯性": (b"h", "hands_on_hips", "neutral",
                       "惯性就是物体保持原有运动状态的性质。", "慣性は物体が運動の状態を保とうとする性質よ。"),
    "眨眨眼，然后说说水为什么会结冰": (b"w", "wink", "neutral",
                         "温度降低时，水分子会排列成晶体。", "温度が下がると水分子が並んで結晶になるの。"),
    "不要叉腰，别做任何动作，只解释一下重力": (b"n", "hands_on_hips", "serious",
                             "地球会吸引它附近的物体。", "地球は近くの物体を引きつけるの。"),
    "给我摇摇头，顺便解释一下重力": (b"s", "none", "neutral",
                         "重力会让松手的苹果落向地面。", "手を離したリンゴが地面に落ちるのは重力のためよ。"),
    "我今天终于把实验做成了！": (b"c", "cheer", "neutral",
                     "实验成功了，值得庆祝。", "実験は成功ね。お祝いしましょう。"),
    "再来一次": (b"r", "none", "neutral", "你想看哪个动作呢？", "どんな動きが見たいの？"),
}


class SyntheticResponse:
    status = 200

    def __init__(self, session, url, **options):
        self.local = url == "http://127.0.0.1:11434/v1/chat/completions"
        self.custom = url == "https://desktop-fixture.invalid/v1/chat/completions"
        self.minimax = url == "https://api.minimax.cn/v1/chat/completions"
        self.gesture = None
        if options["allow_redirects"] is not False:
            raise ValueError("unexpected redirect handling")
        if self.local or self.custom:
            if self.local and (options["headers"] or options["json"]["model"] != "local-fixture:4b"):
                raise ValueError("unexpected local request")
            if self.custom and (options["json"]["model"] != "fixture-C" or
                    not options["headers"]["Authorization"].startswith("Bearer synthetic-")):
                raise ValueError("unexpected custom request")
            prompt = json.loads(options["json"]["messages"][-1]["content"])
            if self.custom:
                if prompt["message"]=="模拟网络断开。":
                    import aiohttp
                    raise aiohttp.ClientConnectionError("synthetic interruption")
                self.gesture = GESTURE_TURNS.get(prompt["message"])
                if self.gesture:
                    if prompt["message"] == "再来一次" and prompt.get("recent_turns"):
                        raise ValueError("a new temporary chat inherited gestures")
                    system = options["json"]["messages"][0]
                    expected = ("wave", "raise_hand", "nod", "explain", "ponder", "shrug",
                                "cheer", "hands_on_hips", "wink", "shake_head", "bow")
                    if system["role"] != "system" or not all(k in system["content"] for k in expected):
                        raise ValueError("missing supported gestures in provider instructions")
                elif prompt["message"] not in ("蓝莓实验的简称定为小蓝。","刚刚说的简称是什么？","从头开始测试。"):
                    raise ValueError("unexpected custom request or startup probe")
                with Path("synthetic-calls").open("ab") as log:
                    log.write(self.gesture[0] if self.gesture else b"*")
            if prompt["message"] == "刚刚说的简称是什么？":
                if prompt.get("recent_turns") != [{"user": "蓝莓实验的简称定为小蓝。", "assistant": "这是本机联测。"}]:
                    raise ValueError("the reopened conversation was lost")
            elif prompt["message"] == "从头开始测试。" and prompt.get("recent_turns"):
                raise ValueError("a new conversation inherited another thread")
        elif self.minimax:
            body = options["json"]
            if (not options["headers"]["Authorization"].startswith("Bearer sk-fixture-")
                    or body["model"] != "MiniMax-M3.1-Flash" or body["max_completion_tokens"] != 2048
                    or body.get("stream") or body["reasoning_effort"] != "low"
                    or json.loads(body["messages"][-1]["content"])["message"] != "讲讲网络延迟的原因。"):
                raise ValueError("unexpected MiniMax request")
        elif url != "https://api.openai.com/v1/responses" or options["json"]["store"] is not False:
            raise ValueError("unexpected request")

    async def __aenter__(self):
        return self

    async def __aexit__(self, *args):
        return False

    async def json(self):
        message = {"text":"这是本机联测。", "speech_ja":"これはローカルのテストよ。",
                   "action":"none","emotion":"neutral","intent":{"kind":"none","page":"none"}}
        if self.gesture:
            _, action, emotion, text, japanese = self.gesture
            message.update(action=action, emotion=emotion, text=text, speech_ja=japanese)
        if self.minimax:
            message.update(text="".join(MINIMAX_LINES), speech_ja="字幕に合わせて二つの文を読んでみよう。",
                           intent={"kind":"help","page":"none"})
        if self.local or self.custom or self.minimax:
            return {"choices":[{"finish_reason":"stop","message":{"role":"assistant",
                     "content":json.dumps(message)}}], "usage":{"prompt_tokens":600,"completion_tokens":120}}
        return {"status":"completed", "usage":{"input_tokens":600,"output_tokens":120},
                "output":[{"type":"message","role":"assistant",
                           "content":[{"type":"output_text","text":json.dumps(message)}]}]}


def child_main(test_profile=None):
    # The test parent installs an independent audit hook forbidding external
    # sockets. Keep a second guard here for direct invocations of this fixture.
    def reject_external(event, args):
        if event in ("socket.getaddrinfo", "socket.gethostbyname"):
            target = args[0]
        elif event in ("socket.connect", "socket.bind", "socket.sendto"):
            target = args[-1][0]
        else:
            return
        if target not in ("127.0.0.1", "::1"):
            raise OSError("offline")

    sys.addaudithook(reject_external)
    from conversation import brain, minimax_speech, private_ai
    from integration import service

    arguments = ["--port", "0", "--private-ai"]
    # Only the isolated, single-use controller fixture can exercise SQLite.
    # Never accept a caller-directed memory database.
    root = Path.cwd()
    if (root.name.startswith("amadeus-cold-") and (root / "fixture-only").is_file()
            and test_profile == root / "integration" / "profile" and "--memory-db" in sys.argv):
        arguments += ["--memory-db", str(root / "desktop" / "test-data" / "profile.sqlite3")]
    if sys.argv[1:] != arguments:
        return 2
    profile = (tempfile.TemporaryDirectory(dir=ROOT/"conversation") if test_profile is None
               else nullcontext(test_profile))
    with profile as folder:
        record = private_ai.ProfileCredential(Path(folder)/"synthetic.dpapi")
        synthetic_key = None
        spoken = []

        def respond(session, url, **options):
            nonlocal synthetic_key
            response = SyntheticResponse(session, url, **options)
            if response.minimax:
                synthetic_key = options["headers"]["Authorization"].removeprefix("Bearer ")
            return response

        async def fake_speech(text, *, key):
            if not synthetic_key or key != synthetic_key or text != MINIMAX_LINES[len(spoken)]:
                raise ValueError("unexpected speech request")
            spoken.append(text)
            return bytes((len(spoken), 0)) * 1600

        with patch.object(private_ai, "_storage", return_value=record), \
             patch.object(minimax_speech, "synthesize", fake_speech), \
             patch.object(brain.aiohttp.ClientSession, "post", respond):
            return service.main()


HARNESS = """
using System;
using System.IO;
using System.Threading;
namespace Amadeus {
    internal static class Program {
        internal static readonly bool Experience=false, SimulatedOnline=false, Native=true, NativeTest=false;
        internal static readonly string Root=Directory.GetCurrentDirectory();
        static int Main() {
            try {
                string keep=null;
                using(var service = new LocalService(0,null)) {
                    if(service.Ready().GetAwaiter().GetResult()!=null) return 1;
                    var ai = service.AI("status").Result.ai;
                    if(ai.enabled || ai.has_key || ai.model!="gpt-6-luna" || !ai.ValidProfiles()) return 2;
                    using(var c=service.Connect()) {
                        if(c.Mode().Result!="mock") return 3;
                        ai=service.AI("save","gpt-6-luna","0.02","sk-"+Guid.NewGuid().ToString("N")).Result.ai;
                        if(!ai.has_key || ai.approval==null || ai.enabled) return 4;
                        ai=service.AI("test",approval:ai.approval).Result.ai;
                        for(int i=0;i<50 && ai.test=="running";i++){
                            Thread.Sleep(50);
                            ai=service.AI("status").Result.ai;
                        }
                        if(ai.test!="passed" || ai.enabled) return 5;
                        ai=service.AI("enable",approval:ai.approval).Result.ai;
                        if(!ai.enabled || ai.verified) return 6;
                        c.CloudApproved=true;
                        var greeting=c.SendAsync("你好",CancellationToken.None,"zh-CN").Result;
                        if(c.LastSource!="mock" || c.LastRoute!="fixed") return 7;
                        var state=c.SendAsync("解释网络延迟。",CancellationToken.None,"zh-CN").Result;
                        if(c.LastSource!="openai" || c.LastRoute!="cloud" || state.text!="这是本机联测。") return 8;
                        if(!service.AI("status").Result.ai.verified) return 9;
                        if(service.AI("disable").Result.ai.enabled) return 10;
                        if(service.AI("delete").Result.ai.has_key) return 11;
                        c.CloudApproved=false;
                        var localTarget=new LocalAiStatus{provider="local",base_url="http://127.0.0.1:11434/v1",
                            input_usd_m="0",output_usd_m="0",max_output_tokens=1024};
                        ai=service.AI("save","local-fixture:4b","0.02",target:localTarget).Result.ai;
                        if(!ai.Usable || ai.has_key || ai.provider!="local" || ai.enabled || ai.approval==null) return 15;
                        ai=service.AI("enable",approval:ai.approval).Result.ai;
                        if(!ai.enabled || ai.verified || ai.provider!="local") return 16;
                        c.ApprovedProvider=ai.provider;
                        c.CloudApproved=true;
                        state=c.SendAsync("解释数据传输。",CancellationToken.None,"zh-CN").Result;
                        if(c.LastSource!="local" || c.LastRoute!="cloud" || state.text!="这是本机联测。") return 17;
                        if(!service.AI("status").Result.ai.verified || service.AI("delete").Result.ai.Usable) return 18;
                    }
                }
                // Two billed synthetic replies (probe + free chat), no
                // greeting or local model charge. Restarting after deletion must
                // retain the 0.00024 estimate and revoke the approval.
                using(var service = new LocalService(0,null)) {
                    if(service.Ready().GetAwaiter().GetResult()!=null) return 12;
                    var ai = service.AI("status").Result.ai;
                    if(ai.enabled || ai.has_key || ai.approval!=null) return 13;
                    if(ai.budget.remaining_usd!="0.019760000") return 14;
                    using(var c=service.Connect()) {
                        var preset=Array.Find(ai.providers,p=>p.id=="minimax");
                        if(preset==null || preset.protocol!="chat" || preset.input_usd_m!="0.15" ||
                           preset.output_usd_m!="0.60") return 21;
                        var target=new LocalAiStatus{provider=preset.id,base_url=preset.base_url,
                            input_usd_m=preset.input_usd_m,output_usd_m=preset.output_usd_m,
                            max_output_tokens=preset.tokens};
                        ai=service.AI("save",preset.model,"0.02","sk-fixture-"+Guid.NewGuid().ToString("N"),
                            target:target).Result.ai;
                        if(!ai.has_key || ai.enabled || ai.speech_enabled || ai.approval==null) return 22;
                        ai=service.AI("enable",approval:ai.approval,speech:true).Result.ai;
                        if(ai.provider!="minimax" || !ai.enabled || !ai.speech_enabled || ai.verified ||
                           !ai.ValidProfiles() || !ai.auto_resume || !ai.speech_authorized) return 23;
                        c.ApprovedProvider=ai.provider;
                        c.CloudApproved=ai.enabled;
                        c.SpeechApproved=ai.speech_enabled;
                        c.SendAsync("你好",CancellationToken.None,"zh-CN").GetAwaiter().GetResult();
                        if(c.LastSource!="mock" || c.LastRoute!="fixed" || c.SpeechParts!=null) return 24;
                        ai=service.AI("status").Result.ai;
                        if(ai.verified || ai.budget.remaining_usd!="0.019760000") return 25;
                        var state=c.SendAsync("讲讲网络延迟的原因。",CancellationToken.None,"zh-CN").Result;
                        if(c.LastSource!="minimax" || c.LastRoute!="cloud" || c.SpeechParts==null ||
                           c.SpeechParts.Length!=2 || String.Concat(c.SpeechParts)!=state.text ||
                           state.text!="先从第一段开始说起吧。这就是第二段，也应该跟着字幕一起播放。") return 26;
                        string turn=c.TurnId;
                        for(int i=0;i<c.SpeechParts.Length;i++) {
                            byte[] pcm=c.ReplyAudio(turn,i,CancellationToken.None).GetAwaiter().GetResult();
                            if(pcm.Length!=3200 || pcm[0]!=i+1 || pcm[3198]!=i+1 || pcm[3199]!=0) return 27;
                        }
                        ai=service.AI("status").Result.ai;
                        if(!ai.verified || !ai.speech_enabled) return 28;
                        var expected=0.019760000m-0.000162000m-0.000060000m*state.text.Length;
                        if(ai.budget.remaining_usd!=expected.ToString("F9",System.Globalization.CultureInfo.InvariantCulture))
                            return 29;
                        c.SendAsync("你好",CancellationToken.None,"zh-CN").GetAwaiter().GetResult();
                        if(c.LastRoute!="fixed" || c.SpeechParts!=null ||
                           service.AI("status").Result.ai.budget.remaining_usd!=ai.budget.remaining_usd) return 30;
                        var mini=ai.FindProfile(ai.profile_id);
                        var other=new LocalAiStatus{provider="local",base_url="http://127.0.0.1:11434/v1",
                            input_usd_m="0",output_usd_m="0",max_output_tokens=1024};
                        ai=service.AI("save","local-fixture:4b","0.02",target:other).Result.ai;
                        if(ai.enabled || ai.speech_enabled || ai.profiles.Length!=2 || !ai.ValidProfiles())return 31;
                        ai=service.AI("enable",approval:ai.approval).Result.ai;
                        if(!ai.enabled || ai.speech_enabled || ai.provider!="local")return 32;
                        ai=service.AI("select",profileId:mini.id).Result.ai;
                        if(!mini.Matches(ai) || !ai.enabled || !ai.speech_enabled || !ai.ValidProfiles())return 33;
                    }
                }
                using(var service=new LocalService(0,null)) {
                    if(service.Ready().Result!=null)return 34;
                    using(var c=service.Connect()) {
                        if(c.Mode().Result!="mock")return 35;
                        var ai=service.AI("resume").Result.ai;
                        if(!ai.ValidProfiles() || !ai.enabled || ai.provider!="minimax" || !ai.speech_enabled ||
                            ai.verified || ai.profiles.Length!=2)return 36;
                        var local=Array.Find(ai.profiles,p=>p.provider=="local");
                        ai=service.AI("delete").Result.ai;
                        if(ai.enabled || ai.speech_enabled || ai.has_key || ai.profiles.Length!=1)return 37;
                        ai=service.AI("select",profileId:local.id).Result.ai;
                        if(!local.Matches(ai) || !ai.enabled || ai.speech_enabled)return 38;
                        c.CloudApproved=true;
                        c.ApprovedProvider=ai.provider;
                        var chat=service.Chat("list").Result.chat;
                        if(!chat.Valid() || chat.temporary || !chat.stored || chat.threads.Length!=0)return 42;
                        c.ThreadId=keep=chat.thread_id;
                        c.SendAsync("蓝莓实验的简称定为小蓝。",CancellationToken.None).GetAwaiter().GetResult();
                        if(c.LastHistory!="saved")return 43;
                    }
                }
                using(var service=new LocalService(0,null)) {
                    if(service.Ready().Result!=null)return 44;
                    using(var c=service.Connect()) {
                        if(c.Mode().Result!="mock")return 45;
                        var ai=service.AI("resume").Result.ai;
                        if(!ai.enabled || ai.verified || ai.provider!="local")return 46;
                        c.CloudApproved=true;
                        c.ApprovedProvider=ai.provider;
                        var chat=service.Chat("list").Result.chat;
                        if(!chat.Valid() || chat.thread_id!=keep || chat.turns.Length!=1 || chat.threads.Length!=1 ||
                            chat.turns[0].user!="蓝莓实验的简称定为小蓝。" || chat.turns[0].assistant!="这是本机联测。")return 47;
                        c.ThreadId=keep;
                        c.SendAsync("刚刚说的简称是什么？",CancellationToken.None).GetAwaiter().GetResult();
                        if(c.LastSource!="local" || c.LastHistory!="saved")return 48;
                        chat=service.Chat("new").Result.chat;
                        if(chat.turns.Length!=0 || chat.thread_id==keep)return 49;
                        c.ThreadId=chat.thread_id;
                        c.SendAsync("从头开始测试。",CancellationToken.None).GetAwaiter().GetResult();
                        if(c.LastSource!="local" || c.LastHistory!="saved")return 50;
                        chat=service.Chat("select",keep).Result.chat;
                        if(!chat.Valid() || chat.threads.Length!=2 || chat.turns.Length!=2)return 51;
                        chat=service.Chat("delete",keep).Result.chat;
                        if(chat.threads.Length!=1 || chat.thread_id==keep || chat.turns.Length!=0)return 52;
                        chat=service.Chat("temporary").Result.chat;
                        if(!chat.Valid() || !chat.temporary)return 53;
                        c.ThreadId=chat.thread_id;
                        c.SendAsync("临时记录测试。",CancellationToken.None).GetAwaiter().GetResult();
                        if(c.LastHistory!="temporary" || service.Chat("clear").Result.chat.turns.Length!=0)return 54;
                        ai=service.AI("disable").Result.ai;
                        if(ai.enabled || ai.auto_resume)return 39;
                    }
                }
                using(var service=new LocalService(0,null)) {
                    if(service.Ready().Result!=null)return 40;
                    var ai=service.AI("resume").Result.ai;
                    if(ai.enabled || !ai.Usable || ai.provider!="local" || ai.auto_resume)return 41;
                }
                return 0;
            } catch(Exception e) {Console.Error.WriteLine(e.GetType().Name);return 20;}
        }
    }
}
"""


@unittest.skipUnless(os.name == "nt", "Windows DPAPI")
class PrivateNativeChild(unittest.TestCase):
    def test_native_client_settings(self):
        # Run the actual C# LocalService and Conversation clients against the
        # real integration.entry point in a temporary, offline profile.
        folder = Path(self.enterContext(tempfile.TemporaryDirectory(dir=ROOT/"conversation")))
        (folder/"integration").mkdir()
        wrapper = folder/"integration"/"service.py"
        wrapper.write_text("import sys\nfrom pathlib import Path\nsys.path.insert(0, " + repr(str(ROOT))
                           + ")\nfrom conversation.verify_private_ai_host import child_main\n"
                           + "raise SystemExit(child_main(Path(__file__).parent/'profile'))\n", encoding="utf-8")
        source, exe = folder/"Host.cs", folder/"Host.exe"
        contracts = (ROOT/"desktop/Preferences.cs").read_text("utf-8-sig")
        contracts = contracts[contracts.index("internal sealed class LocalAiStatus"):
                              contracts.index("internal sealed partial class ControlWindow")]
        source.write_text(HARNESS+"\nnamespace Amadeus {\n"+contracts+"\n}\n",encoding="utf-8-sig")
        compiler = Path(os.environ["WINDIR"])/"Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        env = {k: os.environ[k] for k in ("SYSTEMROOT","WINDIR","TEMP","TMP","SYSTEMDRIVE",
                                          "PATH","USERPROFILE","LOCALAPPDATA") if k in os.environ}
        options = dict(cwd=folder,creationflags=subprocess.CREATE_NO_WINDOW,env=env,
                       capture_output=True,stdin=subprocess.DEVNULL,timeout=35)
        result = subprocess.run([compiler, "/nologo", "/platform:x64", "/codepage:65001",
                                 "/r:System.Web.Extensions.dll","/r:System.Net.Http.dll",
                                 f"/out:{exe}", source, ROOT/"desktop/Conversation.cs",
                                 ROOT/"desktop/GsvSequence.cs",ROOT/"desktop/LocalService.cs"], **options)
        self.assertEqual(result.returncode,0,result.stdout.decode(errors="replace")[:500])
        result = subprocess.run([exe], **options)
        self.assertEqual(result.returncode,0)
        self.assertFalse(result.stdout or result.stderr)

    def test_desktop_pipe_isolation(self):
        env = {k: os.environ[k] for k in ("SYSTEMROOT","WINDIR","TEMP","TMP","SYSTEMDRIVE",
                                          "PATH","USERPROFILE","LOCALAPPDATA") if k in os.environ}
        with patch.dict(os.environ, env, clear=True), patch.object(host, "SCRIPT", str(Path(__file__).resolve())):
            child = host.Child(self, "--private-ai", offline=True)
        self.assertIsNone(child.error)
        secret = "sk-" + secrets.token_hex(24)

        def send(op, **values):
            response = child.command("ai."+op, session=child.token, **values)
            self.assertFalse(any(item in json.dumps(response) for item in (secret,child.token,"api_key")))
            self.assertTrue(response["ok"],response.get("error"))
            return response["ai"]

        self.assertEqual(child.http("/v1/status",auth=False)[0],403)
        self.assertEqual(child.http("/v1/ai/save",{"op":"ai.save"})[0],404)
        self.assertEqual(child.command("ai.status").get("error"),"forbidden")
        self.assertEqual(child.command("status").get("error"),"memory_off")
        initial = send("status")
        self.assertFalse(initial["enabled"] or initial["has_key"])
        self.assertEqual(initial["model"],"gpt-6-luna")
        self.assertEqual(initial["budget"]["window"],"cumulative")
        self.assertTrue(initial["budget"]["persistent"])
        self.assertEqual(send("window",window="24h")["budget"]["window"],"24h")
        self.assertEqual(child.http("/v1/cost")[1]["window"],"24h")
        saved = send("save",model="gpt-6-luna",max_output_tokens=256,budget_usd="0.02",api_key=secret)
        self.assertTrue(saved["has_key"])
        self.assertFalse(saved["enabled"])
        self.assertEqual(child.http("/v1/status")[1]["mode"],"offline")
        # Explicit fake approval exercises only the enable switch. A fixed
        # local greeting after enabling must still produce no provider call.
        enabled = send("enable",approval=saved["approval"],credits_confirmed=True,approved=True)
        self.assertTrue(enabled["enabled"])
        self.assertFalse(enabled["verified"])
        self.assertEqual(child.http("/v1/status")[1]["mode"], "configured")
        status, turn = child.http("/v1/turn",{"text":"你好","session_id":"test"})
        self.assertEqual((status,turn["route"],turn["source"]),(200,"fixed","mock"))
        self.assertEqual(send("disable")["budget"]["spent_usd"], "0.000000000")
        self.assertFalse(send("delete")["has_key"])
        self.assertEqual(child.http("/v1/status")[1]["mode"], "offline")
        self.assertTrue(child.command("stop")["ok"])
        child.exited(self)


if __name__ == "__main__":
    if "--private-ai" in sys.argv:
        raise SystemExit(child_main())
    unittest.main()
