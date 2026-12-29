# Amadeus 本地记忆 · v0.2

**默认仅本机。** 本模块负责保存、检查、查找和修订。它不会连接模型、启动服务、外发资料或导入真实聊天。确认内容与同意云端使用是两个独立操作。旧版记录、首次提取、更正和撤销更正产生的版本均默认仅本机。

## 打开检查窗口

在项目根目录运行。第一个命令使用合成数据，关闭窗口即清空。第二个命令只在本人明确要检查已启用的本机记忆库时使用。两者均不会改变桌面端的记忆开关。

~~~powershell
python -B -X utf8 memory/review.py
python -B -X utf8 memory/review.py --db desktop/.local/profile.sqlite3
~~~

指定路径时只接受已存在、本地、带 Amadeus 标识的 SQLite 文件。首次用新版打开旧库会在单个事务中补充来源、确认、授权、撤回字段。旧记录沿用原编号、原话和历史，来源标记为 `legacy`，确认及分享字段留空。不会扫描磁盘寻找其他资料。

1. 搜索“桂花”，选择饮品偏好。右侧显示正文、有效期、来源、原话时间、证据数和分享范围。勾选“含历史版本”可查被更正和撤回的条目。
2. 点“确认内容”只确认这条内容表达准确。需要允许相关对话引用时，再点“允许云端”并确认。该操作只改变本机权限。可随时点“撤销授权”，已经发出的内容无法追回。
3. “更正”保存新版本。“撤销更正”用上一版原文再生成一版，保留历史，两者都需重新授权。“撤回条目”停止使用，历史可见。“永久删除”删除这个生效日的同主题同类修订链及关联来源。
4. 比较早读规则和明天的例外，查看过期的学习记录以及“模型推测”。推测不能确认、授权或参与召回。若推测属实，需要用户另作明确陈述。

[检查窗口](review.py) 是独立入口。当前桌面端的“查看和删除本机记录”仍按原协议使用本地导出，不会自动出现新版按钮。若宿主需要同一窗口，建议只新增打开检查窗口的本机菜单项，或在原有可信工作线程上调用下列审核方法。不要向模型或网络暴露这些写入方法。

## 本地对话与时间

~~~python
from memory.amadeus_memory import MemoryStore

with MemoryStore(":memory:") as store:
    source = store.add_event("sample", "user", "我喜欢桂花乌龙茶")
    if source is not None:
        store.add_event("sample", "assistant", "好的。")
    match, = store.retrieve("你还记得我喜欢什么茶吗？", limit=5)
    assert match["text"] == "我喜欢桂花乌龙茶"
    assert match["evidence_ids"] == [source]
    assert store.retrieve_for_cloud("乌龙茶") == []
~~~

- `MemoryStore(db_path)` 接受本地专用文件路径或 `":memory:"`。显式传入新文件会创建它，父目录应先存在。每位使用者独立一库，各会话共享。每个线程独立打开、调用和关闭实例，使用 `with` 或 `close()`。
- `add_event(session_id, role, text, occurred_at=None, *, extract=True) -> int | None` 接受 `user` 和 `assistant`，原话限 1 至 16,384 字符。返回事件编号，未必已提取。命中拒绝记录或敏感筛查时不写入并返回 `None`，调用层也应跳过可能复述内容的回复。请使用随机会话标识，库中只存其 SHA-256 摘要。
- 原文、会话、角色和发生时刻相同的重试会复用事件。省略时间会取现在。相同事实版本合并来源。不同日重复的稳定陈述也可合并。证据数量不会增加信任等级。
- `retrieve(query, limit=5, *, on_date=None, as_of=None) -> list[dict]` 保留 v0.1 本地接口。查询上限 256 字，数量范围 0 至 100。结果可序列化为 JSON，包含 `id`、`kind`、`topic`、`text`、`valid_from`、`valid_until`、`recorded_at`、`supersedes_id`、`evidence_ids`。无标签的自动主题可能为 `None`。此接口会返回仅本地资料，禁止用作云端回退。
- 本地按词项覆盖、原文短语、生效日期和编号排序。空白、无匹配及敏感查询返回空列表。参数错误可能抛出 `ValueError` 或 `TypeError`，数据库异常为 `sqlite3.Error`，调用层应继续无记忆对话，避免记录用户文本。

