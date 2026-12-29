# 本地口型、中日双语字幕与朗读语种选择

[lipsync.py](lipsync.py) 供可信宿主在本地调用。播放器提供已经实际播出的采样帧数，模块据此生成口型和字幕状态。它不打开音频设备、不联网、不读写文件。PCM 仅保留在正在播放的对象中，结束或取消时释放该引用。Python 3.11+ 标准库即可运行，遵循随 Python 提供的 PSF 许可。没有附带音色、模型和第三方音频。

## 交给宿主的数据

每个输出声道使用一个 `LipSync` 实例。向 `POST /v1/turn` 或 `POST /v1/chat/stream` 提交请求时，可用 `speech_language` 选择 `zh-CN` 中文或 `ja-JP` 日语。宿主取前者的 JSON 对象或后者的 `final` 事件数据，始终在底部显示两行字幕。不能用临时 `caption` 或旧版三字段回复启动口型。每次播放必须有唯一的 `turn_id`。

示例数据与合成测试一致。

```json
{
  "turn_id": "bbd5a9458390449b8ddd06b160a8c30e",
  "text": "你好，今天想聊什么？",
  "speech_zh": "你好，今天想聊什么？",
  "speech_ja": "こんにちは。今日は何を話そうか？",
  "subtitles": {
    "zh": "你好，今天想聊什么？",
    "ja": "こんにちは。今日は何を話そうか？"
  },
  "language": "zh",
  "speech_language": "ja-JP",
  "playback_allowed": true,
  "subtitle_position": "bottom",
  "action": "wave",
  "state": "speaking",
  "emotion": "curious",
  "source": "mock",
  "fallback": null,
  "proposal": null
}
```

中文 `text`、`speech_zh` 和 `subtitles.zh` 必须完全相同。日文 `speech_ja` 与 `subtitles.ja` 也必须完全相同。模块核对两种文字的基本字形、字段对应和朗读语种，无法自动证明翻译语义一致。旧版双语回复缺少 `speech_zh` 或 `subtitles` 时，分别由 `text`、`speech_ja` 补齐。旧回复缺少 `speech_language` 时按日语处理。

**先检查朗读许可。** `playback_allowed` 如存在，必须是布尔值 `true`。带操作提案或明确禁止朗读的本地记忆摘录不得送入合成器或播放器。传入服务的完整原始回复，切勿删除限制字段。只将 `speech_target` 选出的对应语句交给已授权的本地合成器，或匹配相同语种、相同文本的本地片段。

只把与本次朗读匹配的完整、单声道、有符号 16 位小端 PCM 样本传给模块。采样率可为 8,000 至 96,000 Hz。若源文件是 WAV，先由宿主验证格式并取出样本数据，传入的字节不能含文件头。原始 PCM 无法自行证明声道数、采样率和朗读内容，需要宿主确保一致。

## 调用顺序

以下代码展示一次播放的接线方式。`final`、`local_pcm` 和播放游标由宿主提供。`local_pcm` 只从本地获取匹配语音，返回样本字节与采样率。

```python
from conversation.lipsync import LipSync

sync = LipSync()                     # 创建输出声道时
ticket = sync.reserve()              # 提交本轮对话之前，绑定后续异步结果

def prepare(final, ticket, local_pcm):
    try:
        target = sync.speech_target(final, ticket=ticket)
        if target is None:
            return None
        locale, line = target
        pcm16, rate = local_pcm(locale, line)
        if sync.start(final, pcm16, rate, ticket=ticket):
            # 由宿主启动播放器，并把此编号绑定到播放回调
            return final["turn_id"], pcm16, rate
    except (ValueError, OSError):
        sync.cancel_pending(ticket)
    return None

def on_playback_position(turn_id, played_frames):
    frame = sync.frame(turn_id, played_frames)
    return sync.display_fields(frame)
```

