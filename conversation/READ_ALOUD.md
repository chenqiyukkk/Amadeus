# 让 A 朗读输入的中文或日语

双击 [Start-Read-Aloud.cmd](Start-Read-Aloud.cmd) 即可打开[本机朗读页](http://127.0.0.1:18766/)。如果已经打开旧页面，请刷新一次。页面会静音预热，出现「语音模型已就绪」后延迟最低。预热期间也能先点「朗读」，新文本会等待同一次加载。点「中文问候」或「日语问候」填入示例后即可直接朗读，无须等预热完成。

- 每次支持 1–240 个字符。自动模式按整条判断，有假名则读日语，否则读普通话。像「東京駅」这样的纯汉字日语请手选「日语」。不翻译，不改写，不调用聊天服务。纯西文、代码、路径、表情符号及部分特殊标点不支持。
- 长文本按句子和停顿切段，优先合成开头较短的自然分句。点「停止」会立即停播、清空播放队列并断开请求。已经交给模型的一段允许算完并丢弃，后续段落取消，模型保持就绪。整条完成后可直接「重播」。
- 服务在本机内存中保留近期音频，最多 96 段、32 MiB，按文字与语言的摘要查找。同样的文字、标点和语言才会命中，多个本机调用者共用。编辑或清空输入只会丢弃页面的重播音频。点击「游戏模式 · 暂停并释放显存」会清除服务的临时音频并卸载模型。需要再次合成时点击「恢复朗读」。
- 页面可见时每分钟保持模型就绪；页面隐藏或关闭后，从最后一次合成或预热起计，闲置 10 分钟释放模型与缓存。启动器的服务闲置 30 分钟后退出，再次双击可恢复。模型就绪时本机观测到约 2 GiB 额外显存占用，会随负载变化。其他程序需要显存时请手动暂停。
- 服务每 2 秒检查一次 Windows 的独占全屏 Direct3D 状态，进入后暂停并释放显存，退出后可见页面重新预热。手动暂停会保留到主动恢复。系统信号仅覆盖独占全屏，窗口化、无边框游戏请用手动按钮。此处没有读取窗口标题、应用列表或桌面程序的私有票据。[微软状态枚举](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/ne-shellapi-query_user_notification_state)
- 朗读页独立于桌面开关。使用红莉栖（A）的本机授权合成音，沿用已有 52 条固定缓存与桌面音量处理。动态合成用 GPT-SoVITS V5 Turbo，失败不会换用 Windows 系统音。动态音频不写入持久缓存，不读取或存储聊天历史，不开麦，不请求云端。请仅在授权的本机私用范围内使用。

## 本机 HTTP 接口

在项目根目录使用 `conversation\Start-Read-Aloud.cmd --serve` 可只启动服务并开始预热。也可以运行 `python -B -X utf8 conversation/read_aloud.py --port 18766 --preload --idle-exit 1800`。省略 `--preload` 时模型会在页面发起预热或收到新文本时加载。端口传 0 会分配空闲端口并在控制台打印。省略 `--idle-exit` 时服务持续运行，模型依然按需释放。使用 `--open` 则打开页面，若服务已运行会复用。

`POST http://127.0.0.1:18766/v1/audio/speech` 使用 UTF-8 和 `Content-Type: application/json`。默认返回整条 `audio/wav`，单声道 48 kHz、16 位小端 PCM。API 不接管扬声器，调用者自行播放。Windows PowerShell 例如

~~~powershell
$body = @{text="今天也辛苦啦，早点休息吧。"; language="zh-CN"} | ConvertTo-Json -Compress
$wav = Join-Path $env:TEMP ("amadeus-" + [guid]::NewGuid() + ".wav")
Invoke-WebRequest -UseBasicParsing -Uri 'http://127.0.0.1:18766/v1/audio/speech' -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body)) -OutFile $wav
(New-Object System.Media.SoundPlayer $wav).PlaySync()
~~~

此示例由调用者在临时目录保存一份 WAV。直接使用网页不会创建这份文件。

| 字段 | 值 |
| --- | --- |
| `text` | 必填，中日文纯文本，最多 240 个字符 |
| `language` | 可省略，默认 `auto`，支持 `zh-CN`、`ja-JP` |
| `stream` | 可省略，默认 `false`，传布尔值 `true` 即返回逐段音频 |

