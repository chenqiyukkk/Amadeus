# Amadeus 桌面与 Dock 验收

2026 年 12 月 27 日，日常入口 [Amadeus.exe](../Amadeus.exe)，版本标记 20261227.2。可从[使用说明](../README.md)查看应用切换、键盘操作和模型设置。

## 实机结果

单台 Windows 笔记本，内屏 3200 × 2000，缩放 200%。[本次运行日志摘录](test-output/dock/windows-20261227-1047.txt)只包含版本、窗口挂载和任务栏状态。启动器和运行中的宿主已经通过 SHA-256 对照。

| 本地时间 | 操作 | 结果 |
| --- | --- | --- |
| 10:47:43 | 从项目入口启动 | 系统 Dock 出现，壁纸子窗口挂载到 Explorer。 |
| 10:47:45 | 桌面显示 | 本机服务就绪，前台焦点保持，背景层已显示。 |
| 10:47:53 | 检查工作区 | 4 个应用项，原任务栏隐藏，守护进程在线，屏幕底部预留 148 个物理像素。 |
| 10:49:26 | 在文件资源管理器按 Ctrl+Alt+Shift+F11 | 守护进程接收到紧急恢复请求。程序确认原任务栏可见，Dock 退出。 |
| 10:49:39 | 在同一个窗口按 Alt+Shift+D | Dock 重新接管，已清除保存的禁用选项。 |
| 10:49:49 | 再次核对 | 原任务栏隐藏，Dock 可见，守护进程和工作区正常。 |

受限的命令运行环境在注册恢复键和挂载壁纸时均返回 Windows 错误 5。该环境下程序保留了原任务栏。上表来自正常交互会话里启动的同一版宿主。后续检查应分别记录这两种启动方式。

## 如何复测

在项目根目录的 PowerShell 运行。前两组只使用隔离的桌面控件或临时测试数据。

```powershell
.\desktop\build.ps1 -CheckDock -CheckExperience
.\desktop\build.ps1 -CheckStage
```

- [Dock 检查](test-output/dock/verification.txt)覆盖 252 组合成屏幕宽度、缩放与应用数量，验证布局和点击位置，以及窗口分组、关闭、图标和透明背景。测试会实际启动守护子进程，模拟主界面超时和正常退出，跳过隐藏 Windows 任务栏的动作。
- [桌面回归检查](test-output/native-experience.txt)记录 136 项通过，含聊天输入、切窗后恢复、界面绘制、菜单和桌面层故障处理。屏外全桌面截图中仍保留旧五键快捷栏作为布局测试对象。新 Dock 使用独立的[常态](test-output/dock/rest.png)和[悬停](test-output/dock/hover.png)渲染测试，图标为测试数据。
- 单独执行 `.\desktop\build.ps1 -CheckSystemDock` 会在真实桌面尝试短暂接管并自动恢复。应先正常退出日常实例，确保单屏、原任务栏可见，且前台是普通应用窗口。此项不包含在默认编译或屏外检查中。

### 模型、凭据和对话

```powershell
python -B -X utf8 -m unittest conversation.test_model_providers conversation.test_private_ai conversation.test_cloud conversation.test_budget conversation.test_budget_window conversation.test_budget_restart conversation.test_interruption conversation.test_dialogue_cases conversation.test_bilingual conversation.verify_private_ai_host conversation.verify_model_editor conversation.test_private_credential conversation.test_service conversation.test_proposals conversation.test_clips conversation.test_speech_input conversation.test_voice_session
```

本轮 135 项通过。验证了 13 个服务商及自定义入口的请求和回包、凭据隔离、预算、启用确认、C# 和 Python 通信以及本地 HTTP 服务。使用合成回复和本机回环服务，没有向真实厂商发送付费请求。只保存一份活动配置。切换到新地址后需要新的密钥。自定义模型应兼容所选协议和应用要求的 JSON 输出。

## 接管边界

- [窗口管理](../desktop/SystemDock.cs)与桌面壁纸分开运行。启动时逐屏检查 Dock 窗口的点击位置，再由[守护进程](../desktop/ShellTaskbar.cs)核对进程和窗口，注册紧急恢复键，通过 [Windows 任务栏和 AppBar 控制](../desktop/ShellTaskbar.Native.cs)预留空间。未设置登录自启，也没有替换或终止 Explorer。
- 正常退出、守护进程发现主界面心跳超过 7 秒、窗口失效或配置冲突时会尝试释放占用并恢复已隐藏的任务栏。显示器或缩放改变时可重新启用。系统托盘和 Windows 开始菜单仍由 Explorer 提供。访问原托盘时可按 Alt+Shift+D 暂时切回。
- 实机已覆盖单屏接管、恢复键及再次启用。多屏热插拔、独占全屏、长时间运行、真实进程崩溃以及逐个应用的鼠标操作尚未完成实机验证。没有主动结束用户进程。
