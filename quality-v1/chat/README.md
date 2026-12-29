# 对话卡、草稿与人物响应

在项目根目录运行以下命令。需要 Windows 64 位、Python 3.11+、系统 .NET Framework 4.x 编译器和安装在 Program Files 下的 Node.js。无需联网或安装包。

```powershell
python -I -S -B quality-v1/chat/run.py
python -I -S -B quality-v1/chat/run.py --strict
python -I -S -B quality-v1/chat/run.py --recovery --strict
python -I -S -B quality-v1/chat/run.py --integration --strict
```

普通模式退出 0 只代表完成诊断，须看每条 `ISSUE`。严格模式遇到反例或人物源函数与包不一致退出 1。两种模式遇到源码片段变化、断言异常或依赖不可用退出 2，不能算通过。`--fingerprint` 只读并计算所选片段的摘要。交接后先对照新代码与替身边界，再更新 `run.py` 中对应的 `PINS` 和测试。摘要仅用于限制可执行片段，整包、宿主及在用实例另行核实。

## 2026-12-27 00:10 后第三轮复核

**两项 P1 均通过隔离回归。** 三条严格命令都退出 0。受审片段摘要前缀为 `host 30c0ec61`、`recovery 81f6368b`、`routing 7682e63a`、`avatar 2f87af18`、`mock bc2429c7`。00:17 后的布局选择新增演示分支，测试使用普通原生桌面的 `Experience=false`。此前第三轮早期通过的 `recovery a7e2d630` 不用于认定新版。A 和 B 均为合成标识。

