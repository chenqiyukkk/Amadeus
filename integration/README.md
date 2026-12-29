# Amadeus 20261227.13 集成说明

双击根目录 [Amadeus.exe](../Amadeus.exe) 直接挂载到 Explorer 桌面图标下。首次启动为全身居中、白大褂、水波背景、本机规则回复和静音。首次使用不会开启本地记忆、登录自启或录音。已开启过的本地记忆沿用原设置。日常操作见[根目录说明](../README.md)。[真实桌面验收](NATIVE-DESKTOP.md)和[此前的离屏录制](WALLPAPER.md)分别记录。

## 入口与选屏

本版支持[连续动作预览](test-output/movement-review/Sequence.mp4)、[中日语试说与启动预热](../conversation/GSV_DESKTOP.md)。默认静音只适用于没有选择过语音的首次使用。已有的本机 A 选择可以跨启动恢复，云端朗读仍需有效的单独授权。

本次更新见[对话动作与验证](../conversation/GESTURES.md)。[上一版桌面体验验收](COMPANION-20261227.11.md)涵盖原生聊天窗、人物、设置和下方居中字幕。日常模式保留 Windows 的任务栏和图标。此前的[顶栏、Dock 和环绕图标验收](NATIVE-EXPERIENCE.md)用于旧版测试。网页菜单保留于普通预览与备用面板。

| 入口 | 行为 |
| --- | --- |
| [Amadeus.exe](../Amadeus.exe) | 传入 `--local --desktop`。隐藏控制窗，启动[原生宿主](../desktop/README.md)和自有本机服务。点击人物、托盘或使用 Alt+Shift+A。失焦收起时保留草稿，按 Esc 主动收起时清除当前草稿。Ctrl+H 管理会话，Ctrl+N 新建会话。 |
| [Start-Amadeus-Preview.cmd](../Start-Amadeus-Preview.cmd) | 传入 `--local --scene`，打开普通预览窗口，保留人物点击、Dock 和虚拟图标。 |
| [Start-Amadeus-Debug.cmd](../Start-Amadeus-Debug.cmd) | 等同根目录启动器的 `--debug`，传入 `--local`。可管理记忆、选屏、核对桌面操作，从 **选项 → 壁纸预览** 切回。 |
| [desktop/Start-Amadeus.cmd](../desktop/Start-Amadeus.cmd) | 独立调试入口。无参数时仅运行离线窗口，不自动启动 Python 后端。可单独测试占位页和旧版对话接口。 |

原生入口默认只选择能核实的内屏，右键托盘可选屏或重试。冲突、背景层不可用或屏幕身份异常时停留在托盘说明原因。调试和预览窗口仍默认选择像素面积最小的屏幕。登录自启另行确认。宿主不替换系统壁纸或锁屏。

## 日常功能与授权范围

