# 预览窗口内的人物悬停

[hover.js](hover.js) 仅在顶层 `https://amadeus.invalid/wallpaper.html` 且参数含 `preview=1` 时初始化。由 [Stage](../Stage.cs) 在页面创建时注入 [pointers.js](../../desktop-orbit/pointers.js) 和本脚本。无需重写角色包、添加本地网页映射或注册系统钩子。

预览画面待机时，将鼠标移到人物上，命中部分使用 `OrbitPointers.hover.css` 的矢量光标，首次进入出现约 260 毫秒的小光圈。切到减少动态效果时不显示光圈。缺少美术脚本时使用浏览器的手形光标。移出画面、按下按钮、失焦、暂停、切换构图和进入其他交互时清除本层反馈。原来的可信左击召唤逻辑由角色页独立负责。

## 命中与事件

- 只观察预览页内受信任的主鼠标移动。待机、无动作、归位、没有拾取物品时，按 `#actor` 的 CSS 边界和画布实际像素尺寸换算，只在 1×1 的独立采样画布读取透明度。阈值为 160/255，避开透明边缘和脚下阴影。无法读取就放弃命中。旧版静态 `#portrait` 图片没有此像素命中功能。
- 按[角色接口](../../avatar/kurisu2d/INTEGRATION.md) 在同页派发 `amadeus:hover`，参数为 `{targetId:"actor",normalizedX,normalizedY}`。坐标是整张客户区从左上到右下的 0 至 1，连续移动至少相隔 50 毫秒才采样一次，保留最新点。停止移动后不轮询。离开派发一次 `amadeus:leave`，同时取消排队中的采样。人物表情和视线由角色包决定。
- [现有图标层](../../desktop-orbit/orbit.js) 的 `#amadeus-orbit` 在独立的 Shadow DOM 中做命中和停留判断。它自行发送悬停、离开事件，本脚本只观察 `amadeus:orbit` 的 enter / leave 通知，不重复发送，也不干预图标层自己的样式。图标层单独设置的底层指针外观由该层管理。
- 其他图标层可在实际命中节点加 `data-amadeus-icon`，命中时调用 `window.amadeusHover.update(opaqueId,nx,ny)`，离开或卸载时调用 `window.amadeusHover.leave()`。该接口只管理图标，迟到的离开不会清掉人物反馈。标识以 ASCII 字母或数字开头，后续可加下划线或短横线，总长度 1 至 32，保留 `actor`。只传匿名编号，禁止传文件名、路径或标题。CSS 可用 `var(--amadeus-hover-cursor,pointer)`。同一图标只用一种发送方式。
- 无键盘监听、指针捕获、点击模拟、WebView 消息发送、网络请求或本地存储。状态仅供界面观察，不授权操作。脚本不改变系统光标设置，不挂载 Explorer。

## 验证

使用 `node --check desktop/wallpaper/hover.js` 检查语法。内存替身测试已覆盖来源、子框架和预览限制，2 倍像素换算，阴影排除，连续 1,000 次移动合并，图标交接及不重复派发，错误参数，离开清除，暂停、失焦和减少动态效果。测试未操纵真实鼠标或窗口。

宿主端到端检查可沿用 [WallpaperChecks](../WallpaperChecks.cs) 的离屏 WebView2 测试入口。只向本程序预览页派发 DevTools `Input.dispatchMouseEvent` 的 `mouseMoved`，不发送按键或点击。直接构造的 DOM 事件会因不可信而被忽略。

1. 等待 `document.body.dataset.ready === "true"`、`state === "idle"`、`action === "none"`、`motion === "home"`、`pickup === "clear"`。选择正面半身，先移到客户区宽度 50%、高度 35% 的位置，等候约 120 毫秒。
2. 读取 `document.body.dataset.pointerTarget`，预期为 `actor`。`pointerSamples` 是累计成功发送或观察到的悬停次数，字符串形式，无目标名称或坐标。`getComputedStyle(document.querySelector('main')).cursor` 在已注入美术脚本时应含 SVG。鼠标不移动时次数应保持不变。
3. 移到无图标的空白处，等候约 120 毫秒，预期为 `none`。有合成图标时，移到图标中心并等候约 180 毫秒，预期为 `icon`。再移回人物、移出或暂停，确认状态切换，输入框未唤起，聊天轮次与操作记录不变。

替身测试没有验证真实 WebView2 的光标绘制和人物视线变化。需要结合宿主与已接入悬停事件的角色包验收。
