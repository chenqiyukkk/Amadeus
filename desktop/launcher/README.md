# Amadeus 原生启动器

独立候选入口在 `desktop/launcher/Amadeus.exe`。构建只在本目录生成 EXE 和图标，保留根目录现有入口。程序可从本目录运行，也兼容由集成人员放在项目根目录。启动时以程序所在位置定位整个项目，不依赖快捷方式的起始目录。

## 行为与接口

| 参数 | 行为 |
| --- | --- |
| 无参数 | 检查占用和更新，成功后直接调用 `desktop\bin\Amadeus.Desktop.exe --local --desktop --product`。 |
| `--verify-native` | 同样检查占用和更新，直接调用宿主 `--local --desktop --verify-native` 并等待其退出。此入口可能涉及真实桌面，按宿主规则使用。 |
| `--verify-experience` | 隐藏调用 `desktop\build.ps1 -CheckExperience`，等待隔离验收结束。允许已有日常实例，已有 Check 会话时退出。 |
| `--self-test` | 不打开窗口，不启动其他程序，不枚举真实进程，不接触真实桌面。验证参数、转发计划、隔离互斥量、模拟占用、模拟文件集、项目路径与编入程序的图标。 |

只接受表中的精确参数。多参数、空字符串参数和未知选项均以 2 退出。占用返回 3，启动准备失败返回 1。验收运行时转交相应子进程的退出码。日常启动成功返回 0，表示已交接宿主，后续渲染或服务状态由宿主负责。`--product` 是传给宿主的固定参数，具体行为由宿主版本决定。

- 本地互斥量 `Local\Amadeus.Launcher` 保护检查、构建与启动交接窗口。日常入口和原生验收另检查 `Local\Amadeus.Desktop.Preview`、`Local\Amadeus.Desktop.Check` 及旧版同名进程 `Amadeus.Desktop`。若已有实例，日常入口给出托盘提示，验收静默退出。不会结束进程、切换到已有窗口或覆盖运行中的宿主。
- `desktop\.cache\native-rebuild` 存在，或主程序、Actions、任一 WebView2 运行库缺失时，隐藏执行 `desktop\build.ps1 -OnLaunch`。检查退出码、标记是否清除、组件是否完整及占用状态后才启动。不会自动检测源文件变更，集成更新须沿用现有标记协议。首次构建可能按主脚本规则下载固定版本的 WebView2 SDK。启动器本身不下载依赖。
- PowerShell 取自系统目录。`-File .\desktop\build.ps1` 与开关固定，项目路径只通过工作目录和可执行文件路径传递。拒绝重定向的关键文件及目录。请使用可信的完整本地项目副本，启动器不验证整个项目的签名。
- 日常准备时间超过 1.4 秒时，显示小型、非置顶、不激活的准备提示。验证入口不会显示启动器提示。启动器按当前用户权限运行，不创建控制台，不注册自启。

## 构建和验证

在项目根目录使用 Windows PowerShell 5.1 或 PowerShell 7，后者会将构建交给系统 Windows PowerShell。仅需 Windows x64、.NET Framework 4.8 和系统 C# 编译器。

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\desktop\launcher\build.ps1
$check = Start-Process -FilePath (Resolve-Path -LiteralPath .\desktop\launcher\Amadeus.exe).Path -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
$check.ExitCode
```

本轮在两种 PowerShell 入口下重复构建，隐藏自检均返回 0。PE 检查结果为 x64 `0x8664`、Windows GUI `2`、`asInvoker`。已逐帧核对嵌入图标，并检查 256 像素图像与构建目录清理。未实际运行日常启动、更新、桌面挂载或两种宿主验收。进度卡和重复实例提示的实际外观待联调。

自检失败时，11 表示参数，12–13 表示转发目标或隐藏启动设置，14–15 表示锁或旧进程判定，16–17 表示文件集或启动分支，18 表示项目路径，19 表示图标资源不匹配。其他未处理异常返回 1。

## 依赖与素材

- `Launcher.cs`、`UpdateCard.cs`、`Checks.cs`、`app.manifest` 与 `build.ps1` 是本地实现。使用 C# 5，编译目标 `winexe`。依赖 Windows 系统提供的 .NET Framework、WinForms、GDI+、Kernel32 与 Windows PowerShell，适用微软相应系统许可，未打包分发这些组件。
- `Emblem.cs` 是本项目自绘的字母 A 和金色轨道点。构建生成 `Amadeus.ico`，以 16、20、24、32、40、48、64、96、128、256 像素十种规格嵌入 EXE。未使用外部图标、字体文件、角色贴图或第三方包。
- 运行时主宿主与 WebView2 的版本和许可由 `desktop/build.ps1` 以及宿主随附的许可文件管理。启动器独立构建不编译宿主。
