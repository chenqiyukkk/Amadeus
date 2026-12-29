# 桌面对话接入与恢复

## 实际启动条件

[桌面进程](../desktop/LocalService.cs)在正式原生模式使用 [integration/service.py](../integration/service.py) 的 `--private-ai` 分支。旧启动方式固定创建 `DelayedMock`。新分支使用默认离线的 OpenAI 适配器，继续移除环境密钥。正常启动、重新连接和保存设置不会启用计费请求。模拟、审阅和开发控制台与此分支分开。

## 启用前与故障恢复

1. 在桌面设置打开「AI 模型」。使用自己的 [OpenAI API 密钥](https://platform.openai.com/settings/organization/api-keys)，只在原生密码框填写。程序用 Windows 当前用户 DPAPI 加密保存。不要粘贴到聊天、命令行、配置文件、网页或日志里。
2. 在实际使用的 API 组织[计费页面](https://platform.openai.com/settings/organization/billing/overview)核实可用赠额、有效期和付费余额规则。ChatGPT 会员状态无法证明该组织的 API 额度已到账。见[账户计费说明](https://help.openai.com/en/articles/9039756-managing-billing-for-chatgpt-and-the-api-platform)。
3. 默认 [GPT-6 Luna](https://developers.openai.com/api/docs/models/gpt-6-luna)，备选 [GPT-5.6 Luna](https://developers.openai.com/api/docs/models/gpt-5.6-luna)。保存后仍离线。单次测试和启用聊天均需单独确认。默认 256 输出 token，本机估算预算初值 0.02 美元。重启后继续按[本机预算周期](BUDGET_RECOVERY.md)累计。测试与日常对话共用预算。无自动换模型、自动重试或后台探测。[参考定价](https://developers.openai.com/api/docs/pricing)
4. 连接测试只发一条内置测试文本，不附带用户消息、历史、桌面数据或语音。测试成功后仍为离线。停用会取消在途调用，已发生的用量无法撤销。需要移除凭据可选择「删除密钥」。这只删除本机记录，不撤销平台密钥。

## 私有状态与对话协议

[设置接口](AI_SETTINGS.md)采用现有桌面匿名管道和会话票据。私有控制与 HTTP 自始分离。未使用真实密钥，账号赠额、有效性、实际连通性和模型权限均未验证。

- 只有已授权的自有子进程可返回相应提供商的回复。在线时固定短句仍走本机规则。正式会话拒绝 `simulated`。通过 `/v1/status` 验证初始离线握手，再用私有管道 `ai.resume` 恢复上次明确记住的授权。启动不发测试消息，断线不会自动重发问题。
- `GET /health` 保持原有四个字段。新增 `GET /v1/status` 使用同一 `X-Amadeus-Session` 鉴权。只读，不回传正文、摘要、令牌或上游错误原文。下例为当前桌面私有进程默认状态。

~~~json
{"version":1,"provider":"mock","mode":"offline","model":"gpt-6-luna","reason":"disabled","last_error":null,"credits_confirmed":false,"pending":0,"timeout_ms":20000,"activity":"active","memory":"off","history":{"mode":"off","ttl_seconds":0,"approved_memory":false}}
~~~

- `mode` 可为 `offline`、`configured`、`verified`、`paused`、`simulated`。已配置表示本机确认与凭据格式检查通过。已验证仅表示本次配置曾成功收到符合协议的回答，不能据此推断未来余额或连接。请同时呈现 `last_error` 和最近一轮状态。确认标记来自本次操作，无法查询余额。
- 进入等待时保留用户消息，显示“正在等待回复”并允许打断。`pending` 是本进程正在生成的总数，不标识具体会话。客户端以自己的请求编号管理等待，默认 20 秒，若 `expires_at_ms` 更早则按更短期限。只在 `final` 验证成功后补入本轮完整回答。HTTP 409 表示取消、过期或暂停，429 表示本机繁忙，502 表示上游响应不合约或传输失败，504 表示超时。仅在用户明确选择后重试。流式错误撤回预览，不播放残句。
- `POST /v1/turn` 与 `/v1/chat/stream` 的最终对象沿用[双语协议](HOST_VOICE.md)。新增 `route` 可为 `fixed`、`offline`、`cloud`、`clip`、`simulated`。真实回答用 `source=openai`，固定本地和离线规则为 `mock`，本轮离线原因见 `fallback`。固定问候/动作即使在线也为 `fixed` 和空原因，零 API。兼容 `/v1/chat` 仍只返回 `text/action/state`。
- 主字幕与语音用 `text=speech_zh=subtitles.zh`、`speech_ja=subtitles.ja`。仅在当前轮次仍有效、`playback_allowed=true` 且无提案时按 `speech_language` 选择普通话或日语。`emotion` 限 `neutral/curious/amused/embarrassed/concerned/serious`，`action` 限[原地动作](GESTURES.md)和 `none`。本机走动、换装和系统命令有独立入口。没有固定语音缓存的回复使用 `cache_id=null`，启用 A 时会按需合成，可能有冷启动等待。

## 状态与错误

| 原因 | 解释与恢复 |
| --- | --- |
| `offline_only`、`disabled`、`offline_rule` | 当前宿主只有离线规则、云端关闭或本轮使用离线模板。不要显示成联网成功。 |
| `credits_unconfirmed`、`key_unavailable` | 尚未确认本次额度，或服务进程缺少可用格式的密钥。先核实赠额，再检查凭据注入。 |
| `authentication`、`access_denied`、`model_or_endpoint` | 上游 401、403、404。分别核查认证与组织、访问权限、模型可用性及接口。 |
| `quota`、`spend_limit` | 上游明确返回余额、配额或费用上限错误。到对应组织或项目核实。 |
| `rate_limit`、`limit_unknown` | 明确限流或 429 但具体原因不明。不要把所有 429 都显示为没钱。 |
| `network`、`provider_unavailable` | 连接失败或上游 5xx。核查网络或服务状态，恢复后重新确认。 |
| `budget`、`input_limit`、`local_only` | 预算预留不足、超过 512 字、明确要求保密或请求中包含当前模型密钥。该轮不发送。 |
| `timeout`、`provider_error` | 等待超时或回答无法通过校验。检查本轮错误，禁止悄悄重试。 |

401、403、404、429、5xx 和网络连接失败停用后续云请求。普通请求可以收到 HTTP 200 的离线回复，按上述字段判断。预算、已用与未核实预留查 `GET /v1/cost`。分类参考 [OpenAI 错误码](https://developers.openai.com/api/docs/guides/error-codes)。

## 历史与隐私

正式桌面通过私有管道选定[加密会话或临时聊天](CHAT_HISTORY.md)。`/v1/turn` 带当前 `thread_id` 时，已授权模型可收到同一会话和模型配置最近 8 轮通过筛查的问答，最多 2400 字。不会把会话编号、密钥、桌面数据、语音或长期记忆附入普通聊天请求。启动、切换和回看只读本机记录。临时会话不写入聊天文件或长期记忆。

独立开发服务默认只发本轮文字。可选的 `continuity=True` 或 `--continuity` 使用模型生成的 48 字以内话题摘要，最多 32 个会话，10 分钟过期。它不加载桌面的加密历史。取消或过期的新请求不提交话题。

长期记忆另行选择，只有 `send_memory=True` 时可取原来已授权的最多两条短摘要。使用长期摘要时不继承或产生话题，避免绕过后续撤回。敏感信息识别并不完备，涉及私人内容时关闭云端。`store=false` 不能保证零留存。[数据控制](https://developers.openai.com/api/docs/guides/your-data)

## 验收

~~~powershell
python -B -X utf8 -m unittest discover -s conversation -p "test_*.py"
python -B -X utf8 conversation/smoke.py
python -B -X utf8 conversation/verify_dialogue_host.py
python -B -X utf8 conversation/verify_private_ai_host.py
python -B -X utf8 integration/test-private-ai.py
python -B -X utf8 -m unittest integration.test_service_host.ServiceHostTests.test_loopback_chat_with_external_network_denied integration.test_service_host.ServiceHostTests.test_http_is_private_even_health_and_unknown_paths
python -B -X utf8 conversation/gsv_cache.py --check
~~~

2026-12-26 通过 177 项对话测试、2 项私有 AI 进程联测、1 项原桌面对话回归、8 项宿主设置测试和 2 项原集成测试。三句用户反馈由实际 C# 客户端与私有子进程分别验证两种语言。新设置流程使用临时端口、临时 DPAPI 记录、假凭据和模拟上游，禁止外网、不开窗口、不播放声音。测试覆盖请求路由、指代、撤回、超时、断网和错误分类。未验证真实模型质量、账号赠额、实际网络与最终打包应用的设置界面。
