"""Synthetic prompts and PCM only. Never contact a provider."""
import json
import re
import unittest
from pathlib import Path
from unittest.mock import patch

if __package__:
    from . import brain, test_lipsync as audio
else:
    import brain
    import test_lipsync as audio


class Gestures(unittest.IsolatedAsyncioTestCase):
    def test_renderer_contract_including_voice(self):
        avatar = Path(__file__).resolve().parents[1] / "avatar"
        renderer = avatar / "kurisu2d/motion.js"
        table = re.search(r"const durations=\{([^}]+)\}", renderer.read_text("utf8"))[1]
        self.assertEqual(set(re.findall(r"(\w+):", table)), {
            "none", "wave", "raise_hand", "nod", "explain", "ponder", "shrug", "cheer",
            "hands_on_hips", "wink", "shake_head", "bow"})
        ensemble = avatar / "offline-stage/ensemble"
        actions = json.loads((ensemble / "actions.json").read_text("utf-8-sig"))
        page = (ensemble / "cues.js").read_text("utf-8-sig")
        table = re.search(r"const\s+durations\s*=\s*\{([^}]+)\}", page)[1]
        clips = {key: float(value) for key, value in
                 re.findall(r"""['"]?(\w+)['"]?\s*:\s*([\d.]+)""", table)}
        expected = {"none": 0, **{a["id"]: a["seconds"] for a in actions}}
        self.assertEqual(clips, expected)
        self.assertEqual(set(brain.ACTIONS), set(clips))
        for name in clips:
            with self.subTest(action=name):
                sync = audio.LipSync()
                self.assertTrue(sync.start(audio.reply(action=name), audio.pcm(0, 1000), audio.RATE,
                                           ticket=sync.reserve()))

    async def test_commands_and_capabilities_stay_local(self):
        adapter = brain.OpenAIBrain()
        adapter.configure(True, credits_confirmed=True, credential="local-fixture")
        examples = {
            "红莉栖，你能不能双手叉腰给我看看呀？":"hands_on_hips",
            "能给我摇个头吗":"shake_head", "可以朝我挥挥手吗？":"wave", "你眨一只眼给我看嘛":"wink",
            "请你举一下手吧":"raise_hand", "那就点点头吧":"nod", "能不能耸耸肩":"shrug",
            "能给我打打气吗":"cheer", "请来个鞠躬吧":"bow", "做一个托腮思考的动作":"ponder",
            "做个摊掌讲解的动作":"explain", "ウインクして！":"wink",
            "你会叉腰吗？":"none", "你能做哪些动作？":"none", "你能换装吗":"none",
            "你会走路吗？":"none", "你可以做什么动作呀？":"none",
            "你能左右走吗":"none", "你能连续做动作吗":"none","你会先向左走再向右走吗":"none",
            "叉腰呢":"hands_on_hips", "点头呢":"nod",
            "你不会叉腰吗？":"none", "你是不是不会眨眼？":"none", "你能不能走路？":"none",
            "你能动吗？":"none", "你会点头和摇头吗？":"none", "你能不能换装？":"none",
            "你能告诉我你会哪些动作吗？":"none", "小助手，你能做出哪些动作呢？":"none",
            "你可以做出叉腰的动作吗？":"hands_on_hips", "你试试做个叉腰的姿势呢":"hands_on_hips",
            "能做个动作给我看看吗？":"wink", "你能不能做一些动作？":"none",
        }
        with patch.object(brain.aiohttp, "ClientSession", side_effect=AssertionError("unexpected network")):
            for text, action in examples.items():
                with self.subTest(text=text):
                    reply = await adapter.reply(text, [])
                    self.assertEqual(reply.payload()["action"], action)
                    brain.validate_pair(reply.text, reply.speech_ja)
                    self.assertNotRegex(reply.text, "没有身体|做不到|离线|不会")
                    if "什么动作" in text or "哪些动作" in text:
                        for label in ("叉腰","走","摇头","眨眼","常服"):
                            self.assertIn(label, reply.text)
        self.assertEqual(float(adapter.status()["spent_usd"]), 0)

    def test_mixed_requests_are_not_swallowed(self):
        for text in ("边叉腰边解释一下惯性", "眨眨眼，然后说说水为什么会结冰", "先摇头，再说说为什么",
                     "你会写一个挥手的例子吗", "我想知道你为什么不摇头", "别叉腰，给我点头", "他说“给我叉腰”",
                     "不要摇头，给我讲讲引力", "不同文化的点头都表示同意吗？", "如果你会飞就眨眼"):
            with self.subTest(text=text):
                self.assertIsNone(brain.fixed_reply(text))
                body = brain.request_body("fixture",text,[],"zh",256)
                self.assertEqual(json.loads(body["input"])["message"],text)
                self.assertNotIn(text,body["instructions"])

    def test_hints_apply_only_to_the_current_request(self):
        for text, expected in [
            ("边叉腰边解释一下惯性", "hands_on_hips"),
            ("边叉腰边解释一下什么是惯性", "hands_on_hips"),
            ("请一边挥手一边给我解释什么是量子纠缠", "wave"),
            ("你能不能先对我眨个眼，再告诉我什么是光？", "wink"),
            ("给我眨个眼，然后说说如果明天下雨怎么办", "wink"),
            ("叉着腰告诉我为什么要写实验报告", "hands_on_hips"),
            ("跟我挥挥手，再讲讲昨天的实验", "wave"),
            ("解释完相对论，最后给我眨个眼", "wink"),
            ("请不要一边摇头一边解释","none"),
            ("请把“给我眨眼”翻译成日语","none"),
            ("假如实验结束，就挥挥手","none"),
            ("不要做任何动作，讲讲光学","none"), ("不要挥手，点头就好","nod"),
            ("挥手这两个字怎么读","none"), ("能讲讲挥手这种动作吗？","none"),
            ("你要是同意，就点头","none"), ("这是歌词，不要动","none"),
            ("我让她说，给我眨眼","none"),
            ("别再点头了，给我挥手就行","wave"),
            ("你能一边摇头一边告诉我你为什么不同意吗？","shake_head"),
            ("眨眨眼，然后说说水为什么会结冰","wink"),
            ("给我摇摇头，顺便解释一下重力","shake_head"),
            ("不要叉腰，别做任何动作，只解释一下重力","none"),
            ("别挥手，我在问挥手的含义","none"), ("别叉腰，给我点头","nod"),
            ("他说“给我叉腰”","none"), ("如果你会飞就眨眼","none"),
            ("怎么画双手叉腰？","none"), ("摇头是什么意思？","none"),
            ("能给我解释一下网络延迟吗？",None), ("今天的工作做完了！",None)
        ]:
            with self.subTest(text=text):
                self.assertEqual(brain.gesture_hint(text), expected)
        past = [{"user":"给我摇头", "assistant":"嗯。"}]
        self.assertEqual(brain.gesture_hint("今天天气怎么样？"),None)
        self.assertNotIn("给我摇头",brain.request_body("fixture","天气好吗",[],"zh",256,
                                                        recent_turns=past)["instructions"])

    def test_capability_examples_can_be_spoken_verbatim(self):
        from_actions = brain.ACTIONS[1:]
        for action in from_actions:
            with self.subTest(action=action):
                label = re.search(action + r"=([^、，]+)", brain.GUIDE)[1]
                answer = brain.fixed_reply("你会"+label+"吗")
                self.assertEqual((answer.action, answer.gesture_hint), ("none",action))
                example = re.search("“(.+?)”",answer.text)[1]
                self.assertEqual(brain.fixed_reply(example).action,action)
        for unrelated in ("你会叉腰和后空翻吗", "你会飞吗", "你会叉腰吗？如果会，为什么刚才不行？",
                          "你能做什么工作", "点头是什么含义？", "你会用代码实现摇头吗？"):
            with self.subTest(unrelated=unrelated):
                self.assertIsNone(brain.fixed_reply(unrelated))
