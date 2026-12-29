# Amadeus · 玻璃桌面控件 v1

双击 [demo.html](demo.html) 即可操作。首次打开有两步引导，点「跳过」进入折叠状态，点「开始聊天」直接输入。鼠标沿 Dock 移动，试试发「你好」或「こんにちは」，等待期间可取消。时钟图标可回看。齿轮打开统一设置，在「关于与退出」中可重看引导。

[九张高清截图与无声录屏](proof/index.html) · [设计说明](design.md) · [01 原生接线指南](bridge.md) · [来源与许可](references.md)

**使用范围**　这是独立的本机演示和待接入的 WebView2 控件。未更改 [Start-Amadeus.cmd](../Start-Amadeus.cmd)、桌面宿主或其他模块。演示读取现有 [角色包](../avatar/kurisu2d/bundle.js)，所有对话均为示例。不会请求模型、使用麦克风、写入记忆库、读取桌面项目、切换显示器或退出日常实例。未复制快捷方式环。带人物的媒体限本机私人验收，不随源码公开分发。

## 组件入口

| 文件 | 用途 |
| --- | --- |
| [dist/surface.html](dist/surface.html) 与 [dist/amadeus-glass.inject.js](dist/amadeus-glass.inject.js) | 01 需要的两份文件。每个 WebView2 只显示一个局部区域。构建产物没有外部依赖、角色、演示回复或存储逻辑。 |
| [geometry.js](geometry.js) | 纯布局函数，同时支持普通脚本和 CommonJS，已包含在注入包内。 |
| [tokens.css](tokens.css)、[controls.css](controls.css)、[icons.js](icons.js) | 材质、文字、动效、可访问性样式和原创矢量图标。 |
| [panels.js](panels.js)、[controls.js](controls.js)、[native.js](native.js) | 视图、输入与交互、原生消息适配。 |
| [tidal.svg](tidal.svg)、[demo.js](demo.js)、[demo.css](demo.css) | 蓝灰色程序自有背景与独立演示。只有演示页会尝试保存一个布尔引导标记。 |

### 原生加载

先读 [bridge.md](bridge.md)。每个区域独立创建 32 位小写十六进制会话。由原生侧校验实例、完整地址及导航，用 AddScriptToExecuteOnDocumentCreatedAsync 注入包，只为指定文档返回 surface.html，禁止网络、子框架、弹窗和设备权限。WebView2 默认底色设全透明。两个地址如下。

```text
https://amadeus.invalid/glass.html?surface=dock&session=<32位小写十六进制>
https://amadeus.invalid/glass.html?surface=panel&session=<32位小写十六进制>
```

需要可运行的加载样例可直接看 [WebView2 离屏宿主](webview-test/GlassCheck.cs)。它仅负责隔离验证。正式宿主还要实现 OS 命中、当前状态核验与业务操作。

### 普通页面直接挂载

先加载 dist/amadeus-glass.inject.js。给容器指定绝对位置和尺寸。mount 内部创建 Shadow DOM，不覆盖页面其他元素。局部调用方只收意图，更新后的完整状态由调用方传回。示例不连接服务。

```html
<div id="side" style="position:absolute;left:20px;top:20px;width:386px;height:438px"></div>
<script src="./dist/amadeus-glass.inject.js"></script>
<script>
  const state = {visible:true, mode:"chat", connection:"offline", turns:[]};
  const view = AmadeusGlass.mount(document.getElementById("side"), {
    surface:"panel", state,
    onIntent(intent) {
      // Replace with the trusted controller, never log the body of a submission.
      if (intent.op === "submit") {
        state.turns.push({question:intent.value,answer:"这是本地示例。",source:"示例"});
        view.render(state);
      }
    }
  });
  // view.render(nextState, {activate:true})
  // view.setTexture(base64Png) or view.setTexture(null)
  // view.focus() only after an explicit user action
  // view.unmount() on disposal
</script>
```

### 消息 v1

