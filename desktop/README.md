# Amadeus 桌面宿主 · Windows 20261227.13

**正式入口是[根目录 Amadeus.exe](../Amadeus.exe)。** 日常模式显示壁纸、人物和可收起的聊天窗。资源管理器继续管理任务栏和图标。旧版 Dock、菜单栏和图标环绕只保留在独立测试或演示中。

点击人物或托盘图标，或按 Alt+Shift+A 打开对话。Ctrl+H 管理会话，Ctrl+N 新建。右键托盘图标可选屏和打开设置。普通会话加密保存，已授权模型随启动恢复。详见[日常操作](../README.md)、[会话上下文](../conversation/CHAT_HISTORY.md)和[动作验收](../avatar/kurisu2d/ACTING.md)。日常、预览和调试入口共用单实例锁。

服装、全身大小和位置、点击、闲时互动频率与走动偏好保存在 [CompanionOptions.cs](CompanionOptions.cs) 管理的本机设置中。默认穿白大褂。经典常服支持全身、半身、抱臂、动作和走动。自然与活泼模式会在问候间隙做无声小动作，偶尔用散步代替一次问候。安静模式只在原地互动。输入「先向左走，再向右走，最后挥手」可试用[连续动作](CompanionRoutine.cs)。

[语音启动](VoiceStartup.cs)单独记住桌面版的本机语种和静音选择。启用本机 A 后，启动和重连会在本机服务就绪后预热。[试说口令](CompanionSpeech.cs)支持临时选择中日语，也可直接说「以后用中文说话」更改偏好。未开启声音时只显示提示。

走动只移动角色画布。离开原地时，宿主收起点击区域。停稳后从已加载的本机页面接收单个水平偏移值，在可用工作区内重新检查图标、遮挡和人物范围。聊天窗和字幕位置独立，屏幕位置设置保持不变。[动作与接口说明](../avatar/kurisu2d/INTEGRATION.md)

[直接挂载](NativeDesktop.cs)使用隐藏的消息循环，显示层启用 WS_CHILD、WS_EX_TOOLWINDOW、WS_EX_NOACTIVATE、WS_EX_TRANSPARENT 和 WS_EX_LAYERED。只在就绪后显示。挂载失败或桌面失效时撤下自己的显示层，托盘给出诊断，不弹出普通预览。正常启动记录在 `desktop/.cache/native-desktop.txt`。见[实机证据与复测](../integration/NATIVE-DESKTOP.md)。

## 使用独立的[窗口预览](../Start-Amadeus-Preview.cmd)

普通壁纸预览和备用面板复用[网页菜单](wallpaper/mac/README.md)。本节介绍预览模式。日常入口的聊天、会话记录和设置由原生宿主管理，人物与字幕使用 WebView2 渲染。

1. 点击人物、按 **Alt+Shift+A** 或左键点托盘图标呼出输入。试发「你好」「请挥手」「请点头」或「こんにちは」。预览底部会显示回复的中日字幕，随后淡出。临时输入框失焦或按 Esc 时清除未发草稿及撤销记录。输入法组字期间优先交给输入法处理。快捷键不可用时使用托盘。
2. 右键托盘可打断、暂停、恢复、切换全身或半身立绘，或 **返回调试窗口**。「演示收纳」和「演示放回」让人物原地接住示意图标、收起或放回，不读写真实文件。关闭预览窗口或选托盘 **退出 Amadeus** 可结束本次运行。
3. **环绕图标** 默认只展示能核实的此电脑、回收站和控制面板。可从托盘收起，也可点 **选择环绕图标…**，主动允许后才列出个人快捷方式。悬停触发视线和局部指针。打开前必须在前台核对 Windows 原生确认框。不会改变桌面图标位置或系统光标。[选择和确认规则](OrbitReview.md)
4. **本机朗读** 在托盘和调试窗口的模式菜单中均可选择静音、日语或普通话。两种语言可选[本机 A 音源](../conversation/GSV_DESKTOP.md)，固定问候等短句优先命中本机缓存。Windows 测试音只在调试子菜单提供。没有可用语音时保留字幕。记忆摘录、操作提案和本机查询不朗读。打断会停止配音和口型。[合成与口型](JapaneseSource.md) · [内存播放](LocalJapaneseAudio.md)
5. **手动录音** 与朗读独立。右键录音按钮选普通话或日语，默认普通话。左键授权本次 5 秒采集，再点取消。使用已有的本机模型离线转写，结果只填入草稿，核对后自行发送。没有常驻监听，缺少组件时仍可用文字。[输入与隐私](ManualSpeech.md)

