# 桌面「AI 模型」后端接入

进入桌面设置的「AI 模型」页，选择模型、填写 API 密钥、保存，在核实 API 额度后按需选择测试或启用。保存后仍为离线，测试不会自动开始日常联网。无需打开命令行。下文记录桌面和后台服务的接入方式。

## 接入点

桌面 [LocalService.cs](../desktop/LocalService.cs) 在正常原生模式启动 [integration/service.py](../integration/service.py) 时附加 `--private-ai`。独立测试、模拟和记忆审阅不会持有配置能力。服务调用 [create_private_app](private_ai.py)，沿用宿主生成的 64 位小写十六进制 `token`、本机端口、匿名管道和原来的握手。工厂内置 HTTP 会话校验。以下为接线示意。

~~~python
from conversation.private_ai import create_private_app

# 正常桌面分支
app, ai = create_private_app(token, send_memory=False, continuity=False, **kwargs)
service = app[server.SERVICE]
# commands 先识别已有的记忆与 stop 指令，未命中时交给私有接口
if command is None and ai is not None:
    result = await ai.handle(raw)
    del raw
    # result 为 None 时按 invalid_request 拒绝
~~~

`ai.handle` 在原事件循环内运行。输入为 UTF-8 JSON 字节行，最多 8192 字节，每行一条回复。子进程将超长行读到行尾后整行拒绝，避免尾部被当作第二条命令。EOF 和退出继续走 `runner.cleanup()`。调用 `service.set_activity("privacy")` 或 `"game"` 时清除授权、取消测试，回到 `"active"` 后仍需主动确认。无需新增后台进程。

启动时先验证离线 `/v1/status`，后经管道请求 `ai.resume` 和 `chat.list`。前者恢复已授权配置，后者恢复[桌面会话](CHAT_HISTORY.md)。启动前收到单独的取消请求不影响恢复。若上个子进程正在退出，当前子进程只等待本机账本锁，拿到锁后重新读取最终用量、模型选择与授权。等待无果则报告 `budget_busy`。收到真正的聊天请求后，本次启动的自动恢复窗口结束。不会自动发送测试或重放用户问题。

## 原生界面与消息

在 [LocalService.cs](../desktop/LocalService.cs) 沿用 `Exchange` 的信号量、匿名管道、超时销毁和 UTF-8 换行协议。将 `ai` 加入原生返回类型。所有配置调用都由程序自动附加 `session = ticket`，只在私有管道上传输。不要让页面、模型输出、普通 HTTP、导出、日志、剪贴板历史工具或命令行接触票据、原始请求行和密钥。密码框使用原生密码控件，禁止回填已有密钥，保存后清空输入控件并尽快清理发送缓冲。不要把令牌暴露给 WebView。启动时继续移除 `OPENAI_API_KEY` 和 `PYTHONPATH`，选择可信的绝对 Python 和脚本路径。

| 用户操作 | `op` | 除 `op`、`session` 外的字段 |
| --- | --- | --- |
| 打开设置、刷新或轮询测试 | `ai.status` | 无，不联网 |
| 启动时恢复 | `ai.resume` | 无。仅在新建子进程的离线握手后恢复上次选择与已有授权，不发测试请求 |
| 切换已保存模型 | `ai.select` | `profile_id`，来自最近一次状态的已保存列表 |
| 保存模型与预算 | `ai.save` | `model` 字符串、`max_output_tokens` 整数、`budget_usd` 十进制美元字符串。可选 `api_key`，省略表示保留，空串无效 |
| 删除本机密钥 | `ai.delete` | 无，停用并保留正常的模型偏好 |
| 测试一次 | `ai.test` | `approval` 原生端最近收到的一次性票据、`credits_confirmed:true`、`approved:true` |
| 启用并记住 | `ai.enable` | 同上，必须单独确认。MiniMax 另行授权普通话时附加 `speech:true` |
| 停止测试或测试中关闭设置 | `ai.cancel_test` | 无，只取消测试，保留已有启动及语音授权，当前继续离线 |
| 主动切回离线 | `ai.disable` | 无，取消当前配置的自动启用及语音授权，保留本机密钥和已用预算 |

“保存”按服务商、根地址和模型 ID 更新或新增配置，成功后切回离线。同一服务商和地址可保留密钥，优先保留精确匹配项的原值。保存或修改后重新确认才能启用。状态字段 `profiles` 列出最多 16 个配置的公开信息，`profile_id` 指向当前项，`auto_resume` 和 `speech_authorized` 分别记录模型及语音授权。老版本密钥首次读取时不推断已有授权。删除只移除选中项，不撤销平台密钥。应用不通过命令参数传密钥，也没有获取明文的接口。

网络、鉴权等错误可能使已授权模型在本次进程中离线。此时重新测试后关闭窗口，只发送 `ai.cancel_test`。它会等待测试任务停止并结算预算，已发出的请求仍可能计费。尚在进行的测试返回 `test=cancelled`。测试已结束时保留最终结果，重复取消不会产生请求。如果模型已重新启用，迟到的取消返回 `busy` 并保留当前模型。关闭启用确认后的窗口不会撤销已确认的授权。

