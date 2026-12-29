# Amadeus · 原生清透对话框

**[打开原生预览](preview/Preview.cmd)**　·　[同画面对照与高清截图](proof/index.html)　·　[01 接入步骤](host/README.md)　·　[设计依据](Apple.md)

在资源管理器双击 `preview\Preview.cmd`。这个入口编译并打开独立的 WinForms 预览。F1–F3 分别切换浅色波纹、暮色与当前宿主底图。F4 轮换清透、柔雾和高对比。F5 跳到双语长文，Esc 收起或展开。回车提交本地示例，等待时可取消。鼠标拖动选择文字，Ctrl+A 全选，Ctrl+C 复制。退出预览即丢弃输入。

**建议优先使用清透与浅色波纹。** 当前宿主人物右侧是纯色 `#3C5569`。在这片区域上，透明材质只能保留蓝灰和细小的边缘高光。要得到有层次的磨砂，01 需要让当前壁纸与采样脚本读到同一张项目自有底图，例如将 [tidal.svg](../design-system-v1/tidal.svg) 绘入 `field`。单独设置 CSS 背景图片无法进入当前采样。不得采集系统桌面、用户文件、任务栏或其他应用。

| 宿主采样后的原生组件 | 自带模糊的三档对照 | 自带模糊的 3200 × 2000 全景 |
| --- | --- | --- |
| [当前宿主 · 纯色](proof/adapter-host.png) | [同位置比较](proof/compare-host.png) | [人物与面板](proof/host-3200.png) |
| [隔离对照 · 浅色波纹](proof/adapter-light.png) | [同位置比较](proof/compare-light.png) | [人物与面板](proof/light-3200.png) |
| [隔离对照 · 暮色](proof/adapter-busy.png) | [同位置比较](proof/compare-busy.png) | [人物与面板](proof/busy-3200.png) |

第一列由完整桌面源码的隔离测试程序绘制。它使用生产采样脚本在受限 WebView2 得到的 640 × 400 画布。后两列由同一套控件读取未模糊的 WebView2 画面输出，保留位置和内容。三种底图没有写进生产。人物来自现有角色包，图片仅限本机私人验收，分发范围沿用[项目素材说明](../art-review/Kurisu-2D/README.md)。

## 给 01 的交付

- 编入 [native](native/) 的五个 C# 文件及 [host/NativeChat.cs](host/NativeChat.cs)。保留原 `ChatBook`，替换同名的旧窗体。仅给 `DesktopGlass` 增加一个借用纹理的只读属性。见[适配器说明](host/README.md)。测试、隔离底图生成器与预览入口均不进生产包。
- [ClearChat](native/ClearChat.cs) 是原生子控件，接受原有 `QuickPrompt.DraftBox`。输入框保留系统 IME、撤销和光标。录音、等待、打断、重连与设置沿用宿主命令，凭据及设备权限不进入材质代码。预览明确禁用录音，设置只显示预览说明。
- [Glyph](native/Glyph.cs) 用 GDI+ 路径绘制标志和操作图形。[ClearTranscript](native/ClearTranscript.cs) 处理回看、文字选择、日语断行、滚轮、拖动滚动条、方向键、Home、End 和翻页。正文保持可供辅助功能读取的完整文本。思考标记不进入剪贴板。
- v2 专注原生对话框。Dock、设置及首次引导仍在 [v1](../design-system-v1/README.md)。没有额外的系统图标环、全屏命中层或仿造的桌面数据。未改动生产入口。

```csharp
var chat = new Amadeus.ClearUI.ClearChat(existingDraft);
container.Controls.Add(chat);
chat.Bounds = clientBounds; // local physical pixels
chat.SetScene(ownedWallpaper, monitorBounds, absoluteCard, dpi / 96f,
              revision, Amadeus.ClearUI.GlassStyle.Clear, preblurred: true);
chat.Present(question, answer, japanese, metadata, pending, info);
```

`SetScene` 在 UI 线程同步读取自家纹理。传入未模糊原图时把 `preblurred` 改为 `false`。纹理由调用者持有，内容变化必须递增 `revision`。缺图或跨出当前屏幕时退到浅色实底，避免错位读图。优先让宿主按可用空间移动或收起面板。重复布局、鼠标移动、打字均不会重新取底图。

## 视觉与交互

