# Amadeus v0.4 · 居中修订与 Mac 风格预览

本文记录早期离屏预览。当前根目录入口直接挂载 Explorer，见[原生桌面验收](NATIVE-DESKTOP.md)。

[启动预览](../Start-Amadeus-Preview.cmd) · [4K 抬手、托物、挥手](test-output/Amadeus-Centered-4K.mp4) · [从 Dock 到本机回复](test-output/Amadeus-Mac-Preview.mp4) · [日语音轨与双语字幕](test-output/Amadeus-Centered-Voice.mp4) · [成功收纳与失败放回](test-output/Amadeus-Centered-Prop.mp4)

[![程序自己的 4K 预览，图标为合成测试项](test-output/mac-home-4k-view.png)](test-output/mac-home-4k.png)

2026-12-26 晚在 Windows 10.0.26300、WebView2 159.0.4402.78、24 逻辑处理器环境复测。根目录入口运行实际 Windows 宿主和本地服务，所有窗口在可见屏幕之外。只捕获程序本身，未接管桌面。按用户选择固定居中，已移除行走菜单和指令。历史证据保存在[旧版存档](SIDE-v04.md)。

## 预览与输入

| 功能 | 运行记录 |
| --- | --- |
| [4K 主画面](test-output/mac-home-4k.png) · [小窗口](test-output/mac-preview.png) · [竖屏](test-output/mac-portrait.png) | 纯色背景与居中二维人物。示例环绕图标为 12 个禁止启动的测试项。日常预览只显示能核实的三个系统项，列出个人图标需要主动选择。 |
| [隐藏 Dock](test-output/mac-dock-4k.png) · [Finder 式侧栏](test-output/mac-finder-4k.png) · [快捷提问](test-output/mac-search-4k.png) | 预览内底边唤起 Dock，移开收起。侧栏选择构图、环绕或暂停。放大镜打开提问面板，点击后唤起原生输入框。图标分页让开人物脚部。验证了原生输入 Esc、页面 Esc 和模拟失焦，脚本点击不能召唤输入。 |
| [原生草稿](test-output/centered-input.png) · [菜单录像采样](test-output/mac-menu-preview.png) · [抱臂](test-output/mac-folded-4k.png) | 屏外 WebView2 接收受控指针事件，从 Dock 进入侧栏和提问，发送「请举手」并收到回环服务回复。没有额外图标启动、审批或文件动作。焦点只在测试页面内模拟。 |
| [纯画面](test-output/centered-4k.png) · [半身](test-output/front-4k.png) · [托物](test-output/centered-reach-4k.png) | 单独检查构图时隐藏菜单和图标，用 PNG 检查纯色区域、留白、大褂和头部位置。录制界面时保留菜单。 |
| [双语](test-output/bilingual-4k.png) · [音轨取样图](test-output/mac-voice-review.png) · [问候与应用清单](test-output/Amadeus-Chat.mp4) | 中日输入与配对字幕，按 PCM 音量驱动口型。本机 Windows 测试音，默认静音。日语成片混入实际 PCM，未使用扬声器或麦克风。 |
| [整体验收](test-output/Mac-wallpaper.txt) · [录像清单](test-output/Mac-wallpaper-processes.txt) | 1600 × 900 的十秒界面片包含实际控件和 WebView2 画面。菜单、对话、收纳、朗读分别采到 200、247、210、226 张画面，按时间戳复用邻近采样到 30 帧/秒，不能据此推断显示器呈现帧率。 |

[3.3 移植清单](cloud-v3.3/README.md)列出 ZIP 校验、设计对照和来源。Mac 风格是待用户审阅的本地候选，顶栏与 Dock 仅在普通互动预览中启用。保留原生确认、图标授权和本机规则。无新增服务、云端、通用键鼠代理、工作流、开机自启或持续录音。动作为已有二维分层素材和程序驱动，本轮宿主未改美术目录。系统音合成及手动转写按需启动并退出。预留动态引擎的 30 秒空闲卸载仅用模拟引擎验证。