控件向 WebView2 发送 **JSON 字符串**，使用 TryGetWebMessageAsString 读取。首次消息为下面的结构。seq 在同一文档内从 1 递增，revision 引用当前已接收的状态版本。

```json
{"type":"glass.v1","surface":"panel","session":"0123456789abcdef0123456789abcdef","revision":0,"seq":1,"op":"ready"}
```

收到 ready 且导航验证完成后，宿主用 PostWebMessageAsJson 下发 **对象**。revision 必须为递增正安全整数，旧版、错会话和错区域会被丢弃。每次发送完整状态，不在轮询时重复发送相同内容。先移动并核对窗体，再使控件可见。

```json
{
  "type":"glass.v1", "surface":"panel",
  "session":"0123456789abcdef0123456789abcdef",
  "revision":1, "activate":false,
  "state":{
    "visible":true, "mode":"chat", "page":"ai", "material":"local",
    "connection":"offline", "info":"本机规则可用。", "model":"本机规则", "saved":false,
    "size":72, "position":"center", "voice":"silent", "screen":"内置显示器",
    "invite":true, "paused":false, "memory":false, "busy":false,
    "record":false, "recording":false, "playing":false, "feedback":"",
    "turns":[{"question":"你好","answer":"你好。","time":"19:40","source":"本机规则","japanese":"こんにちは。"}]
  }
}
```

- **Dock 最小状态**　仅发送 visible、mode、page、paused、voice 和可选 material。严禁发送对话、个人项目和凭据。panel 仅接收展示所需字段。不要序列化原生服务对象、配置对象、审批值、令牌、路径或原始错误。可选 version 为版本短文本。
- **展示与焦点**　mode 支持 folded、chat、settings、guide。visible 只有明确传 true 才展示。暂时遮挡保留 mode 和回看状态，传 visible=false。恢复时不带 activate。仅用户主动打开输入才传 activate=true。主动收起切 folded，清空草稿。销毁时不向外导出草稿。引导完成标记由原生端维护。
- **会话**　最多 32 轮，answer=null 表示末轮等待，playing 对应打断，busy 用于临时锁定提交。connection 支持 offline、mock（模拟在线）、online（已核实）、unverified、connecting、error、stopped 和 unknown。未确认状态不标记联网。record=true 才显示录音入口。授权与识别均在本机，完成后可在消息顶层一次性传 transcript 填入草稿，不自动发送。
- **材质**　material 可用 backdrop（同一网页的真实背景模糊）、local（独立 WebView2 默认，程序自有渐变近似）或 solid（关闭透明）。推荐由 DesktopGlass 在构图变化后提供控件实体对应的已模糊裁片，顶层 texture 为无前缀 PNG Base64，最大 2,500,000 字符。省略保持当前裁片，null 清除。换屏必须清除旧裁片。只处理自家画布，不采集桌面。
- **错误与恢复**　反馈放入 feedback，连接详情放入 info。请求无效或拒绝时由宿主返回真实状态与简短原因。恢复连接不自动重发。取消后由宿主作废原请求身份，禁止迟到结果复写。

### 意图白名单

除下表明确列出的 value 外，不传额外业务参数。每个操作均需宿主重新验证来源、当前区域、会话、版本、递增序号、可见性和有效状态。页面不能批准原生敏感操作。

| 区域 | op | value 与处理 |
| --- | --- | --- |
| 两者 | ready、chat、pause | 就绪、请求展开聊天、切换暂停。暂停时仍保留恢复途径。 |
| 两者 | settings | 字符串 ai、voice、screen。panel 另可选 speed、privacy、about。 |
| panel | fold、back、guide、skip、done | 明确收起、从设置返回、重看引导、跳过、完成并聊天。宿主记录进入设置前的模式。 |
| panel | submit | 唯一发送草稿的入口。value 是去首尾空白后的纯文本，最多 1000 个 UTF-16 码元。宿主复核长度及疑似密钥。 |
| panel | cancel、interrupt、clear、retry | 取消等待、打断播放、确认清空本次回看、重连自有服务。clear 不删除持久记忆。 |
| panel | record、stopRecord | 请求原生按次录音授权、停止录音。 |
| panel | credentials | 无参数。只请求打开原生模型设置。密钥、模型选择、预算、联网、测试和删除确认均留在原生窗口。 |
| panel | position、size、voice | 分别仅接收字符串 left / center / right、58 / 72 / 80、silent / ja / zh。size 回传状态时用数字。 |
| panel | screens、icons、invite、hide | 原生选屏、原生快捷方式授权、切换人物入口、收起桌面控件。 |
| panel | memory、review、exit | 请求原生记忆设置或管理、确认退出。记忆开启仍需原生同意。 |