- 根目录入口提供**对话与双语字幕**。未启用模型时使用本机规则，已有授权的配置会随启动恢复。试发「你好」「请点头」或「こんにちは」。有效的双语回复在预览底部同时显示中日字幕。操作提案只显示固定提示，不会由聊天触发系统操作。仅有中文的本机结果和离线备用回复可单独显示中文。
- 从托盘或调试窗口的模式菜单进入 **本机朗读**，可选静音、日语或普通话。默认静音，朗读和录音分别选择语种。只有本轮允许朗读的完整回复才交给[本机 A 语音管道](../conversation/GSV_DESKTOP.md)。固定短句优先走缓存，动态句按需合成。Windows 测试音必须在调试子菜单明确选择。缺少音色、格式错误或超过宿主 15 秒上限时保留字幕。记忆摘录、操作提案和本机查询结果不朗读。字幕按播放进度分段，口型根据波形估算，不提供逐词时间戳。[接口与限制](../conversation/HOST_VOICE.md)
- **语音输入按次授权**。右键录音按钮选普通话或日语，左键授权本次 5 秒采集，再点取消。使用已有本机模型离线转写，只填入可编辑草稿，由用户核对后发送。没有常驻监听，缺组件时可继续打字。[语音输入与隐私](../desktop/ManualSpeech.md)
- **桌面环绕快捷方式**由用户主动勾选，初始为空。**普通预览**默认只显示能核实的“此电脑”“回收站”“控制面板”。托盘 **选择环绕图标…** 允许按次列出个人桌面快捷方式，进一步核验已勾选项。悬停只改变视线和局部指针，打开仍需前台原生确认。原有桌面排序和系统光标保持不变。[图标选择和确认](../desktop/OrbitReview.md)
- 预览和调试窗口都支持**只读查询**。可以发送「应用清单」「相关程序 .pdf」「文件夹清单」「查看音量」。宿主在聊天前分流，只向 [Amadeus.Actions.dll](../desktop/LocalQueries.md) 提交这四种查询。程序只查白名单，文件夹只查可核实的标准位置，音量只读。清单在预览中仅显示数量，调试窗口重查可查看名称。查询不进入聊天或记忆。
- **桌面助手**沿用 v0.2 的[原生预览、确认与撤销流程](SYSTEM-ACTIONS.md)。普通预览中识别到相应文件操作时返回调试窗口核对，真实目录整理只读预览。演示拾取在新建的样本中运行，预览中的「演示收纳」和「演示放回」仅改变画面。回收真实快捷方式另需两次明确确认，尚未实删验收。

## 服务、关闭与回退

[LocalService.cs](../desktop/LocalService.cs) 优先使用根目录 `.venv\Scripts\python.exe`，否则使用 PATH 中的 `python.exe`。以无窗口子进程运行 [service.py](service.py)，重定向标准流，从子进程环境移除 `OPENAI_API_KEY` 和 `PYTHONPATH`。此进程管理本机规则、已授权模型、[会话上下文](../conversation/CHAT_HISTORY.md)和可选长期记忆。启动通过本地私有管道查询会话和恢复模型授权，不发送联网测试。启用云端模型后，普通请求和符合条件的上下文会发到已确认的服务，可能产生费用。可选语音输入和朗读由宿主分别管理。

服务首先独占绑定 `127.0.0.1:18765`。仅在端口不可用的启动响应后用端口 0 重试，让系统分配空闲端口。不会接管已有服务或按端口结束进程。启动成功时通过匿名管道报告端口及会话凭证。凭证仅用于宿主进程与本机服务，不发送给网页或写入日志。

[Controller.cs](../desktop/Controller.cs) 串行处理输入。打断会让旧请求失效并停止当前朗读、口型和字幕。已完成并落库的记录仍需单独删除。桌面入口在启动时核对受保护的 GET /v1/status，服务退出或回复异常时明确说明失败。点击连接说明可重连本机，不自动重发。普通调试窗口仍有备用回复。

退出、改变记忆开关或重连时关闭自有子进程的标准输入。服务取消进行中的请求并等待 SQLite 工作线程完成。4.5 秒内无响应时宿主只终止自己启动并持有句柄的子进程。窗口异常退出时管道也会断开。WebView2 控件随窗体释放，使用独立浏览器配置目录，不结束其他应用的 WebView2。

## 接口约定

