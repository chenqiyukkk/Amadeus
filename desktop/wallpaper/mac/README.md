# Amadeus 预览菜单

从项目根目录的 [Start-Amadeus.cmd](../../../Start-Amadeus.cmd) 打开本地二维预览。点击左上角 Amadeus 查看常用操作，右上角放大镜打开提问面板。鼠标移到屏幕底边中央会显示快捷栏，移开 250 毫秒后收起。面板外的点击照常交给人物或环绕图标。按 Esc、切走窗口、暂停预览或呼出原生输入框会收起面板。

- 顶部高 27 CSS 像素，显示本机星期和时间。只有全身模式且视口高度达到 860 CSS 像素时才连接左右两端的背景。半身及小窗口保留中央透明区，人物位置、画布分辨率和鼠标坐标保持原样。
- 操作面板默认最大宽度 718 像素，侧栏 166 像素，工具栏 43 像素。三个圆钮依次关闭面板、收至快捷栏和切换大小。需要调整环绕项目或返回调试窗口时，请使用任务栏托盘。
- 提问面板最大宽度 570 像素，按钮调用现有原生输入框。文字示例只作提示。页面不接收文本、语音和文件列表，也不能执行查询或批准操作。
- 时钟按分钟更新，暂停或隐藏时停止。无逐帧定时器、全屏滤镜或新画布。遵循减少动态效果和减少透明度偏好。

## 接入范围

[Stage.cs](../../Stage.cs) 在本地二维预览创建文档时先将 [shell.css](shell.css) 作为 JSON 编码的字符串赋给 `window.amadeusMacCSS`，再注入 [shell.js](shell.js)。脚本只在带 WebView2 桥的顶层 `https://amadeus.invalid/wallpaper.html` 且 `preview=1` 时启用。宿主不得在被动 WorkerW 页面注册此脚本。

独立的 `#amadeus-mac` 使用开放 Shadow DOM。宿主节点不接收指针，静止时只有顶栏两侧和底部中央高 8 像素的区域响应。展开时也只增加实际显示的面板或快捷栏。面板内的点击停止冒泡，避免同时触发下方人物。外部点击只收起菜单，保留原有事件。

只有当前文档可见且有焦点、用户直接单击按钮且未按修饰键时，脚本才向 WebView2 发送下列固定字符串。宿主仍需校验页面、前台窗口、会话和暂停状态。页面不接受动态动作参数。

| 消息 | 用途 |
| --- | --- |
| `summon` | 打开现有输入框 |
| `mac.full` | 全身居中 |
| `mac.front` | 正面半身 |
| `mac.folded` | 抱臂半身 |
| `mac.orbit` | 切换虚拟环绕图标 |
| `mac.pause` | 暂停预览，可从任务栏托盘恢复 |

## 复验与截图

在现有隔离预览中检查 `window.amadeusMac` 和 `document.getElementById('amadeus-mac').dataset.state`。调用 `window.amadeusMac.test('close')`，依次换为 `'dock'`、`'finder'` 和 `'search'`，每次等待约 150 毫秒即可截图。有效切换返回 `true`，不认识的名称返回 `false`。`window.amadeusMac.hide()` 只收起浮层。上述接口均不发送宿主消息。

宿主可在隔离 WebView 中按以下方法取得命中点，使用视口内 CSS 像素。快捷栏唤起点为 `(innerWidth / 2, innerHeight - 3)`。

~~~js
const shadow = document.getElementById('amadeus-mac').shadowRoot;
function center(selector) {
  const r = shadow.querySelector(selector).getBoundingClientRect();
  return { x: r.left + r.width / 2, y: r.top + r.height / 2 };
}
center('header [data-ui=finder]');
center('.finder-panel [data-ui=search]');       // 先打开操作面板
center('.search-panel [data-post=summon]');    // 先打开提问面板
~~~

核对 [MacChecks.cs](../../MacChecks.cs) 中的独立预览检查。脚本调用 `.click()` 应保持提问面板打开。真实单击才可呼出输入框。测试时用合成环绕图标，核对聊天次数、文件和应用打开次数没有增加。检查全身、正面和抱臂视图的头顶留白，以及空白处鼠标和人物悬停反馈。此目录独立检查仅完成 `node --check desktop/wallpaper/mac/shell.js` 和静态接口核对，窗口截图及实际交互以宿主验收记录为准。

## 来源与依赖

参考 [3.3 界面说明](../../../integration/cloud-v3.3/source/Integrated/UI.md) 与同目录 `ui/` 的布局尺寸和视觉层级。代码和 SVG 路径独立编写，无复制原包脚本、商标、图形或素材。未引入新的第三方依赖、网络请求、文件权限或系统设置。运行时沿用[宿主依赖和许可证](../../DEPENDENCIES.md)。
