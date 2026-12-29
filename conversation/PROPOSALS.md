# 对话中的桌面操作提案

对话模块只能建议查看帮助，或预览声音、显示设置。每条提案都需要宿主向用户单独确认。提案模块不读取桌面、文件、设备状态或系统设置，不启动程序，也不调用宿主。它只在服务进程内保存短期候选项。

## 输入和宿主对应关系

模型输出中的 `intent` 和角色动作 `action` 各自独立。将 `intent_schema()` 放进严格输出模式的 `properties.intent`，并把 `intent` 列入外层 `required`。解码 JSON 时应拒绝重复键，然后调用 `parse_intent(value)`。它只接受表中四种组合，拒绝多余字段、大小写变体、错误类型和其他参数。

| 离线输入，去除首尾空白后精确匹配 | 模型意图 `intent` | 宿主确认后可构造的请求数据 |
| --- | --- | --- |
| 其他文字 | `{"kind":"none","page":"none"}` | 不生成提案 |
| 请显示桌面助手帮助 或 デスクトップのヘルプを表示して | `{"kind":"help","page":"none"}` | `{"action":"help"}` |
| 请预览声音设置 或 サウンド設定をプレビューして | `{"kind":"settings.preview","page":"sound"}` | `{"action":"settings.preview","page":"sound"}` |
| 请预览显示设置 或 ディスプレイ設定をプレビューして | `{"kind":"settings.preview","page":"display"}` | `{"action":"settings.preview","page":"display"}` |

固定映射取自本项目 [Protocol.cs](../system-actions/Protocol.cs) 的 `Request.Specs`。即便宿主允许更多页面，这里也只接受上表中的两页。用户输入、模型原文、会话编号、文件路径、窗口标题和其他参数都不会出现在映射结果里。不得将字幕或模型原始 JSON 当作宿主请求。

## 生命周期

1. 每个服务实例使用一个 `ProposalBook()`。同会话开始新一轮或用户打断时，调用 `discard(session_id)` 使旧提案失效。切换模式或退出服务时，调用 `clear()` 废弃全部会话的提案。只在当前轮次成功完成、准备返回时调用 `issue(session_id, intent)`。离线输入用 `mock_intent(text)`，无建议用 `empty_intent()`。
2. 无建议时 `issue` 返回 `None`。有建议时，从 `POST /v1/turn` 的响应或 `POST /v1/chat/stream` 的 `final` 事件读取 `proposal`。中途字幕片段不能触发提案。编号由服务内部生成，示例编号不可兑换。

   ```json
   {
     "id": "0123456789abcdef0123456789abcdef",
     "intent": {"kind": "settings.preview", "page": "sound"},
     "requires_confirmation": true,
     "ttl_seconds": 60
   }
   ```

3. 宿主依据本地固定文案展示具体页面，默认取消。确认前不访问宿主操作接口。取消时废弃提案，确认后，由本地 Python 服务进程内的受信任代码调用 `service.proposals.consume(session_id, proposal_id)` 原子取回原始意图并立即使编号失效。**不提供 HTTP 兑换接口**，仅通过 HTTP 接入的客户端只能展示建议。对照展示内容检查一致性，如有差异立即放弃。过期、重放、跨会话、未知编号和旧进程的编号均抛出 `ValueError`。
4. `host_request(intent)` 只生成表中的数据，调用者应仅传入已取回并核对的意图。编号用于关联一次建议，不能证明用户身份或用户已确认。所有用户确认、能力检查、预览、执行和后续确认都由可信宿主独立控制。取回失败、网络中断或宿主拒绝时应停止，需要时重新申请并确认。

从签发起按单调时钟计时，到第 60 秒即失效。每个会话最多一条，服务最多保存 128 条。签发时清理过期记录，超出容量会抛出 `ValueError`。进程退出后全部失效。不要记录提案编号，也不要把它送入长期记忆或模型上下文。

## 独立验证

项目根目录运行 `python -B -m unittest -v conversation.test_proposals`。只需 Python 3.11+ 标准库，遵循 Python 自带的 PSF 许可，无额外依赖。测试用模拟时钟和固定编号，不连接服务、模型或宿主。

本机 11 项测试通过，覆盖字段和组合校验、离线匹配、宿主数据结构、篡改、过期边界、取消、换轮、切换模式、跨会话、重放、容量及多线程重复取回。该测试未验证宿主界面和实际系统操作。
