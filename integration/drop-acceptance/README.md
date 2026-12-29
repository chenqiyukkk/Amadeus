# 人物拖放验收记录

桌面接收区由 NativeInvite、DesktopChrome 和 DesktopVisibility 管理。ActorDropSelection 负责读取拖放对象。ActorDrop 与 ActorDropMenu 检查项目身份和允许的操作。NativeInteraction、DropSpeech 只接收交互阶段和图标类别。

## 可用范围

拾取动画只接收当前阶段和一个布尔值，用于区分应用图标和普通文件图标。语音反馈只接收阶段。文件名、路径和快捷方式目标始终留在本机原生菜单与受控执行流程中，不传给网页或语音模型。

- 保留人物周围桌面留白，避免窗口、桌面图标或输入草稿覆盖人物。目标区按人物实际位置取形，覆盖头、躯干和腿部，中间留空。可退回上半身或脸部小区域。按住鼠标后不新建接收区。拖动时核对前台窗口和捕获来源。没有全局钩子。
- 先读取单个 FileDrop 路径，再尝试通过系统 Shell ID 列表读取单个文件或经系统登记的应用。悬停允许 Copy 或 Link，松开一律返回 None。菜单在松开和二次检查后才显示，选取消不会提交操作。拖入应用标识必须能在 AppsFolder 中重新验证，只提供打开。不能仅凭应用名称或任意文本发起操作。
- 普通权限宿主只处理本地固定盘的普通文件。拒绝 UNC、设备名、流、格式控制符、重解析点和脱机文件等。展示菜单和提交时分别检查文件标识和时间等元数据。这些检查不能消除检查与 Shell 使用路径之间的并发替换风险。
- 文件定位调用 SHOpenFolderAndSelectItems。打开限 ActorDrop.Allows 中列出的文档和媒体后缀及 .exe。其他普通文件只支持定位。快捷方式定位的是链接本身，打开只启动菜单中显示的本地 .exe，忽略参数、工作目录和链接中的运行选项，不解析缺失目标。不支持的链接只可定位。管理员入口只对本地 .exe 或指向此类程序的快捷方式显示，使用系统 runas 和空参数。只有用户主动选择才提交。程序可信性仍需用户判断。
- 菜单回调只传 DropStage 枚举。NativeInvite 在本机计算快捷方式标志，NativeInteraction.DropFeedback 将收到、提交、系统受理或已核实回收、取消或失败、清理映射为 preview、reach、store、return、clear。执行返回进程对象或定位返回 S_OK 才标记受理，不能证明文档加载完成。关联应用复用既有进程可能导致无法核实。取消 UAC 按错误码 1223 处理。无路径、文件名或错误详情发往网页、模型或日志。
- 允许前台资源管理器窗口与人物同时露出。图标环绕、正在走路、编辑器内有输入、真实对话正在处理、系统菜单弹出、人物被遮挡、桌面暂停或跨权限拖动会阻止接收。普通闲时反应可被已确认的拖放中断。开始菜单只在系统实际提供受支持的选中项时可用。任务栏图标和运行窗口不一定会提供文件。

## 分操作反馈

菜单将 Running、Accepted、Failed 分别按打开、管理员运行、定位映射为九种固定提示。清理拾取道具后，使用点头、举手、说明手势和结果不明时的摊手。执行前提示可能被快速返回的结果覆盖，管理员菜单另有静态核对提示。只描述系统受理，不推断窗口或加载状态。加上选择操作、取消、请求回收、已核实回收、通用受理和结果未核实，共 15 组中日双语固定反馈。只有宿主返回 Recycled 后才会说“已经放进回收站了”。人物被遮挡、忙碌或失去空闲状态时沿用原有抑制规则。

一次菜单授权自检查时起两分钟有效。确认后，在报告进度前消耗这次授权，即使系统取消、出现错误或回调重入也不会重复提交。语音接口仅接收枚举。可从[台词试听](../voice-acceptance/listen.html)的“文件拖放”分类单独检查全部 30 段录音，试听不会触发真实文件操作。

全量语音检查见 [integration/voice-acceptance](../voice-acceptance/README.md)。覆盖双语录音、模拟字幕、动作消息、清理、取消、快速切换、损坏缓存和静音降级。这组隔离检查不打开设备、不执行文件操作。实际资源管理器测试的范围与结果另见本次桌面验收记录。

## 原生回收

