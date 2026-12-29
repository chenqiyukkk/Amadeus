# 局部 WebView2 离屏验证

从项目根目录运行以下两行。依赖系统自带的 .NET Framework 4.8 x64 编译器、已安装的 WebView2 Runtime，以及 `desktop/bin` 中的 `Microsoft.Web.WebView2.Core.dll` 和 `WebView2Loader.dll`。脚本不下载或更新依赖。

```powershell
node .\design-system-v1\build.cjs
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\design-system-v1\webview-test\smoke.ps1
```

[测试程序](GlassCheck.cs) 在一个从不显示的屏外父窗口下依次创建两个 WebView2 控制器。设定两倍栅格缩放，用独立的临时配置加载 `dist/surface.html` 和 `dist/amadeus-glass.inject.js`。只为每个控件的完整虚拟地址提供一次本地文档，拒绝额外资源请求、设备、下载及子框架。没有启动正式宿主、调用对话服务或向操作系统投递输入。编译和浏览器临时文件只放在测试目录新建的 `trial-<随机编号>` 内，脚本退出时清理。

检查两个区域的首次就绪消息、源地址、私有会话、显示尺寸和模糊样式。对话使用合成的问候，Dock 检查五个固定按钮。重复版本和错误会话不能收起控件，下一次有效更新可以收起。通过 WebView2 自身的 `CapturePreviewAsync` 检查透明、半透明及接近不透明的像素，只截取控件内容。

- [最近通过的记录](result.txt)
- [聊天控件 · 772 × 876](panel.png)
- [Dock 含悬停预留区 · 772 × 312](dock.png)

PNG 证明浏览器输出具有透明度。最终桌面材质仍取决于宿主窗口的合成方案。这里没有验证原生图标避让、跨进程点击穿透、输入法、前台焦点、混合 DPI 或用户的日常启动入口。
