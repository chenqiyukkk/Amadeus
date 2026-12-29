# 2026-12-27 00:08 单内屏实测 · 更换视觉前的稳定版

旧用户实例自然退出后才冷更新。宿主 076B5A2D… 的受控挂载、同屏重建、手动暂停、解除挂载和焦点检查通过。此构建使用原人物包、旧图标运动与旧玻璃样式。请把下述结论限定在这份构建。后续外观和启动器要单独验收。

## 先前自检漏报过抢前台

23:59 的 [第一次](test-output/recovery-2355/first-native-desktop.txt)在合并检查图层及前台的断言失败。00:01 的 [第二次](test-output/recovery-2355/second-native-desktop.txt)虽然返回成功，[外部采样](test-output/recovery-2355/second-native-witness.txt)在 72 个样本中发现宿主持有前台 70 次。两次都自动退出。原检查直到挂载时才取基准，无法发现管理窗口创建阶段的变化。没有强制切回前台。

隐藏管理窗口现在跳过普通预览的位置、最小尺寸和显示处理，管理窗口和显示层从创建时使用不激活样式。在创建窗口之前留存前台，记录管理窗口收到的激活次数。受控验收在挂载、揭层和重建前复查。改动同时消除了几条可能的激活路径，未进一步让用户承受逐项回滚试验。

## 实际桌面

- [入口返回码和摘要](test-output/native-20261227-000811/native-entry.txt)记录根 Amadeus.exe 2DDE540C… 检出待更新、隔离编译通过，Start-Amadeus.cmd --verify-native 冷构建与受控挂载退出 0，更新标记清除，根 EXE 再检查为 0。此次没有无参双击或执行新版启动器的事务。
- [进程 55508](test-output/native-20261227-000811/native-desktop.txt)实际挂到 3200 × 2000 单内屏，DPI 192。自有子层在 Progman 的 DefView 之后、WorkerW 之前。管理窗隐藏，普通顶层窗口为 0。检查到图标列表 9/9 个父子命中，未点击。原有应用覆盖全部 45 个探测点。没有操作 Alt+Tab、任务栏、鼠标、Win+D 或手动切换应用。
- [独立观察](test-output/native-20261227-000811/native-witness.txt)共 61 次，前台全部相同，宿主取得前台 0 次。宿主九个阶段的激活计数均为零。手动暂停与恢复的画帧序号均为 84。同进程重建后，原窗口销毁、素材快照复用、本机服务 PID 66656 不变。退出时服务正常停止，[原有 Explorer 结构恢复](test-output/native-20261227-000811/native-after.txt)。
- 同进程的屏外输入卡发送合成问候，真实本地服务返回，等待、取消入口、回看和悬停视线通过。原应用提供的 A 预设两种语言 48 kHz 音频与试听 PCM 匹配。没有播放扬声器或访问外部 API。[背景](test-output/native-20261227-000811/native-attached.png)与[双语字幕](test-output/native-20261227-000811/native-attached-subtitles.png)只取自真实挂载的自有 WebView，未截取 Windows 桌面和用户应用。

## 隔离复核

[根启动器构建验证](test-output/native-20261227-000811/root-entry.txt)及[临时构建](test-output/native-20261227-000811/root-experience.txt)先行。随后再次运行[已安装的完全相同宿主](test-output/native-20261227-000811/installed-experience.txt)，PID 40308。123 行通过记录包含 A 屏草稿在 B 挂载失败后恢复、已隐藏卡片关闭再开、故障撤层与过期通知。[安全回归](RECOVERY-2355.md)还包含 26 种内存故障和 1,632 种快捷方式组合。

同屏外进程组，3200 × 2000。待机 2.26 秒为 12.41 次绘制/秒、CPU 0.63%、私有内存 845.4 MiB。模拟覆盖 2.27 秒零新增绘制、CPU 0.11%、835.1 MiB。三次解除模拟遮挡到控件恢复耗时 19、32、28 毫秒。这些数据不能代替 Chrome 往返、Win+D、实际桌面可见首帧、双屏或 GPU 实测。

[文件清单](test-output/native-20261227-000811/source.sha256)和[受控检查脚本](verify-native-focus.ps1)随档保存。脚本默认拒绝挂载，限本机特定屏幕环境。归档的 frozen 目录只保留这次启动器和八个 bin 文件供比对，不含完整项目，不能直接运行。
