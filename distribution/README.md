# Windows x64 便携版

普通使用者请下载 [Release 附件](https://github.com/chenqiyukkk/Amadeus/releases/latest) 并阅读 [使用指南](Quickstart.md)。下面是维护者重新打包已有授权素材的步骤。

## 需要准备

- 公开源码的 Git 工作副本，Windows x64、.NET Framework 4.8、PowerShell 7、Python 3.11 或更高版本。
- Visual Studio 2022 或 2026 的 x64 C++ 桌面开发工具、Windows SDK 和 CMake 3.22 或更高版本。可将 CMAKE_BIN 环境变量指定为 cmake.exe 的完整路径。
- 版本 20261229.12 的完整授权运行目录。需要原始双档 frames.pak、两份二维资源、设置图、动作图鉴和 474 段匹配的中日台词。请勿将媒体、运行记录或模型提交至 Git。
- 在可写的本地短路径构建，不用管理员权限。构建输出和测试目录必须是新目录。

## 构建

在仓库根目录用 PowerShell 执行。请按实际位置修改示例路径。

```powershell
$media = 'D:\Assets\Amadeus-12'
$cache = 'D:\Build\dependencies'
$out = 'D:\Build\release-12'
python -B .\distribution\package.py --assets $media --cache $cache --work $out --fetch
```

首次运行传入 `--fetch` 可下载并校验固定版本的 Python、依赖轮子、识别器源码和听写权重。后续可复用同一缓存。桌面构建脚本会验证 WebView2 SDK 的 SHA-256，缺少时从 NuGet 获取。需要离线重建时，请预先准备 `desktop\.cache\WebView2.1.0.3537.50.nupkg` 和依赖缓存。

`package.py` 在输出目录创建独立编译树和全新的 Amadeus 目录，生成 ZIP 与 SHA256SUMS.txt。不会修改已安装的桌面或从运行目录复制可执行文件。每次编译的 .NET 程序可能有不同的构建标识，使用当次生成的校验值。

## 复测

下面的命令会执行本次构建的程序。请只用于自己构建或信任的版本。正常使用不需要运行这些测试。

```powershell
$zip = Join-Path $out 'Amadeus-20261230.1-Windows-x64.zip'
$hash = ((Get-Content -LiteralPath (Join-Path $out 'SHA256SUMS.txt') -Raw) -split '\s+')[0]
python -B .\distribution\test_zip.py $zip 'D:\Build\复测 12' $hash --cache $cache
```

测试会校验 ZIP、解压到新目录、复核文件白名单和动画索引，并在只提供系统目录的 PATH 下运行 `Amadeus.exe --verify-experience`。桌面检查使用屏外窗口和模拟输入。朗读测试只检查内存中的 PCM，听写测试用包内台词替代麦克风。最后在测试副本里暂时改变 Amadeus.Actions.dll 的文件内容，确认启动器拒绝组件错配并恢复文件。

## 发行边界

- `compact.py` 保留 768 PPU 档原始无损 WebP 数据，重新映射页码并逐帧检查裁切与动作时长，给启动器和宿主写入同一份编译期索引。
- `content.py` 只从固定台词和资源清单确定文件名，校验 `assets.json` 与录音元数据。没有遍历用户缓存的步骤。
- `PortableSpeech.cs` 在独立构建中接管本机朗读，直接读取角色录音，动态句子经 GsvPipe 调用独立 CPU 组件。未安装时保留字幕。
- `Recognize.cpp` 与 `local_input.py` 处理手动语音草稿。识别器由固定提交的 whisper.cpp 在本机构建，只接收受控管道中的五秒音频。原工程的录音确认、取消和草稿校验仍然有效。
- 依赖及素材说明见 [ThirdParty.md](ThirdParty.md)。完整开发工程的双档播放器和本地合成流程可以继续独立编译。

## 从旧版便携包重建主包

使用经过 SHA-256 核验的 20261229.12 Windows x64 发行 ZIP 时，可以免下载复用原来的动画、固定录音、听写和嵌入式 Python。桌面宿主与启动器仍从当前源码构建。输出和解压目录都要选择不存在的本地短路径。

    python -B distribution/rebuild.py --base D:\Build\Amadeus-20261229.12-Windows-x64.zip --sdk D:\Build\WebView2.1.0.3537.50.nupkg --work D:\Build\release-13
    python -B distribution/test_zip.py D:\Build\release-13\Amadeus-20261230.1-Windows-x64.zip D:\Build\verify-13 <主包SHA256> --reuse-12

在解压验收副本内运行 Install-Voice.cmd，安装同一版本的 CPU、Encoders 和 Synthesis 组件。然后在该副本运行 desktop\diagnostics\Voice.exe --with-voice，验证 474 条固定台词、两种语言的真实新句以及合成取消。测试不会打开扬声器。开发者可用 distribution/voice 下的源码对照已安装的 engine.py 和 worker.py。

## 20261230.1 发布检查

- 以校验过的 20261229.12 ZIP 为输入，核对新包的 779 个文件和 2,666 张图集。首次屏外测试在走回原位时超时。同一 ZIP 重新解压到独立目录，用原时限跑完 239 项检查。启动器对故意错配的动作库返回错误码 5。
- 未安装自由朗读时，日语与普通话的 474 段内置台词都能读取，额外新句只显示字幕。离线安装组件后，桌面宿主通过独立进程为两种语言的新句生成非静音的 48 kHz PCM，合成中途取消通过。
- 包内中日语音输入样本都成功转成未发送的草稿。测试在已有 .NET Framework 和 WebView2 的 Windows 环境完成，未连接付费对话模型，未使用真实麦克风或扬声器。CPU 推理耗时受处理器和可用内存影响，普通话可能带有口音。

## 20261229.12 发布包验证（历史记录）

| 项目 | 本次结果 |
| --- | --- |
| 包与源码 | 777 个文件，解压后 1,220,883,921 字节。原工程的 108 项 Python 测试、7 项布局测试、212 项模拟桌面检查均通过 |
| 媒体 | 2,666 张 WebP 图集的尺寸与散列、8,540 帧的裁切范围及 474 条中日录音的台词与音频一致 |
| 启动与操作 | 完整 ZIP 解压至新建的含空格和中文目录，清除系统 Python 路径，运行启动器并通过 239 项屏外检查。改动测试副本的组件后，启动器以错误码 5 拒绝错配 |
| 声音 | 474 条录音通过实际程序的选择器读出。Windows 日语与普通话新句均生成 PCM。用包内录音完成两种语言的草稿转写检查 |

这些结果来自一台已有 .NET Framework 和 WebView2 的 Windows 机器。测试未使用真实麦克风、扬声器、付费模型账户或个人文件，未在刚安装的 Windows 系统和所有多屏布局上复测。
