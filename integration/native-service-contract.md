> 接线前的历史分析。当前桌面入口已改用 NativeChat 和 GET /v1/status，详见[功能清单](NATIVE-EXPERIENCE.md)。

# 原生壁纸的对话状态、恢复和历史

本文记录 2026-12-26 对现有源码的静态核对，供桌面与对话模块并行接入。下文的界面文案、恢复策略和测试矩阵是建议。未启动程序、读取个人记录或凭据、请求实际服务，也没有验证云端连接。

## 已有接口

原生壁纸经 [NativeDesktop.cs](../desktop/NativeDesktop.cs) 的 `MountNative` 启动 [LocalControls.cs](../desktop/LocalControls.cs) 的 `StartLocal`。托盘或快捷键打开 [QuickPrompt](../desktop/WallpaperMode.cs)，输入经 `SubmitPrompt` 分流后才进入 [Controller.Submit](../desktop/Controller.cs)。渲染层保持被动。状态和历史使用原生界面，避免向页面传递票据、历史或服务地址。

| 接口 | 当前含义与限制 |
| --- | --- |
| [LocalService.Ready](../desktop/LocalService.cs) | 通过私有管道接收启动结果，核对内存库状态、端口及会话票据。`Running` 只表示进程未退出。已有端口被占用时改用系统分配的端口，不接管别的服务。 |
| [integration/service.py](service.py) | 默认构造 `DelayedMock`，宿主会移除云端密钥环境变量。只绑定 IPv4 回环，所有 HTTP 路径包括状态查询均核对单个 `X-Amadeus-Session`。来自页面的地址、令牌和请求均不可用。 |
| [GET /health](../conversation/server.py) | 路径位于站点根。返回 `status`、`provider`、`memory` 和 `clips`。健康仅说明该服务响应了查询，不会探测上游。 |
| [GET /v1/cost](../conversation/server.py) | 读取本机运行模式及原因。纯模拟服务为 `provider=mock`、`reason=offline_only`、`spent_usd="0"`。这两个 GET 都可以复用已认证的原生客户端。 |
| [POST /v1/turn](../desktop/Conversation.cs) | 私有客户端提交 `text`、`session_id`、`speech_language`、`request_id`、`expires_at_ms`。完整回复含 `turn_id`、`source`、`fallback`、双语字幕、动作、情绪、朗读许可和可空提案。当前 `ReadLocalTurn` 只接受 `source=mock`。旧 `/v1/chat` 仅返回三个表现字段，无法据此判断来源。 |
| [POST /v1/cancel](../conversation/server.py) | 取消进行中轮次。对已发提案使用已知 `turn_id`。客户端在取消尚无轮次标识的请求前更换会话，避免迟到的取消影响下一轮。 |
| 管道 `status`、`review` | `status` 排在记忆写入之后，只反映记忆库工作状态。未开启时返回 `memory_off`。`review` 可查本机事件。两者均不能用于推断云连接。 |

## 最小接入建议

1. 在 [NativeMenu](../desktop/NativeDesktop.cs) 的 `note` 后增加对话状态、恢复连接和对话历史，单独控制可用性。现有菜单打开回调会统一更新 `note` 之前的项目。临时输入框可显示同一条简短状态，原生模式下隐藏的 `Caption.Text` 无法承担此职责。
2. 分开记录本机服务状态、云配置状态、最近一轮回复来源、记忆状态。启动、用户点刷新或重连后短时查询健康和模式。使用已有票据、禁代理、禁跳转、有限超时和原有响应大小限制。迟到结果必须匹配仍在使用的服务对象和会话代次。不要在每次桌面保活轮询中联网。
3. 当前正常文案可用「本机模拟可用 · 云端未启用」。断连时显示「本机服务已退出 · 可重连」，并提供重试。将 `dependency`、`port_busy`、`memory_unavailable`、`startup` 分别译为依赖缺失、无法绑定端口、记忆库打不开、启动失败。未知或过期结果显示待检查。不要把异常正文、用户原话或路径带到气泡和日志。
4. [云适配器](../conversation/brain.py) 的 `provider=openai` 仅表示本地配置可用。将 `disabled`、`credits_unconfirmed`、`key_unavailable`、`budget`、`network`、`provider_unavailable` 分别显示为云端关闭、费用未确认、配置不可用、预算不足、网络异常、上游不可用。`local_only` 和 `input_limit` 是本轮限制。固定短语可走 `source=mock` 且 `fallback=null`，保留最近一轮真实来源。只有完成并校验的真实上游回复才可标明该轮来自云端。模拟结果始终标明「在线模拟 · 未访问云端」。
5. 恢复优先复用 `Reconnect(null)` 中的服务重建逻辑，保持原先的记忆选择，换票据和会话。服务恢复不触碰桌面挂载、不解除手动暂停、不自动发送上一条问题。`switching` 会使 `OnTick` 提前返回，长时间重试宜独立控制并发，保持显示器、暂停及退出检查。`LocalService.Dispose` 含进程等待，避免在界面线程反复阻塞。主动打断、暂停、过期请求均不应生成演示答复。
6. 对话故障使用固定提示。[State.Simulate](../desktop/Conversation.cs) 默认会回显输入，故障时直接调用可能将私人问题显示在壁纸上。服务有效而记忆写入失败时保留有效答案，单独提示记录不可用。提案沿用只展示审核提示的处理，严禁把生成内容作为操作命令再次解析。