~~~python
from memory.amadeus_memory import MemoryStore

with MemoryStore(":memory:") as store:
    store.add_event("demo", "user", "周一学习3h", "2026-12-21T20:00:00+08:00")
    before = store.retrieve("学习", on_date="2026-12-21")[0]
    store.add_event("demo", "user", "更正周一学习3h为4h", "2026-12-23T12:00:00+08:00")
    now = store.retrieve("2026-12-21 学了多久")[0]
    earlier = store.retrieve("学习", on_date="2026-12-21", as_of=before["recorded_at"])[0]
    assert "4 小时" in now["text"] and "3 小时" in earlier["text"]
    assert now["supersedes_id"] == before["id"]
~~~

`occurred_at` 是发言时刻，接受 ISO 8601 或 `datetime`。有时区按输入日历日处理，无时区按本机时间。`valid_from` 含当天，`valid_until` 不含当天，空值表示无预设结束日。`recorded_at`、`superseded_at` 和证据的 `linked_at` 按实际写入时刻记为 UTC。

`on_date` 优先于查询日期。相对日期按发言日或查询当天解析，裸星期取最近一次相应星期，包含当天。`as_of` 控制“当时已知的版本”，不改变事实日期。**v0.2 收紧了默认时效**。无日期时仅查今天有效的内容，包括学习记录。查以前的学习时长请明确日期或传 `on_date`，过期条目仍可在检查窗口找到。

### 能记录什么

| 合成发言 | 处理 |
| --- | --- |
| 我是大学生、我喜欢乌龙茶 | 单条用户陈述，提取为事实或偏好。不会推测不同偏好之间的关系。 |
| 事实[专业]：计算机、偏好[饮品]：乌龙茶 | 用明确主题组织长期设置。同类型同主题优先用最新生效的一版。 |
| 任务[图书馆]：今天还书、我计划明天去公园写生 | 指定日的任务或计划只在当天生效。未指定日的带标签任务持续到撤回或被替代。没有提醒、调度或执行功能。 |
| 周一学习3h、周一学习3小时 | 同一天同主题的总时长只算一次。未明确更正的冲突留作事件，停止原版授权。 |
| 规则[早读]：每天读两页、例外[早读]：明天休息 | 同主题例外在指定日期覆盖常规规则，到期自动恢复。覆盖判断先于权限、关键词和排序。 |
| 每天晚上八点提醒我学日语、明天别提醒我学习日语 | 支持部分自然短句，单日例外转为具体日期。其他情形优先使用明确主题。 |

自动提取仅处理短句模板，一条事件最多关联一个版本。多意图、指代、省略主题、复杂日期、中文数字和跨句更正可能误判。需要严格控制时用 `extract=False` 和下列结构化接口。

## 检查、纠错和权限

~~~python
from memory.amadeus_memory import MemoryStore

with MemoryStore(":memory:") as store:
    event = store.add_event("demo", "user", "早读先看两页", "2026-12-21", extract=False)
    rule = store.remember(event, "rule", "早读", "每天读两页", valid_from="2026-12-21")
    edit = store.add_event("demo", "user", "前面说错了，是三页", "2026-12-23", extract=False)
    revised = store.correct(rule, edit, "每天读三页")
    skip = store.add_event("demo", "user", "周四暂停早读", "2026-12-23", extract=False)
    store.remember(skip, "exception", "早读", "暂停早读",
                   valid_from="2026-12-24", valid_until="2026-12-25")
    assert store.retrieve("早读", on_date="2026-12-24")[0]["kind"] == "exception"
    assert store.retrieve("早读", on_date="2026-12-25")[0]["id"] == revised
