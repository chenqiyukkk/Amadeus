"""Public, hand-written bilingual text only. No user input is a filename or an action."""
import re
from dataclasses import dataclass


SPEECH_LANGUAGES = ("ja-JP", "zh-CN")


@dataclass(frozen=True)
class Phrase:
    zh: str
    ja: str
    action: str = "none"
    emotion: str = "neutral"

    @property
    def subtitles(self):
        return {"zh": self.zh, "ja": self.ja}

    def line(self, language):
        if language not in SPEECH_LANGUAGES:
            raise ValueError("unsupported speech language")
        return self.zh if language == "zh-CN" else self.ja


# Only the native host can select an actual desktop outcome after observing it.
PHRASES = {
    "greeting": Phrase("你好，我是牧濑红莉栖。今天又冒出什么新假设了？",
                       "こんにちは、牧瀬紅莉栖よ。今日はどんな仮説を思いついたの？", "wave", "curious"),
    "morning": Phrase("早。今天打算从哪个问题开始？", "おはよう。今日はどの問題から始める？", "wave", "curious"),
    "welcome": Phrase("回来啦。要接着昨天的话题聊吗？", "おかえり。昨日の話の続きをする？", "wave", "curious"),
    "goodnight": Phrase("晚安。剩下的实验明天再做，别熬夜。", "おやすみ。実験の続きは明日よ。夜更かししないでね。", "wave", "concerned"),
    "bye": Phrase("那就回头见。", "じゃあ、またね。", "wave"),
    "thanks": Phrase("突然这么郑重干嘛……好啦，不客气。", "急に改まってどうしたのよ……どういたしまして。", "nod", "embarrassed"),
    "wave": Phrase("嗨，我在这儿。", "やあ、ここにいるわよ。", "wave", "amused"),
    "raise_hand": Phrase("我有一个假设。先听我说完，再反驳也不迟。", "一つ仮説があるの。反論は最後まで聞いてからにして。", "raise_hand", "curious"),
    "nod": Phrase("嗯，推理到这里还说得通。然后呢？", "うん、ここまでは筋が通ってる。それで？", "nod", "curious"),
    "desktop.help": Phrase("可以先看看桌面助手的操作说明。", "まずはデスクトップアシスタントの使い方を見てね。", "nod"),
    "desktop.review": Phrase("先看一下提案，确认权在你手上。", "まず提案を見て。決めるのはあなたよ。", "nod", "serious"),
    "desktop.local": Phrase("这项操作请在桌面助手里确认。我还没做任何改动。", "この操作はデスクトップで確認してね。まだ何も変えてないわ。", "none", "serious"),
    "desktop.done": Phrase("好了，操作完成了。", "はい、操作は終わったわ。", "nod"),
    "desktop.cancelled": Phrase("好，已经取消了。", "わかった、取り消したわ。", "nod"),
    "desktop.failed": Phrase("操作没完成。先看看提示吧。", "操作が完了しなかったわ。表示を確認しましょう。", "none", "concerned"),
    "desktop.results": Phrase("结果出来了，看看吧。", "結果が出たわ。見てみて。", "nod", "curious"),
}

