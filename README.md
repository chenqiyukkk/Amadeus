# Amadeus

Windows 互动桌面助手 · **20261229.12** · 私有源码仓库

在桌面上点击人物即可对话。输入「转一圈」可以查看完整转身，输入「先向左走，再挥手，最后点头」可以连续执行动作。从资源管理器拖入本地程序、快捷方式或文件后，松手显示操作菜单，点击取消可保留原件。

这个仓库用于维护和编译源码。完整桌面运行还需要本机授权的角色素材、动画包和语音资源。仓库中没有安装程序、模型权重、聊天记录、个人记忆或账号配置。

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

## 完整运行环境

- [本机使用说明](LOCAL_GUIDE.md) 和 [动作制作记录](avatar/offline-stage/production/atelier12/README-12.md) 描述完整安装目录。其中的演示、音频、截图和部分本地链接只在原工程中可用。
- 私有画稿、模型、烘焙动画、影视参考、配音和历史打包文件留在本机。仓库保留动作定义、着色器、制作脚本及资源校验信息。缺少配套素材时，源码编译通过也无法完整启动人物。
- [语音说明](conversation/GSV_DESKTOP.md) 描述本地模型和缓存。模型服务的密钥、授权、实际对话和个人偏好由各自的运行环境管理。
- `desktop/.local`、`desktop/.cache`、`conversation/voice_data`、`conversation/.voice_cache`、`memory/local`、浏览器配置和打包输出均不入库。提交前检查 `git diff --cached --stat`，避免将本地资源加入历史。

仓库未附予第三方人物、图像、声音或模型的再分发授权。
