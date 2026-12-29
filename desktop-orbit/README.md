# Amadeus · 环绕图标层

双击 [demo.html](demo.html) 可试用独立离线预览。它借用项目已有的二维角色与暮色背景，12 个本机系统资源图标都绑定合成 ID。鼠标悬停或键盘聚焦时，角色会看向选中的图标。点击、Enter 或空格只显示选择结果，不会运行应用。按 Esc 收起，按 O 切换。Tab 进入图标区，方向键选择，Home / End 到页首尾，Page Up / Page Down 翻页。默认 12 项在大屏可一页显示。

[4K 悬停图](proof/orbit-4k.png) · [4K 常态图](proof/orbit-idle-4k.png) · [小尺寸预览](proof/orbit-4k.jpg) · [宿主接入](#宿主接入)

**范围**　模块在独立的可交互壁纸客户区显示图标。原来的 `Start-Amadeus.cmd` 尚未由本模块修改。没有移动、隐藏或覆盖写入 Explorer 的图标，没有接管系统 Shell、安装全局输入钩子或改动全局光标。现有图标在 Explorer 中保持原样。若壁纸窗口位于 Explorer 图标视图后方，单独注入脚本不能接管桌面点击，也不能消除左侧原图标。应从可交互预览或独立的普通壁纸窗口启用；不应将一个全屏常置顶窗口压在其他应用上。本版不提供临时隐藏 Explorer 图标的开关，退出不需要恢复任何系统设置。

## 构建和验收

从项目根目录执行以下命令。第一条只生成宿主需要的两个文件，第二条还生成本地预览与截图。预览仅供本机私用，遵循原素材包的使用范围。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\desktop-orbit\verify.ps1 -HostOnly
.\desktop-orbit\Verify.cmd
```

- 宿主产物为 [Amadeus.Orbit.dll](out/Amadeus.Orbit.dll) 和 [orbit.inject.js](out/orbit.inject.js)。需要 Windows x64、.NET Framework 4.8 和 Node.js。只构建宿主不需要图标样本、人物包或浏览器。
- 完整验证额外需要现有 `art-review/Kurisu-2D`、`avatar/kurisu2d`、`desktop/wallpaper/dusk.png` 和 Chromium。`PLAYWRIGHT_CORE` 可指定 Playwright Core 模块，`CHROME_PATH` 可指定浏览器。如果没有设置，优先复用本机已有的 `node_modules/playwright-core` 和检测到的 Chrome / Edge。不会下载依赖。生成的角色包、测试图标和截图只放在本目录。
- 验收使用随机合成目录和系统自身图标资源。不会枚举用户真实桌面或启动目标程序。原生验证 38 项，覆盖受控 .lnk、默认拒绝、真实 PNG 透明度、身份变化、缺授权、参数、网络路径、提权、单次确认和过期。另有 19 项原生消息入口检查、9 项布局测试（含 2,000 组几何边界）和 4 项指针测试。
- 浏览器验证在离线、隔离的无头 Chromium 中从 `demo.html` 实际入口运行，1920×1080 CSS 像素、DPR 2，对应 3840×2160 输出。验证真实角色模块的 `data-hover` 进入与离开、精确 ID 和坐标、鼠标与键盘、47 项分页、尺寸变化、环形、减少动态效果、暂停、焦点及旧光标恢复。WebView2 通道在同一套宿主 CSP 下由测试替身接收消息。浏览器截图不会记录硬件指针，截图时在相同热点叠入一份实际 SVG。未经手工改图。
- **未验证**　没有操作真实用户桌面、打开应用或系统项目、显示原生授权弹窗、进入真实 WorkerW 桌面或改变外屏。真实混合 DPI、Explorer 版本差异、WebView2 原生点击与系统暗色/高对比度仍需在用户在场时验证。测试中的 `requested` 只表示替身接受请求。

## 宿主接入

### 一、装载与退出

1. 在现有 x64 宿主引用 `Amadeus.Orbit.dll`，仅在受信任的互动壁纸页面、顶层 WebView2、`https://amadeus.invalid/wallpaper.html` 加载。一个窗口一个 `Amadeus.Orbit.OrbitHost`，构造参数是当前完整的 `Stage.Url`，包含查询串。资源仍按 [Stage.cs](../desktop/Stage.cs) 现有白名单提供。导航前通过 `Core.AddScriptToExecuteOnDocumentCreatedAsync` 注入整个 `out/orbit.inject.js`。无需新增图片 URL 或放宽 CSP。禁止开放 HostObjects、动态脚本入口或调试端口。
2. 等可信页面首帧就绪后，由原生菜单的“环绕图标”按钮触发 `OrbitPicker.Pick(owner, host)`，默认不勾选。此时只列出系统项，点击“允许列出我的桌面快捷方式名称”后才读取个人桌面元数据。选择前将原层 `host.Hide()` 的结果发给页面。可用 `host.Choose(false)` / `host.Choose(true)` 自行实现等价原生界面。禁止将勾选权授予模型、网页、快捷方式文字或 JSON。
3. 将选中的 id 数组传给 `host.Present(ids, client, work, actor, ratio, ring, scale)`，把返回的 JSON 原样交给 `Core.PostWebMessageAsJson`。`client` 是 WebView 客户区在屏幕上的物理矩形，`work` 是该屏工作区，`actor` 是人物需要避开的同坐标矩形，均可有负坐标。`ratio` 是每 CSS 像素对应的物理像素数，在默认缩放下通常为 DPI / 96。`scale` 是附加界面缩放（0.65–3，默认 1），不要再乘一遍 DPI。`actor=null` 默认保护中央全高 32% 宽度。大幅近景请传实际更宽的区域。
4. 默认使用左右双弧，`ring=true` 且人物避让矩形较紧凑时启用完整椭圆。人物贯穿屏高、环形放不下时自动回退双弧。翻页只展示当前页。窗口尺寸变化会重新排布，移动到另一屏、DPI 或任务栏变化、人物切换近景时应由宿主重新提交工作区并轮换会话。人物自由走动、交互暂停或遮挡时请收起图标层，避免人物与图标相撞。
5. 退出、关窗、暂停、导航前、WebView 崩溃或换屏前，在原生侧先 `host.Hide()` 使所有旧消息和待确认计划失效。页面仍可用时发送返回的 JSON，最终调用 `Dispose()`。不要只隐藏 DOM。前端移除自己的节点和样式、释放监听、清除目标并恢复此前的焦点。`amadeus:fps` 暂停也会隐藏前端、撤去指针，但不能替代原生撤销授权。

### 二、点击与原生确认

原生 API 运行在普通权限 STA 线程。保持同一线程串行访问。加载图标可能耗时，应限制重复请求并给用户明确反馈。下面为事件顺序，`core`、`owner`、`stageUrl`、`CanInteract()`、`ShowLocal` 及原生审计由宿主提供。仅可信页面发送的请求可显示核对框。确认前后都要检查宿主仍可交互。取消按钮和关闭确认框都不能提交。

```csharp
var orbit = new Amadeus.Orbit.OrbitHost(stageUrl);
await core.AddScriptToExecuteOnDocumentCreatedAsync(File.ReadAllText(injectFile));
// Navigate normally, then run this section from a native user gesture.
core.PostWebMessageAsJson(orbit.Hide());
var ids = Amadeus.Orbit.OrbitPicker.Pick(owner, orbit);
if (ids.Length != 0 && CanInteract()) {
    core.PostWebMessageAsJson(orbit.Present(ids, client, work, actor, ratio));
    if (orbit.Warning.Length > 0) ShowLocal(orbit.Warning);
}
// In Core.WebMessageReceived, preserve the separate existing "summon" path.
string msg;
try { msg = e.TryGetWebMessageAsString(); }
catch (ArgumentException) { return; }
if (msg == null || !msg.StartsWith("orbit.", StringComparison.Ordinal)) return;
var plan = orbit.Review(e.Source, core.Source, msg, CanInteract());
if (plan.Status != "confirm") {
    if (!orbit.Enabled) core.PostWebMessageAsJson(orbit.Hide());
    ShowLocal(plan.Message);
    return;
}
bool yes = Amadeus.Orbit.OrbitPicker.Ask(owner, plan);
var result = orbit.Decide(plan, yes, core.Source, CanInteract());
ShowLocal(result.Message);
```

`Review` 只接收 `orbit.<本次32位会话>.<32位目标ID>` 或本次会话的 `exit` / `error`。回传中没有路径、参数、命令、名称、按键或坐标。两端匹配完整页面 URL。会话号防陈旧消息，不能证明发生了物理点击。前端只响应可信鼠标或按钮键盘事件，抑制 550 毫秒内的重复提交。原生端只允许一个未完成的核对框，必须使用原始 `OrbitPlan` 对象，最长 120 秒，确认时再次核对。没有 Web 消息能提交确认。`refused / failed / cancelled / requested` 分别表示拒绝、失败、取消和已发出请求。任何一种都不能触发“应用已打开”的成功动画。

### 三、人物和光标

- 事件直接送到同一页面的 [attention.js](../avatar/kurisu2d/attention.js)。在一个图标上停留 85 毫秒后发送 `amadeus:hover`，离开立即发 `amadeus:leave`。额外统一事件 `amadeus:orbit` 的 detail 为 `{phase:"enter"|"leave",targetId,normalizedX,normalizedY}`。坐标是实际图标图形中心除以整张壁纸客户区宽高，左上为 (0,0)，不使用鼠标轨迹。键盘聚焦走同一协议。短暂划过不触发，停留时不连续发送。人物自己的姿态、已有动作优先级和招手节流仍生效。
- `window.AmadeusOrbit.focus()` 可由宿主已有的本机菜单将键盘焦点送至当前页。`status()` 返回页码、页数与容量。`unmount()` 只卸载前端。前端独立嵌入接口为 `mount(items,{insets,avoid,mode,scale,onRequest,onExit})`，其中 items 为 `[{id,name,kind,icon}]`，kind 限 system / shortcut，icon 限 PNG 数据 URI。文字用 textContent，ID 严格限小写 32 位十六进制。
- [pointers.js](pointers.js) 原创象牙白和琥珀色光标，SVG 34×34，热点 (2,2)。普通光标仅在激活的壁纸客户区生效，悬停光标仅在图标与分页按钮生效。CSS 不支持时回退 auto / pointer。没有 `SetSystemCursor`、注册表或指针主题修改。

## 安全边界

[OrbitCatalog.cs](native/OrbitCatalog.cs) 只接受当前账户标准本地 Desktop 目录的第一层 .lnk。最多检查 512 个目录项，一次允许勾选 64 个。拒绝重定向、网络、别名卷、联接、脱机、隐藏、系统、硬链接等无法可靠核验的对象。路径逐段相对父句柄打开，核对本地卷、最终路径、属性和文件身份。不透明 ID 来自系统项目的已知 GUID，或链接身份与名字。未变的项跨会话可匹配，替换或重命名后应重新选择。授权本身不会跨会话继承。

- 系统候选为此电脑、回收站和控制面板，使用固定 Known Folder 和本机库存图标。无可见图标时跳过。选择回收站只请求打开其视图，不会清空。应用图标从已核验的本机程序提取，不加载链接自定义图标位置。清单外、附加命令、提权、远程、未知扩展、名称与程序不符的链接均不提供启动入口。
- 对勾选的链接只读取 76 字节至 64 KiB 的固定范围。用 Shell 对本地固定白名单程序创建全新无参数参考，不把外部链接交给 COM 解析。严格比对 PIDL、LinkInfo 和标志。**逐字节一致才请求打开原文件**。若仅有受限描述、工作目录或时间字段差异，通过核验后也只能在明确说明差异并经原生确认时无参数启动固定程序。两条路径不能无提示互换。支持范围包含记事本、计算器、画图、字符映射表及部分固定安装位置的浏览器、Office 和 VLC，许多安装器生成的 .lnk 因额外字段会被跳过。
- 点击、原生确认时重新核对同一链接和目标。持有防止改名和写入的句柄直到提交返回。Windows 可能在提取图标时改变访问时间，若授权依据或可用路径发生变化，宁可拒绝并要求重新选择。受信任安装目录、系统 Shell 后续异步处理和软件自身启动行为不在此库的控制范围。没有真实打开验收，不能保证每个系统版本都能打开。

## 调研依据与许可证

| 公开实现或官方接口 | 设计参考 |
| --- | --- |
| [Flow Launcher](https://github.com/Flow-Launcher/Flow.Launcher)（MIT）及其 [Win32 程序模型](https://github.com/Flow-Launcher/Flow.Launcher/blob/dev/Plugins/Flow.Launcher.Plugin.Program/Programs/Win32.cs) | 区分链接原件与被启动的程序。本模块拒绝 URL、参数和任意路径。 |
| [PowerToys](https://github.com/microsoft/PowerToys)（MIT）与 [FancyZones](https://learn.microsoft.com/en-us/windows/powertoys/fancyzones) | 按显示器工作区布局，剔除任务栏，DPI 换算只做一次。 |
| [Berth](https://github.com/rizonesoft/Berth)（GPL-3.0-or-later）及 [IFolderView 定位接口](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifolderview-selectandpositionitems) | 评估保存并还原真正图标的途径。并发移动、自动排列与显示器切换会使恢复复杂，本版完全不写 Explorer 位置或[文件夹视图标志](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifolderview2-setcurrentfolderflags)。 |
| [ShellLink](https://github.com/securifybv/ShellLink)（MIT）、[MS-SHLLINK 标志](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-shllink/ae350202-3ba9-4790-9e9e-98935f4ee5af)、[LinkInfo](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-shllink/6813269d-0cc8-4be2-933f-e96e8e3412dc)、[IShellLinkW::SetPath](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ishelllinkw-setpath) | 对照文件结构和新建引用的语义，避免解析不受信任的链接目标。 |
| [SHGetStockIconInfo](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shgetstockiconinfo)、[SHGetKnownFolderIDList](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shgetknownfolderidlist)、[ShellExecuteExW](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shellexecuteexw)、[CSS cursor](https://www.w3.org/TR/css-ui-4/#cursor) | 系统图标资源、固定 PIDL、STA 调用、指针热点与回退。 |

仅借鉴以上公开项目的设计，没有复制或链接这些项目的代码，未引入新的第三方运行时依赖。截图使用本机已有的项目素材与 Windows 图标，未公开发布。
