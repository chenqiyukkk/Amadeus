# 手动语音输入

通过根目录的 `Start-Amadeus.cmd` 进入预览，点击人物或从托盘呼出输入框。也可以运行 `Start-Amadeus-Debug.cmd` 使用调试窗口的输入框。

1. 默认不监听。**右键点击录音按钮**选择普通话或日语，选语言不会打开麦克风。每个输入窗口初始为普通话，选择只在该窗口存续期间保留。识别器不自动判断语种。
2. 左键点击 **中文录音5秒** 或 **日语录音5秒** 仅同意本次采集。程序先检查本地组件，看到倒计时后再按所选语种说话。使用 Windows 默认通信麦克风。录音与转写期间锁定本次输入语种。
3. 再按一次按钮即可取消。切走、收起、最小化或关闭输入窗口也会取消。取消会丢弃本次结果，快捷输入框收起时清空原有内容。
4. 录音结束后先关闭设备，再在本机转写。请等到草稿出现后核对、修改。只有你另行按回车或点击 **发送**，文本才会按普通输入处理，适用当前聊天、记忆及操作确认设置。输入语种不会更改回复配音或字幕设置。

如果已有输入，草稿会追加在末尾。转写期间输入已变化或总长度超过输入框上限时，保留当前文字。程序不会自动发送、执行指令、保存录音、把草稿写进日志或改用在线识别。缺少本地组件、设备不可用、声音过轻或转写超时都会提示，可以继续打字。每次重试都需要重新点击。

## 接口和边界

- [ManualSpeech.cs](ManualSpeech.cs) 为 WinForms 的 `ManualSpeech(Form form, TextBox editor, Button button, Action<string> status)`。在界面线程构造，绑定现有按钮、编辑框及非持久提示区。`Busy` 表示本窗口正在处理，宿主可调用 `Cancel()`，销毁窗口时调用 `Dispose()`。两种窗口共用单次任务限制，不排队。
- 宿主仅在本地模式的前台窗口点击录音按钮后启动 [manual_speech.py](../integration/manual_speech.py)。子进程加入宿主创建的独立 Windows 作业对象，检查 Python 版本、模型快照所需文件及模块是否可发现。任一检查失败都不会打开设备。此检查不加载模型，无法预判文件损坏、原生库不兼容或驱动故障。关闭作业句柄可终止所属录音及解码进程。[Windows 作业对象约束](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_basic_limit_information)和[进程关联](https://learn.microsoft.com/en-us/windows/win32/api/jobapi2/nf-jobapi2-assignprocesstojobobject)
- 通过匿名管道发送 `check <作业名>`，收到 `ready` 后再次核对原点击、窗口状态和焦点，再发送单次 `record-once-zh-5` 或 `record-once-ja-5`。子进程逐行返回 JSON，阶段依次为 `recording`、`transcribing`、`draft`，失败为 `error`。宿主只接收 `language` 与本次选择一致且 `requires_confirmation=true` 的当前轮草稿。没有 HTTP、网页或开机录音入口。
- 使用 [WinMM 默认通信输入](https://learn.microsoft.com/en-us/windows/win32/api/mmeapi/nf-mmeapi-waveinopen)，仅提交[一个缓冲区](https://learn.microsoft.com/en-us/windows/win32/api/mmeapi/nf-mmeapi-waveinaddbuffer)，16 kHz 单声道 PCM16，最多 160,000 字节。采集超时或失败会[停止并归还缓冲区](https://learn.microsoft.com/en-us/windows/win32/api/mmeapi/nf-mmeapi-waveinreset)。直接把内存中的 PCM 交给 [conversation.speech_input.transcribe_pcm](../conversation/speech_input.py)，识别进程上限 90 秒。桌面入口无需 FFmpeg。

## 本地依赖和许可

- Windows x64 自带的 WinMM、作业对象与 .NET Framework 4.8 WinForms，使用系统组件，不随此模块分发。
- Python 3.11 或更新版本，标准库遵循 PSF 许可。优先使用项目 `.venv\Scripts\python.exe`，否则使用 `python.exe`。
- NumPy、PyTorch 使用 BSD-3-Clause，Transformers、tokenizers、Hugging Face Hub、safetensors 使用 Apache-2.0。模型与许可见 [Whisper-small 模型卡](https://huggingface.co/openai/whisper-small)。仅使用已有的 `~/.cache/huggingface/hub/models--openai--whisper-small/snapshots/` 本地快照。CPU 离线推理，不自动安装或下载。详见[转写适配器说明](../conversation/SPEECH_INPUT.md)。

## 验证记录

在项目根目录运行以下模拟测试，无需麦克风、扬声器或模型。

~~~powershell
python -B -X utf8 -m unittest -v integration.speech_checks conversation.test_speech_input
~~~

2026-12-26，Windows，Python 3.14。14 项通过。覆盖中日语种传递、拒绝不支持的语种和时长、缺少授权或依赖时禁止开麦、单段采集、释放设备后再转写、静音、错误、超时、并发与取消。另以隔离进程验证真实 Windows 作业对象和匿名管道，替换设备及识别入口，在收到 `ready` 后关闭输入管道，得到 `confirmation_required`。C# 文件用宿主替身单独编译通过。

另用 Windows 本机 Microsoft Huihui 中文声音，在内存中合成“你好，今天是星期五。”，得到 3.205 秒的 16 kHz 单声道 PCM16。将它直接送给 `transcribe_pcm`，离线 Whisper-small 返回“你好,今天是星期五。”，语言为 `zh`。完整记录的一次测量耗时 49.0 秒，含解码进程和模型加载。OMP 与 MKL 各限制两线程，解码进程额外拒绝 Python 网络请求。未播放、未录音、未保留音频。单次结果无法代表日常速度或真实收音准确率。

宿主 `Start-Amadeus.cmd --verify-wallpaper` 中的 `VerifySpeech()` 仅使用模拟草稿。验证模式禁用真实采集路径。尚未使用真实日语语料验证识别质量。按钮的设备权限、真实倒计时及切换窗口后设备释放仍需用户愿意开麦时手动验证。可以在倒计时中切换窗口，确认录音结束且没有迟到草稿，再单独点击一次录音核对文字，全程无需发送。