| 本地调用 | 宿主处理 |
| --- | --- |
| `ticket = sync.reserve()` | 请求前调用，立即作废此前的票据和播放状态。若旧音频还在播，先停掉旧播放器并处理旧轮的重置帧。票据只在本进程内使用。 |
| `sync.speech_target(final, ticket=ticket)` | 合成前调用。返回 `(语种, 朗读文本)`，并绑定本轮编号、语种与两栏字幕。之后修改任一项都会被拒绝。旧票据返回 `None`。禁止播放或字段不匹配时抛出 `ValueError`。 |
| `sync.cancel_pending(ticket)` | 在等候回复或合成期间取消。当前待用票据返回 `True`，已经失效或使用过的返回 `False`。 |
| `sync.start(final, pcm16, rate, ticket=ticket)` | 当前票据返回 `True`，只绑定数据。旧票据或重放返回 `False`，此时不得启动播放。无效字段或音频格式抛出 `ValueError`。 |
| `sync.frame(turn_id, played_frames)` | 输入本轮从零开始累计已播放的**源采样帧数**。零位置、重复、倒退或旧编号返回 `None`，维持当前界面。越过末尾按自然结束处理。 |
| `sync.cancel(turn_id)` | 用户打断时调用。宿主同时停止实际音频并清空队列。当前轮返回一次重置帧，旧编号返回 `None`。 |
| `sync.stop(turn_id)` | 设备停止、输出失败或中途退出时调用。重置效果与取消相同。 |
| `sync.display_fields(frame)` | 在本地绘制前传入本实例最新的原始帧。过期帧、复制品、其他实例的帧和 `None` 均返回 `None`。 |

可在界面刷新时读取播放游标。若设备有重采样，按 `已播放设备帧数 × 源采样率 // 设备采样率` 换算。已写入缓冲区的帧数、请求耗时和字幕字符数都不能替代播放游标。若界面异步排队，绘制前还需比对当前 `turn_id`，丢弃队列里上一轮的旧帧。

## 显示和动作

- 本地帧保留 `turn_id`、`event`、`state`、`text`、`speech_zh`、`speech_ja`、`speech_language`、`subtitles`、`language`、`subtitle_position`、`emotion`、`action`、`mouth_open`、`played_frames` 和 `total_frames`。所有帧固定为 `language="zh"`、`subtitle_position="bottom"`。
- 首次报告已播位置且尚未播完时，`event=start`、`state=speaking`。底部第一行显示中文 `subtitles.zh`、第二行显示日文 `subtitles.ja`，两行均以纯文本渲染。按 `emotion` 设置表情，只在这一帧触发一次动作。后续 `event=frame` 保持双语文本与表情，`action=none` 表示无需重复触发。
- `mouth_open` 范围为 0 到 1。只读已播末尾最多 20 毫秒的样本，计算均方根振幅。低于满幅的 0.8% 时闭嘴，达到 20% 时完全张开，中间线性映射。静音期间字幕仍保留。同步精度为整句字幕与振幅口型，不含逐字时间戳或音素级口型。
- `event=end`、`cancel` 或 `stop` 都会返回 `state=idle`、空的 `text`、`speech_zh`、`speech_ja` 和 `speech_language`、两行空字幕、中性表情、无动作及闭嘴状态。若第一次读取位置时已经播完，只会得到结束帧。
- 旧版角色页的 `amadeus:state` 只接受 `state`、`action`、`text` 三个字段。接入时由宿主在开始和结束时选择这些字段派发，按渲染器支持的独立接口更新口型及表情。直接把整个返回对象发往旧页面会与其字段约束冲突。

宿主只向本地显示层提供 `display_fields` 返回的六个字段，即 `text`、`subtitles`、`action`、`emotion`、`state`、`mouth_open`。异步界面应先在本地排队原始帧，绘制时再取最新可视字段。禁止向 WebView 转发 `speech_zh`、`speech_ja`、`speech_language`、`turn_id`、`proposal`、缓存标识、PCM 或整个帧对象。字幕内容只限本地用户可见的回复，页面不应上传字幕或将其插为 HTML。

```python
# 用户打断时由宿主先停播，再立即绘制重置帧
idle = sync.display_fields(sync.cancel(turn_id))
if idle is not None:
    render_local(idle)
```

## 已验证范围

根目录执行 `python -B -S -m unittest -v conversation.test_lipsync`，或 `python -B -S conversation/test_lipsync.py`。本机 15 项测试通过，包含双语配对、语种选择、旧协议兼容、禁播、显示字段隔离、振幅与静音、轮询频率、边界及重复帧、换轮、取消和停播。

另用内存请求分别调用了服务的 `/v1/turn` 和 `/v1/chat/stream` 处理函数。两个入口各测中文与日语，共四种离线组合，均可绑定 PCM、显示匹配的双语帧并取消。测试仅在内存中构造非音乐的 PCM 电平块，没有发声。未接实际声卡、语音合成器或角色渲染器，未验证设备延迟及真实听感。