## 选屏和调试入口

桌面模式直接用托盘 **选择壁纸屏幕 / 重试**，只有手动选择才会从默认内屏切到外屏。窗口预览和独立调试会按屏幕总像素面积从小到大选择第一块。在预览中可从托盘 **返回调试窗口**，点屏幕菜单选择显示器，再点 **选项 → 壁纸预览**。手动暂停或最小化普通窗口可停止画面。

| 入口 | 使用范围 |
| --- | --- |
| [根目录 Start-Amadeus-Debug.cmd](../Start-Amadeus-Debug.cmd) | 未启动时直接打开带本机服务的调试窗口。通常显示 **本机模拟**，可切换预览、检查记忆和使用桌面助手。若显示 **离线演示**，可在模式菜单重连。 |
| [本目录 Start-Amadeus.cmd](Start-Amadeus.cmd) 或 [Amadeus.Desktop.exe](bin/Amadeus.Desktop.exe) | 无参数时打开独立离线窗口，不自动启动后端。输入「你好」「点头」「举手」测试状态和字幕。可用 **选项 → 重新载入画面** 或运行 `desktop\Start-Amadeus.cmd --placeholder` 测试[占位页](placeholder.html)。 |

独立窗口的 **离线演示 → 本机服务** 只在确认后连接 `127.0.0.1:18765`，仅限本次运行。只在自行启动并信任独立对话服务时使用。该服务可能按其配置存储对话或调用云端。连接、超时或格式异常时字幕会说明已回落到离线回复，下次发送仍会尝试所选服务。可随时切回离线演示。根目录入口使用自有受保护的本机进程，端口被占用时会另选端口，无需连接已有服务。

根目录的预览和调试窗口在聊天前识别「应用清单」「相关程序 .pdf」「文件夹清单」「查看音量」。[本机只读查询](LocalQueries.md)只使用白名单，程序和标准文件夹在预览中显示数量，在调试窗口重查可查看名称。不调整音量，不把查询交给对话或记忆。涉及文件操作时由[桌面助手](../integration/SYSTEM-ACTIONS.md)走独立的原生预览和确认流程。真实目录整理只读，演示拾取只移动新建的合成样本，回收真实快捷方式尚未实删验收。

**记忆** 菜单可开启记录与召回，也可在开关两种状态下检查来源、更正、撤回或删除记录。开启后使用 `desktop/.local/profile.sqlite3`，SQLite 未加密，关闭后保留旧库。已有记录的检查通过私有管道完成。[本机记忆说明](MemoryReview.md)

## 两个可撤销的选择

**调试窗口内的桌面模式**　保留旧的手动入口。选好显示器，点 **桌面模式** 并确认。成功后控制窗口收起，使用托盘或快捷键唤起临时输入。只有从调试窗口进入时才提供 **返回调试窗口**。程序不写系统壁纸配置，也不更改锁屏。

两条挂载路径都依赖 Explorer 内部窗口结构，只使用现有背景层。检测已知程序及背景层实际归属。检查图标层、进程、DPI、窗口样式、位置和层级，监控任务栏重建、显示更改及父窗口健康状态。挂载失效后不自动改挂其他屏幕。

