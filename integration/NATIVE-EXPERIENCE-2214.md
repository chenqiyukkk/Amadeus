> 22:14 旧实例的历史记录。当前入口与界面请看[产品验收](NATIVE-EXPERIENCE.md)。

# Amadeus 桌面交互验收 · 2026-12-26

**22:14 已进入新版原生桌面。** 日常进程 33756 在真实 Explorer 下挂载了新版二维壁纸，22:14:06 记录顶栏、Dock 和折叠输入条同时可见。22:15:23 应用在前台时，独立检查确认宿主的可见普通窗和工具窗均为 0。保留用户正在使用的实例，未重启或另开验收宿主。[本次启动与窗口树](test-output/native-live-2214.txt) · [交叉核验](test-output/desktop-launch-state.txt) · [本机滚动日志](../desktop/.cache/native-desktop.txt)

**尚不能确认启动时是否抢焦点。** 22:14:02 的 foregroundUnchanged=False 表示启动前后前台句柄不同。现有记录不能说明是哪一个程序切换了前台。桌面控件显示记录来自实际运行的宿主，未截取用户屏幕。没有人为触发 Win+D、操作鼠标或关闭应用。

## 日常入口

1. 显示 Windows 桌面。能确认桌面前台、工作区和图标边界时，顶部出现菜单和状态区，底部 Dock 在原任务栏上方。右下方的输入条会寻找避开图标和人物的位置。点输入条、顶栏「对话」或 Dock 气泡展开。点空白处收起，按 Esc 从连接说明返回对话，再按一次收起。未发草稿会被清除。
2. 「你好」「请举手」「请点头」「こんにちは」走本机规则。发送后原位显示思考和取消。点 ‹ › 翻阅本次最近 32 条，清空回看不会删除 SQLite。点「离线规则」看实际服务状态。重连本机只恢复自有服务，不会重发旧消息。当前桌面没有付费联网入口，无法靠输入密钥或点击重连开启 GPT。
3. 顶栏「声音」可选普通话或日语的红莉栖（A）。每次启动默认静音。托盘「本机朗读」可核对本次上次提交到设备的声音和采样率。Windows 测试音在单独的调试子菜单。A 出错时保留字幕。录音按钮是另一个功能，需按次授权。
4. 顶栏「图标」→「选择桌面快捷方式…」。初始没有环绕项。可直接勾选能核验的系统项。要列出个人快捷方式，先点允许读取名称的按钮，再勾选。通过校验后才出现在人物两侧。点击仍需在 Windows 确认目标，取消不打开。「清空本次选择」仅撤销本程序的入口，不删除文件。选屏、撤层和退出会撤销这些临时授权。原图标仍在原处，可能看到同一目标的两个入口。
5. 「显示」调整全身比例及左中右位置。Dock 提供屏幕和暂停键，手动暂停时保留恢复键。「Amadeus」菜单有本地记忆、暂停、收起和退出。收起后可从托盘「桌面菜单与 Dock」恢复。无法核实安全区域时，仍可在桌面显示后按 Alt+Shift+A 或点托盘输入。独立的「备用快捷面板」保留作备用。

## 图像证据

下面三张 3200×2000 图来自同一屏外会话。底图为本机 WebView2 实际输出，叠加同次运行的原生控件绘图，系统图标使用 Windows 提供的图像。这里没有采集用户文件名、真实任务栏或整个 Windows 桌面。第一张为初始无授权状态，第二张演示授权系统项的布局，第三张展示对话与字幕。

[折叠对话与 Dock](test-output/experience-2153/desktop-folded.png) · [系统图标双弧](test-output/experience-2153/desktop-stock.png) · [对话和双语字幕](test-output/experience-2153/desktop-chat.png)

[![屏外控件合成，系统项布局示例](test-output/experience-2153/desktop-stock.png)](test-output/experience-2153/desktop-stock.png)

[![屏外控件合成，回复状态](test-output/experience-2153/desktop-chat.png)](test-output/experience-2153/desktop-chat.png)

## 同实例凭据