~~~

| 本地接口 | 返回与约束 |
| --- | --- |
| `list_memories(query="", *, include_history=False, on_date=None, limit=100, offset=0)` | 返回按编号倒序的检查页。按正文或标签子串过滤，最多 500 条。包括待生效、过期和被覆盖条目，默认隐藏已更正和撤回的旧版。 |
| `inspect_memory(memory_id)` | 返回详情及 `sources`，每个来源包含事件编号、角色、原话、发生时间、写入时间、关联时间。仅用于本人核查。 |
| `remember(event_id, kind, topic, text, *, valid_from=None, valid_until=None)` | 绑定未使用的用户事件，返回记忆编号。支持 `fact`、`preference`、`rule`、`exception`、`study`、`task`、`plan`。主题、正文各限 480 字。学习和例外须有结束日。 |
| `correct(memory_id, event_id, text)` | 以新用户证据更正当前版本，保持类型、主题与有效期，返回新编号。只从某天开始改规则时，使用同主题的 `remember` 和新开始日。 |
| `revise(id, text)`、`undo_correction(id)` | 本人编辑或恢复上一版，原子保存用户证据和已确认的新版本，返回新编号，默认仅本机。 |
| `suggest(assistant_event_id, topic, text, *, valid_until=None)` | 仅显式保留来自助手的 `hypothesis`。自动处理不会从助手回复推导用户事实。 |
| `confirm(id)`、`set_cloud_eligible(id, True/False)` | 分别为确认表达准确、逐版本授权或撤权。授权需要有效、用户确认、有用户证据、通过隐私检查且不超过 96 字。全局设置或自然语言均不会自动授权。 |
| `withdraw(id)` | 停用当前版本并移除授权。历史可以按旧写入时刻回查。 |

检查结果提供 `origin`（user、legacy、model）、`confidence`（declared、confirmed、unverified）、`scope`（local_only、cloud_eligible）、`evidence_count` 和 `status`（active、scheduled、expired、overridden、superseded、withdrawn、unverified）。`fact` 表示用户提出的事实陈述，确认表示用户核对过，均无独立外部核验。模型推测只供本人查看和删除，不会参与覆盖、确认或召回。

## 给对话模块的最小接口

~~~python
from memory.amadeus_memory import MemoryStore

with MemoryStore(":memory:") as store:
    store.add_event("sample", "user", "偏好[饮品]：桂花乌龙茶")
    item, = store.list_memories()
    store.confirm(item["id"])                  # 模拟本人点击确认
    assert store.retrieve_for_cloud("饮品") == []
    store.set_cloud_eligible(item["id"], True)  # 模拟本人单独授权这一版本
    assert store.retrieve_for_cloud("饮品", limit=2, max_chars=193) == ["桂花乌龙茶"]
    assert store.retrieve_for_cloud("音乐") == []
    store.set_cloud_eligible(item["id"], False)
    assert store.retrieve_for_cloud("饮品") == []
~~~

`retrieve_for_cloud(query, *, limit=3, max_chars=240) -> list[str]` 仅返回经授权的当前相关正文，不附原话列表、编号、标签、来源、时间元数据或旧版本。硬上限 3 条，每条 96 个 Unicode 字符，总计 240 字符，条目间预留一个换行。超长项整条跳过。文本本身可能就是用户的原句，须以用户在窗口逐条同意展示的正文为准。

先在本机计算当前生效版本和例外，再筛选许可。证据也须通过隐私检查。历史或未来查询、泛问“我喜欢什么”、无具体主题、无关、被撤销、过期、推测和私密内容均不提供云端候选。匹配偏保守，可能少召回。没有 `on_date` 或 `as_of` 入口可绕过当前时效。

