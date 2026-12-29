# Amadeus 20261229.12 · Windows x64

## 开始使用

1. 将 ZIP 完整解压到本地可写的短路径，例如 D:\Apps\Amadeus。保留 .venv、avatar、conversation、desktop 等子目录，不能只复制 EXE。请勿从网盘同步目录、网络共享或压缩包内运行。
2. 双击文件夹最外层的 Amadeus.exe。使用普通用户权限，便于从资源管理器拖入文件。已有实例时，先从托盘退出旧版。
3. 桌面上未出现人物时，右键任务栏右下角的 Amadeus 托盘图标，选择「选择壁纸屏幕 / 重试」，指定一块屏幕。
4. 点击人物或按 Alt+Shift+A 打开聊天。可以先说「你好」「转一圈」「先向右走，再挥手，最后点头」。也可以在动作图鉴里直接点播。

## 日常使用

- 语音初次默认为日语。托盘「本机朗读」可改普通话或静音，设置会保留。固定台词有中日双语录音。新句使用 Windows 已安装的对应语言女声，缺少时仍显示字幕。
- 想试听录音，可用浏览器打开 integration\voice-acceptance\listen.html。每条都能切换语言试听。
- 手动语音输入可右键选择中文或日语。点击麦克风后在本机识别 5 秒语音，结果只填入草稿。请检查后再发送。转写可能有误，再次点击或切走可取消。
- 从资源管理器拖放本地文件、程序或快捷方式到人物上，松开后才显示选项。可先用临时文本试试「取消」。拖动已打开的程序窗口或任务栏图标不会提供文件。
- 点击托盘菜单可调整服装、人物画面、显示器和声音。切换「人物画面」制作版本后需退出再启动。退出请用托盘菜单。

## 模型与隐私

首次使用无需账号或 API Key。默认离线模式支持固定回复和动作指令。要自由对话，请在「Amadeus 设置 → AI 模型」里添加你自己的本地服务或云端模型，确认使用范围后启用。云服务可能传输对话并计费。不要将密钥发进聊天框。

启动器按目录加载程序。使用后的目录会出现偏好、记忆和缓存。模型配置和对话历史还会使用当前 Windows 账户的 %LOCALAPPDATA%\Amadeus\AI。多份程序可能共用此账户数据。分享给别人请转发原始 ZIP 或 GitHub 下载页，不要转发自己运行过的文件夹。

## 兼容性

推荐 64 位 Windows 11，也可在支持 .NET Framework 4.8 的 64 位 Windows 10 上使用。需要 Microsoft Edge WebView2 Runtime。若启动器提示缺少它，请从微软官方下载 Evergreen 运行时。
https://developer.microsoft.com/microsoft-edge/webview2/

本包包括内置 Python、离线听写、两套服装的完整 768 PPU 动画和 474 条录音。未包含高分辨率重复帧、角色音色训练与合成权重、参考画集或开发环境。离线语音输入使用小型识别模型，和角色朗读是两个独立功能。

此版本没有代码签名。可在 PowerShell 中用 Get-FileHash 检查 ZIP 的 SHA-256，并和发布页的 SHA256SUMS.txt 核对。若文件缺失或校验失败，请重新下载、完整解压到新目录。请勿关闭 Windows 安全防护。

下载与反馈
https://github.com/chenqiyukkk/Amadeus/releases
https://github.com/chenqiyukkk/Amadeus/issues

人物和声音随本包提供。第三方组件和许可见同目录的 THIRD-PARTY.txt。
