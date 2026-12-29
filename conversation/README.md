# Amadeus 本机对话

**在桌面设置中打开「AI 模型」**，可保存、切换或删除最多 16 个本机加密配置。保存后保持离线，选择「启用并记住」后会在启动时恢复上次选中的模型及其授权。「切回离线」取消该模型的自动启用。测试单独确认，启动时不会发送测试请求。费用跨模型累计，重启、换密钥或删除历史不会重置。详见[设置与安全接入](AI_SETTINGS.md)、[周期选择、未确认费用与恢复](BUDGET_RECOVERY.md)和[离线原因与恢复](DIALOGUE_HOST.md)。

**桌面会话会在本机加密保存。** 下次启动可接着聊，也能新建、切换、清空或删除会话。模型只会收到当前会话中同一模型配置的最近 8 轮有效问答，最多 2400 字。临时聊天不写聊天记录，也不读写长期记忆。临时模式下用已启用的模型聊天，仍会把当前消息和该临时会话中适用的上下文发给模型。详见[会话、隐私与使用限制](CHAT_HISTORY.md)。

**只想让 A 读出输入的文字**，双击 [Start-Read-Aloud.cmd](Start-Read-Aloud.cmd)，在[本机朗读页](http://127.0.0.1:18766/)输入中文或日语。独立接口 `POST /v1/audio/speech` 支持 WAV 和分段播放，详见[用法与实测](READ_ALOUD.md)。

**已接入试听选中的 A。** 打开 [Amadeus](../Start-Amadeus.cmd)，右键托盘图标，在“本机朗读”中选择“日语 · 红莉栖（A）”或“普通话 · 红莉栖（A）”。本机朗读初始为静音，另行授权的 MiniMax 朗读会随模型恢复。见[本机缓存、分段播放和实测](GSV_DESKTOP.md)。

在项目根目录打开 PowerShell，使用 Python 3.11 或更高版本单独启动开发服务。下方命令默认离线、静音、无持久化。服务不打开窗口，不注册开机启动，不采集麦克风，也没有执行系统命令的接口。

~~~powershell
python -B conversation/server.py
~~~

出现 `http://127.0.0.1:18765` 即已启动。可试发“你能做哪些动作”“请举手”“你能不能叉个腰给我看看”。[动作清单和问法](GESTURES.md)包含仅完整桌面支持的走动、换装和连续追问。停止服务用 Ctrl+C。端口被宿主占用时改用 `--port 0`，下方示例改填实际端口。

**中文或日语输入，普通话或日语朗读，底部同时显示中日字幕。** 语气参考 2011 年版《命运石之门》第 2 至 5 集红莉栖本人参与讨论和做实验时的日常交流。场景参考来自[万代频道分集简介](https://www.b-ch.com/titles/2985/)。离线使用自写短句，不包含动画录音。云端未启用。

[桌面子进程](../integration/service.py)自建带身份验证的本机服务，按已保存的授权使用所选模型。[桌面客户端](../desktop/Conversation.cs)通过 `/v1/turn` 接收完整回复，兼容路径 `/v1/chat` 仍保留三个字段。直接启动本模块不改变桌面进程。集成说明见[双语宿主接入](HOST_VOICE.md)，授权片段目录及标注见[素材审核](VOICE_DATASET.md)。

用户从第 02 至 05 集的 39 段日语对白候选中[确认保留 36 段](EPISODE_REVIEW.md)。这批文件独立保管，不自动进入桌面播放或语音训练。

[本机中日双语盲听](voice_data/ab/listen/index.html)使用同一段参考音，另 35 段用于离线音色对照。见[试听说明与实测](voice_data/ab/README.md)。试听页与桌面应用分开运行。

如果缺少 aiohttp，可在模块内单独建环境。以下安装步骤需要网络，已有依赖时跳过。

~~~powershell
python -m venv conversation/.venv
.\conversation\.venv\Scripts\python.exe -m pip install -r conversation/requirements.txt
.\conversation\.venv\Scripts\python.exe -B conversation/server.py
~~~

### 手动验证

在另一个 PowerShell 里调用本机服务。用 UTF-8 字节发送中文可兼容 Windows PowerShell 5.1。

~~~powershell
$base = 'http://127.0.0.1:18765'
Invoke-RestMethod "$base/health"
$sid = [Guid]::NewGuid().ToString('N')
$body = @{ text = '你好'; session_id = $sid } | ConvertTo-Json -Compress
$reply = Invoke-RestMethod "$base/v1/chat" -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body))
$reply
~~~