## 历史与隐私

- 本次会话如需回看，使用单独、有上限、退出可清空的内存列表，标明仅本次。避开 [ActionPanel.cs](../desktop/ActionPanel.cs) 已有的 `history` 操作审计。跳过草稿、未完成轮次、打断、过期、系统操作、本地只读查询及明确拒绝记录的内容和相关回显。已有服务没有面向宿主的逐轮保存许可字段，无法确定可记录时只展示状态或使用已经筛选的本机记录。
- [Submit](../desktop/Controller.cs) 在 [BeginVoice](../desktop/JapaneseTimeline.cs) 成功时直接返回。经服务校验且异步等待后再次核对 `generation` 和服务身份，再在播放之前提交一条完整轮次。禁用朗读、分段字幕、语音失败和切换声音都不得造成重复。
- 已同意本地保存时，可由明确的用户操作调用 `LocalService.Review("events", "", 0)`。每页 50 条事件，`more` 指示下一页。`history` 查询记忆修订。`events` 包含该本机档案的多个会话，返回 `kind/id/text/label`，没有可靠的逐轮来源或配对标识，不能凭相邻行推断回合或云端状态。当前服务会先导出再筛选，避免后台轮询或一次拉取全部页。
- [Browse](../desktop/LocalControls.cs) 已支持停用记录后通过 `--review-only` 审阅已存在档案，不创建新库、不监听聊天端口。[MemoryWindow](../desktop/MemoryReview.cs) 还提供删除等编辑能力。单纯历史入口应显式只读，保持编辑入口独立。当前本机记忆由用户主动选择，勿为显示历史擅自开启落盘、召回或上传。

## 无付费验收建议

| 场景 | 复用位置与预期 |
| --- | --- |
| 纯内存模拟 | 仿照 [ContractChecks.cs](../desktop/ContractChecks.cs) 注入 `HttpMessageHandler`。分别构造本机模拟、模拟云成功、降级、超时、无效 JSON、403、409、429、502、504。校验方法、固定回环路径、单次请求和无重试。仅在测试客户端接受合成的云来源，不放宽生产校验。 |
| 仅回环的适配器联调 | [test_cloud.py](../conversation/test_cloud.py) 使用回环假上游，[test_service_host.py](test_service_host.py) 已有外网阻断、票据验证、临时档案、端口冲突、取消和分页用例。使用隔离测试数据，禁止继承真实凭据、访问公网和读取日常档案。不要改动现有 `/health` 的精确响应结构。 |
| 恢复 | 子进程退出、认证失效和重启后，检查原因、恢复按钮、会话更换、旧响应丢弃、手动暂停保持。无问题重放、无新挂载、无其他进程被终止。 |
| 历史与隐私 | 用合成对话验证一次完成一条，分段语音不重复，取消与隐私拒绝不留正文。禁用持久记忆不创建数据库。开启测试档案后，26 个完整回合应有 52 个事件，分页 50 加 2。 |
| 原生路径 | 通过托盘回调、临时输入框和实际 `SubmitPrompt` 处理合成消息。[Program.cs](../desktop/Program.cs) 新增的 `--verify --experience --desktop` 同时设置 `Verify` 与 `NativeTest`。单独走 `--desktop --verify-native` 时 `Verify` 为假，可能进入真实音频和桌面挂载流程。优先选隔离路径，检查对话测试不启动设备、不挂载 Explorer。只记录状态枚举、计数和成败，不保存历史截图或正文。 |

现有 [NativeChecks.cs](../desktop/NativeChecks.cs) 中的输入框失焦和 Esc 检查不能证明一次完整对话、恢复或历史查看已经通过。若对话模块后续交付新的状态契约，接入前应再次核对来源枚举、降级原因和未授权默认值。
