> 早期侧身动画存档。用户后续要求固定人物在屏幕中央。操作说明及实测数据以[居中版报告](WALLPAPER.md)为准。通用名称的截图会在后续测试中更新。

# Amadeus v0.4 · Windows 二维壁纸验收

[双击启动](../Start-Amadeus.cmd) · [调试入口](../Start-Amadeus-Debug.cmd) · [集成与许可](README.md) · [早期夜景存档](NIGHT-v03.md)

当前交付为可关闭的本机预览，另保留经确认才启动的被动桌面层。默认蓝灰纯色 #3C5569，二维人物全身居中。可在托盘切换正面半身、抱臂、自由走动和虚拟图标。场景不自动开启记忆、录音或声音，不启动其他程序。对话使用本地规则，不调用付费 API。

**[播放侧身取物与归中 · 4K 约 10 秒](test-output/Amadeus-v0.4-Side-4K.mp4)** · [第二次独立复测](test-output/motion-4k-260430572471464484e1450b099a1567.mp4) · [步态取样图](test-output/side-4k-contact.png) · [原尺寸单帧](test-output/side-4k.png) · [1600 × 900 宿主预览](test-output/Amadeus-v0.4-Side-Input.mp4)

[![侧身走近测试图标](test-output/centered-step-4k-view.png)](test-output/centered-step-4k.png)

## 侧身动作与帧间隔

2026-12-26 19:10 和 19:20，在本机 Windows 和 WebView2 159.0.4402.78 上从统一入口各做了一轮不录制、一轮录制。两次均载入 19:07:51 的 8,069,657 字节二维包。在 192 DPI、比例 2 的屏外窗口中，CSS 视口 1920 × 1080，实际客户区与场景画布 3840 × 2160，全身人物画布 859 × 2160。素材使用已有正面、四分之三及侧面分层，手臂和腿以程序控制关节迈步。专门手绘的逐帧步态尚未验收。

宿主通过 `amadeus:motion` 发送 `collect`。对同一合成图标依次检查转身、走近、伸手、托起、收起、反向走回和居中。停下后回到约 12 帧/秒。失败放回另走[完整壁纸验收](test-output/side-wallpaper.txt)。未读取、打开或移动个人图标。

| 4K 动作 | 完成绘制帧数 | 帧/秒 | 95% 帧间隔不超过 | 最长间隔 | 整机 CPU 占比 | 私有内存合计 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| [首轮未录制](test-output/side-motion-4k-unrecorded.json) | 197 | 30.01 | 37.0 ms | 38.1 ms | 0.99% | 655.5 MiB |
| [首轮同时录制](test-output/side-motion-4k-captured.json) | 197 | 30.01 | 36.8 ms | 38.5 ms | 2.46% | 964.4 MiB |
| [复测未录制](test-output/repeat-motion-4k-unrecorded.json) | 197 | 30.00 | 36.7 ms | 38.2 ms | 0.88% | 635.9 MiB |
| [复测同时录制](test-output/repeat-motion-4k-captured.json) | 197 | 30.01 | 36.8 ms | 42.4 ms | 2.06% | 935.2 MiB |

- [首轮实测](test-output/side-motion-4k.txt)和[复测](test-output/repeat-motion-4k.txt)分别记录起止时间、图层与进程数据。表中绘制帧率取离开待机到归中前的 196 个间隔，动作段约 6.53 秒。时间戳来自页面完成绘制后更新的帧计数，无法证明屏幕最终呈现的时间。CPU 和内存采样跨约 6.7 秒，覆盖了部分待机，整个采样窗口为 28.35 至 28.90 次绘制/秒。7 个进程合计的短时私有内存会随缓存和读回缓冲变化，尚未达到长期低内存的验收条件。
- 走动由宿主统一调度显示刷新回调。启动动作时重设待机的下一帧时间，录像先预热编码器，再开始走动。早期录制开头曾漏约 1.4 秒。现在直接按实际位置合成人物、目标图层和纯色背景，仅在录制结束后取回数据。录像不含屏幕、真实桌面或其他窗口。成片去掉 3 秒预热，保留可变帧时间戳，未用插帧补足 30 帧。两段 4K 视频均静音。
- [成片独立校验](test-output/walk-pixels-v04.txt)使用编码时间戳检查 0.70 至 6.80 秒的动作。首轮 182 帧，30.02 帧/秒，最大间隔 39 ms。复测 183 帧，30.01 帧/秒，最大间隔 42 ms。还逐帧解码 240 和 241 帧全片，在五条水平线上检查白大褂是否丢层。旧故障片第 1 帧被拦截。详见[检查脚本](check-walk.py)及[首轮进程记录](test-output/side-motion-4k-processes.txt)、[复测进程记录](test-output/repeat-motion-4k-processes.txt)。

## 主入口复测

19:18 至 19:22 复测基础版和壁纸版。早期[基础版采样失败](test-output/diagnostics-timing-v04.txt)时，回复已回到待机。改为从收到回复启动计时，并在网页同一次读取帧数与时间，消除截图延迟和跨进程读取对帧率的干扰。保留原有帧率检查范围。

