# 可选三维入口

**13:05 更新**　默认纯色、全身、居中。宿主仅需打开 `/kurisu3d/index.html?preview=1`。单独近景加 `&view=close`，固定半身加 `&view=bust`，自由行走加 `&walk=free`。可选 `&bg=dusk` 恢复旧背景。保留宿主原有的 `amadeus:state`、`amadeus:pickup`、`amadeus:viewport`，不向字幕里加控制字符。

建议宿主桥接把 `{type:"walk",mode:"target",x:0.25}` 转发为页面事件 `amadeus:walk`，detail 仅含 `{mode:"target",x:0.25}`。x 是人物站位中心在视口内的水平比例，受安全边距约束。mode 还可为 `center` 或 `free`，这两种无需 x。目标模式到站后观察 `document.body.dataset.walk === "at-target"`，再发送原有拾取阶段。操作结束的 store、return、restore 或 clear 自动触发回中。独立位置请求可发 `center` 返程。观察 `dataset.walk` 的 idle、walking、at-target、returning 与 `dataset.centerX`。切换走动时使用全身取景。

WebView2 已把 `avatar/` 映射到 `https://amadeus.invalid/`。可选 URL 为 `https://amadeus.invalid/kurisu3d/index.html`。宿主为该 URL 返回 `avatar/kurisu3d/index.html`，保持 URL 带子目录，允许同目录的脚本、CSS 和 runtime/ 资源。现有入口和 desktop/ 均未修改。原入口仍是默认选项。

- 普通窗口可加 `?captions=0`，桌面可加 `?view=full`，近景可加 `?view=close&quality=lab`。透明合成用 `?bg=transparent`，无常驻输入区。传入 `?preview=1` 时仅信任用户亲自点击角色范围，向宿主发送字符串 `summon` 请求输入。宿主需把该 URL 加入自己的可信检查。
- 保留 desktop/bridge.js 的消息派发和帧率控制。加载完成后异步轮询 `document.body.dataset.ready`。值为 `"true"` 可用，`"false"` 或 `window.__amadeusStageFault` 为失败。建议首次加载给 15 秒，失败时由宿主重新选用原本的 sprite 页面，不移交任何文件或系统权限。
- 交互入口仍为 `amadeus:state`，detail 严格为 `{state,action,text}`，状态和动作枚举保持原样。沿用 `amadeus:viewport` 的物理像素 `{w,h}`，以及 `amadeus:pickup` 的 `{phase,shortcut}`。phase 为 clear、preview、reach、store、stored、return、restore。页面只做视觉反馈，不发起文件操作。DOM 观测字段沿用 `pickup,itemVisible,grasp,settled` 和 `state,action`。
- 两份独立的绑定版放在 [Lite](runtime/Kurisu-Rig-Lite.glb) 与 [Lab](runtime/Kurisu-Rig-Lab.glb)。供其他本地模块复用，勿对外分发。保留骨骼和表情形态键，无预烘焙动作。浏览器入口读取原始 GLB 的离线字节副本，在运行时生成相同绑定。不要再对导出的带骨骼模型重复执行 rigModel。