| 通道 | 约定 |
| --- | --- |
| 启动和鉴权 | 对话进程接收 `--port`，开启记忆时附带 `--memory-db`。所有 HTTP 路径要求私有管道协商的 `X-Amadeus-Session`。保留 Host、Origin、内容类型和字段校验，不开放跨域访问。 |
| 日常对话 | [Conversation.cs](../desktop/Conversation.cs) 向自有服务 `POST /v1/turn`，UTF-8 JSON 包含 `text`、`session_id`、`speech_language`、`request_id`、`expires_at_ms`，启用会话管理时附 `thread_id`。语言为 `ja-JP` 或 `zh-CN`，请求有效期 25 秒，客户端超时 30 秒。无代理、Cookie 或重定向。 |
| 回复 | 校验来源、所选会话、轮次、语言、情绪及提案。双语字幕来自 `subtitles.zh` 和 `subtitles.ja`。宿主只对允许播放的回复选用 `speech_ja` 或 `speech_zh`。提案不转交命令解析器。[服务字段](../conversation/HOST_VOICE.md) |
| 兼容与中断 | 独立调试窗口手动连接的兼容接口为 `POST /v1/chat`，只传 `text`、`session_id`，返回 `text`、`action`、`state`。宿主向 `POST /v1/cancel` 发送 `session_id`，读取 `cancelled`。独立服务没有上述附加鉴权。 |
| 页面 | [Stage.cs](../desktop/Stage.cs) 优先加载 [avatar/kurisu2d](../avatar/kurisu2d/README.md)。[bridge.js](../desktop/bridge.js) 将三字段状态派发为 `amadeus:state`，另传日文字幕、口型幅度、帧率、物理视口、动作及拾取阶段。预览只接受同一受信顶层页面的 `summon` 和限定会话的 `orbit.*` 消息。正式桌面的走动仅上报移动、停步横向偏移及回位。页面不接收服务凭证或语音数据，也没有文件操作或确认权限。 |
| 本地记忆管道 | UTF-8 JSON 按行发送。除 `status / list / delete / clear / stop`，还支持 `review / inspect / confirm / revise / undo_correction / withdraw`。编辑和删除不能与对话生成或请求读取并行。没有网页或 HTTP 记忆管理入口。 |

[记忆检查窗口](../desktop/MemoryReview.md) 每页最多 50 条，可核对来源、确认、更正、撤回、删除或清空。全新配置默认关闭。开关 `desktop/.local/memory-enabled` 和未加密数据库 `desktop/.local/profile.sqlite3` 由本项目各会话共用。关闭记录与召回不删除旧库。关闭后主动检查旧库时启动临时 `--review-only` 进程，只管理已有本机库，不绑定端口或发放凭证。

开启记忆时，包装层通过 `/v1/chat` 注册的绑定方法取得与 `/v1/turn` 共用的 Conversation 对象，复用 Memory 的 `_worker` 和 `_store`。聊天后通过 `status` 等待已排队的写操作。若路由注册方式或内部工作线程接口变更，应同步更新 [service.py](service.py) 并运行进程级回归。本机进程隔离不防范同机其他高权限进程。

## 运行环境与许可

- Windows x64、.NET Framework 4.8、Windows PowerShell 5.1、WebView2 Evergreen Runtime。首次找不到 exe 时启动器调用 [build.ps1](../desktop/build.ps1)。缺少缓存时需联网取得固定 NuGet 包，已有本机构建可离线启动。[WebView2 校验值、系统组件与第三方声明](../desktop/DEPENDENCIES.md)
- Python 3.11 或以上，需内置 sqlite3 和 [aiohttp](../conversation/requirements.txt)。既有环境记录为 Python 3.14.0、SQLite 3.50.4、aiohttp 3.13.3。Python 采用 PSF 相关条款，SQLite 为公有领域，aiohttp 采用 Apache-2.0 AND MIT。沿用[对话模块](../conversation/README.md)和[记忆模块](../memory/README.md)的依赖与许可。按次转写还需[现有本机模型及依赖](../desktop/ManualSpeech.md)，启动器不自动下载。
- 角色取自项目已有[二维素材包](../art-review/Kurisu-2D/README.md)，遵循[二维素材许可](../avatar/kurisu2d/DEPENDENCIES.md)。[旧版素材边界](../avatar/DEPENDENCIES.md)继续适用于回退资源。预览、缓存、截图与录屏只供私人核验。没有训练或还原角色原声。
- [录制](../desktop/Recording.cs) 与[编码](encode-demo.ps1)使用已安装的 FFmpeg / ffprobe 8.1 与其 libx264 构建，未分发这些工具。日常运行无需 FFmpeg。历史调研及许可记录保留在 [research](../research) 和各模块文档中。

