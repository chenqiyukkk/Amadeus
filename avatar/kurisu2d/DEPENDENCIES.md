# 依赖和素材许可

## 用户指定的本地素材

五张基础图来自 [Kurisu-2D](../../art-review/Kurisu-2D/README.md)，路径和校验值见 [共享清单](../../art-review/Kurisu-2D/manifest.json)。构建脚本会逐张核对 SHA-256。图稿在运行时拆成 Canvas 局部图层。原图保留在个人美术包内。

| 包内相对路径 | 使用范围 |
| --- | --- |
| portrait/front.png | 正面头发、脸部、虹膜、颈部、衬衫与大褂上身 |
| portrait/folded-arms.png | 抱臂替换姿势 |
| art/hands.png | 手部补绘的原始参考，保留给旧图标演示入口兼容用，未嵌入当前包 |
| art/jacket.png | 经典常服前视、侧向和静止立姿的参考及局部图层 |
| references/tv/tv-03-lab-side.png | 白大褂侧身的比例参考和独立步态研究，未嵌入当前包 |
| art/mouth.png | A、I、U、E、O 口型图块 |
| references/tv/tv-02-lab-front.png | 下摆、自然垂落的手臂、腿和鞋，匹配正面立绘的颜色和腰线 |
 
斜侧面参考 [Kurisu-2D-Walk](../../art-review/Kurisu-2D-Walk/manifest.json) 的 `poses/three-quarter-left.png`。转身由 `turn-head.js` 和 `turn-body.js` 按角度绘制，运行时省去斜侧面与正侧面整幅图。桌面包共五张主体图和三张手部图集。备用包保留五张主体图与原始手部序列。

新增手部图来自 [Kurisu-2D-Hands](../../art-review/Kurisu-2D-Hands/manifest.json)。本项目美术以原手板与既有动作截帧为对照，用分指矢量轮廓绘制局部动作并导出 512 × 512 透明图。point、wave、offer 的抬起和放下各有一套序列。六组共 72 帧，跨组相同的起止手型共用图像，实际嵌入 62 张手部 PNG。每帧校验值与时长见 [素材记录](hand-frames.json)。使用范围同原稿，仅限用户本机预览。

共享包将 portrait 和 art 标为 AI 辅助的非官方补绘。T02 是包内已有的 [白大褂设定参考](https://steinsgate0-anime.com/#character)，出处和对照记录在 [sources.csv](../../art-review/Kurisu-2D/references/sources.csv)。原作角色及原图权利归相应权利人，未核实商业使用或再分发授权。仅供用户本地私人测试。bundle.js 含完整 PNG 数据，私有预览、缓存、截图和录屏同样不能当作开源素材发布。未使用动画原音、声音模型、第三方角色模型或外部在线资源。

## 代码及工具

运行时使用浏览器自带 Canvas 2D、Path2D、DOM 和 requestAnimationFrame。脚本由本项目编写，无第三方运行时库，项目代码许可由所有者确定。没有引入 Cubism SDK 或其运行库。相关上游调研见 [项目记录](../../research/avatar.md)。

| 工具或项目 | 用途和许可 |
| --- | --- |
| Node.js 24.12.0 | 本机构建与自动测试，MIT 为主，第三方条款见 [LICENSE](https://github.com/nodejs/node/blob/v24.12.0/LICENSE) |
| Playwright Core 1.56.1 | 仅用于无界面浏览器验收，复用本机已有副本，[Apache-2.0](https://github.com/microsoft/playwright/blob/v1.56.1/LICENSE) |
| Chrome、Edge、WebView2、系统字体 | 用户环境提供，各自条款适用。离屏录制工具将项目 desktop/bin 中的 WebView2 SDK 组件及随附许可、NOTICE 一并复制到隔离测试目录。它们不会写入人物包 |
| FFmpeg 与 ffprobe 8.1 | 仅在本机编码和检查无声演示。本机含 libx264 的构建为 GPL-3.0-or-later，未附带任何二进制或库，见 [许可说明](https://ffmpeg.org/legal.html) |
| desktop、desktop-orbit | 仅在集成测试中按项目路径读取已有桥接、预览指针和环绕图标模块。未复制到 bundle.js。图标联调画面使用测试脚本绘制的匿名图标，未采集用户文件或桌面图标 |