| 档位 | 中部混色权重 | 未模糊输入时的近似模糊标准差 | 中心灰阶响应实测 |
| --- | ---: | ---: | ---: |
| 清透 Clear | 12 / 256，约 4.7% | 6.2 DIP | 95.09% |
| 柔雾 Frost | 51 / 256，约 19.9% | 13.2 DIP | 80.06% |
| 高对比 Contrast | 系统实色 | 无 | 0% |
| 现有 `DesktopGlass.Paint`，染色参数 149 | 原宿主叠层 | 此项只测混色 | 29.17% |

灰阶响应是在 16 与 240 两个输入灰阶之间测量到的 sRGB 中部变化比例，反映背景明暗保留程度。窗体 `Opacity` 始终为 1。宿主预模糊模式会保留上游模糊，不重复滤镜。Windows 高对比模式优先，切换主题时由宿主重新提交场景。

- [GlassSurface](native/GlassSurface.cs) 每设计像素约 0.72 个采样点，三轮可分离盒式模糊，边缘向内约 11 DIP 的范围内最多偏移约 2.2 DIP。26 DIP 圆角，0.68 DIP 渐变细边，最少 1 物理像素。其余部分对齐壁纸。标题与小字各自取对比色，正文不加气泡。
- [ReadingField](native/ReadingField.cs) 按正文区域固定文字明暗方向，只在需要的行附近修正局部亮度，合并相邻行边缘。滚动时首尾渐隐，系统高对比模式关闭渐隐。原生 EDIT 下方使用与局部采样接近的实色，避免第二层玻璃和透色光标。
- 头部操作范围通常为 33 × 33 DIP，悬停图形放大到 108%，按下为 92%，命中矩形不动。Tab 进入时有独立焦点描边。窗口与子控件均以圆角 `Region` 裁切，角外留空。通过 [DesktopChrome](../desktop/DesktopChrome.cs) 和 `DesktopVisibility.Free` 复用人物、字幕和图标占位判断，空间不足调用 `Park`。
- 屏幕、窗口坐标为有符号物理像素，局部控件按单个目标屏 DPI 缩放一次。75%、100%、125%、150%、200% 各验五种尺寸，最小 370 × 238、最大 438 × 412 DIP。另验 1000 × 625、1920 × 1080、3200 × 2000 和 3840 × 2160 预览工作区。负坐标测试模拟副屏。切屏、缩放或壁纸修订时重建。临时遮挡保留输入与回看，主动收起清除草稿。未切换真实屏幕或更改系统比例。

## 测量与复现

[材质](proof/surface.txt) · [正文](proof/reading.txt) · [原生控件](proof/controls.txt) · [WebView2](backdrop/check.txt) · [宿主采样](backdrop/samples.txt) · [适配器](proof/adapter.txt) · [预览](proof/preview.txt) · [图库](proof/gallery.txt)

- 876 × 824 物理像素，200% 缩放，31 次构建和 101 次缓存绘制。清透使用原始底图的构建中位耗时 11.438 ms，使用宿主预模糊底图为 8.165 ms，缓存后材质单独绘制为 0.509 ms。整张控件含子控件与文字的 `DrawToBitmap` 中位耗时分别为清透 7.074 ms、柔雾 7.387 ms、高对比 6.748 ms。离屏实测受本机负载影响，不代表桌面帧率。
- 同样的 800 × 404 复杂背景正文衬底，61 次热态测量。重复缩放版本缓存重绘中位数 19.061 ms，改用同尺寸缓存后 0.217 ms，换行 1.606 ms。[优化前记录](proof/reading-before.txt) 保留测量口径。正文衬底测试逐像素得到最低 4.999∶1，小字灰阶测试最低 4.674∶1。未计字形抗锯齿和滚动边缘淡出，未做整窗合规认证。
- 测试用 [WebView2](backdrop/README.md) 仅打开项目角色包，浏览器目录与编译输出留在 v2。使用现有 .NET Framework 4.8 x64、项目 `desktop/bin` 运行库、WebView2 Runtime。运行下面命令可从项目根目录重建。图库检查额外需要本机浏览器和可解析的 `playwright-core`，可设置 `PLAYWRIGHT_CORE` 指向已安装的包。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\design-system-v2\verify.ps1
node .\design-system-v2\checks\gallery.cjs
```

**接入后的实机核对**　由 01 接入后再从 `Start-Amadeus.cmd --verify-experience` 与日常入口核对焦点、候选窗、Explorer 角外命中、原生应用遮挡、跨屏 DPI 和真实服务。此次没有启动日常壁纸或真实模型、麦克风。合成测试只用了屏外窗口和项目自有画布。
