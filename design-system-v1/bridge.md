# 给 01 的原生宿主接线指南

**当前未接线。** 这份说明列出 01 需要在宿主完成的工作。控件协议、五个 Dock 按钮的命中框和构建方式见 [README](README.md)。这里的文件名和方法对应检查时的项目源码，接入时请再核对并行开发中的宿主与 Orbit v2。独立演示不接触 Explorer、凭据或真实对话。

## 从日常入口接入

[根启动器](../Start-Amadeus.cmd) 默认进入 `--local --desktop`。[Stage.cs](../desktop/Stage.cs) 在 Explorer 图标下方加载 [二维角色入口](../avatar/kurisu2d/index.html)，正式壁纸的虚拟地址是 `https://amadeus.invalid/wallpaper.html?view=full&fps=60`。旧的 `summon`、`mac.*`、`orbit.*` 网页命令属于预览路径，正式壁纸保持被动。保留现有壁纸的资源白名单和 [bridge.js](../desktop/bridge.js)。

在 [DesktopChrome.cs](../desktop/DesktopChrome.cs) 的 `StartChrome / PollChrome / PlaceChrome / StopChrome` 管理两个局部透明 WebView2。一个显示 Dock，一个在折叠入口、对话、设置和引导之间切换。复用当前进程和 WebView2 环境。只在玻璃控件已就绪并通过命中检查后替换对应旧控件，避免双份 Dock、输入框、邀请按钮和设置页。托盘及可用的 Alt+Shift+A 也指向同一面板。加载失败时先撤掉新窗口和命中，再恢复旧入口。

### 装载和信任边界

1. 每个区域每次新建文档由宿主生成独立的 32 位小写十六进制会话号，例如 `Guid.NewGuid().ToString("N")`。只接受下列两种完整地址，按已分配给该实例的字符串逐字比对，参数顺序固定。

   ```text
   https://amadeus.invalid/glass.html?surface=panel&session=<32小写hex>
   https://amadeus.invalid/glass.html?surface=dock&session=<32小写hex>
   ```

2. 参考 [NativeShelf.cs](../desktop/NativeShelf.cs) 的独立文档和资源过滤。在首次导航之前，通过 `AddScriptToExecuteOnDocumentCreatedAsync` 注入本地 `dist/amadeus-glass.inject.js`，限制顶层文档及当前完整地址。仅对该地址的一次顶层文档 GET 返回本地 `dist/surface.html`，使用 UTF-8、禁止缓存。拒绝额外导航、框架、下载、弹窗、外部拖放、设备授权和网络请求。关闭 HostObjects、开发工具、默认对话框和上下文菜单。内联样式及所需的本地数据图像按最小范围放行。不向页面映射项目目录。
3. 发消息前后核对 WebView 实例、文档已就绪、完整 `Core.Source`、入站 `e.Source`、区域及当前会话。按区域限制操作、字段、类型、长度和枚举，拒绝未约定的内容。文档会话只能排除陈旧事件，不能证明用户授权。UI 操作排至 `BeginInvoke`，执行前再核对可见性、当前屏幕、工作区、DPI、窗口范围、模态状态和忙碌状态。不要在 WebView 回调中直接打开对话框。参见 [Microsoft WebView2 安全建议](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security)。
4. 在窗口隐藏或变更布局时先停止接收动作，撤销旧布局上按下但未释放的操作。文档销毁、崩溃、换屏、撤层或退出时注销事件，废弃旧会话和异步结果。记录错误类别与尺寸即可，避免记录载荷、会话号、文件名、消息正文或凭据。

## 放置与命中

按下面的顺序生成同一帧的壁纸、面板、Dock 和图标保留区。