| 实例 | 实际看到的结果 | 验证边界 |
| --- | --- | --- |
| [21:28:20，进程 40148](test-output/native-before-bars-mounted.txt) | 根目录启动器加 --verify-native，真实 Explorer 内屏 3200×2000，192 DPI。Progman 子层从上到下为 DefView、Amadeus、WorkerW。宿主普通顶层窗为 0，图标列表 9/9 个层级命中。真实本机请求、等待、回复、回看、暂停、同屏重建和退出清理通过。 | 本轮新增顶栏之前。[挂载中的字幕图](test-output/native-before-bars-subtitles.png)只捕获壁纸 WebView2，输入窗在屏外。前台有应用遮挡，未做实鼠穿透测试。 |
| [21:33:23，进程 44628](test-output/native-start-2133.txt) | 正常模式 verify=False，构建 21:28:09，EXE SHA-256 为 6742C0E5…74B498E4。托盘和热键注册成功。21:35 的[前台窗口只读检查](test-output/shell-live.txt)确认背景层、0 个普通窗口、一个 876×608 的局部工具窗，45 个采样点中 39 个落在原生图标列表，6 个落在本程序。21:40 和 21:50 [自动重挂](test-output/native-live-recovered.txt)均成功，本机服务 PID 23176 未变。 | 22:13:31 同会话复核仍占用，随后由新版取代。旧程序启动时未记录资源摘要，不能反推实际解码的资源或播放的声音。 |
| [21:53:14，进程 24492](test-output/experience-2153/native-experience.txt) | 根目录 --verify-experience，构建 21:53:13，EXE SHA-256 为 6246AA46ACEA8C0AC1C2F77ED6C066E4FB83B8CA8AE8437F7641D6F1E773A208。实际送入 WebView2 的人物包为 06E4E048B634B9B62F570E4A9BF00AC4F261CE31A6FE69E27BA739BEB6BCA3B9，14,251,671 字节。原生 DesktopBar、NativeChat、桌面视线、暂停、双语回复、模拟异常、记忆和两路 A 的 PCM 在同一进程验证。 | 使用应用自己的屏外父窗，未挂 Explorer。桌面图标避让用合成保留区，点击为控件内部测试，语音无设备。备用面板的 Mac+Orbit 摘要与主界面分开。下次启动重新编译，EXE 文件摘要与时间可变化。 |
| [22:14:00，进程 33756](test-output/native-live-2214.txt) | 日常模式 verify=False，22:13:59 构建，SHA-256 为 B603CB9E1BEEA2EC9EFD16B9233BC74AAF9D08DDAB646008B6D46A20E2BF5B82。待更新标记已清除。背景层 593330、子 WebView 和控件同属 Amadeus。Explorer 进程 15332 管理父窗及图标。桥接、布局、人物包摘要与 21:53 隔离验收逐项一致。已连接认证本地 mock，启动静音。 | 22:14:39 至 22:14:48 依次记录靠左 72%、靠左 80%、居中 80%。不能从日志区分设置来自托盘还是顶栏。本轮没有重新运行 --verify-native，旧版退出恢复结果单列。 |

## 功能逐项核对

