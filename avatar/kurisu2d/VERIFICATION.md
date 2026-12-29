# 人物互动、表情与渲染验收

2026-12-26，正式包和隔离构建一致，14,259,913 字节，SHA-256 为 `281deda7741d929c926db58b8ffd2a857c2aa9c2370415299bbc63c592821e4c`。只在独立浏览器测试，未重新加载当前壁纸、挂载 Explorer 或控制用户鼠标。

[本地互动页](interaction.html) · [27 秒原速实录](preview/Interaction.mp4) · [十二张阶段画面](preview/Interaction-frames.png) · [演示页截图](preview/Interaction-demo.png) · [时间序列](preview/Interaction.json) · [事件契约](INTEGRATION.md)

## 录像与事件

独立浏览器加载正式 index.html，以真实时钟接收合成事件，原尺寸 1280 × 1024，静音。图标和准星仅叠加在录像上，字幕按页面位置合成。动画记录共 747 次连续绘制，视频包含 745 帧，原始编码时间跨度 27.026 秒。转码保留原间隔，最长间隔 136 毫秒。第一轮编码预热出现间断，未通过开头检查，延长预热后重新采集。

| 大致时间 | 可检查的反应 |
| ---: | --- |
| 1.30 秒、3.99 秒 | 视线先后看向两侧图标，移开复位 |
| 6.70 秒 | 靠近肩膀，注视和轻微笑意 |
| 7.80 秒 | 主动点击，短眨眼、点头、笑意消退后继续注视 |
| 9.95 秒、11.40 秒 | 倾听与思考 |
| 12.91 秒、15.87 秒 | 抬手讲解和关心 |
| 18.52 秒、20.71 秒、22.90 秒 | 得意、拒绝和稍带傲娇 |
| 25.69 秒 | 回到居中待机 |

[真实桥接脚本与模拟 WebView](preview/Interaction-events.json) 验证 shelf-hover、shelf-leave、orbit、靠近和点击。491 次绘制、3 次接受的点击，重复事件没有反复触发，暂停时不绘制，恢复后无残留回应，测试没有向宿主发消息。[演示页检测](preview/Interaction-entry.json) 验证页面内按钮、背景与人物点击区、两侧注视、连续换手。另通过[入口与尺寸检查](preview/Interaction-verify.log)、[手腕连贯性](preview/Interaction-wrist.json)、[中断](preview/Interaction-interrupt.json)和[节奏测试](preview/Interaction-presence.json)。真实桌面层尚需宿主将用户点击转发为 tap。

## 独立浏览器渲染资源

[原始记录](preview/Interaction-resources.json)。每段预热 1.2 秒，采集 3 秒绘制计数。主线程任务时间占比取自独立 Chromium 渲染器，包含预热。该数值不能代表整机 CPU、GPU 占用或完整内存。每种构图暂停 1.25 秒期间绘制次数均为 0，点击被拒绝，恢复后重新出帧。

| 视口与构图 | 动态画布 | 待机/说话挥手每秒绘制 | 主线程任务时间占比，待机/动作 | 动作结束 JS 堆 |
| --- | --- | ---: | ---: | ---: |
| 3840 × 2160 全身 | 887 × 2160 | 16.67 / 27.67 | 4.92% / 8.24% | 2.09 MiB |
| 3840 × 2160 半身 | 2592 × 2160 | 16.33 / 29.67 | 4.40% / 9.40% | 2.05 MiB |
| 3840 × 2160 近景 | 3840 × 2160 | 16.33 / 30.00 | 3.84% / 8.88% | 2.56 MiB |
| 1280 × 720 全身 | 296 × 720 | 16.33 / 30.00 | 4.14% / 6.98% | 2.22 MiB |

本次 4K 全身动作帧间隔第 95 百分位为 61.7 毫秒，未稳定到 30 帧。真实桌面负载和物理显示器呈现仍需宿主测量。

在本目录运行 `node tests/interaction-entry.cjs`、`node tests/interaction.cjs`、`node tests/interaction-clip.cjs`、`node tests/benchmark.cjs`。录制、资源采集建议单独运行。复用原有依赖，无新增模型。

---

## 上版归档 · 对话表情与自然待机

