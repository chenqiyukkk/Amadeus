# Amadeus 漂浮桌面 v3

[34 秒三组同步对比，含 2.5 倍局部放大](proof/compare.mp4) · [默认方案原尺寸](proof/b-tide.mp4) · [悬停、点按、恢复和减少动效](proof/interaction.mp4) · [悬停静帧](proof/hover.png)

默认采用 **B 缓潮**。14 个合成项目中，10 个沿人物周围的主流移动，另外 4 个在外围往返漂移。图标之间的距离、离人物的远近和起伏节奏各自变化。画面不画轨迹，图标不自转。所有样片均以 30 帧/秒播放 34 秒，单一视频流，无音轨。背景使用项目的 `desktop/wallpaper/dusk.png`，原创机器人用于标示视线方向。演示与正式宿主的角色形状、素材、桌面项目不同。

| 样片 | 14 枚图标的分布 | 平均 / 峰值速度，DIP/s | 峰值加速度，DIP/s² | 取舍 |
| --- | --- | --- | --- | --- |
| [A 微澜](proof/a-quiet.mp4) · [静帧](proof/a-quiet.png) | 14 枚主流 | 15.79 / 37.58 | 10.2 | 队形容易被看成一圈 |
| [B 缓潮](proof/b-tide.mp4) · [静帧](proof/b-tide.png) | 10 枚主流，4 枚外围 | 15.33 / 28.32 | 15.2 | 外围留白和局部回流平衡，峰值速度最低 |
| [C 涌流](proof/c-swell.mp4) · [静帧](proof/c-swell.png) | 8 枚主流，6 枚外围 | 15.07 / 30.48 | 19.7 | 分布更松，外侧运动更明显 |

这些速度来自相同 1600×1000 DIP 合成场景，在 2 倍缩放下计算 120 秒，每半秒取一段位移。默认方案在 30 Hz 下的 50,400 次单图标帧间位移，95 分位为 1.00 DIP，最大 1.41 DIP。数值描述这组测试，不代表所有屏幕、桌面项目或设备的表现。

## 体验与复验

双击 [Preview.cmd](Preview.cmd) 打开独立预览窗口。数字 1、2、3 切换风格，左右键聚焦，空格暂停或释放聚焦，R 切换减少动效，Esc 退出。点击只显示合成项目的本地选中反馈。预览不会枚举、打开真实桌面项目或申请壁纸层。

在本目录运行以下任一命令。仅需 Windows 自带 .NET Framework 4.x x64 编译器和项目源码，重新录制另需 PATH 中的 FFmpeg 与 ffprobe。

```powershell
.\Preview.cmd --host
.\Preview.cmd --verify
.\Preview.cmd --compare
.\Preview.cmd --record
```

- `--host` 只做生产代码的联合编译，输出到 `out`。宿主同程序集使用内部接口，无需发布该 DLL。
- `--verify` 运行合成控制器、窗口、像素、几何、失效回退测试。实际创建的小型图标窗口全部放在虚拟屏幕矩形以外，无激活、无 Explorer 租约，不投递鼠标或键盘输入。
- `--compare` 重录 A/B/C 并生成同步对比，`--record` 重录交互示例与悬停静帧。使用离屏帧编码，不捕获显示器。交互片约 7 秒悬停，9.5 秒点按，12 秒移开，20.5 至 25.2 秒减少动效。

## 给 01 的接入说明

仅将本目录顶层的八个 C# 文件与宿主现有的 `desktop/OrbitV2.g.cs` 在同一个程序集编译。不要加入 tests、out 或另一份 v2 源码。当前代码依赖 01 已在生成镜像添加的 `EmergencyDetach`、`ConfirmInput`、降层和隐藏结果复核。原始 v2 缺少这些接口，不能直接替代已修复镜像。

1. 保留现有 `using Amadeus.OrbitV2`、`WallpaperLease.EmergencyDetach += OrbitLayerFailed`、退出解绑、会话授权与设备变更处理。将 `DesktopOrbit.cs` 的字段类型和 `DesktopChrome.cs` 的构造类型换成 `OrbitV3.DriftTheme`。三参数构造、EnableFromMenu、Update、Suspend、Refresh、Disable、Dispose、Handles、Enabled、Active、Healthy 和 ContainsWindow 保留调用方式。
2. 保留授权顺序。用户从原生菜单确认以后才允许 EnableFromMenu。不得通过启动参数、网页消息、对话文本、恢复设置自动启用。出现屏幕、DPI、Explorer、桌面会话或电源状态变化时，先撤销旧输入和覆盖，再重建、重新确认显示身份和授权。
3. 传入选定屏幕的物理像素矩形、已扣除顶部菜单和底部 Dock 的可用区、角色完整外接矩形、聊天区及该屏实际缩放。聊天卡为空且折叠输入条可见时务必传入输入条边界，避免图标盖住入口。以下片段仅供 01 对照，本目录没有改动宿主。

```csharp
OrbitV3.DriftTheme desktopRing;
// 在现有 EmergencyDetach 注册之后构造
desktopRing = new OrbitV3.DriftTheme(CanUseRing, RingLook,
    text => { if (!closed && access != null) access.Notice(text); });
desktopRing.Configure(68, 132);
desktopRing.ConfigureMotion(OrbitV3.CurrentStyle.Tide, reduceMotion);

// 在现有 PresentRing 的授权、可见性判断之后调用
var reserved = composerCard;
if (reserved.IsEmpty && foldedEntry != null && foldedEntry.Visible)
    reserved = foldedEntry.Bounds;
desktopRing.Update(surfaceId, selected.Bounds, work, nativeActor,
    reserved, chromeScale, true, battery);
```