若迁移到缺少 Python 依赖的新机器，可从项目根目录创建项目专用环境。以下命令仅安装本机对话依赖。

```powershell
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r .\conversation\requirements.txt
```

## 复测

真实挂载需单独运行 [Start-Amadeus.cmd --verify-native](NATIVE-DESKTOP.md)。以下是此前的离屏与模块测试，早期检测到其他壁纸的结论只适用于当时的会话。

修改 C# 后先退出宿主，重新构建。完整壁纸验收使用本机二维包、中日问候和日语点头短句的本机缓存或相应系统音色，以及 `desktop-orbit/native/out/icons.json` 合成图标。缺少测试图标时按[环绕图标模块完整验证步骤](../desktop-orbit/README.md)生成。普通预览不用这份合成数据。以下命令均在项目根目录运行。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\desktop\build.ps1
.\Start-Amadeus.cmd --verify-wallpaper --record
.\Start-Amadeus.cmd --verify-motion
.\Start-Amadeus.cmd --verify-pause --baseline
.\Start-Amadeus.cmd --verify-pause
.\Start-Amadeus.cmd --verify-actions
.\Start-Amadeus.cmd --verify
python -B -X utf8 -m unittest discover -s conversation -p "test_*.py" -q
python -B -X utf8 -m unittest discover -s memory -p "test_*.py" -q
python -B -X utf8 -m unittest integration.test_service_host integration.speech_checks -q
```

壁纸验收可省略 `--record` 跳过视频采集。`--verify-actions` 默认录制，`--verify` 可选加 `--record`。各轮使用随机测试目录，成功后清理合成数据库和中间画面。复跑会替换本机测试日志和截图，同名视频已存在时改用带本轮编号的名称。壁纸、操作、普通对话的视频清单分别见 `integration/test-output/` 下的 `wallpaper-processes.txt`、`action-processes.txt` 和 `processes.txt`。

单独运行 `--verify-motion` 会先实测未录制的 4K 居中手势，再录制同一套动作并检查成片。需要本机 ffmpeg、ffprobe、Python 和当前固定居中的二维包。[动作成片与测量方法](WALLPAPER.md)附有原始帧间隔。新的日志与视频名见 `motion-4k.txt`、`motion-4k-processes.txt`。

2026-12-26 的[壁纸验收日志](test-output/wallpaper.txt)记录了离屏 3840×2160 渲染、双语字幕、模拟播放进度、合成图标、只读查询和子进程正常退出。[Python 记录](test-output/python-v04.txt)的 186 项测试全部通过，包含 120 项对话、42 项记忆和 24 项集成测试。32 个缓存条目通过校验，另有 4 次语音管道输出逐字节匹配。[显示器记录](test-output/displays-v04.txt)只检测到一台 3200×2000、192 DPI 的屏幕。当时检测到其他动态壁纸程序，实际挂载被阻止。后续[真实挂载](NATIVE-DESKTOP.md)单列。该次预览未验收真实 WorkerW、双屏切换、跨应用焦点恢复、全屏游戏、真实托盘与快捷键、麦克风或扬声器。

既有独立回归及早期记录见[集成验收](VERIFICATION.md)、[旧版角色验证条件](../avatar/VERIFICATION.md)。这些入口和本轮壁纸验收各自独立。

```powershell
.\Start-Amadeus.cmd --verify --record
.\Start-Amadeus.cmd --verify-actions
.\desktop\Start-Amadeus.cmd --verify
.\desktop\Start-Amadeus.cmd --verify --placeholder
python -B -X utf8 conversation/smoke.py
node .\avatar\tests\browser.cjs
node .\avatar\tests\host.cjs
```
