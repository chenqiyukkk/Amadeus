# 单屏环绕回退与双屏原型隔离复核

## 第三轮 · 12 月 27 日 00:25 根入口对应版本

**原先两例已修，新发现一例回退结果误报。** 在项目根目录执行 `python -IBS quality-v1/recovery/run.py --strict`，现返回 1。只读 [生成后的生产租约](../../desktop/OrbitV2.g.cs#L1963)、[V3 适配器](../../desktop-orbit/orbit-v3/HostCover.cs#L17) 和 [DriftGuard](../../desktop-orbit/orbit-v3/DriftGuard.cs#L21)，编译前核对摘要并截掉原生函数声明。所有外部函数由 [Lease.cs](Lease.cs) 的内存替身提供，只有虚构的自有句柄 4 可以写入。另由 [audit.py](../audit.py) 比对全部 8 个 V3 单元与编入宿主的 [OrbitReview.cs](../../desktop/OrbitReview.cs#L213)。[本轮清单](../../integration/test-output/tide-v3/source.sha256)同时收录了这些源与生产副本。

- **P1 降层和两次隐藏失败**　当前 [Dispose](../../desktop/OrbitV2.g.cs#L2092) 保持阻断，未执行 pass，仅请求一次紧急撤层。恢复样式后若同步换序再次跑到列表前，则重新阻断。正常降层、单独隐藏成功、选择非空、选择超时、拒绝抬升、失效桌面和扩屏拒绝也已重跑。未在真实系统注入故障。
- **P2 已抬升后镜像切换**　保留一块逻辑屏、尺寸不变，分别增加第二条活动路径、替换唯一目标、令底层查询报错。三类变化在 [ConfirmInput](../../desktop/OrbitV2.g.cs#L1985) 强检和模拟超过 1 秒后的常规轮询中均撤销旧许可，重复检查及清理不再次请求撤层。轮询之前没有通知的时间窗仍可存在。两屏不会因本次修复取得环绕资格。
- **P2 半途拒绝抬升后误报恢复**　先令初始检查、阻断、抬升均成功，再让抬升后的采样命中非预期窗口。令降层和两次隐藏同时失败。此时 [Raise 的 finally](../../desktop/OrbitV2.g.cs#L2091) 已调用 Dispose 并请求一次紧急撤层，窗口仍在前、可见、保持阻断。TryAcquire 返回 null，[HostCover](../../desktop/OrbitReview.cs#L1809) 将 returned 设为真，[Restore](../../desktop/OrbitReview.cs#L1819) 在 current 为 null 时把它当作恢复成功。[DriftGuard](../../desktop/OrbitReview.cs#L639) 返回 clean=True、Fault=False，[上层](../../desktop/OrbitReview.cs#L1425) 跳过故障分支。若完整取得租约再制造同样双失败，clean=False、Fault=True。若未抬升或部分抬升能正常回滚，撤销成功。
- **影响和复核**　[宿主](../../desktop/DesktopOrbit.cs#L32) 已同步撤销许可并通过队列及主循环排空故障，避免断言真实桌面永久阻塞或发生穿透。[01 现有回归](../../integration/LeaseRecoveryFixture.cs#L471)核对申请失败和未激活，外层另核对故障事件、样式。它未断言撤销返回值。建议让 TryAcquire 显式区分未抬升、已确认恢复、撤层处理中，把最后一项传到 Guard，直到确认降层、隐藏或自有句柄销毁才返回恢复成功。失败回调只发一次。复测断言 clean=False、Fault=True、visible=True、inFront=True、blocked=True、queued=1，随后按宿主事件确认 layerGone=True。
- **隔离边界**　`python -IBS quality-v1/recovery/run.py --legacy` 才运行未打补丁的上游 V2 和 orbit-v2-next 纯逻辑。旧缺陷仍可由其复现，不能代表当前生成代码。不得把原型接到生产或尝试改动 Explorer。

## 旧记录 · 仅 `--legacy`

2026-12-26 23:39（北京时间）。检查的是在指定条件下执行了什么代码。没有操作 Explorer、接入原型、调用真实屏幕接口、打开图标、验证实际鼠标消息或改变用户的显示配置。

在项目根目录运行 `python -IBS quality-v1/recovery/run.py --legacy --strict`。当前退出 1。普通模式退出 0 表示测试完成。若已审摘要或依赖改变，脚本返回 2。生产单屏和未来双屏各报告两条独立发现，双屏结果不能推断为产品故障。

[执行器](run.py)核对四个文件的完整 SHA-256。[生产部分](Lease.cs)保留 WallpaperLease 的原方法体，截掉所有外部函数声明，用内存替身模拟 A、B 两种层序、虚构句柄、鼠标命中和失败返回码。[原型部分](Next.cs)只引用纯逻辑 MonitorPlan、DualSession 和 OrbitLayout，自定义能延迟和抛错的内存投影。两者仅在测试进程中运行，生产入口未引用原型。没有使用真实的 DisplayReader、ShellReader、ItemReader，也没有启动原型自带的工作进程。

## 旧版上游单屏

### P1 降层、隐藏同时失败后仍恢复穿透样式

- 前提是图标在后、自有壁纸已成功抬升。让 [Dispose](../../desktop-orbit/orbit-v2/WallpaperLease.cs#L148) 中的降层和两次隐藏都返回失败，保持自有窗口身份与样式写入正常。可复现的调用顺序是 `block → raise → lower → hide → pass → frame → hide`。
- 第 159 行触发 HideOwn，但 [第 169 行](../../desktop-orbit/orbit-v2/WallpaperLease.cs#L169) 没检查结果。之后第 162 行仍加回 Transparent。此时模拟窗口可见、层序仍在列表之前、已恢复穿透样式。released 已置位，重复 Dispose 不会修复。单独降层失败而隐藏成功的对照通过。
- 这证明有一条路径会违反“先露出列表，再恢复穿透”的顺序约束。真实窗口是否出现被画面遮挡的点击、持续多久，取决于系统失败方式和宿主后续恢复。未在实机触发。建议只有在已确认降层或不可见后才恢复穿透。双重失败应立即撤销本次命中和授权，把失败传回 UI 线程，销毁或撤掉仍属本进程的层，重新检查原桌面。不得修改 Explorer 的列表、样式和位置。

### P2 已抬升后，镜像变化不一定使健康检查失效

- 先模拟一块内屏和一路活动输出，取得抬升状态。将活动输出改为两路镜像，逻辑屏仍为一块，几何和窗口树不变，不投递显示变化通知。新申请会被 [SingleOutput](../../desktop-orbit/orbit-v2/WallpaperLease.cs#L183) 拒绝，但原对象的 [Healthy](../../desktop-orbit/orbit-v2/WallpaperLease.cs#L60) 仍为真。正常扩展为两块逻辑屏、或一开始就是两路镜像，均会被拒绝。
- 宿主 [WndProc](../../desktop/Controller.cs#L251) 会在收到显示、DPI、任务栏变化时置位，随后 [CanUseRing](../../desktop/DesktopOrbit.cs#L22) 和 [OnTick](../../desktop/Controller.cs#L269) 会复核。该例特指通知尚未到达或缺失、屏幕数和几何相同的时间段。没有证据表明用户设备真的经历这种变化。
- 建议在设备、会话和电源恢复等通知后立即停放并复核，另以低频校验活动输出，避免每帧查询。跨输出变化使之前的按下失效。只有屏幕身份、数量和授权仍对应才允许下一次抬升。

### 已通过与待补

正常取得与重复释放、按先后顺序恢复层级与样式、原列表有选中项、列表读取超时、前后命中不符、抬升失败、旧视图归属改变、扩展双屏和降层失败时隐藏成功均按预期处理。写操作替身只接受自有壁纸代号。另见 [Windows 隐藏子窗检查](../WindowProbe.cs)，其结果来自自有匿名列表及局部子窗命中规则。实际原桌面列表命中、图标双击、右键、框选、DWM 露出和图标视图恢复仍须会话内真实证据。窗口失去响应时不能依赖同一个 UI 线程的计时器及时撤层。

## orbit-v2-next 原型，保持隔离

合成左侧外屏为 (-2560,-120) 150%，右侧内屏为 (0,0) 200%。只选择内屏。外屏未授权拒绝、跨屏图标撤销、替换 Shell 身份、超期心跳、八种显示与退出消息、投影检查抛错、部分激活失败及正常退出后的旧点击和异步结果拒绝都通过。

| 优先级 | 实际复现条件 | 安全修复建议 |
|---|---|---|
| 合入前 P1 | 新会话已成功激活。旧票据的结果迟到，[Commit](../../desktop-orbit/orbit-v2-next/DualSession.cs#L104) 调用 Retire 处置旧投影，模拟 WithdrawInput 抛错。Hide 和 Dispose 仍会执行。[Retire](../../desktop-orbit/orbit-v2-next/DualSession.cs#L212) 标记 Fault 后当前会话仍 Active，新票据的 MatchesRelease 仍通过。这里只通过目标校验，没有执行打开。 | 清理发生异常时同时使当前授权和输入失效，通知宿主销毁自有显示层。检查 Current、Pulse 和释放校验都拒绝故障状态。保持避免重入和重复释放的保护。 |
| 合入前 P2 | [提交前检查](../../desktop-orbit/orbit-v2-next/DualSession.cs#L113) 通过后，模拟 Reveal 用时 12001 ms。Inspect 产生新鲜窗口样本，第 123 行仍把过期会话设为 Active。库存时间戳仍旧，下一次 CheckDeadline 或 Pulse 会停用。 | 在 Reveal、Inspect、Intact 返回后，用新时钟核验总时限、项目库存和外部样本年龄，过期即撤下，不先向调用方报告激活成功。 |

这两项仅涉及原型接口。不能据此推断生产已支持真实双屏、能防止所有崩溃，或已有可用的双屏适配器。