1. **检查桌面。** 将自有顶层句柄加入 `LocalHandles()`，由 [DesktopVisibility.cs](../desktop/DesktopVisibility.cs) 的 `Observe` 核验目标屏、桌面层级、遮挡、任务栏与图标边界。仅在可见且快照有效时使用 `Icons`。空数组也可能表示数据已过期。失效、遮挡或首次拖选时不新增控件，拒绝用未知区域补位。
2. **测量人物。** 沿用 [NativeInteraction.cs](../desktop/NativeInteraction.cs) 的 `ApplyLayout` 及 [NativeLayout.cs](../desktop/NativeLayout.cs) 和 [NativeLayout.js](../desktop/NativeLayout.js)。`DesktopChrome.Interior` 已为人物扣除上下留白。使用实测的 `nativeActor`，当前由中心横坐标左右各取人物画布宽度的 38%，上下界取头顶和脚底，再加目标屏原点。等待有效测量后再显示控件。
3. **生成候选位置。** 以 [geometry.js](geometry.js) 的 `plan` 为准。输入使用虚拟桌面的物理像素，保留负原点和左闭右开的矩形。传当前工作区 `chromeWork`、人物、已加安全边距的原图标及其他占位。工作区已排除任务栏，避免重复扣除 `Interior` 的 Dock 留白。为保留的顶栏单独提供占位。优先使用人物右侧，空间不够时接受算法返回的另一侧、缩窄或隐藏。宿主只接受当前布局的结果，分别对面板和包含悬停余量的整块 Dock 窗口重新调用 `Free`，并复核两者间距与人物禁区。返回空位置就隐藏相应窗口，禁止复用上一屏坐标。
4. **同步字幕。** 将 `CaptionRoom` 的输入改为实际面板矩形。先减去目标屏 `Bounds` 原点，再通过原壁纸 `desktop-card` 通道更新 `amadeusLayout.avoid`。面板消失后传零矩形。字幕出现时同步更新图标避让范围。

### 缩放与输入

- `scale` 表示每个 CSS 像素对应的物理像素数。初值取目标窗口 DPI / 96 乘 WebView 缩放，首帧、换屏和缩放变化时与实际客户区及网页视口复核。几何输出已经是物理像素，禁止再乘缩放。宿主现有 `Math.Max(1f, ...)` 和 `DesktopVisibility.Locate` 的下限会限制低于 100% 的原生场景，75% 的隔离布局结果不能证明实机可用。保留桌面检查，无法核验时隐藏。
- Dock 实体为 342 × 76 CSS 像素。由实体矩形向左、右各扩 22，向上扩 80，底边不动。扩展量分别按 `Math.Ceiling(n * scale)` 取整。命中只允许 README 定义的五个固定按钮。图标缩放、光晕、提示、间隙与透明余量均不得扩大输入范围。面板按实际轮廓收拢命中，阴影和透明圆角不得拦截 Explorer。
- 绘制范围与输入范围应分开处理。可用独立的穿透绘制层配合固定按钮输入区域。单用 CSS 无法让 Windows 把点击交给 Explorer。将绘制窗裁到按钮范围会切掉放大反馈，跨进程穿透也不能只依赖 `HTTRANSPARENT`。参见 [SetWindowRgn](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowrgn) 和 [WM_NCHITTEST](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-nchittest)。用实际窗口命中和拖选复核，失败时撤去新控件。
- 两个窗口均不置顶、不进入任务栏，自动出现时不激活。仅在用户明确操作需要输入的面板时转交焦点，保留键盘导航和输入法组合。材质优先使用程序自有的同坐标背景。可沿用 [DesktopGlass.cs](../desktop/DesktopGlass.cs) 在构图变化时只采样自家画布的办法，以局部底图近似磨砂。分离窗口的 CSS 模糊不保证透过桌面采样。禁止捕获用户桌面。参见[材质与降级说明](references.md)。

## 将意图交回现有控制器