建议在设置主界面提供始终可见的「AI 模型」入口。显示「本机离线」「已保存，尚未验证」「正在测试」「已通过本次测试，仍为离线」「本次已启用，尚未收到有效回复」「已收到有效回复」等状态。密钥按钮显示「保存 / 更换 / 删除」，不要显示密钥任何一部分。默认模型 `gpt-6-luna`，可切换 `gpt-5.6-luna`，默认输出 256 tokens，可选 96–512。本机估算预算默认 0.02 美元，已有设置保持原值，传入正十进制字符串，最多 6 位整数、9 位小数。

配置完成后显示[创建或管理 API 密钥](https://platform.openai.com/settings/organization/api-keys)和[检查 API 组织余额及有效期](https://platform.openai.com/settings/organization/billing/overview)。用户需自己核实当前组织的 API 额度，付费余额可能被使用。[ChatGPT 与 API 分别计费](https://help.openai.com/en/articles/9039756-managing-billing-for-chatgpt-and-the-api-platform)。测试与启用分别弹出一次本机确认，明确费用、所选模型、估算剩余预算、发送范围，两个确认标记都不能默认勾选。测试可能收费。测试按钮仅在离线时可用，发一条内置短文本，验证实际 Responses 结构，不传历史和记忆，不播放、不执行提案、不把回答送往界面。成功只代表此时的调用通过，无法证明剩余额度。

## 返回结构与状态

普通成功为 `{ok:true,ai:{...}}`，失败为 `{ok:false,error:code}`，已认证的操作失败可附新 `ai`。严禁将整个对象直接转给网页，尤其是 `approval`。原生端按需取以下字段。

- `version=1`，`provider=openai` 表示所选供应商，实际是否联网看 `enabled` 和 `mode`。初始 `mode=offline`，有可用凭据并经明确确认后是 `configured`，收到合规云回复后是 `verified`。另有 `activity`、`verified`、`credits_confirmed`、`has_key`、`reason` 和 `last_error`。
- `models`、`model`、`max_output_tokens`、`budget_usd` 为可选项和已保存的值。`budget` 沿用 `/v1/cost` 的费用字段，含 `spent_usd`、`reserved_usd`、`remaining_usd`、`unconfirmed_usd`、`example_usd`、`price`、`stopped`，另有 `test_hold_usd` 供确认前展示本次测试的本机预扣估计。真实费用以账单为准。改模型、保存、停用、删密钥和重启都不会清除本期支出。预算耗尽时不会自动启用。详见[本机预算与重启恢复](BUDGET_RECOVERY.md)。
- `approval` 为可空的一次性私有确认票据。有效期 120 秒，消费或配置、活动状态变化后失效，不得持久化。原生程序只有在用户单独确认后才使用它。测试立即回复 `test=running`，每 0.5–1 秒查询 `ai.status`，最终为 `passed`、`failed` 或 `cancelled`，初始为 `none`。错误看 `test_error`。不要自动重试或在测试后自动启用。
- `forbidden` 或 `invalid_request` 为票据或帧不合约。`key_unavailable` 缺少凭据，`invalid_key` 为本机格式不通过，`invalid_settings` 为设置越界。`storage_error` 表示本机安全存储不可用或发生变化，先核实 Windows 用户，重新打开或主动更换凭据。存储异常时保持离线。`approval_required`、`stale_approval` 需重新展示确认，不可静默重发。`paused`、`busy`、`budget` 分别代表暂停、尚在测试或已启用、预算不足。其余鉴权、额度、网络错误沿用[对话状态约定](DIALOGUE_HOST.md)。
- [Conversation.cs](../desktop/Conversation.cs) 需要在受信任的新宿主分支接纳已启用的 `provider=openai` 和 `source=openai,route=cloud`。在线期间仍允许本地固定动作 `source=mock,route=fixed` 和带离线原因的降级，鉴权等错误会主动断开。禁止放开模拟来源、动作白名单、字幕一致性或 HTTP 身份验证。变更配置时撤回旧字幕、停止待播语音、取消客户端未完成的轮次，重新读取状态。

## 安全边界

Windows 当前用户 DPAPI 加密整份配置记录，保存到本机 LocalAppData 下的 `Amadeus/AI/openai.v1.dpapi`。使用临时密文原子替换。只在进程内保留必要信息，不保证 Python、.NET 的不可变字符串被立即物理清零。DPAPI 和匿名管道不能抵御同一 Windows 用户身份下已控制宿主的程序。票据校验可防止无票据请求，不能证明真实用户点击，原生端必须保护确认入口。详见 [Microsoft DPAPI](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata)、[OpenAI 凭据建议](https://developers.openai.com/api/docs/guides/production-best-practices)、[当前价格](https://developers.openai.com/api/docs/pricing)。请求保留 `store:false`，这不构成零保留保证。

## 本机联测

[验收入口](verify_private_ai_host.py)从项目根目录运行 `python -B -X utf8 conversation/verify_private_ai_host.py`。复用真实 LocalService、Conversation、设置数据类型和 integration/service.py，临时替换凭据目录及上游响应，禁止外网。两项测试已覆盖启动握手、无票据拒绝、HTTP 无管理路由、加密保存、单次模拟测试、单独启用、本机问候零调用、模拟在线双语答复、关闭与删除。默认规格下测试请求的本机预扣估计为 0.0007615 美元。模拟联测没有真实消耗，预扣不能代替真实账单。

凭据组件使用 Windows 系统库和 Python 标准库，无新增第三方依赖。上游仍复用现有 aiohttp 和 Responses 适配器。未开始真实账户联测或检查用户个人配置。最终桌面安装、可见按钮及实际用户操作由桌面集成验证。
