# 本机语音验收

打开[台词试听](listen.html)，可以按动作、待机、拖放、固定答复等场景筛选，也可以搜索中日台词。点击一行的“日语”或“普通话”可以直接播放和暂停。在播放器顶部切换语言或使用上一句、下一句时只换选，按播放键才会出声。

试听页只读取项目内的固定录音，浏览器音量与桌面应用设置独立。这里播放的是原始 WAV。桌面应用会添加本机试听增益，并按应用音量调节下一段。试听不发起动作请求，不启动模型，不读取历史记录、文件名或设置。请将录音和试听索引留在已授权的本机。

## 覆盖范围

| 场景 | 双语台词组 | 播放行为 |
| --- | ---: | --- |
| 待机、分时段问候、悬停和点击 | 128 | 启用本机角色语音、闲时互动和闲时语音后使用。只有当前语言的录音通过校验才会展示对应语音台词 |
| 原地动作 | 49 | 直接请求时不依赖闲时开关。挥手、点头、举手沿用原有录音 |
| 走动、换装、连播、停止、语言切换和状态反馈 | 26 | 只根据控制器已观察到的结果播放。连播时各步在动作开始后播放对应台词 |
| 文件拖放 | 15 | 根据当前阶段选择固定语音，不接收文件名或路径。系统受理、结果未核实、取消与核实回收使用不同台词 |
| 固定问候和离线答复 | 32 | 包含六组日常离线答复，与新条目共用同一套 WAV 格式 |

以上分类有复用。互动台词表含 215 对，与固定对话表共享 10 对，去重后共 **237 对，474 段**。第 12 版新增 62 个 WAV，并替换了中日各一条连续演示开场录音。录音存放在 `conversation/.voice_cache/gsv-v5turbo-v1/`。

## 隔离检查

从项目根目录运行，需要 Windows x64、.NET Framework 4.8 的 C# 编译器、本地缓存的 WebView2 依赖包、Python 和本机授权录音。请使用脚本建立临时配置和文件副本。测试可执行文件会改写这些临时副本，不要单独启动。

~~~powershell
python -B -X utf8 conversation/gsv_cache.py --check
python -B -X utf8 conversation/companion_cache.py --check
python -B -X utf8 integration/voice-acceptance/listen_index.py
python -B -X utf8 -m unittest conversation.test_companion_cache integration.test_speech_language
python -B -X utf8 integration/voice-acceptance/verify.py
python -B -X utf8 integration/voice-preference-checks/entry.py
python -B -X utf8 integration/voice-preference-checks/verify.py
python -B -X utf8 integration/voice-preference-checks/layout.py
python -B -X utf8 conversation/verify_voice_startup.py
python -B -X utf8 integration/voice-preference-checks/idle.py
~~~

- `verify.py` 编译完整桌面宿主，不运行该宿主。含 FrameVault 的版本需要与画面配套的 `desktop/EnsembleCatalog.cs`，也可在测试目录下从 `avatar/offline-stage/ensemble/EnsembleCatalog.cs` 引入。随后编译独立入口，逐一读取 386 个本机互动语音触发组合，检查语种、WAV 格式、元数据、摘要、时长和口型。三个共享动作各查两次。
- 模拟设备验证待机播放、用户打断、等待旧音频释放、步骤交接、切换语言、静音、文件拖放阶段、损坏录音和驱动失败。独立行走检查覆盖左右方向、空间不足、减少动画、头像切全身时相机无响应，以及新会话替代旧请求。最后给真实输出类注入静音时钟，验证四档音量、取消、异常和恢复。分别模拟打开设备、读取播放位置和释放缓冲期间的驱动阻塞。全程不打开声卡。
- `entry.py` 编译生产入口中的参数与目录选择逻辑，在临时桌面目录内跨八个独立进程验证默认启动、自动登录参数、测试隔离、用户指定本机语言、静音优先级和独立音量。验证代码在创建宿主窗口之前截断，替换了服务及预热接口。启动报告中的 `voice=muted` 是加载偏好前的启动器握手字段。请以恢复偏好后的菜单状态为准。
- 语音偏好与启动脚本使用临时配置、模拟引擎和真实管道。覆盖托盘状态、缓存先于模型就绪、单进程预热、切换语言、手动暂停、静音、预热失败后的恢复和权限边界。布局脚本在隐藏状态下校验五种缩放和两种授权状态。
- `idle.py` 约需六分钟。使用生产计时器和离线模拟引擎，独立测量只读缓存进程的 45 秒闲置释放、已加载进程的 5 分钟闲置释放、取消阻塞中的推理和恢复。
- `integration.test_speech_language` 使用隔离的本机回环服务，验证一次性试音不会覆盖持久选项，以及静音或其他服务授权不会打开本机提示音。固定语音与操作反馈不使用用户的自由输入作为合成内容。

## 维护

[互动台词表](../../conversation/companion_lines.tsv)每行依次为场景、稳定编号、中文台词、日语台词，字段以制表符分隔。变更时同步控制器短语和 `JapaneseSource.cs` 的静态映射。用 `python -B -X utf8 conversation/companion_cache.py --emit-csharp` 生成三个固定映射方法。校验会拦截未登记的台词、错误语种和摘要不匹配的录音。

本机录音修复方法见[语音播放与验收](../../conversation/GSV_DESKTOP.md)。录音变更后用 `python -B -X utf8 integration/voice-acceptance/listen_index.py --write` 刷新时长和波形，并重新运行检查。索引只使用代码中登记的编号，不扫描私人录音目录。

## 验收边界

这些检查验证代码、录音数据和模拟设备状态。实际扬声器音量、用户听感、真实登录后的桌面表现、真实文件操作以及提权弹窗需要在相应设备和授权条件下观察。隔离检查不启动或替换用户桌面，不做真实打开、提权或回收。
