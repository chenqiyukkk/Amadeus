# Orbit v2 · 原生桌面图标环

**[10 秒原速演示](proof/orbit-v2.mp4) · [悬停大图](proof/hover.png) · [常态大图](proof/idle.png) · [离线交互预览](Preview.cmd)**

在 01 的原生宿主中，选居中全身，打开 **桌面图标 → 全部环绕 → 本次允许环绕**。原图标暂时被本程序的壁纸遮住，点击环上任一可用图标会向 Windows 请求打开原项目。只允许本次运行，不自动记住。可在左下控件或菜单中点 **原桌面** 切回。退出壁纸后也会恢复原视图。本目录不发布正式 EXE。

默认每圈 120 秒，每项 68 DIP。鼠标进入立即停住，停留 85 毫秒显示名称并发送视线事件。移开后间隔 160 毫秒，再用 430 毫秒平滑恢复原速。亮边、局部指针和名称不改变原命中区。分页不会压缩图标。标准 1600 × 820 DIP 内区，居中 72% 人物、聊天靠右的合成案例每页 22 项。更紧的构图经过人物、聊天或控件时淡出，离开后重现。空间再小时保留原桌面。

| 原生控件 | 操作 |
| --- | --- |
| 左、右箭头 | 多页时翻页。仅一页或暂停中逐项定位，可以调出暂时不可见的项目。 |
| 中间计数 | 刷新当前桌面快照。新增、改名、替换项目后可用。 |
| 暂停 / 播放 | 停转或解除逐项定位。宿主节能时仍会冻结转动，保留选择和翻阅。 |
| 原桌面 | 撤销本次授权，恢复 Windows 框选、拖放、右键和原有键盘操作。 |

## 离线复验

双击 [Preview.cmd](Preview.cmd) 在普通窗口中体验 38 个合成项目。方向键定位，空格暂停或恢复，Esc 或“原桌面”退出。点击只显示合成选择。预览采用项目原有的空景、原创测试指示物与 Windows 库存图标，不显示真实文件及角色素材。预览画布为等比缩放的 1600 × 1000，视频使用 14 项，交互窗口使用 38 项。画面中右侧文字只演示聊天避让。正式模块不会把图标名传给聊天。演示光标为绘制的测试标记。

从本目录运行下列命令，均不需要下载依赖。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Mode host
.\Preview.cmd --verify
.\Preview.cmd --record
```

- 第一条仅构建自检用的 `out/Amadeus.OrbitV2.dll`。第二条编译并运行同一预览入口的隔离测试，写两张 PNG。第三条额外使用本机 FFmpeg 生成 1600 × 1000、24 帧/秒、10 秒的无声演示。测试产物位于本目录 `out` 和 `proof`。需要 Windows x64、.NET Framework 4.8、项目的 `desktop/app.manifest` 和预览背景 `desktop/wallpaper/dusk.png`。
- 生产源码与测试分开编译，C# 5，警告按错误处理。合成目录只包含测试文件、测试快捷方式和文件夹，另用“此电脑”系统 PIDL 验证。检查同一项目稳定 ID、四类图标像素与透明度、空图回退、撤销、写入中、替换、删除及重入。正向打开用计数器代替 Windows 提交。
- 覆盖 5 种 DPI、3 种图标尺寸、60 组固定布局和 280 组随机布局，以及匀速、渐隐、分页可达、焦点、拖动、双击、长按、节能、刷新与撤层。屏外窗口实际调用 Win32 检查层序、穿透样式、原生列表选择、撤销、层丢失、销毁、指针资源、图标移动和聚焦区域。检查了 38 项预览窗口的缩放命中与键盘入口。测试不移动真实鼠标、不向真实桌面发输入，不枚举个人桌面，不实际打开用户项目。

## 给 01 的交接

命名空间 `Amadeus.OrbitV2`。只取当前层七个 `*.cs`，**非递归**。现有 [同步脚本](../../integration/sync-orbit.py) 将七个文件镜像到宿主同一程序集，运行 `python -B integration/sync-orbit.py --check` 可只读检查。01 同步后使用自己的正式构建流程，不要同时编译镜像和源文件。不要包含 `tests`，不要另开正式进程或同时显示旧版快捷方式与网页环。参见 [DesktopOrbit.cs](../../desktop/DesktopOrbit.cs)、[DesktopChrome.cs](../../desktop/DesktopChrome.cs)、[DesktopVisibility.cs](../../desktop/DesktopVisibility.cs)。

### 接入约定

```csharp
// 创建一次。桌面曝光、场景状态和内屏检查仍由宿主负责。
orbit = new OrbitTheme(
    () => Program.Native && !Program.Verify && !Program.NativeTest && !closed &&
          !switching && !manual && !covered && chromeVisible && !layoutPending &&
          Player != null && Player.Ready && !Player.Paused && selected != null &&
          Screen.AllScreens.Length == 1 && PanelIdentity.IsInternal(selected),
    ShelfHover, text => access.Notice(text));
