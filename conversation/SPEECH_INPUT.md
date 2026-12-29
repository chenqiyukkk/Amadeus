# 单次语音输入与本地转写

[独立适配器](speech_input.py)提供两个入口。宿主可手动录一段语音，也可把按住说话期间取得的本地 PCM 交给转写器。录音和草稿不写入数据库，不自动提交到聊天、记忆、系统操作或云端。默认服务没有打开麦克风的 HTTP 路由。[桌面手动录音](../desktop/ManualSpeech.cs)通过[独立进程](../integration/manual_speech.py)调用本地识别，支持选择普通话或日语并单次录音 5 秒。本轮仅以合成数据检查这一路径。

## 不打开设备的检查

在项目根目录执行。以下命令不录音，不播放，不下载模型。

~~~powershell
python -B conversation/speech_input.py --check
python -B -m unittest conversation.test_speech_input -v
~~~

无参数也只检查。`ffmpeg_found`、`whisper_small_cached` 和 `python_modules_found` 分别表示找到了可执行文件、识别模型缓存及 Python 模块。检查不加载权重，不验证设备权限、FFmpeg 的录音驱动或音质。组件缺失时仍可用原有文字输入。

## 从可信的桌面宿主调用

~~~python
import asyncio
from conversation.speech_input import SpeechError, record_once, transcribe_pcm

# 仅在用户主动点击并确认这一次录音的事件中调用。
task = asyncio.create_task(record_once(selected_device, language="zh", seconds=5,
                                       confirmed=user_confirmed_this_capture))
draft = await task
# 仅把 draft.text 填入本地可编辑输入框。等待用户明确点击发送。
~~~

- `selected_device` 使用用户选定的 Windows 麦克风显示名。每次录音都需要单独确认，`confirmed` 默认关闭。只接受 1 至 15 秒的整数，每次最多一段，录音和识别期间同进程的另一次录音请求返回 `busy`，不排队。
- 开始前停止当前播报，显示麦克风状态、剩余时间和取消按钮。取消、失焦或退出时调用 `task.cancel()` 并等待任务结束，处理 `asyncio.CancelledError`。适配器会终止它创建的采集或识别进程，并丢弃结果。宿主还应按轮次编号丢弃迟到草稿。录音最多额外等待 3 秒启动和收尾，转写进程超时 90 秒。
- 若宿主已有按住说话界面，按下时才开始本地采集，松开即关闭设备，再调用 `draft = await transcribe_pcm(pcm_bytes, language="ja")`。按住期间由宿主负责取消、失焦处理和 15 秒上限。不要把单次固定时长录音的取消当成提交操作。
- 两个函数都返回 `SpeechDraft(language, text)`。语言仅支持 `zh` 或 `ja`。输入为 16 kHz、单声道、16 位有符号小端 PCM 原始字节，无 WAV 文件头，0.25 至 15 秒。近静音检查仅按样本峰值判断，噪声仍可能误识别。请始终让用户核对草稿，明确确认后才将其作为普通聊天文字提交，云模式下提示将发送这段文字。
- 捕获 `SpeechError` 后只显示固定错误码，例如 `confirmation_required`、`missing_local_components`、`too_quiet`、`capture_failed`、`capture_timeout`、`decode_failed` 和 `decode_timeout`。禁止自动重试开麦或改用在线识别。请勿记录输入参数、PCM、草稿及子进程标准输出。

非 Python 宿主可通过匿名管道调用 `python -B conversation/speech_input.py --pcm-stdin --language ja`，按上述规格发送二进制 PCM，写入后关闭标准输入。若要直接使用单次录音模式，**仅在用户明确同意本次录音后**，由宿主传入 `--record-once --device "<本机麦克风显示名>" --seconds 5 --language zh`。命令行开关本身代表本次授权，不能绑定开机启动或后台计时器。命令行宿主需要能终止整个子进程树，例如在 Windows 作业对象中托管，避免只终止外层 Python。

成功时标准输出是单个 JSON 对象，含 `type="draft"`、`language`、`text`、`requires_confirmation=true`。宿主应私下读取，切勿把带文字的输出转给公共日志。失败时返回非零退出码。语音识别和声音合成互相独立，转写不使用角色音色素材。

## 本地依赖及许可

- Python 3.11+ 标准库。Windows 单次录音只调用本机已有的 `ffmpeg.exe`，需要 DirectShow 输入支持。本机 FFmpeg 8.1 的 `-license` 标明 GPL-3.0-or-later，未随项目再分发。
- 转写使用本机已有的 PyTorch 2.10.0 和 NumPy 2.3.5（BSD-3-Clause）、Transformers 4.51.3、Hugging Face Hub 0.36.0 和 safetensors 0.7.0（Apache-2.0）。均为可选组件，基础聊天服务无需安装。
- 只读 `~/.cache/huggingface/hub/models--openai--whisper-small/snapshots/` 下的完整本机快照，模型与许可见 [Whisper-small 模型卡](https://huggingface.co/openai/whisper-small)。识别进程使用 CPU、离线模式、`local_files_only=True` 和 safetensors。不会自动安装、下载、使用较大的其他模型或调用语音云服务。每次单独启动并释放模型，有冷启动开销。

## 验证记录

2026-12-26，Windows 11，Python 3.14.0。六项单元测试使用合成字节和模拟进程，验证显式同意、参数校验、近静音拦截、两种语言的草稿、并发拒绝、取消、超时回收以及固定错误码。

另用 Windows 系统女声在内存中合成“你好，今天是星期六。”，将原始 PCM 直接传入 `--pcm-stdin --language zh`，本机 Whisper-small 返回“你好,今天是星期六。”及 `requires_confirmation=true`。含冷启动约 13 秒。此项验证覆盖离线真实识别引擎，不代表实时性能。未开启麦克风或扬声器，未验证实际录音、日语真实语料、回声处理及桌面交互。

运行 `python -B conversation/verify_voice.py --system-voice --recognize` 可追加一轮日语合成与转写测试。要求系统已有可生成 16 kHz 音频的日语女声及上述本机识别组件。测试仅在内存使用固定测试句。Microsoft Haruka 合成的「朝の空は青いですね。」由本机 Whisper-small 识别，忽略空白和标点后吻合。转写含冷启动耗时 13.62 秒，没有自动提交。另有 `transcribe_sample(pcm, rate, language="ja")` 供[已筛选片段](VOICE_DATASET.md)使用。采样率在 16 至 48 kHz 之间且不等于 16 kHz 时，通过本机已有 FFmpeg 的原始 PCM 管道重采样识别副本。
