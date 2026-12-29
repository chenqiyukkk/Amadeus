# Amadeus

Windows 互动桌面助手 · 牧濑红莉栖 · **20261229.12**

[下载 Windows x64 完整便携包](https://github.com/chenqiyukkk/Amadeus/releases/latest/download/Amadeus-20261229.12-Windows-x64.zip)　·　[发行说明与 SHA-256](https://github.com/chenqiyukkk/Amadeus/releases/latest)　·　[使用指南](distribution/Quickstart.md)

## 第一次使用

1. 在 **Releases** 下载文件名含 **Windows-x64** 的 ZIP。GitHub 生成的 **Source code** 和绿色 **Code → Download ZIP** 只含源码。
2. 将整个 ZIP 解压到本地可写目录，例如 `D:\Apps`。保留子目录，双击最外层的 **Amadeus.exe**。使用普通用户权限。
3. 如果人物没有出现，右键任务栏右下角的 Amadeus 托盘图标，选「选择壁纸屏幕 / 重试」。
4. 点击人物或按 **Alt+Shift+A**，输入「你好」「转一圈」或「先向左走，再挥手，最后点头」。拖入本地程序、快捷方式或文件后松开，出现操作菜单时可先试「取消」。

适用于 Windows 10/11 x64，需要 .NET Framework 4.8 和 [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)。包内已有 Python、人物、动画、录音和离线听写组件。无需编译、安装 Blender 或填写密钥就能体验基础互动。

| 功能 | 便携版 |
| --- | --- |
| 人物 | 两套服装，49 个原地动作，含转身、步行、闲时及拖放在内共 138 个片段。保留 768 PPU 档全部 8,540 帧和二维备用立绘 |
| 朗读 | 内置 237 组中日双语台词，共 474 段角色录音。默认日语，可切换普通话或静音。动态新句使用已安装的 Windows 对应语言女声，缺少时仅显示字幕 |
| 语音输入 | 手动点击录入 5 秒，本机识别为中日文草稿。人名和专有名词可能识别不准，发送前请核对 |
| 对话 | 默认离线，支持固定回复与动作指令。自由问答可在「Amadeus 设置 → AI 模型」接入自己的本地服务或云端模型 |
| 隐私 | 不随包提供账号、密钥、个人偏好、记忆或聊天记录。云模型需另行启用，可能传输对话并产生费用 |

请分享发布页或原始压缩包。使用后的目录可能含个人数据，同一 Windows 账户下的多份程序还可能共用模型配置和聊天历史。

## 在 Windows 上验证

建议在独立的检出目录执行。需要 Windows x64、.NET Framework 4.8、PowerShell 7.4 或更高版本、Python 3.11 或更高版本，以及支持内置测试运行器的 Node.js。构建桌面程序需要 Windows 系统元数据和 WebView2 SDK。启动完整桌面还需要 WebView2 Runtime。

```powershell
git clone https://github.com/chenqiyukkk/Amadeus.git
Set-Location Amadeus
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r .\conversation\requirements.txt
pwsh -NoProfile -File .\tools\Verify-Source.ps1 -Compile
```

去掉 `-Compile` 可只执行离线检查。测试覆盖双语动作指令、语音队列、记忆授权、桌面布局和模拟拖放。拖放测试使用模拟执行器，无需移动鼠标或提供真实文件。

加上 `-Compile` 会额外编译桌面宿主、生成图标并构建启动器。首次构建缺少依赖时，构建脚本会从 NuGet 获取指定版本的 WebView2 SDK 并校验摘要。桌面宿主在临时目录编译，启动器生成在 `integration/test-output/launcher-build/Amadeus.exe`。这套检查不会替换或重启已运行的桌面程序。

## 开发入口

| 目录 | 内容 |
| --- | --- |
| [desktop](desktop) | C# 桌面宿主、原生聊天窗、拖放命中与菜单、动作控制和语音播放 |
| [conversation](conversation) | Python 对话服务、双语指令、模型适配、GPT-SoVITS 本机语音接口 |
| [memory](memory) | 记忆的本机存储、审阅和分享权限，含合成数据测试 |
| [system-actions](system-actions) | Windows 操作、确认流程和测试 |
| [avatar/offline-stage/production/atelier12](avatar/offline-stage/production/atelier12) | 动作设计、服装与步态、离线渲染、帧包制作和播放器源码 |
| [desktop-orbit](desktop-orbit) | 桌面图标、布局和多显示器支持 |
| [integration](integration) | 产品启动入口、构建脚本和联调测试 |
| [launcher-v1](launcher-v1) | 启动器源文件、图标生成器与本机打包检查 |

第 12 版的两套服装共用 49 个原地动作。离线制作流程为每套服装、每档精度生成 69 个片段，两套服装和两档精度合计 17,080 帧。桌面按需读取透明帧，口型随播放时间更新。

## 运行版与开发工程

- [便携版构建与验收](distribution/README.md) 说明如何从匹配的素材构建，以及如何在新目录检查 ZIP。发布用的授权素材只随 Release 提供，Git 历史仅保留程序源码、索引和校验值。
- [完整工程说明](LOCAL_GUIDE.md) 和 [动作制作记录](avatar/offline-stage/production/atelier12/README-12.md) 面向开发者，部分演示和本地链接需要原工程。公开包省去了另一档重复动画、制作工程、影视参考、训练集和角色合成模型。
- [本机音色开发说明](conversation/GSV_DESKTOP.md) 记录完整工程的语音开发环境。便携版固定角色台词可独立播放，听写使用小型 CPU 识别模型。
- [第三方组件与素材说明](distribution/ThirdParty.md) 列出了运行依赖和许可位置。项目为非官方应用，角色及录音随获授权的发行包提供，请尊重各自权利人的使用范围。
