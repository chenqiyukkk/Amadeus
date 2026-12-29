# 离屏底图检查

本次 [WebView2 检查记录](check.txt) 里的宿主页背景为 **#3C5569**。页面 `body` 的计算颜色为 `rgb(60, 85, 105)`，`field` 中心像素透明，图像两侧每 20 像素采样只得到同一种颜色。原生样式和本次离屏渲染结果一致。浅色波纹与暮色场景用于对照材质效果，未改动日常壁纸。

| 产物 | 画面来源 | 左右采样色数 |
| --- | --- | ---: |
| [scene-host.png](../.work/scene-host.png) | [二维入口样式](../../avatar/kurisu2d/style.css)，保留原样 | 1 |
| [scene-light.png](../.work/scene-light.png) | [自有波纹](../../design-system-v1/tidal.svg)，铺满视口 | 5,031 |
| [scene-busy.png](../.work/scene-busy.png) | [暮色背景](../../desktop/wallpaper/dusk.png)，居中等比裁切 | 9,652 |

三张 PNG 均为 3200 × 2000，使用同一冻结的全身待机帧。已查看三张缩略图，人物头脚完整，未出现字幕、操作控件或调试文字。采样色数用于识别空画面及背景差异，可能随渲染器略有变化。

## 构图和取图边界

- 采用 [Stage.cs](../../desktop/Stage.cs) 中原生二维壁纸的完整虚拟地址和装载顺序。离屏页面使用 [index.html](../../avatar/kurisu2d/index.html)、同目录样式和已有角色包 `bundle.js`，注入 [bridge.js](../../desktop/bridge.js) 及 [NativeLayout.js](../../desktop/NativeLayout.js)。工具只读取项目白名单文件，拒绝外部页面资源、设备授权及下载。
- WebView2 的栅格缩放为 2，CSS 视口为 1600 × 1000。为便于对照，假设全屏可作工作区，保留 [DesktopChrome.Interior](../../desktop/DesktopChrome.cs) 顶部 32 和底部 104 个 CSS 像素。按指定目标选择大号人物，调用 `amadeusLayout.set(80,'center',[0,64,0,208],true)`。未读取或模拟额外任务栏高度。
- 实测人物中线在物理横坐标 1600，头顶约 137，脚底约 1518，占屏幕高度 69.09%。人物画布的横向范围约为 1292–1907。若按 [NativeInteraction.cs](../../desktop/NativeInteraction.cs) 的 38% 半宽计算，供原生布局避让的横向范围为 1366–1834。
- 通过 `CapturePreviewAsync` 仅取工具的 WebView2 内容。控制器父窗始终隐藏，程序未接触系统桌面像素、Explorer、个人应用、对话服务或日常实例。此次核对范围是当前磁盘源码及同一页面的离屏输出。实际运行实例可能保留启动时的另一版资源快照，未核验其画面。人物素材使用范围沿用[原项目说明](../../art-review/Kurisu-2D/README.md)，仅供本地验收。

## 复现

在项目根目录执行以下命令。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\design-system-v2\backdrop\render.ps1
```

[运行脚本](render.ps1) 用系统 .NET Framework 4.8 x64 编译 [C# 5 源码](Backdrop.cs)，仅本工具复用 `desktop/bin` 中的 WebView2 Core 和 Loader。需已安装 WebView2 Runtime 和已有二维角色包。编译、浏览器用户目录及临时输出放入本目录新建的 `trial-<随机编号>`。成功后更新表中三张图片和 `check.txt`，最后清理本次临时目录。仅核对编译时可附加 `-BuildOnly`。

## 单独复测宿主的玻璃底图

使用下面的命令可保留现有三张 3200 × 2000 全景图，仅更新 [samples.txt](samples.txt) 和三张 640 × 400 画布样本。取样使用一次新的屏外待机帧，因此与已保存的全景图可能有轻微姿态差异。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\design-system-v2\backdrop\render.ps1 -SamplesOnly
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\design-system-v2\host\verify.ps1 -Samples
```

[Backdrop.cs](Backdrop.cs) 读取 [DesktopGlass.cs](../../desktop/DesktopGlass.cs) 的 `capture` 字符串，在相同虚拟地址下执行原脚本。保留原先的画布缩放、人物合成与模糊参数。第二条命令还会比较实际编译出的字符串和 WebView2 接收脚本的 SHA-256，再逐张校验 PNG 摘要。详情见 [01 适配器复测](../host/README.md)。

| 取样 | 此次卡片内侧的采样色数 | 输入边界 |
| --- | ---: | --- |
| [当前宿主](../.work/host-sample.png) | 1 | 未改页面。当前 `body` 底色为 #3C5569，`field` 中心透明，人物在另一张自有画布上。 |
| [浅色对照](../.work/light-sample.png) | 411 | 只在隔离页面把项目自有的 `tidal.svg` 铺满 `field`。 |
| [暮色对照](../.work/busy-sample.png) | 3,727 | 只在隔离页面把项目已有的 `dusk.png` 等比放大或缩小，居中裁切到 `field`。 |

原采样脚本只读取 `body` 的背景色和两个自有画布。单独修改 CSS 背景图片无法让该脚本读到纹理，所以对照实验明确改变隔离页面的 `field` 像素。三次取样均在同一帧完成。色数来自 640 × 400 样本中横坐标 405–563、纵坐标 96–238 按 2 像素步长采样的独立颜色数，用于区分底图差异。未捕获真实桌面或修改生产壁纸。