| 功能 | 正式入口覆盖 | 证据或限制 |
| --- | --- | --- |
| Explorer 背景层、暂停、同屏恢复、退出 | 新版真实挂载与遮挡时隐藏已确认 | 3200×2000，192 DPI，应用在前台时 WebView 隐藏。当前实例的暂停帧数、恢复和退出清理未测。[早版真实恢复记录](NATIVE-DESKTOP.md) |
| 顶栏、Dock、折叠输入与设置 | 新版真实运行中三个控件均报告可见 | 顶栏和 Dock 呼出、原位展开、Esc 收回、设置菜单填充经隔离验证。设置包含声音、选屏、布局、记忆。未实测菜单点击、快捷键、切屏。 |
| 人物大小、字幕位置 | 真机布局变化已确认，字幕为隔离实测 | 扣除任务栏、顶栏、Dock。居中 72% 和 80% 分别占实屏高 60.31% 和 67.01%。隔离验收中标准尺寸脚底 1474.63，字幕上边 1531.36。[108 组布局](test-output/experience-2153/native-layout.txt)含空人物画布的 4K 与缩放测试。无 4K 真屏、GPU 或游戏帧率结论。 |
| 悬停人物和原生桌面文件 | 真实图标列表可用，避让条件间接验证 | 实例显示控件须先通过 [Explorer 图标区域读取与遮挡检查](../desktop/DesktopVisibility.cs)及[可放置区域判定](../desktop/DesktopChrome.cs)。22:14:13 的[独立复核](test-output/desktop-visibility.txt)在 stage-foreground 停止，未进入两次边界比对和角色命中。22:15:23 的 0/45 是应用在前台时的采样，不能据此判断图标穿透。受控悬停和移开视线复位仅隔离验证。真实鼠标悬停、气泡、右键与拖选未操控。 |
| 系统项和个人快捷方式环 | 已接入，部分验证 | 105 组布局及分页检查，系统项只读核验通过此电脑和回收站，控制面板跳过。只走确认前的检查及取消。未读取个人快捷方式、未启动任何目标。环是可撤销入口，未隐去原图标。 |
| 局部科技风指针 | 已接入，待实鼠确认 | 仅用于本程序桌面小控件。真实文件上保留系统指针，未修改全局主题。 |
| 表情、挥手、举手、收纳与放回 | 已接入，部分验证 | 加载新二维包，问候时的挥手画面、举手回复字段、两条演示动作均进入 reach 已验证。未逐一评价表情自然度。没有移动文件。 |
| 等待、打断、回看与连接失败 | 已接入，隔离实测 | [等待](test-output/experience-2153/native-waiting.png)、[回看](test-output/experience-2153/native-history.png)、[状态](test-output/experience-2153/native-status.png)、[服务停止](test-output/experience-2153/native-stopped.png)、[模拟在线](test-output/experience-2153/native-simulated.png)、[失败](test-output/experience-2153/native-failure.png)。不自动重发，取消后迟到回复不会覆盖回看。 |
| A 声音与手动录音 | 已接入，部分验证 | [A 音源](../conversation/GSV_DESKTOP.md)的 GPT-SoVITS V5 Turbo，greeting.ja-JP.wav 与 greeting.zh-CN.wav 在 GsvPipe.Next 后的 48 kHz PCM 逐样本匹配对应试听增益文件。未开启实际设备、未听评动态合成或实测麦克风。 |
| 本机记忆 | 已接入，合成数据实测 | 默认关。隔离 SQLite 写入、重启后检查、关闭通过。[服务和录音接口 24 项](test-output/experience-2153/native-regression.txt)涵盖更正、撤回、删除和取消。未用真实个人库或真实授权弹窗。 |
| GPT 复杂问答 | 后端已有选项，日常入口未启用 | 仅认证自有服务的 GET /v1/status 和 POST /v1/turn。模拟在线仅验收进程，正式模式只接受 mock。未联网验证，未付费。[对话服务说明](../conversation/DIALOGUE_HOST.md) |
| 替换 Explorer、隐藏原图标或任务栏、全局鼠标样式 | 未实施 | 保留 Windows 原有行为，不把两处同目标入口当作桌面重排完成。 |

## 复核

- 在项目根目录运行 Start-Amadeus.cmd --verify-experience。独立临时构建和测试数据不会覆盖运行中的程序。输出会更新同名日志和截图。
- 仅当没有其他壁纸占用、单独内屏、桌面未处于前台时，用 Start-Amadeus.cmd --verify-native 做短暂真实挂载。无真实按键、点击、录音或扬声器输出。命令结束时释放本次层和子进程。
- 正常启动后日志应出现 mode=native verify=False、host=desktop-local、served avatar/kurisu2d/bundle.js、authenticated loopback provider=mock、desktop theme=local-bars。桌面首次实际显示时会另记 desktop controls=True，包含顶栏、Dock 和折叠输入条是否可见。日志不记录消息、文件名或令牌。
- 仍需用户控制键鼠完成 Win+D 露出和恢复、空白拖选、原生右键、输入法、菜单失焦、Alt+Tab、选屏与外屏游戏测试。无法确认图标边界或其他窗口正在前台时，桌面控件会暂时隐藏。

[宿主和依赖](../desktop/README.md) · [许可](../desktop/DEPENDENCIES.md) · [原生桌面调研](../research/desktop.md) · [图标模块](../desktop-orbit/README.md)
