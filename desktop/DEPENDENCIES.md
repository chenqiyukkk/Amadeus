# Amadeus v0.4 桌面宿主的依赖、源码与许可

## 本机集成增量

- [缓潮运动、布局和绘制](../desktop-orbit/orbit-v3/README.md)来自本项目八份源文件，随 [OrbitReview.cs](OrbitReview.cs) 的受控区域编译，沿用 v2 经修复的授权、目录和撤层实现。运行 [同步检查](../integration/sync-orbit.py)时核对两个区域。
- [清透材质和卡片](../design-system-v2/host/README.md)在本机绘制类内适配。玻璃纹理只取自当前人物页自己的两个画布。录制用 [SHGetStockIconInfo](https://learn.microsoft.com/windows/win32/api/shellapi/nf-shellapi-shgetstockiconinfo) 取 Windows 内置图标，[SystemParametersInfoW](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-systemparametersinfow) 仅读系统动画偏好。未打包用户桌面快捷方式或整套系统图标。
- [人物图集](../avatar/kurisu2d/perf-lab/README.md)使用项目艺术线交付的单文件 baked 版，同原人物资产限本地私人使用。两份文件同时匹配已审摘要时才使用 actor-baked.js，未放宽页内资源范围。删除可选副本或更换原模型后，下次启动选原模型。
- [新版启动器](../launcher-v1/RECOVERY.md)使用项目自己的四个编译单元、图标、清单和[本机入口](../integration/ProductEntry.cs)。[构建适配](../integration/launcher-next/Sync-Launcher.ps1)对齐人物指纹与 v3 日志。原作者及系统组件各自权利不变。本轮没有开放再发行、安装新系统组件或提供便携发行包。

| 项目 | 版本及来源 | 用途与许可处理 |
| --- | --- | --- |
| Windows x64、.NET Framework、WinForms、Windows PowerShell | 系统自带 Framework 4.8 或更新版本、PowerShell 5.1、Framework64 的 C# 5 编译器 | 使用本机系统组件，适用微软相应产品条款。未打包系统运行时。 |
| [Microsoft.Web.WebView2](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.3537.50) | 固定 NuGet SDK 1.0.3537.50，[原包](https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.3537.50/microsoft.web.webview2.1.0.3537.50.nupkg) | 取 net462 的 Core、WinForms 和 win-x64 的 WebView2Loader 三个 DLL。包内 LICENSE.txt 为微软三条款 BSD 式许可，另有第三方声明。构建时将原文复制到 [WebView2-LICENSE.txt](bin/WebView2-LICENSE.txt) 和 [WebView2-NOTICE.txt](bin/WebView2-NOTICE.txt)，转交二进制时应保留两份文件。 |
| [Microsoft Edge WebView2 Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) | [本轮离屏验收](../integration/test-output/wallpaper-recording-v04.txt)使用 159.0.4402.78，另有[早期测试记录](VERIFICATION.md) | 微软运行时条款独立于 SDK。脚本不安装、不更新、不再分发该运行时。 |
| Windows Shell、WinRT、WinMM | 构建时读取系统 WinMetadata，运行时使用系统托盘、文件句柄、系统图标、可选本机声音和按次录音接口 | 适用相应 Windows 产品条款，不附带系统运行时、音色包或驱动。 |

构建脚本在解包前核对 SDK 原包 SHA-256。

```text
5EA526BBD728ADDA0DA4D31219267E96460494A427E4894C4E09D9F320F4B9AA
```

## v0.4 模块与可选组件

[build.ps1](build.ps1) 编译项目源码并使用固定版本的 WebView2 SDK，缺少本地缓存时需要联网下载该包。已有构建和所需本机资源时，日常预览可离线使用。独立调试窗口无参数运行不启动 Python。根目录启动器另外启用本机对话进程。

| 组件 | 来源与边界 |
| --- | --- |
| 二维人物 | [项目二维渲染器](../avatar/kurisu2d/README.md)由 Canvas 2D 绘制，使用[共享素材包](../art-review/Kurisu-2D/README.md)。私有 `bundle.js` 含原图数据，按[素材来源和许可](../avatar/kurisu2d/DEPENDENCIES.md)限本地私人测试。未使用 Cubism、三维运行库或动画原音。 |
| 环绕图标 | [desktop-orbit](../desktop-orbit/README.md) 的 OrbitCatalog、OrbitHost、OrbitPicker 源码编入同一宿主。预览时读取本地布局、指针、样式和图标脚本，无需额外加载独立的 Orbit DLL。系统图标和通过核验的应用图标来自本机，原有权利归属不变。验收使用合成 ID。[图标选择和确认](OrbitReview.md) |
| 白名单查询 | 从项目 [system-actions](../system-actions) 和宿主源码编译独立的 `Amadeus.Actions.dll`，以 `LocalActions` 别名引用。只读入口对应程序清单、按扩展名匹配、标准文件夹和默认输出音量。沿用[扩展调研](../research/system-actions-expanded.md)及[接入边界](LocalQueries.md)。 |
| 对话和记忆 | Python 3.11+ 标准库采用 PSF 相关条款，SQLite 为公有领域，aiohttp 采用 Apache-2.0 AND MIT。版本约束见[对话依赖](../conversation/requirements.txt)，另见[对话](../conversation/README.md)和[记忆](../memory/README.md)许可说明。统一入口使用本机规则。 |
| 日语与普通话朗读 | 默认静音。选中 A 时使用[宿主 A 播放路径](GsvPlayback.cs)和[本机音源约定](../conversation/HOST_VOICE.md)，失败则提示并保留字幕。Windows 系统测试音是另一个显式选项，采用[本机适配器](../conversation/JAPANESE_TTS.md)。私有音源只用于本地核验，不代表原声授权。 |
| 桌面 UI 与启动器 | [设计模块](../design-system-v1/references.md)的品牌、图标、配色、材质和交互规范由本项目提供。使用[离线构建工具](../integration/build-glass-art.cjs)将 13 张图转换为内置 RGBA，开发时使用 Node.js 和 ImageMagick，运行时用 System.Drawing。启动器使用[项目启动器](../launcher-v1/README.md)和[自绘图标](../launcher-v1/art/README.md)。 |
| Orbit v2 | [七个编译单元](../desktop-orbit/orbit-v2/README.md)由[同步工具](../integration/sync-orbit.py)应用[限定源码版本的撤层与屏幕检查补丁](../integration/orbit-lease-fix.py)后生成 OrbitV2.g.cs。图标数据留在进程内。上述项目内部来源不另行授予外发许可。 |
| 手动语音输入 | 可选使用已有 Whisper-small 本地快照，按次在 CPU 离线转写。NumPy、PyTorch 使用 BSD-3-Clause，Transformers、tokenizers、Hugging Face Hub、safetensors 使用 Apache-2.0。模型及依赖来源见[手动语音输入](ManualSpeech.md)和[识别适配器](../conversation/SPEECH_INPUT.md)。不自动下载模型。 |
| 辅助工具 | 重建二维素材包或独立浏览器测试才需 Node.js 等工具，详见[二维模块依赖](../avatar/kurisu2d/DEPENDENCIES.md)。录制与校验使用本机 FFmpeg / ffprobe 8.1，含 libx264 的构建为 GPL-3.0-or-later。未分发这些工具及库。 |

[Python 验收记录](../integration/test-output/python-v04.txt)包含固定短句缓存校验和四次管道输出比对。壁纸验收使用实际波形与模拟播放进度，没有通过扬声器播放或用麦克风收音。缓存和视频有音轨不代表本机声音设备已经验收。

## 历史调研与来源边界

- 对照 [Windows 系统背景材质](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/system-backdrops)、[DWM 系统背景类型](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwm_systembackdrop_type)和本机分层窗口的要求，当前选用程序自有画布的模糊采样，不需要 Windows App SDK，也没有读取其他应用像素。参考 [Seelen UI](https://github.com/eythaann/Seelen-UI)（AGPL-3.0-or-later）和 [Rainmeter](https://github.com/rainmeter/rainmeter)（GPL-2.0）的桌面布局与交互思路，未移植源代码、皮肤或程序。见[调研出处](../design-system-v1/references.md)。

- v0.3 使用 WinForms、WebView2、Windows 自带托盘和快捷键接口，未引入第三方壁纸宿主。该版夜景原图由内置图像生成工具制作，见[背景来源与完整提示词](wallpaper/ART.md)。v0.4 默认纯色背景。[桌面层调研及预检](../research/wallpaper-v03.md)说明与已有壁纸的冲突风险。

- v0.2 使用 Windows 自带 Shell COM、系统文件句柄和 WinForms 组件，没有新增运行库或软件安装。对照 [Files、PowerToys 与 Berth 许可及源码](../research/system-actions.md)，包括 GPL-3.0-or-later 的 Berth 在内均只作研究，没有引入源文件或二进制。拾取使用[已有私人形象](../avatar/DEPENDENCIES.md)的分层函数、独立编写的手部姿势、口袋与示意图标。

- [上游调研](../research/desktop.md)列出 Lively（GPL v3）、WallpaperPlatform（MIT）、Ivy-Windows-Wallpaper（仓库 Apache-2.0 与包声明 MIT 冲突）的固定提交、源文件与取舍。项目只借鉴桌面生命周期、分屏暂停、分层布局探测及网页消息分工。没有移植这些工程的代码、资源或二进制。
- 本目录宿主、状态桥、测试和声纹球占位页独立编写。占位页只用系统字体和 Canvas。未替整个项目选择发布许可。
- 运行时按相对路径读取相邻 avatar 目录，不在宿主中打包角色资产。角色、语音与后端各自的素材和许可由相应模块管理。测试预览仅供本地核验。
