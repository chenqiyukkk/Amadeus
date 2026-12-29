# 在本机查询程序、标准文件夹和音量

从项目根目录打开 [Start-Amadeus.cmd](../Start-Amadeus.cmd)，点击人物，在临时输入框中输入一条命令。壁纸只显示清单数量。要看名称，按 Esc 回到调试窗口后再输入一次，或直接打开 [Start-Amadeus-Debug.cmd](../Start-Amadeus-Debug.cmd)。查询完成时人物点头。无法核验时显示提示，不使用推测值。

| 输入 | 在本机读取的内容 | 限制 |
| --- | --- | --- |
| 应用清单 | 固定位置核实到的白名单程序 | 只覆盖[目录表](../system-actions/Catalog.cs)内的候选，不枚举所有已安装程序，不启动程序 |
| 相关程序 .pdf | 白名单中建议处理该扩展名的可用程序 | 仅接受一个点加 1 至 11 个英文字母或数字，忽略大小写。不检查文件或系统默认关联 |
| 文件夹清单 | 下载、文档、图片、音乐、视频中可核实的本地标准文件夹 | 跳过已重定向或无法核实的目录，不列举内容 |
| 查看音量 | 默认多媒体输出音量百分比及静音状态 | 仅按需读取一次，不调整音量，不读取麦克风、显示器亮度或媒体信息 |

空清单表示本次未核实到匹配项。查询只能从本机入口触发。独立的 [desktop/Start-Amadeus.cmd](Start-Amadeus.cmd) 默认不开启该入口。专用面板的样本操作、设备调整等固定命令在这里会收到本地拒绝提示。旧版桌面操作继续使用独立的原生审批流程。普通聊天仍按原设置处理，请勿将私人文件、密钥或任意指令粘贴到聊天框。

## 接口与边界

- [LocalQueries.cs](LocalQueries.cs) 为同一个原生控制窗提供 `bool TryLocalQuery(string text)`。由 [临时输入框](WallpaperMode.cs) 和 [调试窗](Controller.cs) 在 `Program.Local` 模式下、系统请求和聊天分流之前调用。返回 `true` 即已接管请求，包含格式错误、拒绝和读取失败。返回 `false` 才继续旧流程。
- 只向 [Engine.Submit](../system-actions/Engine.cs) 提交四种固定请求 `app.list`、`app.related`、`folder.list`、`audio.status`。只接受动作相符且状态为 `read` 的回复。没有接入通用命令、确认、提醒轮询、文件操作或网页回调。单次读取使用独立引擎，在后台完成并释放，不保留计划。新输入优先，过时的结果被丢弃。
- 清单名称仅在原生调试窗口可见。壁纸页收到固定格式的数量摘要或音量、静音读数。此路径不建聊天轮次，不把清单或请求写入聊天记忆，验收日志只写检查结论。

## 构建与验证

全新启动由桌面构建脚本生成依赖。已有旧版时先退出宿主，再在项目根目录运行以下命令。

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\desktop\build.ps1
~~~

[构建脚本](build.ps1) 遵循 [动作库构建契约](../system-actions/run.ps1)，用 Windows x64、.NET Framework 4.8、C# 5 和系统 WinRT 元数据，从本项目源码生成独立的 `desktop/bin/Amadeus.Actions.dll`。编译时用 `LocalActions` 别名隔离同名宿主类型。构建在 `desktop/.cache` 的单独目录暂存，检查两个宿主互斥量与待更新文件占用状态后再写入 `desktop/bin`。不改 `system-actions/bin`，无需另开控制台。没有新增第三方包，既有 WebView2 依赖和许可证见[清单](DEPENDENCIES.md)。设计来源见[调研](../research/system-actions-expanded.md)。

本轮独立检查通过 C# 5 内存编译，用实际动作库和替身界面通过 48 项断言。实际白名单查询覆盖程序清单、`.TXT` 和无匹配的合成后缀。没有运行目标程序、查询用户目录或读取真实设备。

[壁纸验收](WallpaperChecks.cs) 通过 `await VerifyLocalQueries()` 在隔离预览中使用 `TestPrompt`，依次提交「应用清单」「相关程序 .TXT」「相关程序 .txt .pdf」「演示移动」。核对字幕内容、输入框收起、聊天轮次及回复数不变、没有文件计划和日志对象。验收模式禁止此适配器读取标准文件夹和音量。替身断言不覆盖真实 WebView2 渲染，整体验收结果以宿主报告为准。