期望得到 `wave`、`speaking` 和“你好，我是牧濑红莉栖。今天又冒出什么新假设了？”。启动命令和端口由桌面集成层管理，本模块没有改动桌面启动项。

## 供桌面端接入

| 接口 | 请求 | 成功返回 |
| --- | --- | --- |
| `GET /health` | 无 | `{"status":"ok","provider":"mock","memory":"off","clips":"off"}` |
| `POST /v1/chat` | `{"text":"你好","session_id":"demo"}` | `{"text":"你好，我是牧濑红莉栖。今天又冒出什么新假设了？","action":"wave","state":"speaking"}` |
| `POST /v1/cancel` | `{"session_id":"demo"}` | `{"cancelled":true}` 表示已中断生成或请求停止该会话的片段。没有可取消内容时是 `false` |

- POST 仅接受 UTF-8 `application/json`，正文上限 32 KiB。只接受表中字段，拒绝重名、额外字段和空白值。`text` 最多 2,000 个字符，`session_id` 最多 128 个字符。中日两栏各最多 240 个字符。动作仅限[表演清单](GESTURES.md)和 `none`。字幕应作纯文本显示。
- 同一会话新输入中断上一轮。客户端可取消 HTTP 请求，或用 `/v1/cancel` 明确打断。显式取消按会话作用，务必在发送新一轮前完成取消，也可直接发新消息。界面保留本地轮次编号并丢弃旧响应。不同会话独立生成，最多同时 16 轮。
- `speaking` 表示开始呈现字幕与动作。界面自行恢复空闲。已成功提交的回复即使中途停播也会保留完整文字。当前没有逐字播放进度或已听内容回传。桌面端只需解析原有三个返回字段，若要在返回后立即停播，需再调取消接口。
- `--timeout 20` 限制单轮检索及生成，单位秒，可选 0.05 到 120。正文读取另限 5 秒。`--port 0` 可选空闲端口并在标准输出首行报告地址，仅用于独立测试。绑定失败会退出，不抢占已有进程。
- 接口错误形如 `{"error":"cancelled"}`。400 表示参数有误，403 表示来源或 Host 被拒绝，404/405 表示路径或方法不支持，408 表示读取超时，409 表示生成被替换或取消，413/415 表示正文过大或格式不支持，429 表示本机并发已满，502 表示上游异常或输出无效，504 表示生成超时。
- 仅绑定 IPv4 回环。通过桌面原生 HTTP 客户端调用，不给跨站网页开放 CORS。回环端口没有本机进程身份验证，同一台电脑上的其他程序仍能调用。仅在可信的个人环境里启用联网或记忆。`/health` 只报告运行模式，不会发起云探测。

### 新的逐轮接口和字幕流

旧 `POST /v1/chat` 保持三个返回字段。下面两个 POST 接受同样的 `text` 和 `session_id`。可另传 `speech_language`，仅 `zh-CN` 和 `ja-JP`。兼容默认日语，独立服务可用 `--speech-language zh-CN` 更改默认值。还可同时附 `request_id` 和 `expires_at_ms`。前者为 1 至 64 位英文字母、数字、短横线或下划线，后者为当前时间之后 60 秒内的 Unix 毫秒时间戳。单进程按会话去重到过期。重放、过期、跨云端切换的旧请求和读完正文时已被后来轮次取代的请求均拒绝，返回 409。宿主也应本地编号，在下一轮启动时清除上轮字幕，不再接受旧回调。

| 入口 | 宿主处理 |
| --- | --- |
| `POST /v1/turn` | 一次性完整 JSON。含 `turn_id`、`subtitles`、`speech_zh`、`speech_ja`、`speech_language`、`playback_allowed`、`cache_id`、`subtitle_position`、`language`、`emotion`、`source`、`fallback`、`proposal` |
| `POST /v1/chat/stream` | SSE 流。每个 `caption` 含 `delta`、`turn_id` 和 `preview=true`。`final` 携带同一轮的完整结果。`error` 携带错误码，之后无 final |
| `GET /v1/cost` | 只读本地状态。独立服务展示模式、单价、示例、本次已用、在途预留、未核实及剩余估算。纯 mock 宿主只返回离线状态与零支出 |
| `GET /v1/status` | 版本 1。区分纯离线、尚未确认额度、密钥不可用、已配置待验证、已有有效响应和暂停。只返回状态、在途数与上下文策略，不发探测请求 |