### 放置与命中

调用 `AmadeusGeometry.plan({work,actor,blocked,scale,mode,side:'right',visible:true})`，得到 `{dock,panel,side}`。传入与返回的矩形均为虚拟桌面绝对物理像素 `{x,y,width,height}`，允许负原点。work 已扣除任务栏，actor 来自宿主测量，blocked 为核实过的图标、字幕和其他保留区。缺少有效信息时隐藏，只有核实为空才传 []。布局计算不能替代 DesktopVisibility.Free。

| 区域 | 标准宽高，CSS 像素 | 最小宽高 |
| --- | --- | --- |
| 折叠 | 320 × 58 | 260 × 58 |
| 对话 | 386 × 438 | 302 × 302 |
| 设置 | 634 × 480 | 318 × 315 |
| 引导 | 386 × 330 | 300 × 270 |
| Dock 玻璃 | 342 × 76 | 固定尺寸，另留绘制空间 |

Dock 的 WebView 客户区为 386 × 156 CSS 像素，实体左、右各扩 22，上扩 80。实体左上角相对客户区是 (22,80)。五个按钮均为 60 × 66、圆角 16。相对实体左上角的标准 x 起点为 **15、75、135、207、267**，y 均为 5。非整数 DPI 下用实测实体中心加横向偏移 **−156、−96、−36、36、96** 得各左边，纵向中心减 33 得顶边。左右和上下边分别换算成物理像素，不逐项累加。图标自身、标签、透明边缘、分隔和放大部分不会扩张命中区。panel 按实体圆角命中，折叠半径 29，其他 26。宿主可另外绘制非命中阴影，透明边角务必放行。

在原桌面上保留左右图标列。启用 Orbit 时，预先把展开对话和 Dock 悬停范围交给 Orbit v2 避让。不可用时暂停环。切屏、失去桌面、DPI 改变时先撤旧命中，再测量并安放。详情见 [01 接线指南](bridge.md)。

## 复测

在本目录运行。构建及几何测试只依赖 Node.js。浏览器测试使用已有 Chrome / Edge 和 Playwright Core，默认也检查相邻项目已有的模块，可用 CHROME_PATH、PLAYWRIGHT_CORE 指定本机路径。录屏另需 ffmpeg。无需联网安装。

```powershell
node build.cjs
node --test geometry.test.cjs
node matrix.cjs
node verify.cjs
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\webview-test\smoke.ps1
node record.cjs
```

[几何回归](geometry.test.cjs)覆盖 7 组测试，含 60 个标准组合及 1,000 种不规则布局。[浏览器矩阵](proof/matrix.json)覆盖 1920×1080、3200×2000、3840×2160 的 75%、100%、125%、150%、200%，共 150 个界面和 1,905 次无障碍名称核对。[交互回归](proof/interaction.json)通过 demo.html 操作，并用隔离状态检查低动态、强制颜色、实色材质、录音转交和卸载。[原生离屏测试](webview-test/README.md)通过两个真实 WebView2 控制器加载上述成品。录屏只采集演示页，指针依据页面鼠标事件显示，无系统录音。

**待实机验证**　根启动器当前仍使用原宿主。未重启日常实例，未验证 Win+D、Explorer 右键与穿透、真实输入法、前台切换、不同 DPI 的物理多屏、Orbit v2 切层或真实模型与音频。75% 为浏览器模拟，现有宿主若限制缩放下限仍需 01 处理。