| 场景 | 采样秒数 | 页面回调/秒 | 整机 CPU 占比 | 私有内存合计 |
| --- | ---: | ---: | ---: | ---: |
| 调试窗口待机 | 3.27 | 15.14 | 0.54% | 478.7 MiB |
| 调试窗口挥手 | 1.88 | 30.27 | 1.31% | 459.1 MiB |
| 2112 × 1188 壁纸预览待机 | 2.14 | 12.34 | 0.36% | 548.1 MiB |
| 4K 全身待机 | 3.64 | 12.18 | 0.54% | 1006.4 MiB |
| 4K 回复 | 1.55 | 29.90 | 1.21% | 1223.1 MiB |
| 4K 暂停 | 2.16 | 挂起 | 0.15% | 736.9 MiB |

[基础版启动和退出](test-output/processes.txt) · [壁纸版复测](test-output/wallpaper.txt) · [录制与退出](test-output/side-wallpaper-processes.txt) · [操作与退出](test-output/action-processes.txt)

[![十二枚隔离示例](test-output/orbit-4k-view.png)](test-output/orbit-4k.png)

## 快速核对

| 证据 | 实际内容 |
| --- | --- |
| [4K 全身](test-output/centered-4k.png) · [正面](test-output/front-4k.png) · [抱臂](test-output/folded-4k.png) · [竖屏](test-output/centered-portrait.png) | WebView2 直接保存的 PNG。背景和人物由本机实时渲染。尺寸指输出画布，立绘各部分的源分辨率不同。 |
| [唤起输入和对话](test-output/Amadeus-v0.4-Side-integrated.mp4) · [临时输入框](test-output/centered-input.png) | 程序自己的原生输入控件与画面合成。发送「你好」到宿主启动的本机服务，再输入「应用清单」，查询真实本机白名单程序数量，最后切换姿态。 |
| [4K 双语](test-output/bilingual-4k.png) · [日语音轨演示](test-output/Amadeus-v0.4-Side-voice.mp4) | 中日字幕与随 PCM 音量变化的口型。使用本机 Windows 测试音，未训练或还原角色音色。 |
| [早期正面侧移](test-output/Amadeus-v0.4-Walk.mp4) · [托起](test-output/centered-reach-4k.png) | 验收版本的走近、托起、收纳、归中，目标为合成图标。此片保留为侧身步态更换前的对照。 |
| [样本确认和撤销](test-output/pickup-cc009263971b46909f8b7206bcf7c86b.mp4) · [操作检查](test-output/actions.txt) | 调试窗口内走原生确认流程。仅在项目中的合成测试目录移动和还原三个样本，检查重名、越界、过期、取消和失败放回。回收真实快捷方式、卸载和打开设置均未执行。 |
| [本地记忆界面](test-output/memory.png) · [首次启动](test-output/first-start.txt) · [重新启动](test-output/restart.txt) | 合成库中 3 小时更正为 4 小时，重新启动后召回，临时例外只对指定日期生效。检查来源、版本、撤销、删除和停用。服务异常时明确显示备用回复，端口冲突时原监听仍可响应。 |

普通窗口录像按时间顺序组合程序自己的窗口控件和 WebView2 画面，成片以 30 帧/秒复用相邻采样。10 秒内[输入与对话](test-output/side-integrated-view.png)取得 194 次采样，[语音字幕](test-output/side-voice-view.png)取得 215 次，[侧身取物](test-output/side-Input-view.png)取得 244 次。此类录像会受截图读回影响，动作流畅度请看上方保留实际时间戳的 4K 片。

## 交互与边界

- 预览中悬停只传目标标识与归一化坐标。人物区域采用透明度命中测试，最多每秒 20 次。自定义指针只用于应用内人物和图标。用 WebView2 内部的测试事件验证注视、离开、点击、旧会话拒绝和暂停恢复。图中为 12 个无启动能力的示例，普通启动仅尝试显示三个系统项目。个人图标需在托盘明确允许读取并选择。详见[核准流程](../desktop/OrbitReview.md)。没有枚举或移动真实个人图标。
- 按 Alt + Shift + A、左击托盘或在预览点人物呼出输入。发送后收起，失焦或 Esc 清除草稿与撤销历史。组合输入时优先把按键交给输入法。无全局键鼠钩子，未实现通用桌面代理。正常焦点切换由 Windows 管理。预览外的被动桌面层只用快捷键或托盘。
- [本地回复](../conversation/HOST_VOICE.md)使用私有回环连接和单轮编号。两种语音由托盘「本机朗读」选择，每次启动静音。短句优先查询已校验的固定缓存。日语与普通话均做了无声设备模拟。用同一时钟按时长分配短句，匹配两栏并用过去 20 毫秒声音能量驱动嘴型。句长分配是近似值，没有逐音素标注。录制使用实测播放起点，把同一段 PCM 混入成片。未通过扬声器播放，未开麦。
- [手动语音](../desktop/ManualSpeech.md)单击才录音，右键选中日文，转写仅填入草稿。识别和系统音合成进程按次启动并退出。30 秒空闲释放适用于语音模块预留的动态引擎，现阶段只用模拟引擎测试。实际中文合成短样本离线识别含加载一次耗时 49 秒，不能据此判断真实麦克风或日语识别效果。物理音频时延、设备切换和录音权限未验收。
- [显示器记录](test-output/displays-v04.txt)只读枚举到 3200 × 2000 一屏，DPI 192，工作区 3200 × 1904，原生任务栏占底部 96 像素。检测到已有动态壁纸程序，未挂载真实 WorkerW。未改 Wallpaper Engine、原任务栏、系统鼠标、壁纸、登录项或策略。没有在外屏显示内容。只能选择目标屏幕，尚未验收两屏同时呈现。
- 只有几何判定和暂停恢复做过受控检查。双屏或混合 DPI 移动、全屏游戏只暂停对应屏、Explorer 重启、空白拖选、桌面点击、托盘和热键、输入法与跨应用 Esc 焦点恢复均待真实环境验证。当前不跨越 Explorer 输入层，不启用透明全屏覆盖。
- Mac 风格 v3.3 为待比较的候选。当前没有拿到 Library ZIP，未移植菜单栏、Dock 或 Finder 组件。原生临时输入与桌面图标功能保留。没有引入其他聊天界面或自动打开资料的工作流。