[对话桥接](../conversation/memory_bridge.py) 已区分 `await recall(query)` 和 `await recall(query, cloud=True)`。后者在原工作线程调用 `retrieve_for_cloud(query, limit=2, max_chars=193)`，每次最多两条各 96 字。外层仍需允许使用记忆并显式开启云端分享。缺少接口、异常、忙碌或超时必须返回空列表，不得使用 `retrieve`、检查详情或导出作为回退。禁止复用授权前后缓存或让模型调用管理方法。已发出或已经读取的当轮内容无法追溯撤回。对话端当前输入是否发送由宿主另外决定。

## 删除、导出与隐私边界

- `delete(memory_id)` 清除相同类型、主题和生效日的所有版本、证据、关联事件和词项。传任何版本编号均可，找不到返回 `False`。其他日期的独立规则、无关联原话和助手回复可能仍在。`delete_event(event_id)` 只删除无关联事件。`clear()` 清空整个数据库，无法撤销。
- `export_data()` 和 `export_json()` 分别返回字典和字符串，保持原导出格式版本 1，默认省略正文、主题和会话标识。`include_text=True` 会包含通过筛查的用户原话、助手回复和历史版本，仅限本人在本机检查。代码不会自动写出导出文件。
- 私密词、常见凭据、邮箱、长号码、部分住址健康线索及拒绝记录表达会阻止写入。仅限本机、禁止分享及额外敏感线索会阻止授权。规则可能误拦或漏判，不能识别所有个人信息或拆开发送的秘密。请在进入模块前排除凭据和私密会话。
- SQLite **未加密**，请避开共享、同步和公开目录。开启了 `secure_delete`，但仍不能清理既有导出、备份或快照，也不能保证介质级擦除。未实现旧聊天导入。

## 依赖与许可证

| 项目 | 用途与许可 |
| --- | --- |
| Python 3.11 及以上，含 `sqlite3` | 核心和测试使用标准库。[PSF 许可及历史声明](https://docs.python.org/3/license.html) |
| SQLite | 普通表与索引，无额外全文扩展。[公有领域声明](https://sqlite.org/copyright.html) |
| [tkinter](https://docs.python.org/3/library/tkinter.html) 和 Tcl/Tk | 独立检查窗口及界面测试需要，本机已具备。[Tcl/Tk 许可](https://www.tcl-lang.org/software/tcltk/license.html) |
| Mem0、Letta、Zep、Graphiti、Home Assistant、Hindsight | 只阅读公开设计，未安装或复制上游代码。[源码与许可证清单](../research/memory.md) |

## 验证记录

~~~powershell
python -B -X utf8 memory/amadeus_memory.py
python -B -X utf8 -m unittest memory.test_memory memory.test_consent -v
python -B -X utf8 -m unittest discover -s memory -v
~~~

2026-12-26 在 Windows、Python 3.14.0、SQLite 3.50.4、Tk 8.6 验证。仅用合成数据，临时文件都在本目录下创建并清理。

- 命令行演示的 `before` 与 `after` 分别是同一个周一学习 3 小时与 4 小时。独立核心测试 34 项，全套共 42 项，包括隐藏窗口测试 7 项和对话桥接测试 1 项。
- 覆盖 v0.1 升级、重启、合并来源、时间边界、纠错与撤回、回查旧版、写入失败、授权与撤权、仅本机例外覆盖已授权规则、无关及敏感内容、拒绝记录、删除和完整性。用两条独立数据库连接验证检查窗口的授权变更在实际对话桥接下一次检索生效。
- 默认演示和 `--db` 两个检查入口都在隐藏状态下验证，未占用键鼠。未在真实屏幕上肉眼验收字体或缩放，未启动桌面程序、HTTP 服务、云模型或个人数据库。
- 内存库插入 2,000 条 `事实[读书笔记N]：冬日图书馆阅读记录第N页`，每种查询各运行 10 次。本机“图书馆”“读书笔记1600”“火星”的中位耗时分别为 6.78、8.39、0.15 毫秒。第二个查询首项为笔记 1600，第三个没有结果。未验证长期磁盘或多进程压力。
