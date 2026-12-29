# 本地日语短句播放

`Amadeus.LocalJapaneseAudio` 每个实例只处理一段内存音频。默认静音由宿主控制，用户明确开启且当前回复仍有效时才调用 `Start()`。构造和无声自测均不会打开音频设备。播放器不读取文件、不访问网络、不采集声音、不修改音量，也不负责选择声音或生成语音。

## 输入边界

构造签名为 `new LocalJapaneseAudio(byte[] monoPcm16Le, int sampleRate)`。输入为已经由宿主验证的单声道、有符号 16 位小端 PCM，采样率 16,000 至 48,000 Hz。播放器检查非空、双字节对齐和最多 15 秒的长度，复制到私有数组。原数组由宿主自行管理。

项目中的 [clips.py](../conversation/clips.py) 使用相同的采样率及 15 秒上限。[japanese_tts.py](../conversation/japanese_tts.py) 的 `--pipe` 会输出 WAV，合成端允许最长 30 秒。宿主须验证容器与格式，只传入音频数据段及采样率。超过 15 秒或格式不符时仅显示中文字幕，整段 WAV、文件路径、网址均不能作为 PCM 输入。避免同时启动第二个播放器。

## 宿主接入

| 接口 | 调用约定 |
| --- | --- |
| `await audio.Start()` | 在后台打开系统默认输出设备并提交 PCM 后返回。启动失败抛异常，提交前取消抛 `TaskCanceledException`。同一实例不能再次启动。 |
| `int PositionMs`、`int DurationMs` | 字幕与口型由宿主定时读取。进度单调、上限为总时长，总时长按整毫秒向上取整。 |
| `bool Completed`、`Stopped`、`Failed` | 分别表示自然播完、收到中断请求、设备或清理报错。清理失败可能和前两者同时出现。 |
| `audio.Stop()`、`audio.Dispose()` | 可反复调用。中断请求立即返回，设备重置和缓冲区清理由原后台线程执行。 |
| `await audio.Completion` | 启动或请求中断后等待后台清理结束。此任务本身不抛异常，结束后读取 `Failed`。刚构造且未启动或中断的实例不会自行结束。 |

宿主需要保留正在播放的实例，以便静音、关闭或切换回复时及时中断。先撤销旧回复的界面更新，再调用 `Stop()` 和 `Dispose()`。替换为新语音前异步等待旧实例的 `Completion`，避免重叠。启动报错或播放中失败时保留中文字幕，取消上一个回复时忽略该回复后续的异步结果。不要在界面线程使用同步等待。

## 播放时钟和资源

播放器使用 Windows 自带的 WinMM 和 .NET Framework 4.8，无新增第三方依赖，无需分发系统 DLL。C# 5 实现独立编写，仅参考 Microsoft 的公开 API 文档。

后台线程通过 [waveOutOpen](https://learn.microsoft.com/en-us/windows/win32/api/mmeapi/nf-mmeapi-waveoutopen) 打开默认输出设备，每轮约等待 12 毫秒后读取 [waveOutGetPosition](https://learn.microsoft.com/en-us/windows/win32/api/mmeapi/nf-mmeapi-waveoutgetposition)。优先请求采样数，也支持毫秒与字节数。计时器只用于检查驱动是否卡住，字幕进度来自设备报告值。使用 [WAVEHDR 的 WHDR_DONE](https://learn.microsoft.com/en-us/windows/win32/api/mmeapi/ns-mmeapi-wavehdr) 判定自然完成。设备缓冲、蓝牙和系统调度都可能带来额外延迟。

中断已提交的缓冲区时使用 [waveOutReset](https://learn.microsoft.com/en-us/windows/win32/api/mmeapi/nf-mmeapi-waveoutreset)。直到 [waveOutUnprepareHeader](https://learn.microsoft.com/en-us/windows/win32/api/mmeapi/nf-mmeapi-waveoutunprepareheader) 成功，PCM 和头部的地址始终固定。正常回收后清空私有 PCM 副本。若驱动一直拒绝归还缓冲区，播放器标记失败并保留仍被驱动占用的内存和句柄，可能持续到进程结束。此时应保持静音，避免连续重试。驱动阻塞在系统调用内时，无法保证中断延迟。

## 无声验证

宿主验收入口可调用 `await LocalJapaneseAudio.VerifySilent();`。自测仅使用内存中的合成样本及模拟设备，不执行 WinMM 调用。覆盖采样率与长度边界、PCM 副本与清理、时间单位换算、进度回退保护、自然结束、启动前及启动中取消、重复启动、重复中断、提交失败和进度查询失败。

该文件已独立通过 .NET Framework C# 5 x64 编译及连续 25 轮上述自测。另核对过 64 位布局，WAVEFORMATEX、WAVEHDR、MMTIME 分别为 18、48、12 字节，WAVEHDR 的 dwFlags 偏移为 24 字节。未启动完整应用，未播放真实音频，尚未验证设备兼容性、实际中断延迟和听感同步。
