# Amadeus 本地语音合成候选与实测计划

**本机试听进展**　用户已确认本次本地中日双语合成试听授权。两个候选均已在本机完成一次短样本试验。[双语盲听页](voice_data/ab/listen/index.html)与[实测记录](voice_data/ab/README.md)仅在本机提供。未训练模型或启用桌面自动播放。

**盲听选择**　用户选择 A，对应 GPT-SoVITS V5 Turbo。经用户另行确认本机中日对话与缓存授权，桌面已提供 A 选项，默认静音。Qwen3-TTS 0.6B Base 仅保留作对照。最新接入与计时见[本机播放说明](GSV_DESKTOP.md)。

以下为试听前的静态核查和测试计划。桌面实时响应、打断和闲置卸载仍需整体验证。

建议将 GPT-SoVITS V5 Turbo 作为首个待测候选，目标是可选普通话或日语朗读，底部同步显示双语字幕。它有四步默认配置，值得先测试短句响应。Qwen3-TTS 0.6B Base 仅列作可选对照。保留现有云端对话方案，不恢复已删除的本地 Qwen 对话模型。未明确选择本地 TTS 时继续静音或使用已获准的预录片段。

## 一、版本、权重与许可

| 核查项 | Qwen3-TTS 0.6B Base | GPT-SoVITS V5 |
| --- | --- | --- |
| 实际版本 | [Qwen/Qwen3-TTS-12Hz-0.6B-Base](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-0.6B-Base)，区别于 CustomVoice 和 VoiceDesign | [官方 V5 说明](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/README.md#L376-L390)及[权重目录](https://huggingface.co/lj1995/GPT-SoVITS/tree/main/gsv-v5-pretrained)可核对 `v5turbo`、`v5dev`。[GitHub Releases](https://github.com/RVC-Boss/GPT-SoVITS/releases) 核查时未列独立发行包 |
| 主项目代码 | [Apache-2.0](https://github.com/QwenLM/Qwen3-TTS/blob/022e286b98fbec7e1e916cb940cdf532cd9f488e/LICENSE) | [MIT](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/LICENSE)，© 2024 RVC-Boss |
| 权重公开标注 | [模型卡 Apache-2.0](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-0.6B-Base) | 上游指向的 [lj1995/GPT-SoVITS 仓库](https://huggingface.co/lj1995/GPT-SoVITS)标注 MIT。V5 子目录可见同一仓库级标签，未见针对 V5 各文件另附的授权文本 |
| 中日语 | [模型表](https://github.com/QwenLM/Qwen3-TTS/blob/022e286b98fbec7e1e916cb940cdf532cd9f488e/README.md#L74-L79)列中文、日语等十种语言。Base 行未列自然语言指令控制能力，不能预设它能按情绪标签控制演技 | [代码支持](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/GPT_SoVITS/TTS_infer_pack/TTS.py#L352-L360) `zh`、`ja` 和纯语言模式，V5 采用[多语列表](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/GPT_SoVITS/TTS_infer_pack/TTS.py#L418-L425)。[项目说明](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/README.md#L30-L37)支持跨语种，未给出本目标说话人的准确率 |

权重仓库的标签不能替代对第三方来源和语音权利的核查。GPT-SoVITS 的[致谢](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/README.md#L468-L474)涉及 [Tencent HuBERT 的 MIT 模型卡](https://huggingface.co/TencentGameMate/chinese-hubert-base)和 [HFL RoBERTa 的 Apache-2.0 模型卡](https://huggingface.co/hfl/chinese-roberta-wwm-ext-large)。未逐字节验证打包文件与上游版本的对应关系。若后续分发，应保留相应版权、许可及适用的 NOTICE 和修改说明，核对每项附属模型、词典、编解码器及资产的许可。

## 二、本机资源与依赖

Windows 11，Intel Core i7-14650HX，24 个逻辑处理器。系统可见物理内存 15.71 GiB，采样时约 2.49 GiB 可用。NVIDIA GeForce RTX 4060 Laptop GPU，驱动 617.71，显存总计 8,188 MiB，采样时空闲 7,341 MiB。数据来自只读系统内存及 CPU 查询、`nvidia-smi`。空闲量会变化，未进行 CUDA 初始化或模型峰值测量。**这次采样尤其要注意系统内存余量，不能只看显存。**

已装 Python 3.14.0、PyTorch 与 torchaudio 2.10.0、Transformers 4.51.3、NumPy 2.3.5，仅核对包元数据。两套上游环境存在版本差异。后续若获准测试，各自独立隔离依赖，绝不覆盖桌面、对话或 Whisper 的现有环境。

- **Qwen3-TTS** 的 [pyproject.toml](https://github.com/QwenLM/Qwen3-TTS/blob/022e286b98fbec7e1e916cb940cdf532cd9f488e/pyproject.toml#L5-L33)要求 Python ≥3.9，固定 Transformers 4.57.3 和 Accelerate 1.12.0，并使用 torchaudio、SoundFile、librosa、SoX、ONNX Runtime 等。[官方示例](https://github.com/QwenLM/Qwen3-TTS/blob/022e286b98fbec7e1e916cb940cdf532cd9f488e/README.md#L106-L142)使用 Python 3.12，建议兼容硬件采用 FlashAttention 2。[FlashAttention 上游](https://github.com/Dao-AILab/flash-attention#installation-and-features)注明 Windows 编译仍需更多测试，先将其视为可选优化。[完整目录](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-0.6B-Base/tree/main)约 2.52 GB，主权重约 1.83 GB，[语音分词器](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-0.6B-Base/tree/main/speech_tokenizer)约 682 MB。
- **GPT-SoVITS** 的[已测环境](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/README.md#L62-L88)包含 Python 3.11、PyTorch 2.7.0、CUDA 12.8。这是项目环境记录，未证明每个组合已验证 V5。[依赖表](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/requirements.txt)要求 NumPy <2、librosa 0.10.2、Transformers ≥4.51 且 <5、pyopenjtalk、pypinyin、torchaudio、FFmpeg 相关组件等。[V5 默认配置](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/GPT_SoVITS/TTS_infer_pack/TTS.py#L324-L360)继承 V4 的 `s1v3.ckpt`、中文 HuBERT 与 RoBERTa，并选择对应 S2 和 [V5 声码器](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/GPT_SoVITS/TTS_infer_pack/TTS.py#L726-L750)。[V5 文件夹](https://huggingface.co/lj1995/GPT-SoVITS/tree/main/gsv-v5-pretrained)包含两份各 766 MB 的 S2 权重和 57.8 MB 声码器。只选其一再加 [S1 约 155 MB](https://huggingface.co/lj1995/GPT-SoVITS/tree/main)、[HuBERT 约 189 MB](https://huggingface.co/lj1995/GPT-SoVITS/tree/main/chinese-hubert-base)、[RoBERTa 约 651 MB](https://huggingface.co/lj1995/GPT-SoVITS/tree/main/chinese-roberta-wwm-ext-large)，所列文件合计约 1.82 GB。

上述均为文件大小，不能据此推出最低显存、RAM 峰值、完整安装空间或实时性能。没有查到能直接适用于本机和桌面并发场景的官方最低资源保证。

## 三、哪些速度数字适用

1. [Qwen3-TTS 技术报告 3.4 表 2](https://arxiv.org/html/2601.15621v1#S3.SS4)中，12Hz 0.6B、并发 1 的首包延迟为 97 毫秒，实时率 RTF 为 0.288。测量使用内部 vLLM V0、torch.compile 和 CUDA Graph，每包约 320 毫秒语音。该节没有给出这台笔记本的结果，数字也不含 GPT 等待、进程冷启动和本机播放缓冲。[公开 Python 接口](https://github.com/QwenLM/Qwen3-TTS/blob/022e286b98fbec7e1e916cb940cdf532cd9f488e/qwen_tts/inference/qwen3_tts_model.py#L460-L468)注明该开关只模拟流式文本输入，实际[先生成后返回整段波形](https://github.com/QwenLM/Qwen3-TTS/blob/022e286b98fbec7e1e916cb940cdf532cd9f488e/qwen_tts/inference/qwen3_tts_model.py#L547-L576)。不能把报告首包值当成该接口的默认表现。
2. Qwen 的[多语测试](https://github.com/QwenLM/Qwen3-TTS/blob/022e286b98fbec7e1e916cb940cdf532cd9f488e/README.md#L561-L646)给出 12Hz 0.6B Base 对应中文、日语的 WER 表值 1.145 和 6.404，使用上游数据与[评测参数](https://github.com/QwenLM/Qwen3-TTS/blob/022e286b98fbec7e1e916cb940cdf532cd9f488e/README.md#L463-L466)。[跨语种表](https://github.com/QwenLM/Qwen3-TTS/blob/022e286b98fbec7e1e916cb940cdf532cd9f488e/README.md#L771-L810)只列 1.7B 的 Qwen 版本，不能将其日语参考转中文数据套到 0.6B。
3. GPT-SoVITS [首页](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/README.md#L46-L47)的 4060 Ti 上 RTF 0.028 对应 **V2 ProPlus**。V5 的[默认采样步数](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/GPT_SoVITS/module/models_v5.py#L42-L55)为 Turbo 4 步、Dev 32 步，步数不等于耗时比例。V5 [启用声码器](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/GPT_SoVITS/TTS_infer_pack/TTS.py#L600-L641)，所查[推理分支](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/GPT_SoVITS/TTS_infer_pack/TTS.py#L1214-L1218)会把流式请求改为分段返回。不能据此宣称逐字流式播报。未找到该版本在本机型号下可复核的官方首包延迟、RTF 或显存峰值。

## 四、神经语音引擎接入与卸载方案

- **单一实例。** 启动桌面时不加载神经语音模型。用户开启动态合成、选择已核准的本地素材且需朗读新台词时才启动一个独立工作进程。只接受本地已备齐的模型与固定配置，禁用自动下载、代理和遥测。缺文件或内存不足时保留字幕和动作。不得悄悄换声线、启用云语音或主动关闭其他程序。
- **排队与打断。** 单进程单请求，按完整短句输出。保留会话及轮次编号，合成结果与字幕都须匹配当前轮次。新输入立即停播并丢弃旧队列，若推理无法合作取消则结束旧进程，确认退出后才能再启动。切换候选时也必须先卸载。首次测试将 Whisper 识别与合成串行安排。
- **回收。** [会话适配器](voice_session.py)默认在合成任务结束并闲置 30 秒后请求卸载，自动测试把此间隔缩短至 0.1 秒。真实引擎及工作进程的退出和资源回收仍须实测。关闭语音、退出、切换引擎或内存紧张时立即释放。清空音频和参考特征，退出工作进程，核查显存和进程内存回落。不得靠清空缓存函数推断已完全卸载。超时、低内存和取消均不自动重试。
- **隐私。** 音频、参考文本、特征与评测文件只在本机处理，不进入 GPT、网页或日志。记录模型版本、资源与耗时即可。仅存量预录播放许可不能代替动态合成、跨语种或训练授权。

## 五、授权后如何做中日语横评

1. 单独确认目标说话人的本地合成及相应语言范围。没有这些权限时保持静音或仅按播放许可使用既有片段。授权范围允许时，从同一人、独白、无配乐、无重叠的素材选 3、5、9 秒三档，人工校对原文。Qwen 的[参考接口](https://github.com/QwenLM/Qwen3-TTS/blob/022e286b98fbec7e1e916cb940cdf532cd9f488e/README.md#L241-L245)可用音频与逐字稿。GPT-SoVITS [检查 3 至 10 秒](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/GPT_SoVITS/TTS_infer_pack/TTS.py#L907-L919)，且 [V5 需要提示原文](https://github.com/RVC-Boss/GPT-SoVITS/blob/6d51ffceafbf240145619af4c92408a6e54b7924/GPT_SoVITS/TTS_infer_pack/TTS.py#L1261-L1267)。按来源分开参考与验收素材，不使用待评句作参考。
2. 两个主候选固定为 V5 Turbo 和 0.6B Base，在授权允许每个候选参与时依次测试。使用同一批自拟中日双语短句，各 12 句，覆盖问候、数字日期、专有名词、疑问、解释与轻微情绪变化。同样本先测日语参考到日语。仅在另有跨语种许可时增加日语参考到中文。有同一目标说话者的合法中文参考时，另测中文到中文及中文到日语。缺项明确留空，不用其他人的声音补齐。
3. 每个引擎记录三次独立冷启动和三轮热运行。分别记录加载、收到完整短句至首段可播放、播放开始、整句生成、打断至静音和卸载时间。RTF 定义为生成秒数除以音频秒数。按语言与长度报告中位数、P95、峰值 RAM 和显存、桌面帧时间及失败率。保持桌面负载一致，不同时运行两套引擎。另测空闲卸载和频繁切换，确认不会遗留进程或旧轮次音频。
4. 人工盲听时随机化顺序，等响试听，分别评估日语重音与停顿、中文声调、错漏字、情绪贴合、音色一致性及伪影。若获准比较原始参考才评价目标相似度。优先满足不中断桌面、可及时打断、语句正确，再比较表现力及速度。没有实测成绩前不承诺任意台词的实时效果或逐字复现。