2026-12-26，正式人物包与隔离预览构建一致，14,251,671 字节，SHA-256 为 `06e4e048b634b9b62f570e4a9bf00ac4f261ce31a6fe69e27ba739beb6bca3b9`。本轮只更改人物模块，没有操作正在运行的桌面或挂载 Explorer。

[原速视频](preview/Dialogue.mp4) · [成片抽帧](preview/Dialogue-frames.png) · [逐帧记录](preview/Dialogue.json) · [六种近景](preview/Dialogue-sheet.png) · [离线演示](dialogue.html)

## 原速对话

用独立离屏 Chromium 运行正式 index.html?view=front&captions=1&fps=30，实时时钟派发三字段事件。按每次绘制完成的时间，记录人物画布、状态、动作、语气、眼睛中点和眨眼闭合量。纯色底与可见字幕按页面边界、文字和样式合成。只录人物页，不采集显示器、键鼠或音频。1280 × 1024 静音 H.264，保留帧时间，转码前后时间戳差为零。

| 大致开始时间 | 画面 |
| ---: | --- |
| 0 秒 | 待机，呼吸与眨眼 |
| 2.6 秒 | 倾听，抬眉和轻点头 |
| 4.6 秒 | 思考，目光偏移和眉毛不对称 |
| 7.2 秒 | 抬手说明，口型在标点处停顿 |
| 10.3 秒 | 关心，眉眼放松，头部偏转 |
| 13.2 秒 | 稍带傲娇，短暂侧视、脸颊微红 |
| 16.3 秒 | 挥手和收手，表情延后消退 |
| 19.3 秒 | 恢复待机 |

本次从第一条指令至结束约 21.92 秒，观察到 562 次连续绘制。录制按最接近预热结束的编码帧切入，成片 563 帧，时间戳跨度 21.881 秒。非待机区间 477 次绘制，平均 28.57 次/秒，最长间隔 101 毫秒。真实桌面挂载及 4K 运行稳定性仍待宿主测试。一次录制未通过预热边界检查，已重录并按相同标准通过。

## 独立检查

- [正式页与模拟宿主](preview/Dialogue-verify.log) 通过实际桥接脚本、状态、暂停恢复、口型优先、透明背景、横竖屏、奇数分辨率及 4K 缩放检查。目标图标使用匿名模拟数据。当前桌面实例未被刷新。
- [演示入口](preview/Dialogue-entry.json) 检查重定向、全部状态、字幕显隐、居中与第二轮循环。[表情取样](preview/Dialogue-sheet.json) 从同一正面角度选睁眼帧，仅用于对照表情。
- [计时逻辑](preview/Dialogue-motion.json) 使用固定种子和可控时钟。模拟 120 秒待机，检测到 29 次不同间隔的眨眼，脚部位移指令和抬臂指令均为零。另检查降低动态效果、状态衔接、句末合嘴和播放幅度优先。
- [双侧手腕](preview/Dialogue-wrist.json) 与 [中断收手](preview/Dialogue-interrupt.json) 覆盖两侧、重复状态、袖口连接和手指画布边界。手势与表情使用独立随机序列。
- [脚部检测](preview/Dialogue-feet.json) 两种画布读取模式分别检测 553 和 552 帧，预热后鞋底最大偏移均为 0 像素。

在本目录运行 `node tests/presence.cjs`、`node tests/dialogue-entry.cjs`、`node tests/expression-sheet.cjs` 和 `node tests/dialogue.cjs`。实录脚本自动避开同名产物。测试复用现有 Node、Playwright Core、Chromium、FFmpeg 及 ffprobe，没有新增运行依赖。

---

## 上版归档 · 随机左右手与居中动作验收

2026-12-26，使用 [正式入口](index.html) 和本机素材离线检查。运行包与隔离构建完全一致，共 14,244,850 字节，SHA-256 为 `786ad0b7e75d635b1b58696c723d316784754777662fec4ff1b566d2b113ec97`。上版结果保存在[手腕逐帧验收](VERIFICATION-wrist.md)。

## 原速录像

[上半身](preview/Both-close.mp4) · [4K 全身](preview/Both-4K.mp4) · [从成片抽出的九帧](preview/Both-contact.png) · [逐帧计时](preview/Both-clip.json)

