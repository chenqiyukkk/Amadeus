# Amadeus v0.3 · 互动壁纸验收

2026-12-26，本机 Windows x64 10.0.26300，WebView2 159.0.4402.78。**普通窗口的壁纸画面、临时输入、本地回复和原生 4K 离屏输出已通过。当前机器有 Wallpaper Engine 运行，未实际挂载 Explorer。** 没有更改已有壁纸、桌面布局、登录项、显示缩放或系统策略。所有窗口测试均在虚拟屏幕外，未模拟真实键盘或移动系统鼠标。

[启动预览](../Start-Amadeus.cmd) · [打开调试界面](../Start-Amadeus-Debug.cmd) · [4K 待机](test-output/wallpaper-4k.png) · [4K 挥手与字幕](test-output/wallpaper-reply-4k.png) · [竖屏](test-output/wallpaper-portrait.png) · [十秒演示](test-output/wallpaper.mp4) · [验收日志](test-output/night-wallpaper.txt)

![普通构图](test-output/wallpaper-preview.png)

## 操作与退出

- 双击主入口会在所选小屏上打开带系统标题栏的普通预览，画面中没有常驻工具栏、输入框、标志或状态提示。预览与桌面层使用同一组渲染文件。当前默认使用本机模拟对话服务，记忆沿用用户此前的选择。没有调用 GPT、Luna、联网语音或付费服务。
- 在预览里点人物区域，或用 Alt + Shift + A、托盘左键打开[临时输入](test-output/wallpaper-input.png)。回车发送。失焦或 Esc 清空未发送草稿并收起。快捷键冲突时只保留托盘。右键托盘可以输入、打断、暂停或恢复、返回调试窗口、退出。预览窗口还可用 × 或 Alt + F4 退出。
- 要更换屏幕、连接本机服务、管理记忆、查看和确认文件操作，先返回调试窗口。预览中发送桌面助手指令会返回原生预览与确认流程。真实挂载期间只提示先返回调试窗口。调试窗口的 **选项 → 壁纸预览** 可切回。只允许一个普通实例。
- **真实桌面层**需要从调试窗口显式选择屏幕并确认。设计为挂到已有桌面图标下方，收起主窗，不显示浮动桌宠。桌面层不监听点击，只支持托盘或快捷键。暂停时隐藏自有图层，恢复时显示。退出或切回调试时释放输入框、快捷键、托盘和自有图层。
- [只读预检](../research/wallpaper-v03.md) 检测到了一个 wallpaper64 进程。手动和旧登录配置共用 [Shell.cs](../desktop/Shell.cs) 的冲突检查。检查失败、发现已知壁纸程序或找不到合适图层即停止，不发创建 WorkerW 的私有消息。挂载后每 750 ms 检查图层、屏幕和前台全屏覆盖，另每约 5 秒检查已知壁纸程序。未知第三方程序仍可能漏检。没有尝试共存或替其他程序调整设置。

## 渲染与模型

[壁纸页面](../desktop/wallpaper/wallpaper.html) 通过固定白名单加载本地脚本和图片。[宿主](../desktop/Stage.cs) 把 Win32 视图的客户区像素通过 `amadeus:viewport` 传给渲染器。程序以每显示器 DPI 感知方式运行。布局尺寸使用 CSS 像素，背景画布按实际物理宽高分配，防止奇数分辨率产生一像素误差。旧调试页继续使用较小画布。背景构图等比覆盖屏幕，超宽或竖屏会有不同裁切。

[场景](../desktop/wallpaper/scene.js) 将夜景、灯光与演员分层。静态底图只在实际像素尺寸变化时重画，局部刷新塔灯、灯下尘埃和热气。人物使用原有呼吸、眨眼、视线、口型、头部和手臂动作，添加暖侧光与冷色阴影。4K 时人物活动画布 1329 × 2160。待机回调目标 12 次/秒，互动目标 30 次/秒，暂停时停止回调并请求挂起。字幕在收到回答后浮现，在状态结束后淡出并清空。

**4K 描述最终输出。** [无人研究室底图](../desktop/wallpaper/dusk.png) 由内置图像生成工具生成，源分辨率为 1672 × 941。[来源与完整提示词](../desktop/wallpaper/ART.md) 已保存。简化人物沿用原有 1205 × 1306 立绘和 2172 × 724 动作图，人物实际有效像素更少。两者都存在放大。未更换高精度建模包，没有把静态模型计作已绑定动画。

后续换模需先核对用户选定的外观与素材许可，再验证透明边缘、分层遮挡、各动作及缩放。当前接入点为 [player.js](../avatar/player.js) 中的素材加载、尺寸检查和 `buildPortrait(base,wave)`，由 [portrait.js](../avatar/portrait.js) 返回 `draw(context, pose)`。替换比例、骨骼或渲染器时同步调整场景定位和拾取手部坐标。上游仍只接收 `amadeus:state` 和独立的拾取阶段信号。预览页反向只允许固定 `summon` 消息，不能提交文字、执行指令或获取服务凭证。

