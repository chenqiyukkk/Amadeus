# 日语人声素材的本地审核和切分

[准备工具](voice_dataset.py)只处理用户提供并逐条审核的独立日语人声。没有自动获取素材、联网、说话人识别、音轨分离、训练或克隆功能。原始文件、许可依据、标注与导出均留在已忽略的 `conversation/voice_data/`。请保管好这个目录，Git 忽略规则不提供加密或访问控制。

本轮以 2011 年版《命运石之门》第 2 至 5 集中红莉栖本人的日常交流为参考。可先选平常交谈、认真追问、轻微吐槽和关心对方等场景。讲座中辩论、在实验室共同研究的背景可参阅[万代频道第 2 集](https://www.b-ch.com/titles/2985/002)和[第 5 集](https://www.b-ch.com/titles/2985/005)的文字简介。分集页面仅提供剧情背景。

第一批建议准备 5 至 10 条干净的 3 至 10 秒短句，每条尽量只有一个完整意思，保留自然停顿和尾音。这个数量便于快速发现串音、削波、断字及字幕对应问题。一条合格片段即可验证预录播放。任意台词的动态合成需要另行确定许可、方案和验收标准，当前不能从片段数量推算可达到的音色或承诺实时性能。

## 操作

1. 在 `conversation/voice_data/source_audio/` 放置有明确许可的单声道、16 位有符号 PCM WAV，采样率 16 至 48 kHz。只用本地普通文件，不接受链接、子路径和网址。文件名使用 1 至 64 位英文字母、数字、下划线或短横线，加小写 `.wav`。
2. 复制[空白审核模板](voice_manifest.example.json)为 `conversation/voice_data/manifest.json`，已有清单时保留原件并合并条目。清单采用 UTF-8，最多 4 MiB。人工核实目标说话者、素材使用范围、独白纯净度、起止时间、日语原文和情绪。下方示例的许可与审核默认关闭。未确认的字段必须保持关闭或未知。
3. 在项目根目录运行检查。它只输出计数和拒收原因，不显示音频文件名、台词和授权凭证。检查通过后使用新批次名导出。`--clips` 只在需要本地预录候选时使用。

~~~powershell
python -B conversation/voice_dataset.py --check
python -B conversation/voice_dataset.py --build review_01
python -B conversation/voice_dataset.py --build review_02 --clips
~~~

不传参数等同于 `--check`。输出位于 `conversation/voice_data/exports/<批次名>/`，不存在的目录按需创建。批次名和其他标识符采用与文件名主体相同的字符限制。拒绝 Windows 保留设备名、重复标识和覆盖已有批次。完整批次通过校验后才移入目标位置。没有通过审核的样本时退出码为 1，构建模式仍可留下仅含拒收情况的报告。部分通过时请检查 `rejected` 数量。

## 清单示例

~~~json
{
  "target_speaker": "kurisu_ja",
  "sources": [
    {
      "group": "sg2011_ep02",
      "file": "take_01.wav",
      "rights": {
        "confirmed": false,
        "reference": "",
        "prepare": false,
        "training": false,
        "playback": false
      },
      "segments": [
        {
          "id": "sample_001",
          "start_ms": 500,
          "end_ms": 3500,
          "speaker": "kurisu_ja",
          "speaker_checked": false,
          "overlap": null,
          "music": null,
          "clean": false,
          "language": "ja-JP",
          "transcript": "テスト",
          "proofread": false,
          "emotion": "neutral",
          "clip": {
            "trigger": "测试片段",
            "text": "测试",
            "action": "nod"
          }
        }
      ]
    }
  ]
}
~~~

### 如何审核

- 每份来源只声明一次。`rights` 对该文件内所有片段生效。许可依据独立保留，`reference` 填本机对应记录的代号，格式为 `AUTH-` 加 1 至 56 个字母、数字、下划线或短横线。人工确认后才设置 `confirmed=true`。还需 `prepare=true`，并将 `training`、`playback` 分别设为明确的布尔值。两个用途都未获授权时不读取音频。工具只能检查声明，无法判定授权真实性或适用范围。
- `training=true` 才能导出用于后续训练或验证的语料。仅获播放许可的素材须同时允许整理，标为 `training=false, playback=true`，只可作为预录候选。训练、克隆、转换、发布和商业使用的许可范围需分别确认。本工具没有训练或发布入口。
- `speaker` 必须与目标标识相同，并由人工确认 `speaker_checked=true`。听辨后要求 `overlap=false`、`music=false`、`clean=true`。有重叠对白、配乐、明显环境声、失真或说话人不确定的片段不通过。不得用其他声线代替目标角色。
- `start_ms` 包含起点，`end_ms` 不含终点，均为从文件开头计算的整数毫秒。每段 0.5 至 15 秒，起止时间向下取整到采样点。保留原采样率和波形，不做变速、降噪或增益调整。
- 使用 `ja-JP`，逐字核对 `transcript` 后才设 `proofread=true`。要求 1 至 240 字符、至少一个假名。纯汉字日语句也会暂时拒收，请先保留原始标注。情绪限 `neutral`、`curious`、`amused`、`embarrassed`、`concerned`、`serious`。
- `clip` 可整项省略。预录播放要求 `trigger` 唯一，中文 `text` 含汉字且不含假名，均为 1 至 240 字符。`action` 仅限[原地动作](GESTURES.md)和 `none`。同批次最多 64 个可播放片段，清单不超过 128 KiB。工具用现有 [clips.load_catalog](clips.py) 复查输出。

## 可选的日语原文草稿

把一段的许可、说话人、日语、无配乐、无重叠人声、洁净度和时间范围核实后，可在人工校对之前运行以下命令。将示例编号替换为对应的 `id`。

~~~powershell
python -B conversation/voice_dataset.py --draft sample_001
~~~

命令只按指定起止毫秒截取该片段并质检。合格后使用[本地识别器](SPEECH_INPUT.md)转写日语。使用已有 Whisper-small，缺失时不下载。采样率不为 16 kHz 时需要已有 FFmpeg，只对内存中的识别副本重采样。此步骤不启动麦克风，不处理整集或自动判定说话人。

草稿留在 `conversation/voice_data/drafts/<id>.json`。命令行不显示原文，不改清单，不覆盖已有草稿。根据疑问词、笑声文字或关心用语等少量规则给出 `emotion_hint`，没有线索就留空。它不分析真实语调，反讽、害羞和否定含义需要人工判断。正式字段保持 `emotion=null`、`proofread=false`。听辨后把校对过的日语、最终情绪和对应中文填回清单，再标记校对完成。导出不自动使用草稿。

## 导出和质量比较

`review.json` 包含每段的 `id`、来源分组、审核结果与可用的质量指标。音频审核采用以下初筛阈值，可用于定位异常，不代表听感或说话者相似度。

| 指标 | 处理方式 |
| --- | --- |
| `rms_dbfs`、`peak_dbfs` | 相对满量程的均方根与峰值，最低记为 −120 dBFS。均方根低于满量程的 0.5% 时拒收 |
| `quiet_fraction` | 约 20 毫秒分帧，帧内绝对峰值低于 328 的帧占比超过 70% 时拒收 |
| `clipped_fraction` | 绝对值达到 32760 的采样点占比达到 0.1% 时拒收 |
| `dc` | 平均值绝对值超过满量程的 3% 时拒收 |

`shortlist` 提供至多五个 3 至 10 秒的候选片段供本地人工比较。只从训练集或获准训练但尚未划分的片段选择，依次优先削波少、近静音少、均方根接近 −20 dBFS 的片段。选择前仍需听辨发音、停顿和情绪。无真实样本时无法评价角色音色。

### 防止同源泄漏

- `group` 由人工按实际来源填写。同一集、同一录制场次或同一母带拆出的文件共用一个组，忽略英文字母大小写。完全一致的录音文件不能在训练许可下跨组重复登记，完全一致的片段 PCM 只保留先通过审核的一份。重新编码、改过音量或切点不同的副本无法仅靠文件摘要识别。
- 至少有两个可训练来源组时，工具按组名摘要固定排序，约 20% 的组留作验证，最少一组。组集合不变时，调整清单顺序不影响分组。增加或移除来源可能改变划分，比较实验时应沿用同一份已审定的分组。仅有一组时只生成 `unsplit`，不伪造独立验证集。
- `train.json`、`validation.json` 或 `unsplit.json` 中的 `audio` 相对于批次目录。索引包含分组、日语原文、校对标记和情绪。仅使用对应索引读取语料，禁止递归扫描整批次，否则可能混入验证集或仅播放授权的文件。
- 预录候选在批次内独立的 `clips/` 中，含 `catalog.json` 和 WAV 文件。工具不会改动当前播放目录。人工复核后，在现有播放清单中合并已批准的条目并复制对应音频，保留已有文件，避免同名冲突。随后执行 `python -B conversation/server.py --check-clips` 做静音检查。手动启用方式见[对话模块文档](README.md)。

## 验证与依赖

~~~powershell
python -B -m unittest conversation.test_voice_dataset -v
~~~

2026-12-26，Python 3.14.0，12 项测试通过。另在临时隔离目录实际调用 `--check` 和 `--build acceptance --clips`。三份合成非音乐 PCM 分别归入训练、验证、仅播放，三个获准播放的条目均通过现有加载器。用系统日语测试音另构造一条临时 48 kHz 样本，实际调用 `draft_segment`，本机 FFmpeg 和 Whisper-small 完成重采样及转写。日语原文吻合，正式情绪为空，校对状态为否，导出审核仍未放行。未打开麦克风或扬声器，未读取真实素材，未下载、训练或克隆任何声音。

基础检查和导出使用 Python 3.11+ 标准库（PSF License）和现有播放模块，依赖及许可沿用 [README](README.md)。可选草稿使用本机已有识别组件，依赖和许可见[语音输入](SPEECH_INPUT.md)。没有随项目分发额外库或第三方语音资产。