## 4K 居中动作

两轮载入同一份 7,707,359 字节居中版，SHA-256 为 `0A6E63B0C50F8164E84FF0E6F0BD3736A0DD38758CB12336422B5467A9003F71`。物理客户区和画布 3840 × 2160，CSS 视口 1920 × 1080，DPI 192，人物画布 859 × 2160。以实际 WebView 缩放 50%、75%、100% 验证同一 4K 客户区的有效像素比 1、1.5、2。输出尺寸不代表每张立绘的源分辨率。

| 样本 | 抬手帧/秒 | 原地收纳帧/秒 | 挥手帧/秒 | 动作合计帧/秒 | P95 | 最大间隔 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| [首轮普通](test-output/Centered-motion-4k-unrecorded.json) | 29.97 | 30.01 | 29.97 | 29.98 | 36.8 ms | 37.8 ms |
| [首轮录制](test-output/Centered-motion-4k-captured.json) | 29.97 | 30.03 | 30.00 | 30.00 | 37.1 ms | 44.7 ms |
| [复测普通](test-output/Mac-motion-4k-unrecorded.json) | 30.01 | 29.97 | 29.97 | 29.98 | 36.9 ms | 50.1 ms |
| [复测录制](test-output/Mac-motion-4k-captured.json) | 29.98 | 30.01 | 29.96 | 29.98 | 37.1 ms | 37.9 ms |

[首轮计时](test-output/Centered-motion-4k.txt) · [复测计时](test-output/Mac-motion-4k.txt) · [复测录像](test-output/Amadeus-Centered-4K-Repeat.mp4) · [逐帧独立校验](test-output/centered-video.txt)

计时来自每次画布完成绘制后更新的帧号和页面时间。逐帧检查朝向正面、中心横坐标、帧号连续、目标先在手中再收起。只统计同一动作内相邻绘制的间隔，排除动作间待机。包含待机的资源采样窗口约 4.8 秒，复测未录制时每秒 27.20 次绘制，CPU 0.90%，私有内存 671.9 MiB。同时编码时每秒 27.19 次绘制，CPU 2.71%，私有内存 966.6 MiB。

静音 4K 成片按真实绘制位置合成人物画布和纯色背景，保留可变帧时间戳，移除前三秒编码预热。画面不含系统桌面或菜单。独立解码检查 252 + 251 帧的头部位置和五行大褂像素。初版检查行穿过眼睛，引发误判。修订后使用眼睛上方的深色发顶和背景区分，检查宽度及边界中点。旧侧移片在第 13 帧被拦截。

## 每屏遮挡、暂停与输入

