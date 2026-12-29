# Amadeus 桌面控件修复 20261227.1

**2026-12-27 早间复核，已准备下次启动更新。** 07:16 磁盘上的宿主仍是旧版 `64984E18…`，待更新标记存在。最后一次启动记录仍指向 00:34 的实例。01:51 确认进程 42056 正在运行，早晨查询进程的自动审批两次超时，当前是否仍在运行未确认。未强制关闭程序。已通过新源码的独立窗口实测和根启动器隔离联测。新版本在用户桌面上的效果仍待确认。

## 在电脑上核对

1. 如果旧版仍在运行，留好需要的草稿，右击托盘图标，选「退出 Amadeus」，等它自行退出。双击根目录 [Amadeus.exe](../Amadeus.exe)，保持离线即可。启动器会从本项目源码重建。旧便携包没有这次修改。
2. 按 **Win+D**，收起托盘和右键菜单，确认能看到顶栏、底部 Dock、人物右侧的对话入口。若关闭过控件，从托盘「桌面菜单与 Dock」开启一次并合上菜单。勾选表示已请求，菜单文字另行说明能否使用。
3. 按 **Alt+Shift+A**。看标题旁的前后翻页、清空、设置、收起，以及输入框旁的录音、发送。切换「离线规则」说明再返回，按钮底下应没有重复文字、黑方块或上一屏碎片。可发「挥挥手」，等回复后再输入一行不发送的测试文字。
4. 保持卡片展开。切到 Chrome，再点任务栏上的 Chrome 将它最小化。**先不要再按快捷键**。桌面露出后，卡片应自行恢复，草稿、回看位置还在，输入框不会抢焦点。再试一次 Win+D。点桌面空白应保留草稿，主动收起或按 Esc 退出对话会清稿。
5. 在桌面收起、再开启顶栏和 Dock，分别点顶栏「对话」和 Dock 齿轮。两处都能显示并命中后，人物才会为它们留出空间。关闭两栏时，已展开的卡片仍应支持第 4 步。原生图标、空白框选、右键和 Windows 任务栏应照常可用。

若仍异常，只需记下**发生时间、做到哪一步、画面缺了什么**。无需发送私人桌面截图、对话记录或密钥。可从[启动日志](../desktop/.cache/native-desktop.txt)的本次启动段查找 `desktop controls revision=20261227.1`。如未出现该行，先核对是否已退出旧实例和使用项目根入口。

## 三项反馈的证据

| 反馈 | 已证实的情况 | 修复与边界 |
|---|---|---|
| 按钮重复显示其他文字 | 控制窗口内复现了[旧版自然残影](test-output/controls-20261227.1/prior-natural.png)。先画带有「屏幕 1　3200 × 2000」的测试图样，再重画按钮，[旧版残留](test-output/controls-20261227.1/prior-client.png)会随前一张图样变化。 | [修复后](test-output/controls-20261227.1/current-client.png)及[紧凑布局](test-output/controls-20261227.1/current-compact.png)均未检出标记。设置页同类按钮也已处理，见[修复前](test-output/controls-20261227.1/prior-settings.png)和[修复后](test-output/controls-20261227.1/current-settings.png)。 |
| 切应用回来只剩壁纸 | 旧卡片最小化后恢复可触发[尺寸异常](test-output/controls-20261227.1/prior-minimize.log)。另可让窗口保持可见标志但落在桌面宿主后面。还观察到[命中已恢复、首帧仍白](test-output/controls-20261227.1/before-firstpaint.png)的短暂状态。 | 先恢复有效尺寸和层序，再同步画出卡片。被动恢复保持同一窗口、草稿和回看，不激活输入框。[刚恢复](test-output/controls-20261227.1/current-controller-immediate.png)和[处理完绘制消息](test-output/controls-20261227.1/current-controller-return.png)的对照图逐字节相同。原用户日志没有上述尺寸异常，无法仅靠旧日志确定那一次丢失的原因。 |
| 开启 Dock 人物缩小，控件却看不到 | 过去开启选项即改变构图。隔离环境还发现，本进程右下角两个小型输入辅助窗口会让整个屏幕被判遮挡。 | 当前根据实际的顶栏、Dock 按钮命中决定留白。保留辅助窗口的完整输入区域与边距，[完整宽度测试](test-output/controls-20261227.1/current.log)确认无重叠。具体是哪个窗口挡住用户当时的桌面，仍待真机复核。 |

