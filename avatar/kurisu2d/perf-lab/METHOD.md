# 复核说明

所有路径相对本目录。脚本只写入此处。不要将实验目录配置为生产根目录。Windows x64、PowerShell 7 在项目已有环境可执行。单个窗口位于所有屏幕左边界以外，带 NOACTIVATE 和 TOOLWINDOW，禁用焦点切换、下载、权限请求和外部资源。每个实验建立独立临时浏览器资料，退出后关闭本次实例。没有读取屏幕、桌面图标、用户内容或正在运行的壁纸状态。

## 复跑

先在此目录打开 PowerShell。以下仅顺序运行，避免多个测量窗口争用资源。

~~~powershell
node variants.cjs
.\run.ps1 -Cases external,atlas,compact,adaptive,baseline,viewport,surface,blank
.\run.ps1 -Cases blank,surface,viewport,baseline,adaptive,compact,atlas,external
.\run.ps1 -Layout -Cases baseline,baked,lean,compact,inline
.\run.ps1 -Layout -Cases lean,baked,baseline
node summarize.cjs
.\run.ps1 -Cadence -Cases baseline,baked,lean,baked,baseline
node cadence.cjs
~~~

本地视觉回归沿用 [现有浏览器入口](../../tests/chromium.cjs)，需要本机 Chromium 和项目可解析的 playwright-core。若不在 Node 默认路径，可将环境变量 PLAYWRIGHT_CORE 指向其已有模块目录。无需服务端、桌面实例或网络。先跑完内存测量再执行下列命令。

~~~powershell
node quality.cjs
node smoke.cjs
node verify.cjs
~~~

- [variants.cjs](variants.cjs) 读取并断言正式包结构，若 66 张源图的键名、手帧结构或预期代码片段不匹配就中止。不会改父目录。每次构建保留动作、关注、暂停与阶段代码，精确复核 62 张手图的有效绘制区域。生成目录 dist 下的 baked 可单独打开，也可通过测试入口虚拟映射。lean 的七个外部文件见 [清单](dist/lean/assets.json)，按精确路径和 SHA-256 验证。
- [run.ps1](run.ps1) 在 runs 下为每组创建新的 GUID 目录，只复制桌面模块已有的 WebView2 运行库和许可，编译并在屏外启动 [Bench.cs](Bench.cs)。每组独立进程、冷资料目录，子进程由该 WebView2 环境创建。启动失败或资料目录冲突时停止。失败细节及临时文件只在 runs，成功样本才进入 [logs](logs)。-CompileOnly 只检查编译。
- [summarize.cjs](summarize.cjs) 读取日志，检查脚本哈希、WebView2 版本、处理器数、画布、手势、暂停、挂起、唤醒、GPU 读数和进程稳定性。旧的两次试运行因未单列 WebView CPU 而排除。相同条件重复执行会合并同组中位数。版本变动时请分目录保存旧日志，避免跨版本拼接。完整摘要见 [JSON](summary.json) 和 [CSV](summary.csv)，单次数据与范围以每行 JSON 日志为准。
- [quality.cjs](quality.cjs) 采用页面时钟、固定随机源和同源离线资源，合成 3840×2160 的人物画面。比较待机、抬手中途、最高点、点击四帧，核对动作序号、眨眼、手侧、帧数、躯干和鞋底。还核对暂停时点击无效、恢复后有新帧。仅捕获隔离页面，没有采集 Windows 桌面。这是无头 Chromium 渲染，和下述资源测试独立。可用 --only=baked,lean 缩减复跑范围，输出会更新同目录质量报告。
- [smoke.cjs](smoke.cjs) 单独走本机 file 互动演示，在隔离页内用按钮分别抬手、挥手两次并核对两边手腕及落手。无需系统鼠标。
- runs、dist、挂载缓存和画质截图属于可再生成的本地测试产物，不应打包发布。不要将 WebView 用户资料带入后续快照。

## 计量口径