# Static mock replies share the private bilingual voice cache. They never
# trigger a command or influence routing of a free conversation to the cloud.
OFFLINE_PHRASES = {
    "offline.latency_example": Phrase("想象你给朋友发消息，数据在网络里走了半秒。这半秒就是网络延迟。离线只能先举个例子。",
                        "友達に送ったメッセージがネットを通るのに半秒かかったとするわ。その半秒が通信遅延よ。オフラインでは例だけね。", "nod", "serious"),
    "offline.latency": Phrase("网络延迟要看具体场景。我现在离线，没法替你分析这次的原因。",
                        "通信遅延は状況次第よ。今はオフラインだから、今回の原因までは分析できないわ。", "none", "neutral"),
    "offline.review": Phrase("复习累了？好啊，我陪你歇会儿。虽然离线只能说几句，但这几分钟，咱们就不聊考试了。",
                        "復習で疲れたの？ じゃあ、一緒にひと休みしようか。オフラインで少ししか話せないけど、今は試験の話はなしね。", "nod", "concerned"),
    "offline.day": Phrase("今天嘛，你来找我聊天，我还挺高兴的。可惜现在离线，只能先说几句。等联网了，换你讲讲今天的事吧。",
                        "今日？ あなたが話しに来てくれて、ちょっと嬉しいわ。今はオフラインで少ししか話せないけど、つながったらあなたの一日も聞かせて。", "none", "curious"),
    "offline.chat": Phrase("想聊聊啊。我现在离线，只能回几句固定的话。等连上了，再慢慢说吧。",
                        "話したいのね。今はオフラインで決まった返事しかできないの。つながったらゆっくり話しましょう。", "none", "neutral"),
    "offline.explain": Phrase("这个问题得展开讲。我现在离线，要连上对话服务才能具体回答。",
                        "それは詳しい説明が必要ね。今はオフラインだから、接続してから答えるわ。", "none", "serious"),
    "offline.record_missing": Phrase("没查到相关记录。给我一个关键词？",
                        "記録には見当たらないわ。手がかりをくれる？", "none", "curious"),
    "offline.intro": Phrase("我是牧濑红莉栖，研究脑科学。你也对这个感兴趣？",
                        "牧瀬紅莉栖よ。脳の研究をしてるの。あなたも興味あるの？", "none", "curious"),
    "offline.time": Phrase("你说时间机器？那我先问一句，你打算怎么验证？",
                        "タイムマシン？ じゃあ一つ聞くけど、どうやって確かめるつもり？", "raise_hand", "serious"),
    "offline.experiment": Phrase("先别急着下结论。实验条件和上次一样吗？",
                        "結論を急がないで。実験の条件は前と同じだったの？", "raise_hand", "curious"),
    "offline.lunch": Phrase("已经中午了？等我把这一行写完就一起去。",
                        "もうお昼？ この一行を書き終えたら、一緒に行くわ。", "nod", "amused"),
    "offline.name": Phrase("都说了叫我红莉栖就好……你是故意的吧？",
                        "紅莉栖でいいって言ったでしょ……わざとやってるの？", "none", "embarrassed"),
    "offline.heard": Phrase("消息收到了。嗯，你接着说。",
                        "メッセージは届いてるわ。うん、続けて。", "nod"),
    "offline.rest": Phrase("先休息一下。实验可以重来，睡眠可不能一直欠着。",
                        "少し休んだら？ 実験はやり直せても、寝不足は放っておけないわ。", "nod", "concerned"),
    "offline.weather": Phrase("我现在离线，查不到实时天气。",
                        "今はオフラインだから、天気は確認できないわ。"),
    "offline.fallback": Phrase("嗯，我在听。现在是离线模式，复杂的问题先记在实验笔记上吧。",
                        "ええ、聞いてるわ。今はオフラインだから、難しい話はひとまず実験ノートにね。"),
}

_TRIGGERS = {
    "greeting": ("你好", "您好", "嗨", "你好红莉栖", "红莉栖你好", "hello", "hi", "打招呼", "打个招呼", "こんにちは", "やあ", "こんばんは"),
    "morning": ("早", "早安", "早上好", "おはよう", "おはようございます"),
    "welcome": ("我回来了", "ただいま"),
    "goodnight": ("晚安", "おやすみ", "おやすみなさい"),
    "bye": ("再见", "拜拜", "またね", "さようなら"),
    "thanks": ("谢谢", "谢谢你", "ありがとう", "ありがとうございます"),
    "wave": ("挥手", "挥挥手", "挥个手", "挥挥手吧", "挥挥手吗", "招手", "手を振って", "手を振ってください"),
    "raise_hand": ("举手", "抬手", "举个手", "举一下手", "手を挙げて", "手を上げて", "手を挙げてください"),
    "nod": ("点头", "点点头", "点个头", "点一下头", "うなずいて", "頷いて", "うなずいてください"),
    "desktop.help": ("桌面助手", "桌面操作", "系统操作", "デスクトップアシスタント"),
}
_INDEX = {text: key for key, lines in _TRIGGERS.items() for text in lines}
# A conservative safety net for basic command phrasing missed by a host.
# No command is executed and no dynamic text is interpolated into a fixed line.
_DESKTOP = re.compile(
    r"^(?:打开|关闭|启动|卸载|删除|关机|重启|静音|取消静音|清空|整理桌面|演示整理|撤销整理|"
    r"切换窗口|最小化|最大化|恢复窗口|播放音乐|暂停播放|下一首|上一首|专注模式|休息模式|"
    r"(?:查看|调整|调高|调低|设置|列出|预览|查询|显示|把|将|添加|取消|设个|开启|停止|搜索|移动|复制|整理|清理|扫描|恢复|撤销)"
    r".{0,40}(?:音量|声音|亮度|设置|桌面|窗口|图标|计时器|提醒|备忘|文件|应用|软件|目录|程序|操作记录|快捷方式|回收站)|"
    r"音量|亮度|计时器|提醒我|帮我计时|桌面助手|操作记录|操作日志|系统设置|"
    r"明るさ|画面設定|ディスプレイ設定|サウンド設定|設定を|デスクトップ|タイマー|リマインダー|"
    r"ウィンドウ|ミュート|再起動|シャットダウン|.*(?:を開いて|を閉じて|を削除して|を起動して)$)"
)