~~~powershell
$body = @{ text = '请预览声音设置'; session_id = $sid } | ConvertTo-Json -Compress
Invoke-RestMethod "$base/v1/turn" -Method Post -ContentType 'application/json' -Body ([Text.Encoding]::UTF8.GetBytes($body))
Invoke-RestMethod "$base/v1/cost"
~~~

- `--language auto` 根据假名判断输入语言。纯汉字有歧义时可固定为 `--language ja` 或 `--language zh`。输出始终为同轮中日 `subtitles.zh` 和 `subtitles.ja`。云端一次请求生成中文 `text` 和日语 `speech_ja`。服务复用 `text` 填入 `speech_zh`，选择播放语言无需再次调用云端。短句以各 80 字以内为目标。校验会拒绝缺失、明显语言颠倒或含控制字符的文本，无法保证每句翻译准确。离线回忆中的本地摘录仅显示，`playback_allowed=false`，日文栏提示找到记录。
- `turn_id` 是服务端生成的 32 位小写十六进制编号。`POST /v1/cancel` 可同时送 `session_id` 和 `turn_id`，仅中断匹配的在途轮次或撤销未过期提案，旧编号或已完成且没有提案时返回 409。还没有编号时，可取消 HTTP 请求，或在下一轮发出前完成会话级取消。已交给宿主的音频由宿主自行停播。
- `emotion` 可为 `neutral`、`curious`、`amused`、`embarrassed`、`concerned`、`serious`。`language` 是兼容的主字幕语言，始终为 `zh`。`source` 为 `mock`、`openai` 或 `clip`。`fallback` 标明离线原因或为空。`proposal` 为空或含一次性提案，详见[提案与宿主确认](PROPOSALS.md)。只支持帮助、声音设置预览和显示设置预览，60 秒后失效。没有执行端点。
- 模型流从 Responses 的 `response.output_text.delta` 抽取可安全解码的首字段文字。只将 `response.completed` 后通过校验的内容作为整轮结果。工具参数、情绪和动作不通过临时字幕执行。离线字幕按短段发送。已开始的流用 SSE 错误事件表示取消和超时，宿主收到错误或连接在 final 前断开应撤回临时文字。未知动作、情绪、提案或不完整输出整轮拒绝。[官方流式说明](https://developers.openai.com/api/docs/guides/streaming-responses) · [结构化输出](https://developers.openai.com/api/docs/guides/structured-outputs)

## 可选能力

### 本地记忆

~~~powershell
python -B conversation/server.py --memory-db ":memory:"
~~~

这是临时模式。持久化时将 `":memory:"` 替换为专用本地 SQLite 文件路径，例如 `memory/profile.sqlite3`，父目录需要存在。数据库按用户区分，同一库跨会话检索。不要让不同用户共用数据库。试发“我喜欢蓝色积木”，再问“还记得我喜欢哪种积木吗？”。

[适配层](memory_bridge.py)只加载相邻的 [MemoryStore](../memory/amadeus_memory.py)，在同一工作线程构造 `MemoryStore(db_path)`、调用和关闭。`retrieve(query, limit=5)` 提供最多五条摘要，每条取前 300 字。超过 256 字的查询或等待超过 0.75 秒时跳过本轮检索。成功生成后按顺序排队调用 `add_event(session_id, role, text, occurred_at=None)`。用户事件若被隐私筛查拒绝，连同回复一起跳过。未提交的取消或超时轮次不入队。

`/health` 的 `memory` 取值为 `off`、`ready` 或 `unavailable`。模块缺失、数据库打不开或发生读写错误时，继续提供无记忆对话。强制结束进程可能丢失尚未完成的写入。详见[记忆模块](../memory/README.md)。

### 独立开发控制台与单次运行预算

桌面设置使用独立的私有管道和 Windows 当前用户加密凭据，不需要运行以下命令。仅在调试单独的开发服务时使用交互式终端。开发服务不会读取桌面保存的凭据，默认离线。

~~~powershell
python -B conversation/server.py --console --model gpt-6-luna --max-output-tokens 256 --budget-usd 0.02
~~~

| 终端按键 | 作用 |
| --- | --- |
| `S` | 查看成本估算，不向 OpenAI 查询余额 |
| `Y` | 表示本次已核实可用 API 赠额并允许联网。有进程环境密钥才启用，切换时取消旧轮次及提案 |
| `N` | 立即停用、取消在途对话和播放，释放适配器的密钥引用，不重置本次预算 |

控制台只读取该窗口输入，不注册全局热键。`--provider openai` 仅在另有 `--credits-confirmed` 且服务进程已有 `OPENAI_API_KEY` 时才启动到云模式。否则回退离线。密钥只能由服务进程从环境读取，不放在参数、文件、WebView、字幕或日志里。不要将服务环境整体传给子进程。独立服务未限制其他本机进程，正式接入应沿用宿主的私有会话鉴权。

- [GPT-6 Luna](https://developers.openai.com/api/docs/models/gpt-6-luna) 是首选，也可在启动时换为 [GPT-5.6 Luna](https://developers.openai.com/api/docs/models/gpt-5.6-luna)。固定 Responses 文本接口、标准服务层、`reasoning.effort=none`，不传工具、附件、历史会话编号或音频。`--max-output-tokens` 可设 96 到 512，计入结构化字段。过低可能使输出不完整。默认 256，字幕硬上限 240 字。
- [固定短句](fixed_lines.py)、已识别的桌面操作、已匹配的预录片段都直接本地处理，不请求云模型。桌面操作由宿主先拦截，服务用规则补充筛查，不能保证识别任意自然语言指令。自由对话发送上限 512 字，超过则仅本地回应。明确要求仅本地、含常见密钥标记或 Windows 路径的输入也仅本地回应。此筛查可能漏判，敏感对话请先按 `N`。默认不附加记忆。要使用授权摘要，需同时启用 `--memory-db` 与 `--send-memory`。只使用 `retrieve_for_cloud(query, limit=2, max_chars=193)` 返回的前两条完整短句，每条最多 96 字。缺少接口、未逐条确认并允许、授权撤回、无关或超长时不附上相应记录。不会回退到本地 `retrieve`，不发原始历史、桌面信息、录音和声线素材。`store=false` 不等于零留存。[数据控制说明](https://developers.openai.com/api/docs/guides/your-data)
- 按 2026-12-26 [标准短上下文定价](https://developers.openai.com/api/docs/pricing)，Luna 每百万输入、缓存读取、输出 token 分别为 0.10、0.01、0.50 美元。600 输入加 120 输出按普通输入约 0.000120 美元，千次约 0.12 美元。缓存写入另计。GPT-5.6 Luna 同一示例每轮约 0.000264 美元。
- 独立开发控制台的 `--budget-usd` 默认 0.02 美元，每次启动重置。桌面私有服务则使用跨重启账本。按压缩 JSON 的 UTF-8 字节数加 256 估算输入，Luna 采用较高缓存写入价并预留全部输出。并发先预扣，完成后按 usage 估算。缺失用量、失败和取消保留预扣。单次预估超限时不发请求，实际用量费用超出预扣则锁停后续请求。401、403、429、5xx 或连接失败停用云端，普通请求回退本地。已开始的流遇到断连只报错，避免拼接另一条回复。超时禁止重试，停用无法撤销已发生的处理。
- **预算是本机估算，不是账户硬限额。** 不探测账户，也无法自动判断赠额是否到账或耗尽。赠额用尽后可能继续扣付费余额。请先在所属 API 组织检查赠额和支付设置，未确认前保持离线。[订阅赠额规则](https://developers.openai.com/api/docs/guides/chatgpt-api-credits)

### 可信宿主接线

以下为后续集成示意。保留现有宿主的回环鉴权、匿名管道和受控关停。切换、记忆授权、提案兑换都只能在可信的本机代码中进行，避免把这些操作注册为网页或 HTTP 命令。

~~~python
from conversation import server

adapter = server.OpenAIBrain("gpt-6-luna", max_output_tokens=256, budget_usd="0.02")
app = server.create_app(adapter, memory_db=None, send_memory=False)
service = app[server.SERVICE]
status = adapter.status()
# 宿主的明确确认事件里传入实际布尔值，默认均为 False
status = service.set_cloud(user_enabled, credits_confirmed=user_confirmed_credits)
status = service.set_cloud(False)
~~~

宿主仅将审核后的字幕、情绪和动作发给显示层。停止或暂停时先取消本轮及清空待播音频。独立开发服务可重启并修改 `--model`。这个开发入口的新进程需重新确认，其进程内预算也会重置。正式桌面使用上文的加密模型配置和持久账本。

### 语音输入

[单次语音输入与本地转写](SPEECH_INPUT.md)提供 `record_once` 和 `transcribe_pcm`。默认不打开设备。手动录音最长 15 秒，可取消。按住说话的采集按钮由宿主实现，松开后提交本机 PCM。识别结果仅为待确认草稿，用户明确发送后才能进入对话。没有录音 HTTP 接口。

### 语音和显示

一轮对话只选一种朗读语言，显示两种字幕。`POST /v1/turn` 或 SSE `final` 的 `speech_language` 决定朗读 `speech_zh` 还是 `speech_ja`。`subtitles` 始终包含 `zh` 和 `ja`，只在屏幕底部显示这一对。临时流式预览不启动朗读。完整的请求、回调、打断和桌面结果编号见[双语宿主接入](HOST_VOICE.md)。

- 默认静音。用户主动选择 Windows 测试音时，使用[本机语音适配器](JAPANESE_TTS.md)。预生成 16 组问候、手势及桌面反馈共 32 段音频与对应双语字幕。只缓存[白名单文本](fixed_lines.py)，用户输入、记忆和自由对话都不写语音缓存。预录只使用授权的现有片段。缺少指定语种时保留字幕。
- [VoiceSession](voice_session.py) 将 [LipSync](LIPSYNC.md) 口型和双语字幕绑定到实际已播帧数，支持撤销旧音频和两行字幕。注入单引擎适配器时按需加载，默认闲置 30 秒后请求释放。游戏和隐私模式由可信宿主调用 `set_activity` 暂停，禁止后台主动监听或扫描进程。Windows 系统音动态生成的独立进程用完即退。
- [桌面客户端](../desktop/Conversation.cs)和[本机语音管道](../desktop/JapaneseSource.cs)均已通过无窗口联调。录音、设备静音、模式切换、屏幕布局及缓存播放的实时体验由宿主负责。A 的实际接线、缓存和延迟见[语音说明](GSV_DESKTOP.md)。

~~~powershell
python -B conversation/phrase_cache.py --build
python -B conversation/phrase_cache.py --check
python -B conversation/verify_voice.py --system-voice
python -B conversation/verify_host_voice.py
~~~

上述命令静音运行。首次构建使用本机普通话和日语女声，后续复用有效缓存。单独的 `python -B conversation/verify_voice.py` 无须任何语音组件或缓存。Windows PowerShell 5.1 下，手动 `.\conversation\speak.ps1 -Check -Language zh-CN` 或 `-Language ja-JP` 只检查内存合成。仅向脚本传入有效完整回复并显式附 `-Play` 时会发声，独立脚本不受 HTTP 取消接口控制。

### 用户提供的预录片段

本地审核入口见[素材准备说明](VOICE_DATASET.md)和[清单模板](voice_manifest.example.json)。只使用由用户提供并确认可用于该用途的独立日语人声。请保留来源与授权范围，避免背景音乐、混响、其他说话人和明显削波。当前没有随项目提供任何角色录音。仅有播放许可的片段不能据此推定可用于训练、转换或合成。

1. 将本地文件与 `catalog.json` 放在 `conversation/clips/`，该目录已忽略。清单是 UTF-8 数组，最多 64 条、128 KiB。每项各字段须为 1 至 500 字符的非空字符串，触发词唯一。文件名仅限 1 至 64 个英文字母、数字、短横线或下划线，加小写 `.wav`。不支持网址、子路径和链接文件。
2. 每段为单声道、16 位有符号 PCM WAV，16 至 48 kHz，最长 15 秒且不超过 2 MiB。日语原文 `transcript` 须含假名，语言 `language` 固定为 `ja-JP`。原文和字幕各限 240 字。情绪 `emotion` 用于显示。`text` 是对应的中文字幕。下例是字段示意，不含真实录音或角色台词。
3. 先执行 `python -B conversation/server.py --check-clips`，按清单序号输出秒数、峰值和均方根，振幅相对满量程，未换算为响度。它不播放音频，也不启动服务。确认后只在需要播放时使用 `python -B conversation/server.py --clips`。清单缺失或格式不符会退出。

~~~json
[
  {
    "trigger": "测试片段",
    "file": "sample_01.wav",
    "text": "测试字幕",
    "action": "nod",
    "language": "ja-JP",
    "transcript": "テスト",
    "emotion": "neutral"
  }
]
~~~

输入去掉首尾空白后精确匹配 `trigger`，直接返回预设中日文本和动作，不调用模型。未匹配则走所选对话适配器。`--clips` 下，只有兼容接口 `/v1/chat` 由服务端在 Windows 播放，停止用同一会话的新消息或 `/v1/cancel`，播放结束按文件时长估算。扩展接口一律交由可信宿主本地播放，避免重复出声。现有桌面私有服务固定 mock，接入预录时需由宿主同时启用服务端清单及本地校验。更换片段后重启。未训练或加载克隆模型。

## 验证记录

~~~powershell
python -B conversation/smoke.py
python -B -m unittest discover -s conversation -p "test_*.py" -v
python -B -m unittest integration.test_service_host integration.speech_checks -v
~~~

2026-12-26，Windows，Python 3.14.0，aiohttp 3.13.3。使用已有环境，没有全局安装。测试临时子进程均已关闭。

| 覆盖范围 | 实测结果 |
| --- | --- |
| 命令行离线启动 | 1 项通过，检查健康状态、四种动作、无效请求、费用、提案取消与日志，使用独占随机端口 |
| 独立 Windows 终端 | 空密钥环境选择 nano、128 token 和 0.01 美元。实测 Y、S、N，仍为 mock，显示 key_unavailable，支出 0 |
| 自动化测试 | 120 项通过，覆盖预算、取消、超时、提案、离线回退、双语配对、云端模拟、记忆授权、语音草稿、预录和打断、素材质检、片段转写、缓存、模拟引擎加载与回收、游戏及隐私暂停 |
| 宿主回归 | 24 项通过，包括私有回环、离线运行、打断、模拟 SQLite、进程退出与中日语手动输入。另用禁外网子进程验证 `/v1/turn`，未鉴权返回 403，两种语言询问午餐得到同一中日回复且轮次不同 |
| 双语语音与字幕 | `verify_voice.py --system-voice` 用两种语言问候，分别走逐轮和流式接口。四组语种和接口组合均通过。Microsoft Haruka 与 Huihui 的问候分别为 190,240、211,520 字节 16 kHz 单声道 PCM16。验证两行字幕、模拟进度口型、两次取消、两次自然结束 |
| 固定缓存和桌面入口 | 首次构建 32 段，复测复用 32 段，音频和元数据共 4,287,784 字节。`verify_host_voice.py` 临时编译原有 C# 客户端类，通过禁外网私有服务和原生管道，两语种通过，无窗口或声卡访问 |
| 本地识别 | 本机 Whisper-small 实际转写合成中文、日语，含冷启动分别约 13 秒和 13.62 秒。详见[语音输入](SPEECH_INPUT.md) |
| 本地素材 | 用合成波形验证审核、筛除、按来源分组、预录导出、文件替换和错配拒绝。无实际角色素材 |

固定测试音缓存仅存放于本机 `conversation/.voice_cache/`，其余语音测试用内存与隔离临时目录。未实际录音、试听扬声器、评估角色声线、请求计费服务或打开桌面窗口。模拟云端只使用两个临时回环端口和测试值。所有记忆测试均使用模拟记录。

## 依赖与许可证

| 组件 | 本次版本与许可 |
| --- | --- |
| Python 标准库，含 wave、winsound、asyncio | 3.14.0，PSF License。最低 3.11 |
| [aiohttp](https://github.com/aio-libs/aiohttp) | 3.13.3，Apache-2.0 AND MIT。唯一直接安装依赖，范围见 [requirements.txt](requirements.txt) |
| aiohappyeyeballs、aiosignal、attrs | 2.6.1 PSF-2.0、1.4.0 Apache-2.0、25.4.0 MIT |
| frozenlist、multidict、propcache、yarl | 1.8.0、6.7.1、0.4.1、1.22.0，均 Apache-2.0 |
| idna、typing-extensions | 3.11 BSD-3-Clause。Python 3.11 和 3.12 还会用到 typing-extensions，PSF-2.0 |
| Windows PowerShell 5.1、Windows.Media.SpeechSynthesis、.NET SoundPlayer、系统语音及 PlaySound | 可选，按本机 Microsoft 许可使用，未打包或再分发 |
| OpenAI 文本服务 | 可选，直接 HTTPS，无 SDK 依赖。使用受相应服务条款约束 |

识别依赖和许可证另见[语音输入](SPEECH_INPUT.md)。上游只参考架构。所查版本、MIT 权属、独立资源许可和实现取舍见[调研记录](../research/conversation.md)。