## 首批 4K 验收

2026-12-26 18:57 的[本机日志](test-output/wallpaper-recording-v04.txt)和[子进程清理](test-output/wallpaper-processes-recording-v04.txt)使用 Windows 10.0.26300、WebView2 159.0.4402.78 和 24 个逻辑处理器。为更换成侧身步态前的对照测量。固定托管页面和人物源来自[本机二维模块](../avatar/kurisu2d/INTEGRATION.md)。[静态候选](test-output/still-v04/front-4k.png)本身没有绑定动作。当前采用程序化局部动作，未动 3D 美术包。素材和演示限私人查看。

[缩放检查](../desktop/WallpaperScaler.cs)同时核实视图 HWND、客户区、DPI、缩放、CSS 视口、画布和 PNG 尺寸。物理客户区保持 3840 × 2160，WebView 缩放 50%、75%、100% 分别得到有效像素比 1、1.5、2 和 CSS 视口 3840 × 2160、2560 × 1440、1920 × 1080。竖屏输出 1080 × 1920，另检查 1793 × 1011。均为离屏窗口，未调真实显示设置。

| 场景 | 秒 | 页面回调/秒 | CPU 占整机 | 私有内存合计 |
| --- | ---: | ---: | ---: | ---: |
| 2112 × 1188 预览待机 | 2.14 | 12.13 | 0.27% | 498.0 MiB |
| 4K 全身待机 | 3.74 | 12.02 | 0.52% | 859.7 MiB |
| 4K 半身缩放后 | 2.19 | 12.32 | 0.48% | 1123.4 MiB |
| 4K 回复 | 1.55 | 31.57 | 1.09% | 1219.5 MiB |
| 4K 暂停 | 2.15 | WebView 已挂起 | 0.18% | 760.5 MiB |

CPU 为宿主、服务和 WebView2 共 7 个进程的 CPU 时间增量除以采样时间和逻辑处理器数。内存是采样末尾各进程私有字节之和，可能包含画像缓存、截屏缓冲和浏览器进程开销。短采样不能代表长期占用。回调数受异步读取和计时影响，不能当作面板呈现帧率。未测 GPU、长期功耗和 4K 60 帧。

十秒录像是 1600 × 900 或 720 × 850 的 30 帧/秒时间轴，临近帧按真实采样时间复用。检查[编码结果](test-output/video-v04.txt)。录制时发现过一次重开预览后白大褂图层缺失，已改为软件预合成静态切片，新增全身 PNG 中段采样及[逐帧录像检查](check-walk.py)。旧坏片第 1 帧即被拦截，重录的 300 帧均通过。保留[旧故障样本](test-output/diagnostics-coat-before/Amadeus-v0.4-Walk.mp4-check.png)供回归排查。

## 复测

在项目根目录执行以下入口。自动模式不注册热键、不开托盘、不触发桌面挂载或真实音频设备，均使用隔离测试窗口。修改 C# 后先退出宿主再运行构建脚本。

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\desktop\build.ps1
.\Start-Amadeus.cmd --verify-wallpaper --record
.\Start-Amadeus.cmd --verify-motion
.\Start-Amadeus.cmd --verify-actions
.\Start-Amadeus.cmd --verify
.\integration\check-displays.ps1
~~~

[离线单元报告](test-output/python-v04.txt)的 186 项全部通过，含 120 项对话、42 项记忆、24 项私有服务与手动语音检查。另校验了 32 条缓存和 4 份管道 WAV，逐字节比对吻合。[系统操作模块报告](test-output/system-actions-v04.txt)与[环绕模块](../desktop-orbit/README.md)各自保留独立测试。模块测试与实际桌面操作的验收范围不同。
