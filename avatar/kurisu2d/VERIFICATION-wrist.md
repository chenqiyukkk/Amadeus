# 居中人物与手腕逐帧动作验收

2026-12-26 本机离线验证。[正式入口](index.html) 使用的 bundle.js 与隔离构建一致。长度 14,242,551 字节，SHA-256 为 `e45c12bdd6fd805a6f271630b3c995ee6cca47b1dcca24eb9d26d6d55ed21285`。已核对[美术包](../../art-review/Kurisu-2D-Hands/manifest.json)的 6 组 72 帧。部分端点和放松姿势共用图像，去重后为 62 张手部图，另有 4 张基础图。手部在加载时拼为四张图集。

## 本机 4K 实时预览

[原速全景](preview/Wrist-4K.mp4) · [原速上半身](preview/Wrist-close.mp4) · [抬手与放下半速特写](preview/Wrist-detail-half.mp4) · [录像细节分解](preview/Wrist-detail-contact.png)

在独立的 Windows 屏幕外窗口中运行 WebView2 159.0.4402.78。使用人物正式页面和桌面项目的 bridge.js、motion-check.js，按真实时钟触发抬手、原地托物与收纳、挥手。将动态画布按原始位置合成在 3840 × 2160 纯色底上。全程正面、中心 x=1920、无走动。没有挂载到 Explorer，未验证真实桌面负载、物理显示器呈现帧率及长时间运行。

先测一次启动后的完整动作，再录制同一组动作。下表按连续动作区间分别计算，不计两次动作间的低帧率待机。两轮均保留原始计时。首次运行仍有 3 个超过 50 毫秒的间隔，其中两个在抬手段。

| 统计范围 | 动作帧数 | 平均帧/秒 | 95% 帧间隔上限 | 最大间隔 |
| --- | ---: | ---: | ---: | ---: |
| [首次运行，未录像](preview/Wrist-cold.json) | 208 | 29.43 | 37 ms | 118.5 ms |
| [预热后，录像中](preview/Wrist-trace.json) | 215 | 29.98 | 37 ms | 38.4 ms |
| 原速 MP4 抬手与放下 | 73 | 30.01 | 37 ms | 38 ms |
| 原速 MP4 托物与收纳 | 74 | 29.97 | 37 ms | 37 ms |
| 原速 MP4 挥手 | 68 | 29.98 | 37 ms | 39 ms |

[成片复核](preview/Wrist-clip.json) · [录制时间戳与版本](preview/Wrist-timing.json)。两份原速 MP4 均为静音 H.264，10.148 秒，253 帧。去掉编码器启动预热，保留实际间隔，未插帧。上半身从全景 x=1216、y=0 裁剪 1280 × 1280。两片播放时间戳逐帧一致，动作合计平均 29.986 帧/秒，最长间隔 39 ms。半速片单独取全景约第 0.4 至 3.7 秒的 416 × 896 区域，将帧间隔延长一倍，专供观察手指。

## 浏览器检查

- [腕部连续性](preview/wrist.json) 使用浏览器可控时钟，在 1920 × 1080 下共检查 249 次绘制。抬手、挥手、托物的抬起和放下阶段各观察到 10 种中间手型，另有两端姿势。袖口与手腕连接、皮肤覆盖及侧边裁切检查均通过。这些测量不能判断动作是否自然。
- [腕部逐帧采样](preview/Kurisu-wrist-sheet.png) · [手臂动作分解](preview/Kurisu-arm-sheet.png) · [全身抬手](preview/Kurisu-explain-4K.png) · [半身抬手](preview/Kurisu-raise-4K.png) · [接取](preview/Kurisu-offer-4K.png) · [收纳](preview/Kurisu-stow-4K.png)。分解图来自运行时采样。实际手指使用逐帧图，袖口、前臂和手腕分别旋转，收手有独立序列。没有模拟逐指抓住图标。
- [入口验证](preview/verification.log) 覆盖本地文件、宿主桥接脚本与模拟 WebView 消息、透明背景、口型、暂停恢复、尺寸与缩放、原地接取、取消与失败。另测了[合成图标悬停与离开](preview/hover.json)。
- [双脚稳定性](preview/feet.json) 在两种画布读取设置下分别检查 551 和 552 帧，预热后的脚部区域变化为零。[中断与收手](preview/interrupt.json) 验证抬手和挥手中途结束时均经过收回动作，最终恢复待机。

## 复测

本目录运行。浏览器使用本地 Playwright Core 与 Chrome 或 Edge，可设置 PLAYWRIGHT_CORE 和 CHROME_PATH。成片复核需要 ffprobe。

```powershell
node build.cjs --stage
node tests/verify.cjs
node tests/feet.cjs
node tests/interrupt.cjs
node tests/hover.cjs
node tests/wrist.cjs
node tests/hand-detail.cjs
node tests/arm-sheet.cjs
node tests/render.cjs --stills
node tests/native-clip.cjs --wrist
```

最后一项只读检查本次归档的原速录像和对应记录。另行采集可运行 [tests/wrist-preview.ps1](tests/wrist-preview.ps1)，需本地 WebView2、桌面项目的运行依赖、FFmpeg 及 ffprobe。新采集写入 preview/_wrist-host 下单独目录，应使用同一批次的时间戳与视频。