def match_phrase(text):
    word = re.sub(r"^(?:请你?|帮我|麻烦你?|能不能|给我)\s*", "", text.casefold().strip())
    word = word.rstrip("！!。？?~～. ").strip()
    return _INDEX.get(word) or ("desktop.local" if _DESKTOP.match(word) else None)


_LANG = r"(?:普通话|中文|汉语|国语|日语|日文|日本語|中国語)"
_LEAD = re.compile(r"^(?:(?:牧濑)?红莉栖[，,]?)?(?:(?:那(?:么)?|然后|现在)[，,]?)?(?:请问|请|麻烦)?(?:你(?!好))?")
_ABILITY = re.compile(r"(?:能不能|可不可以|能否|会不会|会|能|可以)(?:说|讲|用)(" + _LANG + r")(?:说话|聊天)?")
_INTRO = re.compile(_ABILITY.pattern + r"[吗么][？?，,。]+")
_TRIAL = re.compile(r"(?:说|讲|用|来|念|读)(?:说|讲|一?下|一?句|几句|两句|一点|点|一?段)?" + _LANG +
                    r"(?:说话|聊天|说一?句|说一?下|说说?|讲一?句)?(?:[，,]?(?:给我|让我)?(?:试一?下|试一?试|听一?下|听听?|看看)){0,2}")
_EXAMPLE = re.compile(r"(?:用|以)" + _LANG + r"(?:跟我|和我|给我|帮我)?(.+)")
_READ = re.compile(r"(.+)[（(](?:请)?用?" + _LANG + r"(?:读|说|念|复述|朗读|回答|回复|播报)(?:出来|一?遍|一?下)?[）)]")


def spoken_example(text):
    """Short, entirely local replies. Never copy arbitrary quoted input to TTS."""
    if len(text) > 100:
        return None
    word = _LEAD.sub("", re.sub(r"\s+", "", text).rstrip("！!。？?~～."))
    if intro := _INTRO.match(word):
        word = _LEAD.sub("", word[intro.end():])
    if word.startswith(("不会", "不能")) and word.endswith(("吗", "么")):
        word = word[1:]
    word = re.sub(r"(?:吧|呀|啊|呗|呢|嘛|好吗|可以吗|吗|么)$", "", word)
    # Demonstrate in the requested language immediately, without waiting for
    # the synthesizer. A subsequent trial uses the distinct cached greeting.
    if _ABILITY.fullmatch(word):
        return "offline.intro", OFFLINE_PHRASES["offline.intro"]
    word = re.sub(r"^(?:能不能|可不可以|能否|会不会|会|能|可以|我想听你|试着)?(?:给我|帮我|跟我|和我)?", "", word)
    if _TRIAL.fullmatch(word):
        return "greeting", PHRASES["greeting"]
    match = _EXAMPLE.fullmatch(word) or _READ.fullmatch(word)
    if not match:
        return None
    request = match[1]
    if re.fullmatch(r'(?:说|讲|念|读|复述|朗读)?(?:一?下|一?句|一?遍)?[：:]?[“「"‘]?(?:你好|您好|こんにちは)[”」"’]?', request):
        return None, Phrase("你好！", "こんにちは！", "wave", "amused")
    if re.fullmatch(r"(?:打(?:个)?招呼|问个好)", request):
        return "greeting", PHRASES["greeting"]
    if re.fullmatch(r"(?:介绍(?:一?下)?你?自己|(?:做|来)?(?:一?个|一?下)?自我介绍)", request):
        return "offline.intro", OFFLINE_PHRASES["offline.intro"]
    if re.fullmatch(r"(?:来|说|讲)一?个(?:冷)?笑话", request):
        return None, Phrase("实验室里谁最冷静？离心机。被人转得团团转，还能把事情分得一清二楚。",
                            "研究室で一番冷静なのは？ 遠心機よ。あんなに振り回されても、きっちり分けてくれるんだもの。", "wink", "amused")
    return None


def describe(key, language="ja-JP"):
    """Local cache metadata for a trusted host. Never commit a desktop effect."""
    if key not in PHRASES or language not in SPEECH_LANGUAGES:
        raise ValueError("unknown fixed line")
    phrase = PHRASES[key]
    return dict(cache_id=key, subtitles=phrase.subtitles, speech_language=language,
                text=phrase.zh, speech_zh=phrase.zh, speech_ja=phrase.ja,
                language="zh", subtitle_position="bottom", action=phrase.action,
                emotion=phrase.emotion, state="speaking", source="mock", proposal=None,
                playback_allowed=True, fallback=None)
