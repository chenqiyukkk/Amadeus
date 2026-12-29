# 本地形象验证记录

2026-12-26，Windows。测试只使用项目内的页面和本机已有工具。普通浏览器测试由无界面的独立进程完成，关闭后释放。录制只取测试标签页画面，未采集桌面、麦克风或其他应用数据。

## 实际结果

| 检查项 | 结果 |
| --- | --- |
| Chrome 159.0.8154.113、Edge 159.0.4402.78 | `file://` 入口、四种状态、三种动作按时结束、错误参数拒绝、带 HTML 的字幕按字面显示、隐藏字幕、打断说话后不再绘制嘴部开合层均通过。浏览器离线，未观察到外部请求或 WebSocket |
| 透明与窄屏 | 960 × 600 经典背景截图完全不透明。360 × 640 透明模式中，约 50.7% 像素完全透明，46.4% 像素接近全不透明。窄屏无横向溢出。手动检查 [竖屏截图](preview/test-360.png) 的指尖和字幕 |
| 帧率控制 | `fps=12` 约 1.1 秒采样，Chrome 12.66、Edge 12.58 次绘制/秒。包含状态改变触发的即时刷新和窗口边界误差，仅用于验证节流 |
| 桌面消息 | 在离线 Chromium 中映射两个宿主入口并执行项目的 `desktop/bridge.js`。模拟 WebView2 的 15 → 30 → 0 → 15 帧请求，暂停后 450 毫秒绘制计数保持 9，恢复后增至 13。普通窗口模式 `?captions=0` 不重复显示字幕 |
| 宿主实测旁证 | 已复核桌面模块生成的 [普通窗口日志](../desktop/test-output/normal.txt) 和 [窗口截图](../desktop/test-output/normal-window.png)。WebView2 159.0.4402.78 加载本模块并记录 `listening:none → thinking:none → speaking:wave`，暂停、恢复和桌面子窗口字幕检查通过。这轮由桌面模块在屏幕外测试，形象模块没有操作真实桌面 |
| 动作预览 | 从 [demo.html](demo.html) 跳转到真实入口，控制浏览器时间取帧，记录待机、挥手、聆听、思考、抬手、点头全部六个阶段。检查了各阶段截图和透明全身图。FFprobe 检出一条 H.264 视频流，1024 × 640，20 帧/秒，210 帧，10.5 秒。FFmpeg 全片解码无错误 |
| 素材 | 两份 PNG 与用户指定的旧文件 SHA-256 完全一致。详见 [来源清单](DEPENDENCIES.md)。无运行时下载 |

人工查看时发现旧桌宠放大后的手指边缘、闭眼残留与窄屏裁切问题，已修整对应轮廓、眼睑和构图。现有画质仍受原始像素限制。未验证正式原作高分辨率图、真实语音对口型、长时间 GPU 功耗、真实 Explorer 挂载或登录自启。后台集成测试的帧回调计数不能代表所有屏幕和设备的实际 GPU 帧率。

## 复测

从项目根目录运行。使用本机现有 Node.js 和 Playwright Core。可通过 `PLAYWRIGHT_CORE` 指定模块目录，通过 `CHROME_PATH` 指定浏览器。没有这两个变量时使用正常模块解析和常见浏览器路径。本机复用已有工具的命令如下。

```powershell
$env:PLAYWRIGHT_CORE = Join-Path $PWD 'node_modules\playwright-core'
node avatar/tests/browser.cjs
node avatar/tests/host.cjs
```

`host.cjs` 需要同级桌面模块。录制另需系统已有的 FFmpeg 和 ffprobe。以下命令会更新本模块 `preview/` 中的同名演示文件。

```powershell
node avatar/tests/record.cjs
ffprobe -v error -show_entries stream=codec_name,width,height,r_frame_rate,duration,nb_frames -of json avatar/preview/actions.mp4
ffmpeg -v error -i avatar/preview/actions.mp4 -f null -
```

手动验收时先打开 [待机入口](index.html) 停留数秒，检查呼吸及随机眨眼。再打开 [动作演示](demo.html)，观察手腕往复和抬手停留的区别、眼神和字幕变化。用 [集成示例](README.md) 的两条指令先开始说话，再中断回待机，核对嘴部、字幕和手臂归位。关闭标签页即可停止。
