# Orbit 双屏隔离原型 · 01 交接

**建议保留现有单屏路径。双屏新增独立入口，先选屏、再授权，只在选中屏显示该屏自己的项目。** 原型已具备只读采集、分屏、撤销接口和屏外测试。真实桌面渲染适配器尚未启用。此目录没有修改上一版、01 宿主、正式 EXE 或启动器。

[双屏合成示意](proof/two-displays.png) · [复验入口](Verify.cmd) · [测试记录](proof/verification.txt) · [宿主状态机](DualSession.cs) · [异常退出演练](tests/CrashChecks.cs)

## 已验证的边界

| 场景 | 行为与证据 |
| --- | --- |
| 单一图标视图跨两屏、每屏独立视图 | 两种模型都在测试进程自有的屏外父窗中建立。选择左侧或右侧，仅抬升所选区域大小的子窗。另一侧保持同一个原图标窗口，始终可由父窗局部命中。 |
| 原位恢复 | 每轮 18 次正常升降，校验父子关系、原始样式、窗口坐标、原有兄弟窗口及顺序。4 次子进程带着处于前面的自有壁纸窗主动退出，不经过正常清理，检查原窗口仍在、子窗消失、两侧原图标均可命中。另有 2 次模拟图标层更换及 1 次无效票据拒绝。 |
| 混合 DPI 与负坐标 | 内屏 3200 × 2000、200%，外屏 2560 × 1440、150%，外屏原点为 (-2560, -120)。45 个内屏项、13 个外屏项。68 DIP 分别为 136 和 102 物理像素。逐页检查 720 个相位，选中屏的按钮始终在该屏工作区内，另一屏合成示意逐像素一致。另测了 125%、竖置、上下扩展与非标准缩放拒绝。 |
| 撤销与换屏 | 拔出、分辨率或缩放变化、同尺寸设备替换、主机或列表更换、旧点击、旧异步结果、图标跨屏、准备中撤权、超时和部分激活失败，均用合成数据检查回退。没有执行真实热插拔。 |

### 异常退出为什么能恢复

