# 桌面端中日语合成与口型

用户可以用中文或日语输入。桌面宿主从本轮完整、已校验的回复中选择合成台词和语种，字幕单独显示。缺少所选语种的女声、脚本受限或合成失败时保留字幕，不自动切换到其他语言或在线服务。此模块不播放声音。

## 接口

[JapaneseSource.cs](JapaneseSource.cs) 在后台调用[项目本地合成器](../conversation/JAPANESE_TTS.md)。仅由可信宿主调用。

~~~csharp
JapaneseSource source = await JapaneseSource.Synthesize(line, locale, turnToken);
// 在使用结果前复核轮次和用户的声音开关。
byte[] samples = source.Pcm;
int hz = source.Rate;
int totalMs = source.DurationMs;
double opening = source.Opening(playedMs);
~~~

- `Synthesize(speechJa, turnToken)` 保留默认日语。三个参数的重载只接受大小写完全匹配的 `ja-JP` 或 `zh-CN`。日语请求只发 `speech_ja`，必须含假名。中文请求只发 `speech_zh`，必须含汉字且不能含假名。其他语种及不匹配的台词在启动进程前被拒绝。
- `Pcm` 每次返回一份独立副本。格式为无文件头、单声道、有符号 16 位小端 PCM。采样率为 16,000 至 48,000 Hz，时长向上取整至毫秒，单条最多 15 秒。超长整条拒收。
- 传入实际已播放的毫秒位置。与 [conversation/lipsync.py](../conversation/lipsync.py) 相同，向前取最多 20 毫秒已播放样本，计算归一化均方根。0.008 以下闭口，0.20 以上全开，中间线性映射。开始、结束、越界均返回 0。打断时由宿主停止播放并闭口。
- 调用者只可传可信回复中所选语种的台词。不得传用户原文、历史、路径、整条回复对象或流式片段。单条至多 240 个 UTF-16 代码单元，拒绝路径分隔符、尖括号、控制字符等。这类形式校验无法判断语义、翻译质量或来源。
- 取消抛出 `OperationCanceledException`，超时抛出 `TimeoutException`。合成器默认限时 6 秒，桌面整轮限时 10 秒。格式、进程或环境错误都应丢弃本轮音频。不要记录台词、管道原始字节或转发异常细节。

## 进程和依赖

仅向匿名输入管道写入单字段 UTF-8 JSON，关闭输入后读取受长度限制的 RIFF/WAVE。台词不进命令行。子进程使用精简环境，不继承服务凭据、代理或 Python 搜索路径设置。输出与错误合并到同一私有管道，退出码、长度或 WAV 结构不符即拒收。

在启动 Python 时使用 Windows [进程创建属性](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-updateprocthreadattribute)限定继承的两个管道端点，同时把进程放入独立的作业对象。宿主保留唯一的作业句柄。[关闭作业时终止关联进程](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_basic_limit_information)覆盖 Python 及其 PowerShell 子进程。无法配置时拒绝启动。

需要 Windows 10 或更新的 x64 系统、.NET Framework 4.8、Python 3.11+ 标准库（PSF License）、Windows PowerShell 5.1、WinRT 和所选语种已安装的 `ja-JP` 或 `zh-CN` 女声。优先使用项目虚拟环境，其次从本机 PATH 解析 Python 绝对路径。Windows 自带组件及音色遵循系统许可，不随此模块分发。无需额外软件包、网络或模型下载。

## 静音验证

2026-12-26，在独立的 .NET Framework 测试宿主中验证，未播放、录音或写音频文件。

- `JapaneseSource.Verify(Action<string> pass)` 已核对两种语言的单字段 JSON，拒绝 8 组无效或不匹配的输入。内存样本还验证了负数采样、静音、20 毫秒窗口、不提前张口、开口上限、结束闭口及 PCM 副本隔离。逐一破坏 13 个头字段，均被拒绝。该检查不启动子进程。本次兼容升级未实测中文音色。
- 7 种无效输入、启动前取消及运行中取消均通过。在常规 Windows 权限下，固定句「朝の空は青いですね。」经真实 `--pipe` 返回 75,680 字节、16,000 Hz 的单声道 PCM，时长 2,365 毫秒，开口峰值 1.0。一次合成含启动耗时 2,592 毫秒。受限环境中 PowerShell 无法读取策略时返回不可用，测试未更改执行策略。
- 在隔离测试宿主中用只等待的 Python 与隐藏 PowerShell 代替合成器，核对私有作业内的两个进程。取消、测试期限缩短至 1.8 秒、宿主带待处理任务退出三条路径均确认两进程已结束。

上述验证不涉及扬声器、音色听感、字幕时间或真实桌面渲染。