**登录自启**　调试窗口中 **选项 → 登录时打开普通窗口** 需单独确认。挂载后控制窗收起，托盘不提供新增桌面自启入口。旧配置尝试恢复时也会核对选屏和壁纸冲突。可管理的启动项仅限当前用户的 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下的 `Amadeus.Desktop.Preview`。本轮没有写入启动项。

撤销时点 **选项 → 关闭登录自启** 并确认。只处理当前程序拥有的命令。关闭窗口或返回普通窗口不会删除已经选择的自启项。移动项目或移除程序前请先关闭自启。若旧路径已经失效，可在注册表编辑器的上述路径核对可执行文件路径后，仅移除对应值。同名但指向别处的值不会被应用覆盖。

## 构建与目录

环境为 Windows x64，建议 Windows 10 1903 或更新版本、.NET Framework 4.8、Windows PowerShell 5.1、Microsoft Edge WebView2 Evergreen Runtime。构建桌面宿主使用 Framework64 的 C# 5 编译器及系统 WinRT 元数据。根目录入口的本机对话还需 Python 3.11+、sqlite3 和 aiohttp。独立离线窗口无需 Python。日常运行已有二维包无需 Node.js，重建素材包的要求见[二维渲染器说明](../avatar/kurisu2d/README.md)。

首次找不到 exe 时启动脚本会自动构建。修改 C# 后需先退出宿主，在项目根目录重新构建。页面和桥接脚本可以直接重载。

若在普通实例运行时准备升级，可运行 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\desktop\build.ps1 -PrepareUpdate -CheckStage`。先在项目独立目录编译并用屏幕外父窗运行占位页测试，成功后标记一次待更新。不会替换运行中的程序。旧实例退出后，下一次启动根目录入口会从源码构建。若检测出已有实例，需先从托盘退出。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\desktop\build.ps1
.\Start-Amadeus.cmd
```

[构建脚本](build.ps1)在 `desktop/.cache` 暂存，在 `desktop/bin` 输出宿主、动作库及 WebView2 组件。请保留项目相对目录和配套文件。首次缺少缓存时从 NuGet 下载固定 SDK，无网络时可预置相同原包到 `desktop/.cache/WebView2.1.0.3537.50.nupkg`。[依赖、校验值及许可](DEPENDENCIES.md)

WebView2 数据分别位于 `desktop/.cache/profile/` 和 `desktop/.cache/test-profile/`，页面仍可使用自身的浏览器存储。独立入口的验证输出为 `desktop/test-output/`，统一验收输出为 `integration/test-output/`，合成数据库与中间画面位于本次随机测试目录。请勿公开同步私人素材、浏览器配置或记忆库。

## 集成接口

| 方向 | 约定 |
| --- | --- |
| 启动器 → 宿主 | 根目录日常入口传 `--local --desktop`，独立预览传 `--local --scene`，根目录调试入口传 `--local`。直接运行无参数 exe 为独立调试窗口。 |
| 宿主 → 页面 | 固定源 `https://amadeus.invalid`。优先使用 `avatar/kurisu2d`，预览为 `/wallpaper.html?view=full&preview=1`，真实挂载为 `/wallpaper.html?view=full`，本机调试窗口为 `/portrait.html?view=front&captions=0`。二维页只额外读取 `style.css` 和 `bundle.js`，无需静态 HTTP 服务器。 |
| 页面回退 | 独立普通窗口使用 `avatar/index.html?captions=0`。缺少二维包或首帧检查失败时可回退到旧版角色页或 `desktop/wallpaper/wallpaper.html`，后者使用独立资源白名单。缺少基础入口或旧版加载异常时可使用 `/placeholder.html`。回退页不保证支持全部二维交互。 |
| 宿主 → 对话 | 原生 HttpClient 向自有回环服务 `POST /v1/turn`，使用会话凭证和逐次请求编号。独立窗口手动连接时使用 `POST /v1/chat`。无代理、Cookie 或重定向，超时 30 秒，单请求串行。输入上限 1000 个 UTF-16 代码单元，响应上限 64 KiB。[完整接口](../integration/README.md) |
| 对话 → 宿主 | 基础 `text` 为非空纯文本，最多 8192 个 UTF-16 代码单元。状态为 `idle / listening / thinking / speaking`，动作限[11 个原地动作](../conversation/GESTURES.md)和 `none`。未知状态和动作分别归为 `speaking` 和 `none`。本机扩展轮次另校验回复来源、语种、中日字幕、情绪及提案。 |
| 宿主 → 渲染 | [bridge.js](bridge.js) 在顶层本地页调度 requestAnimationFrame。壁纸待机目标 12 帧/秒，普通调试窗口待机 15 帧/秒，互动时目标 30 帧/秒。`amadeus:fps` 的详情为 `fps` 和 `paused`。独立 Worker、CSS 或视频帧率不受此限制。 |
| 页面 → 宿主 | 只在可信预览页接收 `summon` 和受限的 `orbit.*` 消息，核对发送来源和当前顶层地址。网页没有通用请求代理、原生确认权限、注册表或文件操作对象。 |

