# Amadeus 应用图标

[Amadeus.ico](Amadeus.ico) 可直接编入 Windows 程序。图标沿用桌面顶栏的蓝色 A 与圆点，把字母横杠画成青绿色的声波。字形、曲线和底板由 [AmadeusIcon.cs](AmadeusIcon.cs) 中的矢量路径绘制，不依赖字体、人物素材或下载资源。预览图的尺寸标签使用 Windows 自带的 Segoe UI。

![在浅色和深色背景下查看十档图标](Preview.png)

图标含 16、20、24、32、40、48、64、96、128、256 像素十档 32 位透明图层。16 至 24 像素采用加粗笔画、较大的圆点和简化光影。16 至 128 像素采用带 AND 遮罩的 DIB，保证旧版 WinForms 在调用 `ToBitmap()` 时可以读取。256 像素采用 PNG。

## 开发者重建与检查

在本目录执行以下 PowerShell 命令即可重建同名 ICO 和预览图。使用本机 Windows x64、.NET Framework 4.8 和系统 C# 编译器，无需安装组件。

```powershell
.\Build-Icon.ps1
```

脚本会在本目录创建一个名称带空格的临时目录，用 `/target:winexe /win32icon` 将图标嵌入测试程序，验证关联图标、WinForms 读取 16 至 128 像素图层、Windows 原生提取全部十档图标以及透明边角。完成后清理测试程序。脚本不启动桌面宿主。

本机用 Windows PowerShell 和 PowerShell 7 重建均通过上述检查，两次输出的 ICO 完全相同。交付版共 178,720 字节，SHA-256 为 `F53F7D946D3BA2565C67F3358BE0EE2F1CDC03327397C0589360BB13FE5EE3C2`。已检查深浅背景的原尺寸预览，未更改真实桌面图标或系统缓存。

正式构建时在编译参数中加入 `"/win32icon:$PSScriptRoot\art\Amadeus.ico"`，其中 `$PSScriptRoot` 指向 `launcher-v1`。发行的 EXE 运行时可直接使用 `Icon.ExtractAssociatedIcon(Application.ExecutablePath)`。在本机旧版 .NET Framework 中，直接使用 `new Icon(path, 256, 256)` 会选到较小的图层。需要完整 256 像素图像时可使用 Windows 原生图标提取接口。