分段响应的类型为 `application/x-ndjson`，每行一个 JSON 对象。按 `index` 顺序依次解码各段完整 WAV，播放时可继续读取下一段。取消时同时停止播放器和关闭 HTTP 请求。

~~~json
{"type":"audio","index":0,"language":"ja-JP","audio":"<Base64 WAV>"}
{"type":"done"}
~~~

- `GET /health` 不启动模型。除 `service`、`voice`、`busy`、`max_chars` 和 `sample_rate` 外，返回 `idle_seconds`、`model`（cold、loading、ready、failed、paused）及 `pause_reason`（game、manual 或 null）。只有 ready 代表新文字可直接合成。
- 控制请求均用 `POST`、`Content-Type: application/json` 和空对象 `{}`，返回同一状态结构。`/v1/audio/warm` 立即开始或延长预热，不解除暂停。`/v1/audio/pause` 释放资源并暂停。`/v1/audio/resume` 解除手动暂停并预热，游戏暂停优先。暂停时合成返回 409 和 `paused`，已开始的流发出错误事件。调用者应同时停止本机播放器。
- 不允许未知或重复字段。输入无效返回 400，请求太大 413，媒体类型错误 415，跨源调用 403，同时只处理一条，忙时返回 429。合成失败返回 503，超时 504。错误体如 `{"error":"unavailable"}`。已经发送音频后出错则以 `{"type":"error","error":"unavailable"}` 结束，收到 `done` 才算完整成功。
- 只绑定 `127.0.0.1`，禁止网页跨源调用，不启用访问日志，不接受文本查询参数。服务未配置身份验证，其他本机程序也能访问。不要通过反向代理或端口转发公开服务。

## 依赖与验证

入口使用 Windows 上的 Python 3.11+ 和 [aiohttp 3.13.3 至 4 之前的版本](requirements.txt)（Apache-2.0）。若入口环境已有 NumPy（本机为 2.3.5，BSD-3-Clause），会用它加速音量处理，否则使用标准库。页面只用浏览器自带的 Web Audio。语音工作进程复用现有 Python 3.10、PyTorch CUDA、本地 GPT-SoVITS（MIT）、参考片段及词典，见[桌面 A 的运行条件](GSV_DESKTOP.md)及[模型与各依赖许可](VOICE_MODELS.md)。无需安装新依赖。不会自动下载缺失的权重。

在项目根目录运行以下命令。验证脚本只检查本机 HTTP 请求和音频内容，不播放。

~~~powershell
python -B -X utf8 -m unittest discover -s conversation -p "test_*.py"
python -B -X utf8 conversation/verify_read_aloud.py --port 18766
python -B -X utf8 conversation/verify_read_aloud.py --model
python -B -X utf8 conversation/verify_read_aloud_ui.py
~~~

本机回归 159 项通过，覆盖预热握手、缓存淘汰和语言区分、停止后不重新加载、模拟游戏状态、手动暂停、闲置释放、增益一致、跨源隔离等。使用 `--model` 时只运行一个模型实例，已有服务在运行可加 `--port 18766` 复用。端口实测采用 `Start-Read-Aloud.cmd --serve`，两条问候与桌面 A 的 PCM 摘要一致。

| 本机单次测试 | 从请求到收到音频或状态 |
| --- | --- |
| 服务已启动、从预热请求到就绪 | 33.87 秒，另一轮并行测试为 86.93 秒 |
| 预热期间两条固定问候 | 18、43 毫秒 |
| 预热完成后新中文首段 / 两段全部返回 | 0.92 / 1.82 秒 |
| 新日语短句 / 纯汉字日语 | 0.82 / 0.64 秒 |
| 上述中日文本重复朗读，PCM 完全一致 | 2–24 毫秒 |
| 间隔约一分钟后新中文短句 / 同句再次请求首段 | 0.90 秒 / 约 2 毫秒 |

以上未计入声卡播放，时间随负载和内容变化。独立空白配置的静音 Chrome 使用模拟模型状态与两条真实问候缓存，验证了页面预热、中文朗读、中途停止、手动暂停、恢复、日语播放结束、重播和清空。未启动真实游戏或通过扬声器听评。
