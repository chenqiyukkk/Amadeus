# Windows 原生桌面验收

**最新实机记录**　22:14 正常实例 33756 已挂入 Explorer，报告顶栏、Dock 和折叠输入条同时可见。22:15 另一应用在前台，独立核对了背景层归属和原生图标层，宿主没有可见顶层窗。启动前后台句柄不同，焦点归属尚待确认。[原始记录](test-output/native-live-2214.txt)及[新版桌面交互](NATIVE-EXPERIENCE.md)将本次结果与下方的早期测试分开。

2026-12-26，Windows 11 10.0.26300，笔记本独立内屏 3200 × 2000，192 DPI。屏幕当前由 Explorer 的分层 Progman 托管。下表只计入真实桌面证据，既往 4K 离屏录像单列在[窗口预览报告](WALLPAPER.md)。

**日常入口**　双击 [Amadeus.exe](../Amadeus.exe)。显示桌面后点击右侧输入条、顶栏「对话」或 Dock 气泡输入。若桌面过于拥挤，可用 Alt+Shift+A 或托盘图标。切走保留草稿，Esc 明确收起后清除。右键托盘可选屏、重试、暂停、恢复和退出。同一会话只开一个日常实例。程序不移动图标，不修改系统壁纸、光标、任务栏、登录项或 Explorer。

**窗口入口**　[Start-Amadeus-Preview.cmd](../Start-Amadeus-Preview.cmd) 保留独立窗口预览。[Start-Amadeus-Debug.cmd](../Start-Amadeus-Debug.cmd) 用于管理记忆和调试。这两个可选入口需先退出正在运行的实例。

## 真实挂载

[![真实挂载期间仅捕获宿主的 WebView2 画面](test-output/native-attached.png)](test-output/native-attached.png)

图中只包含挂载时的本机 WebView2 输出，未采集个人桌面文件名或其他窗口。下表前台命中与背景抽样属于早期普通实例，帧计数取自首轮日志。

| 检查 | 结果与证据 |
| --- | --- |
| 启动与层序 | [统一入口实测](test-output/native-desktop.txt)中使用 `--local --desktop --verify-native`。Progman 是父窗，子窗自上而下为 SHELLDLL_DefView、Amadeus、WorkerW。WebView2 是 Amadeus 子窗。第二次申请同一位置被拒绝。 |
| 像素和刷新 | 物理客户区及截图均为 3200 × 2000，CSS 1600 × 1000，DPR 2。待机目标 12 fps，在一次约 520 ms 采样中帧数由 18 到 24。没有推断 4K 或 GPU 成绩。 |
| 任务栏和切换窗口 | 真实挂载、暂停与恢复时管理窗不可见，普通顶层窗口数均为 0。显示层有 CHILD、TOOLWINDOW、NOACTIVATE、TRANSPARENT，无 APPWINDOW。系统任务栏保持原句柄。没有操作 Alt+Tab 切换器或点击任务栏。 |
| 显示桌面和图标 | 挂载期间 9/9 点通过 Explorer 的 DefView → SysListView32 两级命中。[正常实例](test-output/native-live-start.txt)在 20:45 启动时被遮挡。20:46 和 20:48 [前台只读实测](test-output/shell-live.txt)均看到桌面为前台，真实列表命中 45/45，宿主命中 0/45。20:48 的 18 个背景点都匹配 #3c5569，每通道容差 8。没有保存采样像素。 |
| 交互和失焦 | 测试在屏幕外呼出不激活的原生输入框，直接调用 Deactivate 和 Esc 处理函数，检查收起及清空。20:47 有一次现场采样显示一个工具窗和一个普通顶层窗，宿主命中 1/45。随后两窗均消失。该样本未记录类名，无法确定临时窗口类型或其 Alt+Tab 行为。 |
| 暂停和恢复 | 初测先隐藏父窗，WebView2 挂起超时。改为先隐藏 WebView2 再隐藏父窗。实测 TrySuspendAsync 成功，帧率切换从 0 回到 12 时计数均为 32，恢复后帧数由 33 到 39。 |
| 退出还原 | 测试走正常 Shutdown。渲染层和 WebView2 句柄销毁，测试前后的前台句柄一致。Progman、DefView、列表、WorkerW、系统任务栏的句柄与可见性逐项一致，背景槽恢复空闲。没有关闭其他实例。 |

## 后续发现和重连

20:50 正常实例记录一次撤层。前后 Explorer 根和图标句柄未变，WorkerW 从 4851392 变为 4000270。旧版日志无法单独确定触发原因。该次正常实例独立于已通过退出测试的受控实例。

后续版本为桌面层或渲染失效增加了有上限的同屏重连。先撤下自己的旧层，再间隔 450 ms 复核显示器身份、冲突、层序和 WorkerW。连续两次空闲且为同一背景句柄时才重新挂载。最多采样 10 次，15 秒内再失效则留在托盘。手动暂停不会被重连解除。[重连判定](../desktop/LayerRecovery.cs)的 [13 个用例](test-output/native-recovery.txt)覆盖换屏、占用、忙碌、抖动、超时和成功恢复。

20:58 的[新版独立宿主测试](test-output/native-remount-isolated.txt)已实际销毁并重建本程序的子窗口和 WebView2。测试使用项目自己的隐藏父窗和占位页。此时正常实例仍在托盘，复测入口检测到单实例占用，未覆盖旧进程。随后[真实挂载测试](test-output/native-before-bars-mounted.txt)已通过同屏重挂，且[普通实例](test-output/native-live-recovered.txt)在 21:40、21:50 分别自动恢复。 旧实例退出后，根目录入口依据 `desktop/.cache/native-rebuild` 自动从源码重新编译，成功才清除标记。不需要手工替换 exe。

原始挂载证据保留为[首轮通过日志](test-output/first-native-desktop.txt)及[同轮宿主画面](test-output/first-native-attached.png)，方便与后续复测对比。

## 复测范围

1. 在项目根目录运行 `integration\check-native-recovery.ps1` 只测试重连判定。运行 `integration\inspect-desktop.ps1 -Live` 只读检查宿主、系统层序和命中。额外指定 `-CheckBackground` 时，需单屏、桌面在前、所有网格点属于 Explorer 图标层，才对右侧纯色区的 18 个点计数。不会保存截图或颜色。
2. 实机短测需当前无 Amadeus 和其他壁纸占用，单独内屏、本地会话、桌面不在前台。运行 `Start-Amadeus.cmd --verify-native`，使用独立 WebView2 配置、无记忆的模拟服务与受控暂停，禁用验收实例的托盘和快捷键。它会真正挂到 Explorer，暂时允许在遮挡状态下渲染以核验帧计数。退出时释放本次创建的层和子进程。结果在 `integration/test-output/native-desktop.txt`。测试会覆盖同名截图和日志。
3. 尚未实际按 Win+D、打开 Alt+Tab、拖框选图标、发出物理鼠标点击、切换双屏或操纵全屏游戏。未主动触发 Explorer 重启，未验证传统顶层 WorkerW 机器、真实快捷键与跨应用焦点回到原窗口。需要这些测试时应保留用户对键鼠和显示器的控制。

[宿主代码](../desktop/NativeDesktop.cs) · [图层校验](../desktop/Shell.cs) · [验收实现](../desktop/NativeChecks.cs) · [调研及微软文档](../research/desktop.md) · [依赖和许可](../desktop/DEPENDENCIES.md)