WebView2 使用与宿主相同的 https://amadeus.invalid/wallpaper.html?view=full&fps=60。这个地址只在脚本内部通过 WebResourceRequested 虚拟提供。采用原 index.html、style.css、desktop/bridge.js。仅 GET 精确名单映射到本机文件。通过原来的 viewport、rate、state 消息控制布局与节奏。人物点击走 amadeusAvatar.tap，随后发送说话和挥手。页面参数 60 是上限，运行时由桥限制帧率。普通组隔离人物，不装载额外宿主布局。-Layout 组加载原 desktop/NativeLayout.js，依次检查 58%、80%、72% 居中安全区后留在 72%，边距为零。未挂载 WorkerW、系统图标、业务面板、对话或语音进程。不能把本表私有内存直接从整合版的总占用里扣掉。

每次运行的时段按下表执行。延迟是观察目标，实际时长见每行 seconds 和 startSecond。帧数与 CPU 的采样边界有少量跨进程查询差异。屏外统计不是物理显示器呈现率。

| 日志阶段 | 测量内容 |
| --- | --- |
| idle12、idle30 | 页面就绪后等 1.9 秒，12 帧目标观察 2.6 秒，切 30 帧等 320 毫秒再观察 2 秒。仍可能含解码及上传和回收 |
| gesture、rest12 | 确认点击，再发送说话及挥手，观察约 1.84 秒，回待机 1.15 秒后观察 2.1 秒 |
| warm12a、warm30a、warm30b、warm12b | 仅布局组，另等 1.9 秒后按 12、30、30、12 顺序，每段 4.1 秒，切换后等 350 毫秒。汇总 warm12、warm30 分别取同帧率各段中位数 |
| paused | 保留可见末帧，发 rate 0 并等待 350 毫秒，检查全程零新增绘制。普通组 1.55 秒，布局组 5.7 秒 |
| suspend | 保持 rate 0，控件隐藏再 TrySuspendAsync。等待 630 毫秒，普通组观察 1.68 秒，布局组 5.7 秒。只查外部进程与 IsSuspended，帧数留空，避免 JS 查询唤醒 |
| resume12 | Resume 后恢复控件与 12 帧。wakeMs 是到检测到第一帧的耗时，含轮询和消息往返。等 670 毫秒后另取 2.05 秒的恢复样本 |

**内存** 使用每段起、中、末三次 PrivateMemorySize64 进程合计的中位数，单位 MiB。webMiB 仅含本次环境的浏览器、渲染、GPU 和辅助进程。privateMiB 再包含独立测试宿主。roleMiB、workingSetMiB 是末次读数，工作集包含可共享页，不代表独占。空白页只有同色背景和桥，无绘制循环。它可以观察 WebView 固有成本，但加载人物后还会激活不同的图形路径。

**显存** 由 [GpuUsage.cs](GpuUsage.cs) 在时间段末用 Windows PDH 读取 GPU Process Memory 的 Dedicated Usage 与 Shared Usage。按本次实际进程号汇总各适配器，含测试宿主。计数器不可用会返回缺失并使汇总校验失败。显存、进程私有内存、工作集可能重叠，三者禁止相加。GPU 进程私有内存也不等于显存。

**CPU 与绘制** 使用相同进程集合的 TotalProcessorTime 增量除以实测墙钟秒数和逻辑核心数，换算整机百分比。webCpuPct 不含采样程序，cpuPct 含采样程序，cpuOneCorePct 以一核为基准。fps 来自页面 data-frames 增量和 performance.now，maxFrameMs 是观察器记录的最大绘制间隙。测试不直接测 DWM 显示帧或 GPU 利用率。采样过程、本机并行负载、驱动和缓存回收会引入抖动。

## 依赖与使用范围

- 构建为本机 Node.js 24 内置模块，含 zlib.crc32。图片无额外解码依赖。回归使用项目已有 playwright-core，Apache-2.0。
- 编译和计数使用 Windows 自带 .NET Framework 4.x 编译器、WinForms 和 PDH。WebView2 采用 [桌面模块随附许可](../../../desktop/bin/WebView2-LICENSE.txt) 与 [声明](../../../desktop/bin/WebView2-NOTICE.txt)。不下载、不安装任何运行库。
- 保留 [原始图稿和手部素材使用限制](../DEPENDENCIES.md)。仅使用本机已有版本，图稿、衍生包、截图和日志供私人测试。没有发布或追加素材授权。


