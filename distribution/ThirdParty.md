# Amadeus · 组件与素材说明

本项目为非官方桌面应用。按项目发布者确认的授权，本发行包随附本版运行所需的人物素材、动画与中日录音。素材和录音的权利分别归其权利人所有。公开下载并不表示第三方素材可另行提取、转授权、训练或独立分发。

## 随附组件

- Microsoft Edge WebView2 SDK 1.0.3537.50 的 x64 加载器和 .NET 组件。许可与声明在 desktop\bin\WebView2-LICENSE.txt 和 WebView2-NOTICE.txt。
  https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.3537.50
- Python 3.14.11 Windows embeddable package (64-bit)。含随发行版提供的依赖及其声明，请参阅 .venv\Scripts\LICENSE.txt。应用仅调整了 python314._pth 中的模块搜索路径。
  https://www.python.org/downloads/release/python-31411/
- aiohttp、aiohappyeyeballs、aiosignal、attrs、frozenlist、idna、multidict、propcache、yarl。各组件的版本和原始许可随附在 .venv\Lib\site-packages 中各自的 .dist-info 目录，含 aiohttp 所用 llhttp 的声明。
  https://pypi.org/project/aiohttp/
- 语音输入使用 whisper.cpp v1.9.6 的 CPU 后端和 OpenAI Whisper 多语种模型的 GGML 量化版本。编译时将源码诊断路径处理为相对路径。分别参阅 conversation\asr\whisper.cpp-MIT.txt 和 conversation\asr\Whisper-MIT.txt。
  https://github.com/ggml-org/whisper.cpp/tree/96ec4d9823e9d0211944172da35f9f29134af990
  https://github.com/openai/whisper
  https://huggingface.co/ggerganov/whisper.cpp/blob/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-tiny-q5_1.bin

## 系统组件

Windows、.NET Framework、系统语音和 Microsoft Edge WebView2 Runtime 由使用者的系统提供。程序不包含 Windows 语音包。可选云服务由各自的服务提供商运营。