- 正式菜单按项预检。只接受普通权限、x64 STA、固定 NTFS 卷的单个普通文件（含 .exe）或 .lnk。拒绝目录、隐藏、只读、系统、离线、重解析、加密、多硬链接、缺少文件 ID 等情况。目录链使用禁止共享删除的句柄。回收站查询、已知文件夹、源 Shell 路径、父路径或父文件夹传输接口不可用时禁用回收，保留定位。预检只能判断接口与对象条件，不能预知配额和执行结果。
- 原生二次确认列出完整路径，默认“否”。快捷方式只传链接本身。预览两分钟有效，仅提交一次。确认后重新获取全部接口和文件身份，保留原文件允许重命名、拒绝写入的元数据句柄。调用前再次核对原路径、标识、授权。基于路径的 Shell 操作不能原子锁定最后一个路径分量，仍有并发置换窗口。
- 只调用一次 ITransferSource.RecycleItem，目标 FOLDERID_RecycleBinFolder，使用 TSF_NORMAL 即 0。不调用 DeleteItem、RemoveItem、通用文件删除、提升或回退。不绑定快捷方式目标。不会自动重试。专用接口的契约是回收到指定位置，不保证用户日后始终能还原。
- 成功须同时满足 HRESULT 为 0、有输出对象、原句柄最终路径位于原卷当前 SID 回收目录且为直接 $R 子项、回执父对象与回收站一致或回执路径与该路径相同、重新打开后卷号与文件 ID 一致。微软列出的肯定回答、排队、重试、忽略等成功类状态本身均不足以证明完成。缺证据时提示无法核实，实际可能已移动，请先核对原位置和回收站。
- 本机 Windows SDK 10.0.26100.0 的 ShObjIdl_core.h 核对了两个 IID、IUnknown 继承、槽序及签名。RecycleItem 是 IUnknown 后第 6 项，前一项 MoveItem 只占位，声明在 RecycleItem 截止。ShlGuid.h 和 KnownFolders.h 核对传输和回收站 GUID，shellapi.h 核对 x64 SHQUERYRBINFO 为 24 字节，sherrors.h 核对模拟状态码。
- 微软文档 [源目录绑定](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ishellitem-bindtohandler)、[回收方法](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-itransfersource-recycleitem)、[传输接口](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-itransfersource)、[传输标志](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/ne-shobjidl_core-_transfer_source_flags)。

## 隔离验证

在 integration/drop-acceptance 下运行 ./Verify.ps1 独立编译拖放模块和 NativeInvite，Stubs.cs 强制验证模式。./Verify.ps1 -Full 只读引用 desktop/bin 三个已有托管 DLL，编译完整宿主源码与检查入口。两者均仅在本目录输出 Checks.exe，入口固定为 DropChecks.Main。

两种模式均通过

    Actor only 18 synthetic placements, blocked regions, DPI and face/torso bounds
    PASS 212 synthetic checks, fake executor only

18 组为 NativeInvite.Verify 合成几何验证。212 项包含单文件路径、Shell ID 列表、应用标识格式与二次检查、后台 STA、并发阻断、超时后丢弃结果、异常恢复、单项路径、释放按键、效果与换包、快捷方式标志、权限与确认、过期拒绝、单次提交、进度重入、模拟 UAC 取消、假执行器异常、COM 元数据和结构大小、属性排除及合成回执。语音验收另用实际 Stage.Pickup 序列化代码核对普通文件与快捷方式的拾取消息，要求消息中只有 type、phase、shortcut 三个字段。

本机用新生成的 TXT、无执行代码的 EXE 占位文件、DAT 和指向该占位文件的 LNK 通过只读预检。四项均可定位、可进入回收确认，DAT 禁用打开，只有 EXE 及其链接显示管理员选项。首次同步预检约 1 秒。改成后台后，复测调用线程在 0–6 毫秒返回，预检本身耗时 24–62 毫秒。缓存和系统负载会影响时间。模拟一次约 1 秒的慢检查，WinForms 计时器仍响应 31 次，8 次失效回调均未弹菜单。另在屏幕外检查了 7 种菜单布局和默认取消。

这组隔离检查未调用真实 COM 回收，未测系统处理器实际执行、返回码、回收目录布局或句柄共享兼容性。隔离程序不做真实 Explorer/OLE 拖放、桌面框选、定位、打开、提权、回收、还原或跨显示器验证。验收脚本不替换 desktop/bin，不启动或重启宿主。
