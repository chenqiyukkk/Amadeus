# 本机日语与普通话语音测试

用户可用中文或日语输入。宿主选择输出语言，默认日语。日语只取 `speech_ja`，普通话只取 `speech_zh`。`text` 留作字幕，缺少指定台词时不补读其他字段。宿主须等回复完整并通过校验后再调用，不能把流式片段、用户输入或历史记录直接送来。合成器没有播放、录音、联网、文件输出或自动启动功能。宿主默认静音。

## 静音检查

在项目根目录运行以下命令。前两条只输出语言、系统音色名、采样率和 PCM 字节数，第三条用模拟引擎验证接口。

```powershell
python -B conversation/japanese_tts.py --check
python -B conversation/japanese_tts.py --check zh-CN
python -B -m unittest conversation.test_japanese_tts -v
```

本机通过 `--check` 和 `--pipe` 静音验证，并独立解析管道输出，核对音频头和非零采样。

| 语言 | 测试句 | 系统声音 | 采样率 | PCM 字节 |
| --- | --- | --- | --- | --- |
| ja-JP | 朝の空は青いですね。 | Microsoft Haruka | 16,000 Hz | 75,680 |
| zh-CN | 早晨的天空真蓝啊。 | Microsoft Huihui | 16,000 Hz | 83,520 |

10 项自动测试通过，包含缓存命中和未命中模拟。另将本机预生成的 `greeting` 台词分别送入管道，日语 190,284 字节、普通话 211,564 字节的 WAV 均与各自缓存逐字节一致。全程未播放，未评估听感，也未运行 C# 宿主。受限环境若阻止 Windows PowerShell 加载脚本且缓存未命中，会返回 unavailable。

## Python 接口

```python
from conversation.japanese_tts import synthesize, TTSUnavailable

# 在异步宿主内传入已验证的回复对象或字典，按需选择一种语言。
audio = await synthesize(reply, timeout=6.0, language="zh-CN")
# 原有 await synthesize(reply, timeout=6.0) 等同于 language="ja-JP"。
pcm, hz = audio.pcm, audio.sample_rate
```

`audio.pcm` 为单声道 PCM16LE 的 bytes，无文件头。`audio.duration` 单位为秒，`audio.voice` 为系统音色名，`audio.wav()` 返回带头的字节。宿主可以对合成任务调用 `task.cancel()` 并等待它结束。已完成的旧轮次数据由宿主丢弃。

- 台词为 1 至 240 个 Unicode 码位。日语须含平假名或片假名，普通话须含汉字且无假名。拒绝控制字符、尖括号和 SSML。此项只能筛掉明显不合格的输入，不能证明翻译质量。
- 合成超时默认 6 秒，可指定大于 0 且不超过 30 秒的值。输出最长 30 秒。非法输入抛 `ValueError`，超时抛 `TimeoutError`，本机引擎、指定语言女声或有效音频不可用时抛 `TTSUnavailable`。宿主保留字幕即可。

## C# 匿名管道

用本机 Python 3.11+ 启动 `python -B conversation/japanese_tts.py --pipe`，每轮一个进程。stdin 只收一个 UTF-8 JSON 对象，最大 4096 字节，写完关闭。只允许 `{"speech_ja":"朝の空は青いですね。"}` 或 `{"speech_zh":"早晨的天空真蓝啊。"}` 这样的单字段对象。两种语言同时出现、重复字段、额外字段或缺少台词均拒绝。不要把台词拼到启动参数。

仅 `--pipe` 在验证通过后调用可选的 `phrase_cache.cached_line(reply)`。本地短句命中时直接返回 WAV，缺少缓存模块或未命中时调用指定语言的 Windows 语音。直接调用 `synthesize()` 和 `--check` 均跳过缓存。

stdout 仅在成功时写单个 RIFF/WAVE。头固定 44 字节，偏移 24 的小端 uint32 为采样率，偏移 44 起为单声道 PCM16LE。请用二进制流，不要调用文本读取方法。退出码 0 成功，2 输入错误，3 本机语音不可用，4 合成超时。失败时不使用输出。stderr 仅含简短状态，无原文。

下例适用于 .NET 6+ 的异步方法。`pythonExe` 和 `scriptPath` 为可信本机绝对路径，`speechJa`、`speechZh` 来自已验证的本轮回复，`language` 为所选语言，`turnToken` 用于打断整个子进程树。宿主仍需检查轮次是否有效。

```csharp
var json = language switch {
    "ja-JP" => JsonSerializer.SerializeToUtf8Bytes(new { speech_ja = speechJa }),
    "zh-CN" => JsonSerializer.SerializeToUtf8Bytes(new { speech_zh = speechZh }),
    _ => throw new ArgumentOutOfRangeException(nameof(language))
};
var info = new ProcessStartInfo(pythonExe) {
    UseShellExecute = false, CreateNoWindow = true,
    RedirectStandardInput = true, RedirectStandardOutput = true,
    RedirectStandardError = true
};
info.Environment.Remove("OPENAI_API_KEY");
info.ArgumentList.Add("-B");
info.ArgumentList.Add(scriptPath);
info.ArgumentList.Add("--pipe");
using var child = Process.Start(info)!;
using var stop = CancellationTokenSource.CreateLinkedTokenSource(turnToken);
stop.CancelAfter(TimeSpan.FromSeconds(10));
using var cancel = stop.Token.Register(() => {
    try { child.Kill(entireProcessTree: true); }
    catch (InvalidOperationException) { } // Already exited.
});
using var audio = new MemoryStream();
var read = child.StandardOutput.BaseStream.CopyToAsync(audio, stop.Token);
var errors = child.StandardError.BaseStream.CopyToAsync(Stream.Null, stop.Token);
await child.StandardInput.BaseStream.WriteAsync(json, stop.Token);
child.StandardInput.Close();
await Task.WhenAll(read, errors, child.WaitForExitAsync(stop.Token));
stop.Token.ThrowIfCancellationRequested();
if (child.ExitCode != 0 || audio.Length <= 44) return;
var wav = audio.ToArray();
var sampleRate = BinaryPrimitives.ReadUInt32LittleEndian(wav.AsSpan(24, 4));
var pcm = wav.AsMemory(44);
```

## 依赖和授权

仅使用 Python 标准库（PSF License）、Windows PowerShell 5.1 和 Windows WinRT `Windows.Media.SpeechSynthesis`。后两项及本机声音按 Windows 与对应语音组件的许可使用，不随项目分发。实时合成仅选择系统已安装且语言匹配的 `ja-JP` 或 `zh-CN` 女声，找不到就返回 unavailable。未复制角色或真人声优录音，未下载模型或更改系统策略。