**图片取自隔离测试。** 聊天和设置使用 Windows 创建的原生窗口，读取自己的窗口客户区。整幅 3200×2000 对照图使用本项目 WebView2 的[人物静帧](test-output/controls-20261227.1/native-centered.png)、卡片客户区和系统已接受的分层窗口像素组合，另核对命中点与透明度。图中「服务中断」表示这个专用窗口测试不启动对话服务。可另看[有离线标识的同屏排布](test-output/controls-20261227.1/current-restored.png)。这些图没有获取用户屏幕，也不能证明 Explorer 实际显示效果。

**01:58 追加最小化复测。** 在同一个隔离桌面里，让受控窗口覆盖整个测试屏，再将其最小化。Windows 仍报告它具有可见标志，同时确认处于最小化状态。用[开启两栏](test-output/controls-20261227.1/current-after-minimize.png)和[关闭两栏](test-output/controls-20261227.1/current-after-minimize-bare.png)两种状态复测，原聊天窗口均自动恢复，草稿、回看位置及窗口坐标一致，未抢焦点。见[切换记录](test-output/controls-20261227.1/app-minimize.log)。两图共用同一人物静帧，只对照控件。覆盖窗口属于测试进程，测试将其几何传给覆盖判断，并走实际的窗口顺序和命中检查。没有控制真实 Chrome 或点击任务栏。

## 修复细节

### 画面

旧 [NativeChat](nativechat-0025.source) 和[设置页](visibility-lab/settings-0025.source)与 [00:25 的源码摘要](test-output/tide-v3/source.sha256)一致。自绘按钮运行时 `Opaque=True`，背景绘制可被跳过，复用的绘图缓冲区中残存其他控件的内容。现在[聊天按钮](../desktop/NativeChat.cs)和[设置按钮](../desktop/DesktopSettings.cs)每次绘制先覆盖整块按钮，再画图标和字。发送、取消与输入框共用圆角路径和焦点边线，避免矩形底色切掉圆角。[毛玻璃输入](../desktop/DesktopGlass.cs)仅从本项目的背景和人物画布生成，未发现这条路径读取其他应用画面的代码。

旧实现首轮聊天控件的测试色采样命中 7,696 个，设置页 10,320 个。[旧记录](test-output/controls-20261227.1/prior.log)与[新记录](test-output/controls-20261227.1/current.log)显示，两处都降到零。覆盖半幅局部重绘、显示连接说明、取消、移动并重新展开和 100% 到 250% 的七档宿主布局比例。这里改变的是传入布局的比例，未改变 Windows 的实际缩放设置。

测试另在同一线程暂缓消息循环，观察到[恢复时的空白](test-output/controls-20261227.1/before-firstpaint.log)。改为在卡片显示、恢复或移动时完成首帧绘制。恢复当下与正常处理消息后，68,376 个点中均有 66,342 个呈现预期的底色，1,128 个为亮部。两张 PNG 的 SHA-256 均以 `F85DE493` 开头。日常待机无需逐帧截图或重画卡片。

### 桌面与焦点

[显示检查](../desktop/DesktopVisibility.cs)验证当前显示器、图标边界、遮挡、窗口尺寸、最小化与系统隐藏状态，然后核对窗口命中。聊天卡检查三个位置，桌面条检查实际按钮。只有确认本程序的工具窗口落在已核实的桌面宿主之后时，才尝试把它放回紧贴宿主上方的普通层。保留其他应用的前后关系，不更改 Explorer。用到的窗口放置和非激活选项见微软文档 [WINDOWPLACEMENT](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-windowplacement)、[SetWindowPlacement](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowplacement)、[ShowWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-showwindow) 与 [SetWindowPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos)。

右下角的避让只适用于同进程其他线程创建、类型带有 `Input`、位于屏幕内且满足大小限制的非前台辅助窗口。保留边距并反复确认窗口身份和位置，桌面九点命中规则不变。有局部保留区域时，图标环需等区域清空。其他应用遮挡时收起控件。未知窗口不会凭尺寸小或名字相似获得许可。最初[整屏被拦截的记录](test-output/controls-20261227.1/before-input-reservation.log)中 2960 像素的窄区结果仅用于定位问题。最终用完整 3200 宽度，验证两个保留区均无重叠。

