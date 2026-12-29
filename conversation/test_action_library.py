"""Exercise the bilingual gesture contract without a desktop or network."""
import json
import re
import unittest
from pathlib import Path
from unittest.mock import patch

if __package__:
    from . import gestures, brain
else:
    import gestures
    import brain

ROOT = Path(__file__).resolve().parents[1]
MANIFEST = ROOT / "avatar/offline-stage/ensemble/actions.json"


class ActionLibrary(unittest.IsolatedAsyncioTestCase):
    def test_manifest_matches_grammar(self):
        entries = json.loads(MANIFEST.read_text(encoding="utf-8-sig"))
        self.assertEqual(len(entries), 49)
        self.assertEqual([item["id"] for item in entries], list(gestures.GESTURES))
        self.assertEqual(len(set(gestures.ACTIONS)), 50)
        for entry in entries:
            name = entry["id"]
            with self.subTest(name=name):
                spec = gestures.GESTURES[name]
                self.assertEqual(entry["group"], spec.group)
                self.assertEqual(entry["label"], spec.label)
                self.assertEqual(round(1000 * entry["seconds"]), spec.ms)
                self.assertRegex(spec.label, "^(" + spec.words + ")$")
                self.assertRegex(name, "^[a-z_]+$")
                brain.validate_pair(spec.zh, spec.ja)

    async def test_explicit_cues_never_need_a_model(self):
        adapter = brain.OpenAIBrain()
        adapter.configure(True, credits_confirmed=True, credential="local-fixture")
        cases = [
            ("红莉栖，能不能给我比个心呀？", "heart"),
            ("请先向左边看一下吧", "look_left"),
            ("整理一下刘海", "fix_hair"),
            ("向右边指一指", "point_right"),
            ("转一圈", "spin"),
            ("转个圈给我看看", "spin"),
            ("请原地转一圈", "spin"),
            ("一回転して", "spin"),
            ("くるっと回って", "spin"),
            ("跳一支舞给我看看好吗？", "dance"),
            ("可以跟我击个掌吗", "high_five"),
            ("请伸个懒腰", "stretch"),
            ("做个暂停的手势", "stop_palm"),
            ("请你招手让我过来", "beckon"),
            ("请竖起大拇指", "thumbs_up"),
            ("帮我打打气", "cheer"),
            ("歪一下脑袋", "tilt_head"),
            ("请给我演示一下捂着嘴笑", "laugh"),
            ("我想看你捂脸害羞的样子", "blush"),
            ("向左转头", "look_left"),
            ("转头向右", "look_right"),
            ("把头转向左边", "look_left"),
            ("头转向右侧", "look_right"),
            ("请转头看看右边", "look_right"),
            ("向左边扭一下头", "look_left"),
            ("把刘海整理一下", "fix_hair"),
            ("捋一捋头发", "fix_hair"),
            ("轻轻拨一下刘海", "fix_hair"),
            ("用手比个心", "heart"),
            ("来一段舞蹈", "dance"),
            ("ちょっと、踊ってみて！", "dance"),
            ("紅莉栖、ハートを作ってくれる？", "heart"),
            ("クリス、腕を組んでね。", "cross_arms"),
        ]
        for name, spec in gestures.GESTURES.items():
            cases.extend([
                (spec.label, name),
                ("请给我做个" + spec.label + "的动作。", name),
                ("我想看看你" + spec.label + "，可以吗？", name),
                ("红莉栖，能不能帮我" + spec.label + "一下？", name),
            ])
            for jp in spec.commands.split("|"):
                cases.extend([(jp, name), ("紅莉栖、" + jp + "ください！", name)])
        with patch.object(brain.aiohttp, "ClientSession", side_effect=AssertionError("actual network")):
            for phrase, name in cases:
                with self.subTest(text=phrase, action=name):
                    reply = await adapter.reply(phrase, [])
                    self.assertEqual(reply.action, name)
                    brain.validate_pair(reply.text, reply.speech_ja)
                    self.assertEqual((reply.text, reply.speech_ja),
                                     (gestures.GESTURES[name].zh, gestures.GESTURES[name].ja))
                    self.assertEqual(reply.intent["kind"], "none")
        self.assertEqual(float(adapter.status()["spent_usd"]), 0)

    def test_capability_is_not_an_instruction(self):
        for name, spec in gestures.GESTURES.items():
            for phrase in ["你会" + spec.label + "吗？", "你支持" + spec.label + "这个动作吗？",
                           "你会不会" + spec.label, "你不会" + spec.label + "吗",
                           "你能" + spec.label + "吗？", "你可以" + spec.label + "吗？",
                           *[j + "？" for j in spec.questions.split("|")]]:
                with self.subTest(text=phrase, action=name):
                    reply = brain.fixed_reply(phrase)
                    self.assertIsNotNone(reply)
                    self.assertEqual((reply.action, reply.gesture_hint), ("none", name))
                    self.assertEqual(brain.fixed_reply(re.search("“(.+?)”", reply.text)[1]).action, name)
        for phrase in ("你能做什么动作", "动作列表", "手势清单", "你会多少个动作", "動きの一覧", "何ができるの？",
                       "你能不能告诉我你都有哪些动作", "请把动作库给我看看"):
            with self.subTest(text=phrase):
                reply = brain.fixed_reply(phrase)
                self.assertIsNotNone(reply)
                self.assertIn("49", reply.text)
                self.assertEqual(reply.action, "none")
                self.assertIsNone(reply.gesture_hint)
        groups = {s.group for s in gestures.GESTURES.values()}
        for group in groups:
            reply = brain.fixed_reply(group + "动作有哪些？")
            self.assertEqual(reply.action, "none")
            for spec in gestures.GESTURES.values():
                if spec.group == group:
                    self.assertIn(spec.label, reply.text)

    def test_no_false_demo(self):
        for name, spec in gestures.GESTURES.items():
            label = spec.label
            for phrase in ("请不要" + label, "如果有时间就" + label, "翻译“" + label + "”",
                           "怎么画" + label + "的动作", "同学说，让她" + label,
                           "我不是让你" + label, "他刚才" + label + "了",
                           "不要做动作，只介绍" + label + "的含义"):
                with self.subTest(phrase=phrase):
                    self.assertIsNone(brain.fixed_reply(phrase))
                    self.assertEqual(brain.gesture_hint(phrase), "none")
            with self.subTest(name=name):
                jp = spec.commands.split("|")[0]
                self.assertIsNone(brain.fixed_reply("「" + jp + "」を翻訳して"))
                self.assertEqual(brain.gesture_hint("「" + jp + "」を翻訳して"), "none")
                self.assertEqual(brain.gesture_hint("边" + label + "边解释一下这次实验"), name)
                self.assertEqual(brain.gesture_hint(jp + "、光について教えて"), name)
        for text in ("解释一下惯性", "给我讲一个笑话", "我想看电影", "欢迎来到北京",
                     "帮我查时间", "现在几点了", "看一下时间", "要给同学加油吗？",
                     "先转头再删除文件", "能不能不要再点头了",
                     "我要听音乐", "把这张照片点赞的按钮去掉",
                     "一边拍手一边解释一下声音是怎么产生的", "帮助我写一个比心的代码",
                     "请帮我整理一下头发的照片", "笑话", "再见的日语怎么说", "停下来是什么意思",
                     "左を見ないで", "ダンスしてほしくない", "ハートを作ってと言われた",
                     "我把头转向右边就疼", "你转头向左的时候还是很僵硬", "讨论一下转身的问题", "刘海有点僵", "整理刘海的动画怎么做"):
            with self.subTest(text=text):
                self.assertIsNone(brain.fixed_reply(text))
        for text in ("提醒我半小时后休息", "打开动作列表里的文件"):
            with self.subTest(text=text):
                self.assertIsNone(gestures.local_line(text))
                self.assertEqual(brain.fixed_reply(text).action, "none")
        for text in ("别做动作，先挥手", "先别比心", "拍手的意思是什么", "如果今天晴天，先鞠躬",
                     "你说『向右看』是什么意思？", "不要再挥手了", "不需要你跳舞", "别转圈", "不要原地转一圈", "讨论一下转一圈的问题", "動かないで",
                     "踊らないで", "手を振らないで", "ハートを作ってほしくない",
                     "先向右看，算了", "先点头，还是别动了", "保持静止，讲讲你的实验"):
            with self.subTest(text=text):
                self.assertEqual(brain.gesture_hint(text), "none")

    def test_combination_hints_are_current_and_safe(self):
        for phrase, expected in [
            ("不要挥手，给我比个心", "heart"), ("别比心，点头就好", "nod"),
            ("一边歪头一边讲讲这是什么", "tilt_head"), ("请给我鼓鼓掌，然后说说今天的实验", "clap"),
            ("你别做任何动作，只讲讲怎么敬礼", "none"), ("先别动，讲讲你的研究", "none"),
            ("跳支舞，然后告诉我你喜欢什么", "dance"), ("先向左看，然后解释什么是重力", "look_left"),
            ("你今天过得怎么样", None), ("帮我解释一下光学", None), ("不想听音乐", None),
        ]:
            with self.subTest(text=phrase):
                self.assertIsNone(brain.fixed_reply(phrase))
                self.assertEqual(brain.gesture_hint(phrase), expected)

    def test_no_paths_or_desktop_actions(self):
        for name in ("stroll", "stroll-left", "wear-classic", "recycle", "delete", "open", "admin", "settings",
                     "command", "files", "stop", "repeat", "raise_hand;wave", "dance.wav"):
            with self.subTest(name=name):
                self.assertNotIn(name, brain.ACTIONS)
                self.assertIsNone(gestures.local_line(name))
                with self.assertRaises(ValueError):
                    brain.Reply("测试", name).payload()

    def test_guide_matches_the_entire_catalogue(self):
        guide = (ROOT / "conversation/GESTURES.md").read_text("utf-8-sig")
        for name, spec in gestures.GESTURES.items():
            row = f"| {spec.group} | {spec.label} | {spec.commands.split('|')[0]} | `{name}` |"
            self.assertIn(row, guide)

    async def test_offline_answers_honor_opt_out_and_current_cue(self):
        for adapter in (brain.MockBrain(), brain.OpenAIBrain()):
            for text, expected in [
                ("不要动，解释一下网络延迟", "none"),
                ("不要挥手，我在做实验", "none"),
                ("“比心”在实验中代表什么", "none"),
                ("一边比心一边解释一下网络延迟", "heart"),
                ("请先整理一下刘海，然后告诉我什么是网络延迟", "fix_hair"),
                ("手を振らないで。研究室の話をしよう", "none"),
            ]:
                with self.subTest(adapter=type(adapter).__name__, text=text):
                    reply = await adapter.reply(text, [])
                    self.assertEqual(reply.action, expected)
                    if expected == "none":
                        self.assertEqual(reply.gesture_hint, "none")
                    brain.validate_pair(reply.text, reply.speech_ja)
