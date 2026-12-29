# 原生桌面快捷面板

通过任务栏托盘中的「快捷栏与环绕图标」打开。主画面保持被动。面板内可输入消息、切换构图、显隐系统图标或暂停壁纸。点击右上角 ×、按 Esc、切换至其他窗口或暂停时收起。打开系统项需再核对原生确认框，默认选择「否」。

[NativeShelf.cs](../../NativeShelf.cs) 只在用户明确呼出时创建一个非置顶的工具窗，宽高上限分别为目标工作区的 55% 和 58%。收起时撤销会话并释放这一个 WebView。页面复用[菜单](../mac/README.md)、[图标层](../../../desktop-orbit/orbit.js)和 [OrbitHost](../../../desktop-orbit/native/OrbitHost.cs)。没有角色资源、额外对话服务、网页输入框或全局指针监听。依赖沿用[桌面宿主](../../DEPENDENCIES.md)，无新增第三方素材。

## 原生调用

- `new NativeShelf(Action<string> command, Action<double,double> hover)` 在宿主界面线程创建。`Open(CoreWebView2Environment env, Rectangle workArea, float dpiScale)` 使用目标屏的物理工作区和缩放比例。调用方在遮挡、暂停和切换桌面层时调用 `Hide()`，退出时调用 `Dispose()`。
- `command` 仅回传 `summon`、`front`、`folded`、`full`、`pause`。面板内部处理 `mac.orbit`。图标停留后回传其中心在目标工作区中的归一坐标，离开时返回两个 `double.NaN`。回调不包含文件名或本机命令。
- 每次打开创建独立的顶层文档，限定精确虚拟地址，资源只含项目内页面、脚本、样式和数据图标。禁止网页网络连接、子框架、下载、外部拖放及新窗口。
- 系统项来自 `OrbitHost.Choose(false)`。不枚举个人快捷方式。`Present` 分配新会话，`Review` 核对来源、会话和白名单，原生 `OrbitPicker.Ask` 完成确认。`Decide` 前再次检查当前窗口、可见性、前台、工作区、缩放和会话。关闭面板撤销未决确认，页面无法批准打开操作。

## 隔离检查

[NativeShelfChecks.cs](../../NativeShelfChecks.cs) 的 `VerifyAsync(outputDir)` 只在 `Program.Experience` 验收分支中运行。先调用 `Open`，再检查工具窗位于全部屏幕之外、无焦点、未置顶、无任务栏入口，且不存在真实目录对象。图标由内存绘制。测试只向该 WebView 投递指针事件，依次检查悬停、离开、菜单、脚本点击拒绝与关闭。输出 `native-shelf.png` 和 `native-shelf-menu.png`。最后的鼠标释放有超时保护，避免等待一个已销毁的渲染器。

截图只覆盖面板本身。检查结果需以宿主的完整验收日志为准。屏外模式不验收真实系统项打开、操作系统焦点切换、实际屏幕覆盖或 Explorer 挂载。