旧版 `/v1/chat` 兼容请求与响应示例适用于独立窗口。

```json
{"text":"你好","session_id":"desktop-示例"}
```

```json
{"state":"speaking","action":"wave","text":"你好！"}
```

状态仍派发为三字段事件。`listening` 表示正在编辑，不能据此推断麦克风已打开。提交后转为 `thinking`。没有朗读时普通对话通常在 3.2 到 15 秒后回到待机。

```js
window.dispatchEvent(new CustomEvent("amadeus:state", {
  detail: { state: "speaking", action: "wave", text: "你好！" }
}));
```

日文字幕作为宿主消息的独立 `ja` 字段交给桥，口型幅度由 `mouth` 消息更新。启用朗读时两行字幕按同一播放进度切换，分句数量不匹配时一起显示全文。口型取最近 20 毫秒已播波形估算。WebView2 本身保持静音，播放由原生 WinMM 处理。宿主拒绝外部导航、新窗口、下载和页面权限请求，未修改系统跨域策略或开启调试端口。

[遮挡判定](ScreenCoverage.cs)约每 750 毫秒检查当前屏幕的可见窗口。全屏或最大化覆盖该屏工作区时暂停，前台焦点移到另一屏不会解除遮挡。普通预览还要求遮挡者位于自己上方且覆盖该屏可见客户区。排除桌面、任务栏、宿主自身、最小化与隐藏窗口。暂停时隐藏 WebView2 并尝试挂起，恢复时重新同步状态。手动暂停优先，退出全屏不会解除手动暂停。

## 验证范围

真实挂载见[Windows 桌面验收](../integration/NATIVE-DESKTOP.md)。下列离屏录制属于此前独立测试。

[壁纸验收](../integration/test-output/wallpaper.txt)使用 WebView2 159.0.4402.78，核对了离屏 3840×2160 输出、字幕、模拟播放进度和合成图标。根目录运行 `Start-Amadeus.cmd --verify-motion` 可分别测试不录制和同时录制的[居中动作](../integration/test-output/Amadeus-Centered-4K.mp4)。记录脚本只由隔离验收进程加载，平时不创建录制画布。[显示器记录](../integration/test-output/displays-v04.txt)只有一台 3200×2000、192 DPI 的屏幕。4K 是画布和截图尺寸。该次预览未实测真实 WorkerW、双屏切换、跨应用焦点恢复、全屏游戏、托盘与全局快捷键、麦克风或扬声器。

[本轮集成与复测](../integration/README.md) · [壁纸实测](../integration/WALLPAPER.md) · [上游原项目与官方 API](../research/desktop.md) · [早期独立宿主复测与资源数据](VERIFICATION.md)