[布局与恢复](../desktop/DesktopChrome.cs)跟踪控件的请求、停放、实际命中和构图状态。两栏连续可命中至少 160 毫秒后才为它们让位。短暂遮挡不引起反复缩放，壁纸仍露出但控件持续缺失 600 毫秒后释放留白。整屏覆盖则保留上一帧。屏外联测用模拟命中驱动真实布局，默认人物高度从屏高 71.97% 到 58.72%，取消保留后回到 71.97%。这些数值是这台设备的测试构图。

日常日志中的 `forms=TDC` 只说明三个窗口的显示标志。另看 `top`、`dock`、`card` 和 `inset`。其中 `hit` 表示检查点可命中，`behind` 表示窗口在桌面之后，`parked` 表示暂时收起，`obstructed` 表示被挡。命中不能代替目视确认。屏外日志明确写 `scope=offscreen hits=unmeasured`。

## 验证记录与复现

| 环境 | 已完成 | 仍有限制 |
|---|---|---|
| [独立 Win32 桌面](visibility-lab/Probe.ps1) | 创建未切换到前台的临时桌面。真实窗口的最小化、遮挡、恢复、移位、控件开关与层序检查通过。14 次切换保留同一窗口、草稿和回看位置，前台保持不变。句柄采样 GDI 129 → 129，USER 103 → 103。 | 独立桌面没有 Explorer。使用本程序的窗口和子控件充当图标宿主，图标占用区、任务栏区域及遮挡应用均为受控替身。没有发送键鼠事件。 |
| [根入口联测](test-output/controls-20261227.1/product-entry.txt) | 01:50 运行根目录图形启动器的 `--verify-experience`。临时宿主进程 64332，摘要 `21BD149C…`，人物资源 `4F18371A…`，界面版本 `20261227.1`。真实本机回环服务、双语回复、回看、取消、模拟联网、关闭两栏后恢复草稿、手动暂停和退出清理通过。[完整记录](test-output/controls-20261227.1/native-experience.txt) | WebView2 在屏外运行。模拟覆盖时父窗口和 WebView 保持可见，绘制计数停止。没有使用真实模型、扬声器或麦克风。 |
| 隔离性能短测 | 3200×2000，7 个相关进程。聊天待机 2.30 秒，CPU 0.57%，私有内存 753.4 MiB。模拟整屏遮挡 2.30 秒，CPU 0.14%，私有内存 698.1 MiB。 | 只代表本次短样本。不能推算真实桌面切换延迟、长期内存、显存或 4K 性能。 |
| [下次启动检查](test-output/controls-20261227.1/cold-check.txt) | 根入口摘要 `582DC96C…`。`--check` 返回 10，表示检测到待更新标记。`--check-build` 返回 0。检查前后已装宿主摘要均为 `64984E18…`。 | 未替换正在使用的程序，未验证用户下一次双击后的实际升级、真实 Win+D、Chrome、托盘、原图标拖选及双屏。临时编译文件摘要不作为下一次重建的固定值。 |

仅供开发复现。在有本项目依赖的 Windows 内屏环境下逐条运行以下命令。前两条预期返回失败以证明旧组件问题，第三条检查新组件。脚本只在独立桌面读取本测试进程自己的窗口，拒绝在输入桌面上运行。临时输出位于 `integration/visibility-lab`，不会覆盖本次存档。

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\integration\visibility-lab\Probe.ps1 -Original
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\integration\visibility-lab\Probe.ps1 -Original -MinimizeOnly
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\integration\visibility-lab\Probe.ps1
```

旧组件检查只换回两个旧绘制文件，未回滚整个项目。开发入口由[项目代码](ProductEntry.cs)固定参数。根启动器 `--check-build` 只编译，`--verify-experience` 使用临时构建，日常双击才会在旧实例退出后执行更新。

**存档**　[本轮源码和复现用例](test-output/controls-20261227.1/desktop-fix-source.zip)包含 11 个宿主文件和 7 个复现文件，日常使用仍从项目根目录进入。[输入摘要](test-output/controls-20261227.1/source.sha256)按项目根路径记录，[证据摘要](test-output/controls-20261227.1/evidence.sha256)按本次存档目录记录。与 00:25 相比，[文件变化](test-output/controls-20261227.1/changed-since-0025.txt)还包括已在工作目录中的 5 个对话模块文件，本轮未改动或合入其他候选版本。