## 像素、性能与限制

[尺寸检查](../desktop/WallpaperScaler.cs) 同时验证 WebView HWND 客户区、控件尺寸、CSS 视口、设备像素比、完整背景画布和截图解码尺寸。Windows 将普通外窗边框限制到 3230 × 2030，离屏子视图完成布局后实际客户区是 3840 × 2160。使用 WebView2 CapturePreviewAsync 原样保存 PNG，未对截图进行放大。此观测不能替代物理 4K 显示器上的观感和性能测试。

| 实测环境 | CSS 视口 | 有效像素比 | 实际画布 |
| --- | --- | --- | --- |
| 普通预览 | 1056 × 594 | 2 | 2112 × 1188 |
| UHD，WebView 缩放 50% | 3840 × 2160 | 1 | 3840 × 2160 |
| UHD，WebView 缩放 75% | 2560 × 1440 | 1.5 | 3840 × 2160 |
| UHD，WebView 缩放 100% | 1920 × 1080 | 2 | 3840 × 2160 |
| 奇数宽高 | 897 × 506 | 2 | 1793 × 1011 |
| 竖屏 | 540 × 960 | 2 | 1080 × 1920 |

真实系统窗口 DPI 始终为 192，测试改变独立 WebView2 的 ZoomFactor 后恢复原值。未更改 Windows 缩放设置，未实测跨显示器拖动或热插拔。

| 阶段 | 秒 | rAF 回调/秒 | 整机 CPU | 专用内存 |
| --- | ---: | ---: | ---: | ---: |
| 普通预览待机，截图前 | 2.15 | 12.11 | 0.76% | 587.5 MiB |
| 4K 待机，截图前 | 3.65 | 12.06 | 0.32% | 785.4 MiB |
| 4K 缩放恢复后待机 | 2.14 | 12.13 | 0.36% | 736.3 MiB |
| 4K 文字回应 | 1.55 | 30.98 | 1.22% | 805.9 MiB |
| 4K 暂停 | 2.14 | 目标 0，已挂起 | 0.15% | 797.9 MiB |

取宿主、本机服务和自有 WebView2 共 7 个进程的 CPU 时间差，按 24 个逻辑处理器归一化，内存为采样末尾的专用字节合计。短时回调计数受采样边界影响，不能代表 GPU 呈现帧率。暂停会保留大部分内存，尚需优化。未测显卡负载、显存、长期功耗、物理多屏、4K 60 fps 或真实全屏游戏。

## 验收记录

在根目录运行。省略 `--record` 可跳过视频编码。录制只取自有 WebView2 和输入框，按真实位置合成，不截图其他程序。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\desktop\build.ps1
.\Start-Amadeus.cmd --verify-wallpaper --record
.\Start-Amadeus.cmd --verify
.\Start-Amadeus.cmd --verify-actions
```

- [壁纸验收代码](../desktop/WallpaperChecks.cs)在普通窗口离屏预览。只向自有 WebView 渲染器发点击事件，人物区域唤起输入框，背景点击无响应。调用与托盘、快捷键相同的回调和输入框失焦处理，确认草稿清空且没有发请求。输入中文后真实 loopback 返回挥手与字幕，随后字幕消失。另验证打断、暂停恢复、调试界面切换和文件指令分流。未注册真实全局快捷键，未实际点击系统托盘或切换用户的前台焦点。
- [演示文件](test-output/wallpaper.mp4)为 1600 × 900 静音 H.264，十秒 300 个编码帧，首次采样 171 帧，以实际时间戳重复最近样本。已完整解码并检查[逐秒画面](test-output/wallpaper-strip.png)。[加入人物点击测试后的复测](test-output/wallpaper-ddd2a1ed5a844e65812aa4bb7ecb6657.mp4)采样 178 帧，最大间隔 83 ms。[编码检查](test-output/night-wallpaper-video.json)与[进程退出](test-output/night-wallpaper-processes.txt)通过。复跑保留已有视频，新文件追加随机编号。
- [调试角色页](../desktop/test-output/normal.txt)和[占位页](../desktop/test-output/placeholder.txt)分别通过。自有离屏 Win32 父子窗口的样式、范围、内嵌网页、字幕和可逆隐藏恢复通过，覆盖判断使用合成边界。**未验收真实 WorkerW 图层、桌面图标点击穿透、真实游戏自动暂停、Explorer 重启、登录自启。**
- [本地记忆、打断与字幕](test-output/first-start.txt)、[重启召回与异常回退](test-output/restart.txt)、[桌面助手](test-output/actions.txt)全部回归通过。另复测离线浏览器角色页与宿主桥、12 项服务集成。未启用语音识别、原声、云端聊天、真实文件移动或删除。

