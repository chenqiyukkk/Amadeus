# 桌面宿主的双语对话与语音接入

默认静音。输入可以是中文或日语，与声音选择无关。显示层在屏幕底部同时显示中文和日文，不设英文栏。桌面开关、声卡、窗口、游戏模式检测和麦克风仍由宿主拥有。实际桌面 A 使用[独立语音管道和 26 组缓存](GSV_DESKTOP.md)。下文的系统测试音缓存与 Python 会话示例供其他适配器使用。

## 一次请求

[桌面私有服务](../integration/service.py)原有回环鉴权、会话、过期时间和去重规则不变。推荐在 `POST /v1/turn` 或 `POST /v1/chat/stream` 请求中把本轮选择锁定为 `speech_language`。只接受 `ja-JP` 和 `zh-CN`。省略时使用服务默认值 `ja-JP`。旧 `/v1/chat` 仍仅接受 `text` 和 `session_id`，仍返回三个字段。

~~~json
{"text":"你好","session_id":"local-example","speech_language":"zh-CN"}
~~~

最终结果示例（节选）如下。

~~~json
{
  "turn_id": "8dd67cf477a24a3684e44a498237cc41",
  "text": "你好，我是牧濑红莉栖。今天又冒出什么新假设了？",
  "speech_zh": "你好，我是牧濑红莉栖。今天又冒出什么新假设了？",
  "speech_ja": "こんにちは、牧瀬紅莉栖よ。今日はどんな仮説を思いついたの？",
  "subtitles": {
    "zh": "你好，我是牧濑红莉栖。今天又冒出什么新假设了？",
    "ja": "こんにちは、牧瀬紅莉栖よ。今日はどんな仮説を思いついたの？"
  },
  "language": "zh", "speech_language": "zh-CN", "subtitle_position": "bottom",
  "state": "speaking", "action": "wave", "emotion": "curious",
  "cache_id": "greeting", "playback_allowed": true,
  "source": "mock", "fallback": null, "proposal": null
}
~~~

1. `language` 保留为兼容字段 `zh`。校验 `speech_language` 与本轮选择相同，`text == speech_zh == subtitles.zh`，`speech_ja == subtitles.ja`。两栏均为纯文本。`caption` 只提供中文预览。同步显示时等到 SSE `final` 一并呈现两栏。中途报错、过期或序号不符时撤回预览。
2. 仅在用户打开声音、当前轮次仍有效、`playback_allowed=true`、`proposal=null` 且处于活动模式时合成或播放。记忆摘录、待确认的操作提案和中文模式下仅有日语预录的回复均静音。云端仅为自由对话生成一份中日双语结构，模型不能决定声音、缓存路径、宿主行为或是否确认。
3. 系统测试音固定缓存见下表。动态系统音沿用 [Windows 本机适配器](JAPANESE_TTS.md)。`python -B conversation/japanese_tts.py --pipe` 的标准输入只传 `{"speech_zh":"本轮中文"}` 或 `{"speech_ja":"本輪の日本語です。"}`。收到 WAV 后复核轮次。系统测试音与 A 分别管理，不可静默替换。
4. 参考 [LipSync](LIPSYNC.md)，按音频设备的已播放进度打开和关闭嘴型。双语字幕同时出现和撤回。给显示端仅传 `text`、`subtitles`、`state`、`action`、`emotion`、`mouth_open` 六个可视字段，旧三字段页面由宿主做兼容投射。禁止传原始 JSON、音频、路径、提案、轮次编号、用户输入或会话密钥。
5. 对话中断、换语言、换轮、静音、隐私或游戏模式均先让回调失效，立即停播放器、清空队列和两行字幕、闭口并恢复中性表情。按轮取消在途 HTTP 请求、朗读任务和本轮子进程。`/v1/cancel` 可附 `turn_id`。已完成且没有提案的轮次返回 409，不影响客户端停播。等待旧播放器退出再播放下一段。

## 固定问候与桌面结果