`reduceMotion` 由宿主本地偏好或系统减少动效状态提供。可在现有轮询里同步，不需要每帧调用。图标默认 68 DIP，可选 64–72，主流参考周期 132 秒，可调 90–150。A、C 有独立速度倍率。角色视线接收归一化中心点和离开时的一对 NaN，不发送项目名或路径。宿主应在拒绝视线、休眠或退出时复位表情。

如果只替换布局算法，可调用 `DriftLayout.Create(work, actor, card, scale, sizeDip, ids, style)` 和 `Sample(page, seconds)`。时间用暂停可冻结的连续秒数，切勿按圈取模。结果 Bounds 与实际窗口共用同一份物理像素矩形，Index 对应输入 ID 顺序。ID 仅用作局部运动种子，不能作为启动授权。返回 null 时保留原桌面。多屏规划器将来只能传入已核实属于选定屏幕的项目子集，绝不能将全桌面清单在两屏各显示一次。

## 运动、命中与资源使用

- [DriftLayout.cs](DriftLayout.cs) 先求包围人物的安全内边界和可用空间，平滑改变每个项目的切向间距和法向距离，再叠加小幅上下浮动。最小间距独立保留，所有波形按稳定种子确定，无逐帧随机。外围项目各自使用独立空间，主流与外围之间不会突然换位。
- 空间不足时优先保留图标大小、人物和聊天区。以 68 DIP 为例，上下通常各需 76 DIP，左右各需约 129 DIP。典型 1600×1000、72% 居中构图可绕行。人物过高、聊天过近或紧凑屏幕时，`OpenWater == false`，两侧保持局部漂移，无法完成整圈。远处的局部回流项目本来就不会绕人物完整运行。容量由可用区决定，超量只通过用户操作换页，末页不回填、不计时跳转。
- [DriftMotion.cs](DriftMotion.cs) 固定按下时的位置与命中，移开后停留 160 ms，再用 430 ms 平滑恢复。85 ms 后显示名签与视线提示。按下与抬起需命中同一窗口、同一位置和同一输入来源，移动超过阈值、超时、连击、页面切换、授权丢失均取消。原生点击仍只走现有 ShellCatalog 的复核路径。
- [DriftArt.cs](DriftArt.cs) 的圆角高光、阴影与内部轻微抬升不会扩大点击区。透明角落不拦截点击，像素命中外形在悬停和按下时不变。[DriftLabels.cs](DriftLabels.cs) 避开人物、聊天、图标和分页条，优先就近显示。主机只在位置改变时移动窗口，图案只在状态改变时重绘，静止期间复用布局和名称位置。电池模式冻结漂移，减少动效另停用抬升与视线。覆盖应用时由宿主 Suspend 撤下全部自有图层。

## 失败处理与验证边界

[DriftGuard.cs](DriftGuard.cs) 的 IDriftCover 在授权前不得抬升。检查失败立即作废当前授权，撤销旧点击。正常退出先销毁图标窗口，再请求 Restore。只在确认已降到原图标后面或自有子窗确实隐藏后才可恢复点击穿透。失败时 Retire 触发或复用宿主的紧急撤层回调，并冻结主题。排队的撤层请求不算恢复成功。[HostCover.cs](HostCover.cs) 只接宿主已修复的实现，不提供旧版降级路径。

宿主的 OrbitLayerFailed 必须立即撤销权限，并在安全时点销毁仍由该宿主拥有的故障壁纸层、复核原桌面。不得修改 Explorer 列表、坐标、样式或注册表。若系统连撤层都拒绝，程序只能停用交互并提示退出，不能保证原图标已重新露出。UI 线程完全卡死的情况也不能仅靠同线程计时器恢复。

本次验证包含 1、5、9、14、24、49、113 项，1,400 个随机场景，100%–300% 合成缩放，外屏负坐标，窄屏回流，跨周期连续性，1,764 个名签位置，以及 100%、125%、150%、200% 合成缩放下的离屏 HWND 边界。回退使用模拟覆盖层注入镜像变化、过期、选中项、部分抬升、降层和隐藏同时失败、撤层抛错。未运行主 EXE、联机启动项目、真实显示热插拔、DWM 回退或崩溃验收。双屏安全原型仍隔离，生产适配器保留单内屏限制。

建议 01 在隔离本地账户或虚拟机内复验。仅使用自己创建的空文件夹与无害快捷方式，记录开启前的原位置，验证用户确认、直接点击、切换应用、切回原桌面、注销及退出。另用独立测试进程模拟异常退出，核实壁纸自有窗口消失、原图标可见可点、外屏不变。卸载前确认无残留窗口或显示设置变更。未取得上述证据前不应把原生恢复和双屏视为已验收。

## 设计参考

动效处理参考 [Apple Motion](https://developer.apple.com/design/human-interface-guidelines/motion) 与 [Reduced Motion](https://developer.apple.com/help/app-store-connect/manage-app-accessibility/reduced-motion-evaluation-criteria)，优先即时反馈、可暂停和减少位移。间距、连续扰动和平滑恢复的思路分别参考 [d3-force](https://github.com/d3/d3-force)（ISC）、[FastNoise Lite](https://github.com/Auburn/FastNoiseLite)（MIT）和 [react-spring](https://github.com/pmndrs/react-spring)（MIT）。本模块自行实现，没有复制上述项目代码或引入运行时依赖。