独立的屏幕外 WebView2 窗口加载正式人物页、桌面 bridge.js 和 motion-check.js。只录制人物画布与纯色背景，使用真实时钟和页面自身随机选择，不采集用户屏幕。每次启动先做一轮不录像的动作，再原速录一轮。四轮均记录了每个动作选用哪只手，左右以画面方向为准。最后一轮既包含左右两侧，又没有超过 50 毫秒的动作间隔，故选取该轮完整演示。

| 录像轮次 | 抬手 | 接取和收纳 | 挥手 | 动作平均帧/秒 | 最长间隔 |
| --- | --- | --- | --- | ---: | ---: |
| [第 1 轮](preview/Both-take1.json) | 左 | 左 | 左 | 29.29 | 70.5 ms |
| [第 2 轮](preview/Both-take2.json) | 右 | 左 | 左 | 27.46 | 89 ms |
| [第 3 轮](preview/Both-take3.json) | 右 | 右 | 右 | 30.01 | 43.2 ms |
| [第 4 轮](preview/Both-trace.json) | 右 | 右 | 左 | 30.01 | 42.8 ms |

[第 4 轮启动后首次运行](preview/Both-cold.json)约 29.46 帧/秒，最长间隔 112.1 毫秒。录像中与首轮均有波动，不能保证一直达到 30 帧。尚未验证真实桌面挂载或长时间运行。

[编码记录](preview/Both-timing.json)中的两条无声 H.264 影片均长 10.18 秒、251 帧。将编码器启动预热段移除，保留待机降帧，无插帧或变速。3840 × 2160 原片与从 x=1216、y=0 裁切的 1280 × 1280 特写时间戳一致。动作区间合计 211 帧，平均 30.01 帧/秒，95% 间隔不超过 37 毫秒，最长 43 毫秒。全程站在中央，中心 x=1920。

## 左右与中断检查

[两侧动作对照](preview/Both-sheet.png)使用本地浏览器可控时钟拍摄。测试为复现两侧的不同情况而控制随机输入。单页连续选择左、左、右、右，验证新动作允许同侧重复。托物覆盖两侧的 preview、reach、store、stored、restore、return、clear 七个阶段，另测中途由右侧抬手切到左侧挥手，旧手先收回，再检查接取失败。两侧使用同一套 72 帧手腕与手指原稿，单独镜像手臂。左右肩线各自裁切，脸、头发和衣襟方向固定。

[手腕和画布边缘](preview/Both-wrist.json) · [中断与重复消息](preview/Both-interrupt.json) · [入口和模拟宿主](preview/Both-verification.log)

1920 × 1080 下两侧各检查 249 次绘制。三种动作的抬起和放下均显示了 10 个中间手型，腕部未检测到断开，指尖离画布边缘最近 8 像素。两侧的抬手和挥手在中断后都继续播放了 13 至 14 帧收回动作，期间没有改用另一只手。

模拟宿主 4K 半身测试的第一次带字幕挥手仅测得 10.75 次回调/秒，低于待机的 12.39，未通过调速断言。相同版本、相同条件重跑，待机 12.11、动作 30.74 次回调/秒，入口与宿主检查通过。此处计数为 1.25 秒内的浏览器回调，不能代替显示帧率。波动原因尚未确定。另已通过[图标悬停测试](preview/hover.json)，含两个方向、重复悬停和离开。

## 复测

本目录内运行，Chromium 测试使用本地 Playwright Core 与 Chrome 或 Edge。可通过 PLAYWRIGHT_CORE、CHROME_PATH 指定路径。

```powershell
node build.cjs --stage
node tests/hand-choice.cjs --stage
node tests/wrist.cjs
node tests/interrupt.cjs
node tests/verify.cjs
node tests/hover.cjs
node tests/native-clip.cjs --both
```

最后一项使用 ffprobe 比对本次归档的录像与动作记录，并核对每个动作只使用一侧。另行实时采集可用 [tests/wrist-preview.ps1](tests/wrist-preview.ps1)，需要本机桌面项目依赖、WebView2、FFmpeg 和 ffprobe。新一轮结果写入 preview/_wrist-host 下独立目录，trace.json 第 14 列按帧记录画面侧别。