| 场景与复现顺序 | 结果与安全边界 |
|---|---|
| A 已展开，保留草稿和回看项 → B 身份校验后连续三次就绪失败 → 返回 A → 全区占用 → 腾出空间 | [开始停驻与提交](../../desktop/NativeInteraction.cs#L18) 保留同一张卡。三次失败后都没有绑定给 B。[挂载顺序](../../desktop/NativeDesktop.cs#L216) 静态确认在释放前停驻、显示成功且交互启动后才提交。回 A 后有空位才显示。另测 B 成功或程序关闭，旧卡均释放。 |
| A 已展开 → 同 A 连败三次 → 正常恢复 → 主动请求输入 | 卡片内容、回看索引、草稿版本保持，恢复时激活和聚焦计数均为首次打开的 1 次，主动请求后各变为 2 次。[Reveal](../../desktop/NativeChat.cs#L196) 的激活条件以替身核实。卡片停驻期间拒绝跨屏锚点。 |
| A 已展开，分别从可见和受阻停驻两种状态关停桌面菜单与 Dock → 重新启用 → 恢复可用空间 | [ToggleChrome](../../desktop/DesktopMenus.cs#L9) 现在调用 Park。两种情况均保留草稿和回看，不清撤销记录。无快照时保持隐藏，恢复后仍可主动请求聚焦。 |

测试执行受审的停驻、提交、布局、恢复与输入条件。挂载成功或失败由合成参数指定，切换开关的外围行为、窗口激活、输入法、屏幕坐标和 Shell 由替身提供。没有验证真实 Windows 焦点、键入结果、跨屏挂载或画面。成功改变目标后原稿随旧卡释放，设备位置或分辨率改变是否导致身份变化，需按 [Login.Target](../../desktop/Login.cs#L38) 另验。

### 接入与反馈证据

`--integration --strict` 仅只读对照项目文件，独立运行。它检查以下前两项。人物反应测试由 `--strict` 执行。

| 模块 | 本轮能证实的范围 |
|---|---|
| design-system-v2 | [构建脚本](../../desktop/build.ps1#L78) 编译桌面源码，[NativeChat](../../desktop/NativeChat.cs#L71) 已创建 ClearChat，并从 [ClearScene](../../desktop/DesktopGlass.cs#L25) 取得场景。五个命名空间体逐个比对。ClearTranscript、Glyph、ReadingField 一致，ClearChat 采用宿主指针，GlassSurface 允许宿主传入圆角半径。实际清晰度、高对比模式和画面刷新仍待实机确认。 |
| avatar perf-lab | [Stage.MatchingAtlas](../../desktop/Stage.cs#L46) 校验原包 `281deda7` 和桌面 `actor-baked.js` 的摘要与长度，后者与 perf-lab 的 baked 产物 `4f18371a` 逐字节相同。当前文件满足新原生会话的 baked 选择条件。两包的注意力函数、数学助手相同，均与本轮受审片段匹配。旧会话可复用旧快照，虚拟 URL 仍为 bundle.js。须对齐启动实例的 [actor pack 与 snapshot](../../desktop/Stage.cs#L90) 及实际服务的脚本摘要，才能判断在用版本。 |
| 人物点击与悬停 | [身体点击](../../desktop/NativeInvite.cs#L266) → [TapActor](../../desktop/NativeInteraction.cs#L257) → [桥接](../../desktop/bridge.js#L82) → [注意力逻辑](../../avatar/kurisu2d/attention.js#L27) 分段执行。合成有效点击仅发一次 actor-tap，胶囊只召唤。暂停、来源不符、非二维人物、说话、思考、切换中、遮挡、布局未完成、控件不可见共九种条件均不发。未连接真实 WebView。 |

模拟停留 129 ms 尚无反应，131 ms 已进入 near。点击后 160 ms 已出现眨眼和倾听参数，380 ms 笑意及下沉幅度增加。间隔 849 ms 的重复点击受抑制，851 ms 再次响应。图标移向人物后停留 600 ms 仍有效，暂停后须重新采样。这些数字来自逻辑时钟。真实可见延迟、帧率与表情自然度均未测量。

## 历史证据 · 23:20 后第二轮复核

以下两轮保留当时的复现证据与行号，源码后续已变更。问题状态以上述第三轮为准。

**新增两项草稿丢失反例。** 基线严格模式仍退出 0。单独加 `--recovery --strict` 退出 1，受审片段摘要前缀为 `host b05bff21` 和 `recovery 2627618d`。复核使用同一份 [卡片替身](Probe.cs.in)，另加入 [显示器与可用空间替身](Recovery.cs.in)。没有枚举或切换真实屏幕。这里的 A、B 只是合成标识。

**P1　切到 B 失败后回 A，原卡已销毁。** A 展开对话，保留一条合成草稿与较早回看项。假定 B 已通过身份检查，但就绪检查失败，再重试 A。[MountNative](../../desktop/NativeDesktop.cs#L203) 在第 211 行的就绪检查前就按目标身份释放原卡并更换标识。[CloseInteraction](../../desktop/NativeInteraction.cs#L116) 遇到不同目标直接 Dispose 并清空引用。B 尚未成功挂载，A 卡已经不可恢复。测试通过合成参数触发就绪失败，执行实际身份判定和释放分支，没有调用 Shell。另测同 A 连续失败再重试，草稿与回看均保留，换到 B 也不会自动显示 A 的草稿。

建议先将 A 卡停驻在本进程内，记录仅用于判断原目标的身份，等 B 成功挂载后再决定是否释放。失败回滚时只有原目标通过复核才允许恢复。不要将 A 卡直接显示在 B。[Login.Target](../../desktop/Login.cs#L38) 包括设备、屏幕坐标与尺寸，原屏改变分辨率或排列也会产生不同标识。后者是源码推断，未实机改分辨率。

**P1　收起桌面控件会清掉已停驻的草稿。** 先展开聊天，再让合成障碍覆盖可用区，卡片应临时停驻。此时切换托盘「桌面菜单与 Dock」为关闭。[ToggleChrome](../../desktop/DesktopMenus.cs#L9) 调用 [Conceal](../../desktop/NativeChat.cs#L409)，导致草稿及撤销记录消失。建议将隐藏菜单和 Dock 改用 Park，重新启用时复核当前屏幕和可用空间后再无激活恢复。明确关闭对话的 Esc 行为可保留。

**安全回退通过。** 在 100%、125%、150%、200% 缩放和负坐标工作区执行实际 Fresh、Free、Obstacles、ChatSpace、Gap、卡片布局与恢复分支。缺快照、快照满 1200 ms、无效窗口预留、全区受阻、环绕层失效时均停驻。恢复可信快照后，原草稿、索引和焦点调用次数保持不变。原卡位有障碍时移到安全空位。另测人物在暂停后不会自行恢复过期的悬停，收到同位置的新样本才重新响应。

**说明需区分入口与可用性。** [日常入口说明](../../integration/NATIVE-EXPERIENCE.md#L12) 提及空间不足时可用快捷键或托盘。原生路径均经过 [ShowNativeChat](../../desktop/NativeInteraction.cs#L136)。已启用控件且状态为 visible、无安全空位时，测试确认只提示并返回。仅 icons-pending 会短暂排队。建议明确提示先腾出空位，不应绕开空间检查。

## 历史证据 · 2026-12-26 第一轮隔离结果

已复核 22:51 更新的聊天绘制及随后接入的人物交互。样式和布局绘制不参与逻辑指纹。最新范围包括延迟请求、人物命中和来源分离，片段摘要前缀为 `host b05bff21`、`mock bc2429c7`、`avatar 2f87af18`。普通与严格模式均退出 0。之前复现的两项问题在这组片段中均已通过。磁盘包和源文件的 `makeAttention` 一致。正在运行的桌面实际加载了哪一版，须核对该次启动的资源日志。

| 场景 | 隔离结果与边界 |
|---|---|
| 展开、失焦、遮挡和返回 | 10 次通过，含保留卡片的重复卸层调用、最小化、位置变化。验证同一对象、草稿相等、回看索引不跳、没有再次调用 Activate 或 Focus。仅替身接收调用，未验证系统前台与实际窗口层级。 |
| 图标待就绪时主动请求 | [请求暂存](../../desktop/NativeInteraction.cs#L140) 与 [延迟处理](../../desktop/DesktopOrbit.cs#L62) 通过。模拟 350 ms 内获得安全空位，仅展开一次，不主动聚焦。延迟 1201 ms 后请求过期，已遮挡或有设置请求时不额外展开。1200 ms 为现有实现时限。实机还需核验用户立即输入时焦点所在，延迟路径明确传入 deliberate=false。 |
| 输入法、Esc、历史 | 输入法组字时不处理 Esc，连接说明内首次 Esc 返回对话，明确收起后清草稿和撤销记录。历史上限 32，等待中不重复入列。 |
| 离线 | 提取现有 MockBrain 同步完成的分支，使用四组公开合成输入，检查中日文本、问候、举手、离线解释。固定回答和 offline_rule 符合预期。不涉及传输、密钥、记忆或真实服务。 |
| 点击和悬停 | 身体与胶囊分开判定、拖动阈值、停留门限、目光方向、离开、暂停清除和防连点通过。图标直接到人物的旧问题在本次隔离复核中已修复。 |

### 给 01 的首轮复现与复核

**回归通过　备用快捷面板保留未发草稿。** 在有安全空位的桌面展开卡片，填一条临时测试草稿，右击托盘选「备用快捷面板」，再关闭面板返回。较早宿主片段 `747e14d5` 的 [OpenShelf](../../desktop/NativeInteraction.cs#L204) 直接调用 [Conceal](../../desktop/NativeChat.cs#L414)，丢失草稿。当前第 210 行改为 Park，隔离测试确认隐藏时保留展开标志，回到安全空位后草稿未变、回看索引未变、没有额外激活或聚焦。与普通 Chrome 切换分开登记。

**回归通过　Windows 图标快速移向人物。** 合成条件为未开环绕、人物空闲、对话收起、邀请控件可用、当前图标已命中。一个轮询间隔内从图标移到人物轮廓内并停住。[PollChrome](../../desktop/DesktopChrome.cs#L249) 先调用 PlaceChrome，通过 [BodyFeedback](../../desktop/NativeInvite.cs#L197) 发出人物进入，随后发旧图标离开。旧版两个来源共用 native-orbit，模拟 600 ms 后 `hover=false`。新版 [入口](../../desktop/NativeInteraction.cs#L124) 改用 ActorLook，[桥接](../../desktop/bridge.js#L82) 分开 actor、shell-item 和 native-orbit。相同轨迹 `icon > actor > leave` 现在保持 `hover=true`。23:10 受审代码另有 [localBody](../../desktop/DesktopChrome.cs#L383) 和 [RingActorBackdrop](../../desktop/DesktopOrbit.cs#L18) 两项判断，须在环绕已抬升、确认目标属于环绕且桌面可交互时单独核验，此用例没有覆盖该分支。

**隔离通过　原生点击与桥接分段验证。** 在合成身体窄条中心释放，[Click](../../desktop/NativeInvite.cs#L263) 触发一次 tap 与一次召唤。点击胶囊只召唤，在目标外释放不触发。另向实际桥接发送两次 actor-tap，人物只响应一次，暂停期间拒绝。检查了 [TapActor](../../desktop/NativeInteraction.cs#L231) 的源码映射。未触发真实 Windows 输入、窗口层级、WebView 消息传输或人物渲染。实机仍需确认胶囊旁的透明区能框选、图标优先、操作无意外焦点变化，人体有效区一次点击只展开一次。

## 实机交叉核对

- 以同一真实挂载为前提，用户自愿操作时用无私密内容的未发草稿，选中较早回看项，再切 Chrome 并最小化返回。分开记录 Win+D 和普通失焦。期望卡片保持展开、位置可用、草稿及索引相同，不自动激活，无多余窗口。单独点桌面空白应保留卡片，明确收起才清空。旧文档中预览 QuickPrompt 失焦清稿的描述不能用于新版 NativeChat。
- [原有屏外测试](../../desktop/NativeExperienceChecks.cs#L135) 直接传入全部空闲。真实桌面需另外核验图标、任务栏、前台、可用空间与 Z 序。若卡片停留 parked，先区分设置面板占位、空间不足和可见性探测失败。若日志为 open 但看不见，检查同实例是否仍在图标层之下。仅 Visible 不能证明实际露出。
- [DraftVersion](../../desktop/NativeChat.cs#L103) 随文本变动递增，[TraceControls](../../desktop/DesktopChrome.cs#L453) 首次观察到停驻时才取样。`sameDraft=True` 只支持取样后文本未再变化，不能证明停驻前已有内容或回看未跳转。建议隐藏前取样，在同一卡片内比较版本并只记录布尔结果。严禁记录原文、原文散列、文件名或光标轨迹。

## 执行边界

`run.py` 只将已复核片段插入 [Probe.cs.in](Probe.cs.in)。替身使用合成矩形、指针位置、按钮状态、窗口标识与事件，不引用 WinForms 或原生接口。编译和执行位于此目录临时子目录，结束自动清理。测试会把合成信号交给 [feedback.cjs](feedback.cjs) 的内存事件环境，运行实际桥接与磁盘包内的注意力逻辑。只检查逻辑响应，不评判真实动作是否自然。没有打开用户桌面、拍屏、代按按键、读取对话或启动产品。