原图标控件始终由模拟桌面进程持有，保持可见且启用。测试工作进程只拥有一块局部覆盖子窗。正常时先降低覆盖窗，再恢复该窗自己的穿透样式。异常演练用受控的 `Environment.Exit(71)` 跳过工作进程的 `using/finally`。窗口线程终止时 Windows 释放其窗口资源，原视图因此重新露出，不依赖还原脚本、磁盘快照或守护进程。微软说明了[线程终止时的窗口资源释放](https://learn.microsoft.com/en-us/windows/win32/procthread/terminating-a-thread)和 [Environment.Exit 跳过 finally](https://learn.microsoft.com/en-us/dotnet/api/system.environment.exit)。

每轮包含 7 个由同一测试程序启动的隐藏工作进程。真实试验中没有杀进程、制造系统故障、发送真实输入或操作 Explorer。父子进程以私有管道、父 PID、同一测试文件、一次性随机值、窗口所有权与屏外边界交叉验证。每次核验在两侧各取 25 个点，用两组父窗局部命中规则同时检查。检查的是 Win32 句柄与命中结果，**没有采集真实桌面像素**。示意图由合成几何绘制。

**不能从此推出所有崩溃都能自动修复。** 只有渲染器挂掉、宿主卡死、窗口仍存在时，操作系统未必能自动撤去覆盖。宿主必须在 WebView 失败时立即撤层。如果 UI 线程完全不响应，UI 线程自己的计时器也不能保证及时恢复。Explorer 已被替换时，旧窗口可能全部消失，用户的坐标恢复由 Windows 决定。这里不向新 Explorer 写旧位置。

## 01 升级接口

只引用本目录顶层的五个 C# 源文件，并沿用宿主内已有的 `Amadeus.OrbitV2` 源码。要求同一程序集、x64、.NET Framework 4.8、`Accessibility.dll` 和支持分屏 DPI 的 Windows 清单。`ItemReader.cs` 通过 partial 复用原来的 PIDL 身份算法。不要同时编译旧镜像和旧源文件，也不要将 `tests/`、测试程序或 `out/` 纳入 01。

1. **选择目标。** [DisplayReader.Read()](DisplayReader.cs) 在本地、感知每显示器 DPI 的上下文对当前有效路径和 GDI 工作区重复核对。只接受两块边缘相邻、无重叠且独立的扩展显示器。屏幕 ID 用进程内随机密钥计算，含端点、接口、时序、方向、几何与缩放。主屏序号、显示器名称或最近屏都不能替代用户选择。外屏必须单独明确允许。不要保存设备路径或指纹。
2. **建立会话。** 在 UI 线程创建 `new DualSession(() => stopwatch.ElapsedMilliseconds)`，使用同一单调时钟。原生菜单调用 `ChooseFromMenu(pair, chosen, allowExternal, 68)`。返回 null 就保留 Windows 原视图。票据仅对本次有效。后台只读 `ticket.Live`，不能从聊天、网页或磁盘恢复授权。
3. **读取与分屏。** [ShellReader.Inspect](ShellReader.cs) 在壁纸所属 UI 线程交叉核对进程启动时间、Progman、DefView、原列表、WorkerW 和自有壁纸，壁纸矩形必须精确等于所选屏，实际 HWND DPI 必须匹配。保留 01 的前台、应用遮挡、桌面选择、任务栏及真实命中检查，作为 `hostSafe`。传入开始采样的时间，不要用返回时间冒充。此处要求已就绪且仍在原图标下方的自有不透明壁纸。
4. **绑定图标。** 仅经用户授权，在普通权限、PerMonitorV2 的后台 STA 调用 [ItemReader.Read(() => ticket.Live)](ItemReader.cs)。Shell 位置与无障碍矩形、命中和仅本机使用的名称摘要必须一一对应，两个快照一致。所有可见项目都需核对归属，包括未选屏的临时元数据，未选屏名称与图标不会交给渲染层。任何越界、跨缝、重复、隐藏、链接身份不可核验或测量不一致时放弃整次切换。不能用图标中心点猜测归属。
5. **准备。** 在项目读取前后分别取得未抬升的 `Sample`，交给 `Prepare(ticket, before, rows, after)`。返回 [MonitorPlan](MonitorPlan.cs) 后，在同一类后台 STA 调用 `ItemReader.ReadSelected(plan.Selected, () => ticket.Live)`，只取选中屏名称和图标。必须使用原始对象引用，禁止按 ID 重建。加载前后会重新核验全视图，失败需释放候选目录并调用 `Stop`。原有 `OrbitTheme.Update` 会载入全部项目，不能直接用于此路径。
6. **提交。** 01 提供仅操作自家窗口的 `IProjection`。在隐藏状态准备好目录与图标，重新获取项目和未抬升样本，再调用 `Commit(ticket, latest, verifiedRows, projection)`。接口在进入时接管候选对象，失败也会清理。实现 `Reveal` 时只允许作用于已经验证的自有子窗；必须让人物、图标、局部光标和页控件都裁切到选定屏内。不得用全虚拟屏幕覆盖、修改共享 DefView 或直接沿用桌面顶层漂浮按钮。若不能确保热插拔时所有可交互控件随自有子窗一起退出，保留原视图。抬升后再次检查选中屏归本程序、另一屏仍归原视图。当前目录只提供合成适配器，真实接线和兼容性验证归 01。
7. **运行与点击。** UI 每约 100 ms 调 `CheckDeadline()`，新样本调 `Pulse(ticket, sample)`，另在单一 STA 做异步 `Audit(ticket, rows, began, finished)`。不要为卡住的 Shell 调用不断新建线程。进入操作时先冻结相位和目标，放开时用最新的屏幕、图标快照和实际命中调用 `MatchesRelease`。它只验证本页目标，不会打开任何项目。仍须检查原生手势、前台、鼠标按下/释放、完整会话及上一版目录的 PIDL 身份。任何一项不通过均取消。
8. **撤销。** 控制窗将显示、设备、DPI、工作区、会话、电源、关闭等通知传给 `OnWindowMessage(msg, taskbarCreated)`，并让子窗转发 DPI 通知。该方法的返回值表示已撤销会话，不要吞掉系统默认消息。应用覆盖、导航、手动暂停、失去原生选择或渲染失败时主动 `Stop(reason)`。先销毁命中与授权，再隐藏自有覆盖并释放。Explorer 更换或面板断开时绝不就近迁移、自动回选或把双屏授权继承到单屏。若清理抛错，当前实例不再接受新授权，由 01 销毁原自有渲染层并重建。

### 超时与拒绝条件

- 启动准备 12 秒，首轮图标测量与前后采样总长最多 3.5 秒，UI 样本 300 毫秒，活动心跳 450 毫秒，项目复核 5 秒。Shell 读取每次协作式预算 2.5 秒，最多 2,048 项，选中项目引用证明 8 秒有效。单次阻塞 COM 调用不能被该预算强制中断，过时结果必须丢弃。
- 只支持与旧版相同的 raised Progman 结构。经典 WorkerW、镜像、远程会话、间接屏、无可核实 EDID、3 屏以上、特殊缩放或跨屏图标均不启用，保留原视图。若 Windows 暴露的全部标识完全相同且通知也丢失，同型号显示设备替换有可能无法区分。
- Windows 未承诺该 Explorer 窗口树长期不变。显示器几何重排和应用收到通知之间也不存在原子切换保证。此原型无法保证真实热插拔时零帧越界，不能直接删除旧版单屏限制。实际设备上如不能证明局部隔离，应继续只用原桌面。
- 有跨屏拖选、桌面键盘操作或需使用右键时切回原视图。不抢焦点、不注册全局钩子、不移动桌面图标，不调用显示设置写入接口，不保存用户名称、文件路径或显示器标识。

## 复验

双击 [Verify.cmd](Verify.cmd)，或从项目根运行下列命令。无需网络、安装或管理员权限。

```powershell
.\desktop-orbit\orbit-v2-next\Verify.cmd
```

脚本只读引用旧版的 `OrbitLayout.cs`、`ShellCatalog.cs` 和 01 的 Windows 清单。独立编译原型及测试，测试仅读合成 DTO，创建本进程和专用工作进程自己的屏外窗口。只用虚拟屏幕外框确定安全的屏外坐标。不会运行生产显示器/桌面枚举、启动用户文件或调用主入口。下阶段应由 01 在隔离测试设备用测试账户验证真实共享列表、不同缩放下的坐标映射、DWM 合成、热插拔、渲染器单独崩溃和失去响应时的撤层体验。

## 调研依据

- [Lively](https://github.com/lively-community/lively)（GPL-3.0）和 [PowerToys](https://github.com/microsoft/PowerToys)（MIT）的 [FancyZones](https://learn.microsoft.com/en-us/windows/powertoys/fancyzones) 用于核对分屏工作区和不同缩放的边界。只借鉴设计原则，未复制实现或新增第三方包。
- Microsoft [QueryDisplayConfig](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-querydisplayconfig)、[GetDpiForWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getdpiforwindow)、[WM_DPICHANGED](https://learn.microsoft.com/en-us/windows/win32/hidpi/wm-dpichanged) 与 [WM_DISPLAYCHANGE](https://learn.microsoft.com/en-us/windows/win32/gdi/wm-displaychange) 说明了显示路径、DPI 与分辨率通知的含义。
- Microsoft [IFolderView::GetItemPosition](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifolderview-getitemposition) 返回左上角位置。配合 [IAccessible::accLocation](https://learn.microsoft.com/en-us/windows/win32/api/oleacc/nf-oleacc-iaccessible-acclocation) 的矩形与 [ChildWindowFromPointEx](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-childwindowfrompointex) 的父窗局部命中进行保守判断。