// 可选配置，图标 64–72 DIP，每圈 90–150 秒
orbit.Configure(68, 120);
// 仅本机用户明确允许本次使用后调用
orbit.EnableFromMenu();
// PollChrome 每 100ms，覆盖或不展示时传 false 或立即 Suspend()
orbit.Update(surfaceId, selected.Bounds, DesktopChrome.Interior(chromeWork,chromeScale),
             nativeActor, composerCard, chromeScale, show, powerSave);
// 主动切回“Windows 原桌面”
orbit.Disable();
// 暂停、遮挡、换层前立即取消命中并归还壁纸层，保留本次意愿
orbit.Suspend();
// StopChrome / 退出 / 重新挂载前
orbit.Dispose();
```

1. `Enabled` 是本次使用意愿，`Active` 表示正在覆盖原图标。仅在 `Active` 时将 `Controller.OnTick` 的 `Shell.Healthy` 替换为 `orbit.Healthy`。在 `Shell.ShowLayer`、停帧、菜单、换屏、导航、WebView 错误与任何卸载前先 `Suspend()`。刷新桌面可调用 `Refresh()`。用户从环左下角点“原桌面”会清掉 `Enabled`，菜单每次打开时读它。
2. `LocalHandles()` 追加 `orbit.Handles`。保留 `DesktopVisibility` 原有前台窗口、遮挡、菜单、拖选和任务栏检查。仅 `Active` 时，`ListExposed` 采样把 `orbit.ContainsWindow(hit)` 当作壁纸命中，至少一次，其他只允许本地控件，任何原列表或未知命中应撤层。拖选判断同理。此时忽略原图标的 MSAA 占位和 OverIcon，仍避开顶栏、Dock、聊天与实际字幕。严禁在原桌面暴露时放宽检查。
3. 整个 `Enabled` 期间关闭旧 `DesktopShortcuts` 和重叠的邀请控件。请优先给右侧聊天保留距右边缘约 20 DIP 的完整卡片，折叠时也保留。适用居中全身 72%，原始 `nativeActor` 和 `composerCard` 均传物理屏幕坐标。若字幕正在底部显示，先缩短可排布工作区或暂停。控制器仅把相对整屏的归一化坐标发给 `ShelfHover`，离开为双 NaN。
4. 只支持宿主已挂载并揭幕的单内屏 raised Progman 层。只调整自家壁纸 HWND 的同级次序和穿透，保留 Explorer 列表与原排列。旧 WorkerW、外屏、多屏、远程、层级或手势无法核实时保留原桌面。应用覆盖后原桌面可用。Orbit 激活时需先切回原桌面再做 Explorer 框选、拖放或右键操作。

### 材料与操作边界

- [ShellCatalog.cs](ShellCatalog.cs) 用 `SWC_DESKTOP` 查找当前 Shell 视图，在后台 STA 遍历 `IFolderView` 的全部项目，包含可见的个人及公共桌面、文件、文件夹、快捷方式和系统图标。跟随 Explorer 实际显示配置，未显示的“此电脑”不会凭空添加。出现重复 ID、读取不完整、项目超过 32,768 或超过 12 秒等异常时不切换。阻塞中的 Shell 调用可能稍后返回，撤权后丢弃结果。
- 仅在进程内保存原始 PIDL、标识、身份元数据、名称和图标。程序不发送、记录或持久化名称与路径。图标优先来自 Windows 的图标缓存，冷缓存时仅为图标读取本地快捷方式元数据或固定卷资源；不解析网络图标、不请求文档缩略图。无法提取时取类型图标或默认图标。Shell 或第三方扩展本身的行为由 Windows 管理。
- 点击须通过可见窗口、原生鼠标来源、按下与抬起位置、当前命中、前台归属及宿主状态检查。匿名 ID 只查本次目录，打开前重查原视图、PIDL、文件身份和修改标记。只有固定 `open` 动作，无传入路径、可选命令、参数或提权入口。普通快捷方式仍遵循其原有目标和参数，应只点击信任的项目。系统接收请求不等于成功打开。无法核对的项目（如网络重定向、被替换或读不到身份）需刷新或用原桌面。此模块不提供聊天、模型或网页打开接口。
- [OrbitTheme.cs](OrbitTheme.cs) 和 [OrbitWindow.cs](OrbitWindow.cs) 只使用本地小窗口和非激活式鼠标事件。宿主心跳超过 380 毫秒由正在运行的 UI 定时器撤层。Windows 的输入来源检查不能证明一定是物理鼠标，也不拦截全局键盘。Explorer 有选择时拒绝开启，运行中发现选择后退出。检查有轮询间隔，键盘操作 Explorer 前仍应主动切回。图标名称不写入窗口标题，遮挡时释放窗口。本次会话可保留内存快照，停用时释放。
- [WallpaperLease.cs](WallpaperLease.cs) 在前后两次命中检查之间，只提高本程序自己的不透明壁纸子窗并关闭它的鼠标穿透。返回时先降回原层，再恢复透明穿透样式。没有写注册表、改变 Explorer 显示标志、修改坐标、截屏、全局钩子、系统指针替换或守护进程。若层级已丢失，仅隐藏失效的自家子窗，由宿主恢复挂载。宿主需保持 WebView2 禁止外部拖放、任意导航和网页启动。

### 真机验收计划

1. 由 01 在独立本地测试账户或可回退虚拟机启动正式入口 `Start-Amadeus.cmd`。仅使用单内屏、普通权限、居中全身。准备空文件夹、本地测试文本、指向该测试目录的快捷方式和已显示的系统图标。人工记住排列，不导出桌面清单。生产账户不做故障注入。
2. 先取消授权、选择原桌面、有选择时启用，各次应保留原图标。清空选择并允许本次使用，检查无双份、任务栏正常、右侧聊天无遮挡、悬停不漂移、拖出不提交。单击测试目录或“此电脑”一次，核对只打开正确对象。替换测试链接后点击旧项应拒绝。用计数键刷新，再检查分页、节能和恢复。
3. 切到其他应用、打开菜单、暂停、恢复、正常退出，核对工具窗、局部指针和原位置恢复。反复切换三次。隔离环境中仅销毁测试壁纸实例验证异常退出回滚，无须停止 Explorer 或用户程序。卸载时先点“原桌面”并正常退出，移除 01 的应用包即可，本模块没有自启动、服务或外部状态待清理。
4. 本次只验收了独立预览与合成窗口。真实 Shell 枚举、从原生控件打开目标、Explorer 合成和硬件输入、主程序退出或崩溃、真机卸载均待 01 按上述流程确认。

## 设计来源

先核对了 [Seelen UI](https://github.com/eythaann/Seelen-UI)（AGPL-3.0）、[Rainmeter](https://github.com/rainmeter/rainmeter)（GPL-2.0）与 [Flow Launcher](https://github.com/Flow-Launcher/Flow.Launcher)（MIT）。仅参考可撤销视图、局部桌面控件和本地启动器的分工，未复制实现、素材或引入上述依赖。

接口依据包括 Microsoft 的 [IFolderView::Item](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifolderview-item)、[IShellItemImageFactory::GetImage](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ishellitemimagefactory-getimage)、[SHELLEXECUTEINFOW](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/ns-shellapi-shellexecuteinfow)、[SetWindowPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos)、[UpdateLayeredWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-updatelayeredwindow)、[QueryDisplayConfig](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-querydisplayconfig) 和 [输入来源](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ne-winuser-input_message_origin_id)。