参考 [Lively #3110](https://github.com/lively-community/lively/issues/3110) 的用户报告，原来的前台单窗口判定可能在切换焦点时错误恢复。改成 [ScreenCoverage](../desktop/ScreenCoverage.cs) 针对所选屏幕分别判断。真实桌面模式检测完整覆盖屏幕的窗口，以及已最大化且完整覆盖工作区的窗口。普通预览还要求候选窗口位于预览上方，且挡住预览在目标屏可见的整个客户区。排除最小化、隐藏、透明、非激活浮层、系统桌面、任务栏和宿主自身。无法确认遮挡时保持运行。没有运行时窗口内容、标题或输入的记录。详见[官方 API 与取舍](../research/desktop.md)。

[测试脚本](../desktop/PauseChecks.cs)使用模拟几何和真实宿主。首轮检查发现工作区与屏幕包含关系反向，已修正并保留[故障证据](test-output/pause-geometry-diagnostic.txt)。左屏模拟游戏全屏，随后切为最大化，右屏维持最大化，六次切换前后顺序，始终阻止唤起。还覆盖跨屏、半屏、前台预览压住其他最大化窗口和手动暂停优先级。采样期间不向已挂起页面求值。暂停、恢复事件记录的完成帧号均为 207，间隔 4,377 毫秒。WebView2 报告已挂起，恢复后实测 11.90 次绘制/秒。

模拟遮挡时取消普通回复、语音播放、转写、延迟合成和待处理请求，清除原生草稿和撤销历史。输入法组字按键处理分支和 Esc、失焦分别检查。中文和日语问候使用真实缓存波形、无声播放时钟，焦点切换不重播旧回复，撤下后不再显示旧口型或字幕。切页前未完成的语音合成也不回流到新页面。图标会话暂停时撤销，恢复后拒绝旧会话点击。

## 同条件内存对照

[原缓冲策略](test-output/pause-before.txt)与[优化后](test-output/pause-after.txt)均用此次居中包、同一 Mac 预览、相同 4K 尺寸、无录像、收起环绕层，按相同顺序采样。改用顺序读取脚本资源，避免宿主另持有整份包的字节数组。预览完全由 WebView 覆盖时停用窗体双缓冲，调试窗口保留。不降分辨率或清空系统缓存。测试命令的 baseline 参数只切换这两项。

| 采样阶段 | 原合计 MiB | 新合计 MiB | 原 CPU | 新 CPU |
| --- | ---: | ---: | ---: | ---: |
| 启动后约 4 秒 | 870.0 | 857.8 | 0.42% | 0.33% |
| 约 11 秒 | 621.5 | 614.9 | 0.34% | 0.28% |
| 约 15 秒待机 | 610.8 | 614.4 | 0.33% | 0.30% |
| 遮挡挂起 | 598.6 | 602.0 | 0.12% | 0.12% |
| 解除后约 5 秒 | 615.5 | 604.9 | 0.30% | 0.30% |

稳态宿主进程由 48.0 降至 37.5 MiB，WebView2 图形进程的私有内存从 402.3 到 416.2 MiB。合计基本持平，没有证明总内存稳定下降。此前旧包无菜单的[对照](test-output/pre-menu-pause-before.txt)和[复测](test-output/pre-menu-pause-after.txt)是 618.7 与 555.5 MiB，不外推到新版。含连续截图和构图切换的验收中，总量仍可能超过 1 GiB。CPU 由宿主、私有服务与 WebView2 共七个进程的 CPU 时间增量除以采样秒数与 24 个逻辑处理器得出。私有内存是采样时各进程的私有提交字节合计，不是显存、GPU 使用率或物理工作集。未测长期功耗、GPU 和 4K 60 帧。

## 验收边界与复测

- [显示器记录](test-output/displays-v04.txt)只读枚举到一块 3200 × 2000 屏，DPI 192，工作区 3200 × 1904，底部任务栏 96 像素。发现其他动态壁纸程序后保留现状。没有启动 WorkerW、替换壁纸、修改系统光标或全局设置。真实双屏需用户先连接第二块显示器，并在方便时自行退出其他动态壁纸程序再做挂载验证。未验收真实游戏、双屏混合 DPI、物理拖选和点击、托盘快捷键、系统输入法与跨应用焦点恢复、Explorer 重启、开机自启、实际音频设备或原声。
- [基础版首次启动](test-output/first-start.txt)、[重启](test-output/restart.txt)、[进程退出](test-output/processes.txt)核验合成记忆 3 小时更正为 4 小时、临时例外、取消、服务中断、端口冲突和回退。[合成样本操作](test-output/actions.txt)覆盖取消、确认、失败放回与撤销。没有真实卸载、删除或用户文件移动。[186 项离线测试](test-output/python-v04.txt)及 32 条缓存、4 个 WAV 对照见模块报告。
- 在项目根目录使用以下命令。测试输入只发送给自己的屏外预览。记录脚本仅在测试模式启用。一般测试日志和同名 PNG 会随复测更新。已保留本轮两份动作原始采样。

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\desktop\build.ps1
.\Start-Amadeus.cmd --verify-wallpaper --record
.\Start-Amadeus.cmd --verify-motion
.\Start-Amadeus.cmd --verify-pause --baseline
.\Start-Amadeus.cmd --verify-pause
.\Start-Amadeus.cmd --verify-actions
.\Start-Amadeus.cmd --verify
.\integration\check-displays.ps1
~~~