| 控件 | 宿主接入点与边界 |
| --- | --- |
| 对话与回看 | 复用 [NativeChat.cs](../desktop/NativeChat.cs) 的 `ChatBook`，本次进程最多 32 轮。清空回看与删除本机记忆分开。保留 `ShowNativeChat` 的可见性检查和 `AskNative / FinishNative / CancelNative` 的业务路径。先抽离对 `nativeChat.Latest()` 等旧窗体的直接依赖，避免替换后空引用。 |
| 发送、取消与重连 | 宿主复查 1000 字符上限、空白、疑似密钥和单轮等待。按当前请求身份关联回复，取消或换服务后丢弃旧结果。等待时取消，播放时打断。连接状态取 `LiveMode / ConnectionReason`，`Reconnect(null)` 只重连。显式收起按 `Conceal` 清草稿，暂时遮挡按 `Park` 保留进程内草稿、展开状态和回看位置，停止录音。 |
| 设置与首次引导 | 参考 [Preferences.cs](../desktop/Preferences.cs) 的 `PresentConfig / CompleteWelcome`，由宿主读取和维护 `Program.Data/welcome-v1`。只在用户完成或主动跳过引导时更新标记。重建窗口、自动隐藏和进入设置不应冒充完成。 |
| AI 模型 | 仅通过原生入口进入 [DesktopSettings.cs](../desktop/DesktopSettings.cs) 的凭据界面。原生侧保留 `KeyBox`、`RunConfig`、额度及联网、测试、删除确认。网页只接收约定的显示状态，禁止直接序列化 `LocalAiStatus`，其中含审批令牌。密钥、审批值、本地服务认证信息不得进入 JavaScript、URL、网页存储或日志。 |
| 人物与语音 | `SetComposition` 接受 58、72、80 和左、中、右。朗读交给 `SelectVoice`，默认静音，日语和普通话沿用本地 A 音源。[ManualSpeech.cs](../desktop/ManualSpeech.cs) 依赖可见的原生按钮和编辑框。网页最多请求原生按次授权，不能代点授权。未接通时隐藏录音入口，转写结果只填草稿。 |
| 桌面、性能、记忆与退出 | 复用 [DesktopMenus.cs](../desktop/DesktopMenus.cs) 的选屏身份校验及 `MountNative`、`ToggleScenePause`、`ToggleChrome`、`allowInvite`。记忆沿用 `AddMemoryItems` 的原生确认与 `Browse` 的管理流程。退出交给 `ControlWindow.Close` 走完整清理。未接通的操作保持不可用，状态由宿主回传。 |

## 与 Orbit v2 共存

默认保留 Windows 原桌面。页面不枚举快捷方式、不接收文件路径、不代画图标环，也不自行改变 Explorer 排列、可见性或壁纸层级。按 [Orbit v2 原生约定](../desktop-orbit/orbit-v2/README.md) 区分用户的本次意愿 `Enabled` 与实际覆盖状态 `Active`。该模式会临时覆盖原图标，仅由原生端在用户明确选择且单内屏层级合格后处理。要求原图标始终可见时保持关闭。

为图标环传物理坐标的 `nativeActor` 和完整聊天预留矩形，折叠时也预留展开空间。若面板更大则更新占位。Dock 上方的悬停范围可能超出 `Interior` 的预留，应一并避让。避不开时暂停图标环。旧 `DesktopShortcuts`、邀请按钮和新版环不能重叠运行。仅在已核验 `Active` 时按 v2 的专用规则检查命中。恢复原桌面前先撤去相关输入和浮层，调用 `Suspend`，再按原生图标重新测量。不要让临时放宽的图标检查延续至普通桌面。

## 01 接通后的验收

- 先在项目根目录执行 `Start-Amadeus.cmd --verify-experience`，为新入口补充局部窗口与来源校验。确认实际加载了两个新区域，旧控件的通过记录不计入新版。用合成消息验证取消、迟到回复、未接线提示、记忆确认和引导恢复，不触发真实付费、录音或文件操作。
- 用日常 `Start-Amadeus.cmd` 核对 Win+D、非激活显示、输入法、键盘焦点、按钮边缘、透明间隙、提示区、原图标右键与桌面拖选。覆盖后应撤去输入，恢复时重新检查工作区、任务栏和图标，禁止抢焦点。手动暂停时保留恢复途径。
- 对照 1920 × 1080、3200 × 2000、3840 × 2160 和 75%、100%、125%、150%、200% 隔离矩阵，实机另测左右负原点、混合 DPI、投屏拔插和 Explorer 重建。换屏或退出时撤销图标会话与待确认动作，清理窗口和自有服务。分别记录隔离、真实挂载和未覆盖项。