| 本机命令 | 用途 |
| --- | --- |
| `python -B conversation/phrase_cache.py --build` | 仅手动预生成缺失的 16 组中日短句。串行合成 32 个 Windows 系统测试音，不打开扬声器。 |
| `python -B conversation/phrase_cache.py --check` | 校验容量、格式、固定台词、音频摘要和语言。无需加载语音引擎。 |
| `python -B conversation/phrase_cache.py --list` | 输出固定元数据数组。按 `cache_id` 与 `speech_language` 索引。仅含静态双语台词和展示字段。 |
| `python -B conversation/phrase_cache.py --pipe` | 以 UTF-8 只送 `{"cache_id":"desktop.done","speech_language":"zh-CN"}`，关闭 stdin，成功返回二进制 WAV。非零退出时只显示字幕。 |

[固定表](fixed_lines.py)包括 `greeting`、`morning`、`welcome`、`goodnight`、`bye`、`thanks`、`wave`、`raise_hand`、`nod`。桌面结果用 `desktop.help`、`desktop.review`、`desktop.local`、`desktop.done`、`desktop.cancelled`、`desktop.failed`、`desktop.results`。**仅宿主在确实看到操作结果后选相应编号。** 不要把文件名、设备状态、窗口标题、操作明细或动态结果送给聊天模型或语音缓存。缓存声明不等于指令。`desktop.review` 若对应待确认提案保持静音。桌面本机确认与实际执行继续走[原有操作协议](../system-actions/Protocol.cs)。

公开固定文本保存在代码中。私有运行目录 `conversation/.voice_cache/` 存储对应 WAV 和双语元数据，限定 `windows-test-v1` 测试音。新机器需手动执行一次 `--build`。缓存缺失或校验失败时记录可用性，禁止尝试云端补齐。单字段旧版系统语音管道也会查固定表，未命中时允许现有本机系统测试音临时合成。严格缓存模式请使用 `phrase_cache.py --pipe`。

## 按需加载与模式切换

可信宿主按 [VoiceSession](voice_session.py) 维护单声道播放会话。示意代码需在拥有该对象的事件循环中调用。

~~~python
from conversation.voice_session import VoiceSession

channel = VoiceSession(system_voice=True)  # 只在用户选定系统测试音时使用
ticket = channel.reserve()
# 此时才发送这一轮请求
audio = await channel.prepare(ticket, final, trigger=local_input)
if channel.is_current(ticket) and audio is not None:
    player.start(audio.pcm, audio.sample_rate)
# 播放回调中按本次的 turn_id 和已播源采样帧数更新
frame = channel.frame(turn_id, played_frames)
visible = channel.display_fields(frame)
# 模式切换时先停真实设备和网页输出，再传入同一个 mode
service.set_activity(mode)
reset = await channel.set_activity(mode)
# 退出时
await channel.aclose()
~~~

`mode` 限 `active`、`game`、`privacy`。`service` 为 `app[server.SERVICE]`。两种暂停模式均拒绝新对话，打断旧生成和播放，清除提案并卸载语音引擎。隐私模式还停用云配置，恢复后要重新确认。接口限可信本机调用，未对网页提供切换端点。宿主若让服务独立运行，须通过自有可信通道通知子进程，或暂停时关闭子进程。宿主还须单独停止手动录音及本地转写。

默认 `VoiceSession()` 静音。Windows 系统语音每次动态合成使用短生命周期子进程，结束立即释放。Python 会话可用 `VoiceSession(loader=load_one, idle_seconds=30)`，`await load_one()` 只返回一个适配器。该对象实现 `await engine.synthesize(single_field, language=locale) -> Audio` 和 `await engine.aclose()`。取消必须清理加载中的资源。不能并用系统测试语音和其他引擎。新增的 `offline.*` 标识仅出现在离线模拟答复中，普通适配器校验文本、动作和情绪后仍按原来的动态流程处理。桌面 A 由 C# 直接管理。
