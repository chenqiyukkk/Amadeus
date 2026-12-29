# 给 01 的 WinForms 聊天适配器

这个示例只替换 [NativeChat](NativeChat.cs) 的实现。它与 [ClearChat](../native/) 和 01 的代码编译到同一个 .NET Framework 4.8 x64 程序。当前目录的文件不会自动进入 [正式构建](../../desktop/build.ps1)，根启动器尚未使用本示例。

## 接入改动

1. 在 [生产 NativeChat.cs](../../desktop/NativeChat.cs) 中完整保留 `ChatBook`，去掉旧的 `NativeChat : Form` 类。在同一编译单元加入本目录的 `NativeChat.cs` 和 `design-system-v2/native/*.cs`。避免重名或重复编译。不要包含 `tests`、`.check` 或演示入口。现有的业务回调、输入法控件、录音及本机连接照常由 01 提供。
2. 在 [DesktopGlass](../../desktop/DesktopGlass.cs) 内增加下面这一个只读属性。代码只在宿主 UI 线程同步借用自家壁纸的模糊画布。纹理随修订号替换和释放，所有权归原宿主。

   ```csharp
   internal static System.Collections.Generic.KeyValuePair<Rectangle, Bitmap> ClearScene
   {
       get { return new System.Collections.Generic.KeyValuePair<Rectangle, Bitmap>(screen, texture); }
   }
   ```

3. 继续从 [NativeInteraction.cs](../../desktop/NativeInteraction.cs) 创建 `NativeChat`。保留 `ApplyLayout` 采样完成后的 `nativeChat.Invalidate()`，以刷新同坐标、不同修订号的底图。现有 `DesktopGlass.Sample` 已做画布模糊，示例调用 `SetScene(..., preblurred: true)`。若 01 日后提供自有画布的未模糊底图，可改传 `false`，由 [GlassSurface](../native/GlassSurface.cs) 局部模糊。没有底图或底图不包含当前矩形时传空纹理。面板和 Form 各自持有独立圆角区域，窗体整体不降透明度。
4. [DesktopChrome.cs](../../desktop/DesktopChrome.cs) 的 `ChatSpace / PlaceChrome` 决定是否有空间。沿用现有 `DesktopVisibility.Free`、工作区、人物、字幕和 Orbit 占位检查。以有符号物理像素传入 `composerCard`，宽度 370–438、高度 238–412 设计单位，乘当前缩放后分别取整。提供非空但已越界的锚点时适配器拒绝放置。无空位时调用 `Park()`。不要另建全屏输入层，也不要对坐标重复缩放。

## 保留的行为

| 生产契约 | 适配行为 |
| --- | --- |
| 打开、遮挡和关闭 | `Reveal` 仅在用户主动输入时激活编辑器。失焦保留面板和草稿，取消录音。临时遮挡或同屏重挂用 `Park`，复用同一个窗口并保留回看位置和 `DraftVersion`。主动折叠用 `Conceal` 清除草稿及撤销记录。换屏和退出仍由宿主判定何时销毁。 |
| 输入及录音 | 直接传入 [QuickPrompt.DraftBox](../../desktop/WallpaperMode.cs)，输入法候选期间让出 Enter 和 Esc。普通 Esc 先从连接页返回，再收起。保留 1000 字符限制、疑似密钥拦截、原生 `AcceptButton`。[ManualSpeech](../../desktop/ManualSpeech.cs) 独占真实录音按钮的点击、菜单、倒计时、转写和取消，转写只填草稿。 |
| 对话 | 提交、打断、重连、设置和失焦由构造参数接回原宿主。等待时可取消，播放时可打断。保留原 `ChatBook` 最近 32 轮，`Clear` 仅清进程内回看。连接、失败、模拟状态和语音问题均使用原宿主提供的文本。 |
| 兼容性 | 保留原有构造、可点击的按钮、`State / Latest / TestDismiss` 和状态属性。当前生产验收读取的 `Body.Text` 保留全文。其控件类型由 `TextBox` 改为可选中文字的 `ClearTranscript`，新增调用方请勿依赖原生编辑框专有 API。 |

## 隔离复测

从项目根目录运行以下命令。需要本机 .NET Framework 编译器、项目已有的 `desktop/bin` 引用库和完整的 v2 原生控件源码。添加 `-CompileOnly` 可仅编译。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\design-system-v2\host\verify.ps1
```

[verify.ps1](verify.ps1) 将生产 `ChatBook` 原文和默认只增加一个属性的 `DesktopGlass` 副本写入本目录的 `.check`，编译器临时文件也设在该目录。读取其余生产源码，指定 [AdapterChecks](tests/AdapterChecks.cs) 为唯一执行入口。默认运行 52 项检查，无需任何场景图。测试窗位于所有显示器之外，禁激活。测试直接使用真实的输入框与按钮，在 `Verify + WallCheck` 分支使用合成转写，不连接服务、不接触个人记录、不启动壁纸、不打开麦克风。

### 可选的 WebView2 画布衔接测试

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\design-system-v2\backdrop\render.ps1 -SamplesOnly
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\design-system-v2\host\verify.ps1 -Samples
```

第一步运行[受限的离屏 WebView2 页面](../backdrop/README.md)，由生产 `DesktopGlass.capture` 原脚本生成三张已模糊的 PNG。第二步共运行 73 项检查，包含上述 52 项。它核对编译后的采样脚本与 [WebView2 记录](../backdrop/samples.txt) 一致，再验证 PNG 摘要。只有 `-Samples` 生成的测试副本增加脚本校验和图像注入接口。它把上一步返回的 PNG 字节交给由生产 `Sample` 方法原文提取的解码、克隆和修订号更新逻辑。**禁止把这个测试接口带入正式程序。**

三次绘制都使用同一个屏外 `NativeChat`、同一个负原点模拟屏和真实的 `ManualSpeech` 按钮。屏幕尺寸 3200 × 2000，卡片位于距屏幕左上角 (1992, 430) 的位置，尺寸 876 × 824，缩放 200%。[合成对话](../preview/Samples.cs) 进入真实 `ChatBook`，由 `Form.DrawToBitmap` 输出窗口内容。该测试包含同坐标切换纹理、重复绘制时缓存复用和无图时回退。没有运行生产 `ControlWindow`、真实服务及 Explorer 挂载流程。

| 此次输出 | 底图来源 | 控件记录的最低采样对比度 |
| --- | --- | ---: |
| [当前宿主](../proof/adapter-host.png) | 未改动的宿主画布，卡片处为蓝灰纯色 | 5.42 |
| [浅色对照](../proof/adapter-light.png) | 隔离页面 `field` 铺满浅色波纹 | 5.31 |
| [暮色对照](../proof/adapter-busy.png) | 隔离页面 `field` 居中裁切暮色背景 | 4.95 |

[本次记录](../proof/adapter.txt) 给出每张图的摘要及采样结果。对比度来自控件内部对文字区域的采样，不能代表整窗的无障碍合规结论。回看时间来自运行中的 `ChatBook`，再次运行时图片摘要会变化。

01 接线后还需用 `Start-Amadeus.cmd --verify-experience` 验证真实壁纸底图、双语回复、取消与同屏重建，再用日常入口复核真实输入法、焦点、遮挡、跨屏 DPI 和 Explorer 命中。隔离测试中的 75% 为直接传入的比例，生产入口目前仍对缩放设有下限。
