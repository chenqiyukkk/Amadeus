# Amadeus 桌面控件的设计依据与许可

这份记录将上游公开说明与本项目的设计选择分开。下表右栏是针对 Amadeus 的取舍，不能作为原生宿主已实现或实机已验收的证明。

## 交互与材质

| 参考资料与可核实的行为 | 在此桌面上的取舍 |
| --- | --- |
| Apple 将玻璃主要用于导航与控件，对承载大量文字的浮层推荐更有遮盖力的材质。[HIG · Materials](https://developer.apple.com/design/human-interface-guidelines/materials) | 把边缘高光留给 Dock 和输入区。对话与设置加强底色，消息、说明和列表避免层层叠加模糊。用红发、白衣和浅蓝灰背景分别检查文字。 |
| macOS 可独立调整 Dock 基准尺寸与悬停放大程度。[Apple · Desktop & Dock](https://support.apple.com/en-gb/guide/mac-help/mchlp1119/mac) | 按钮命中框保持固定，只移动和缩放内部图形。键盘焦点也能辨认目标。减少动态效果时用底色或描边反馈。 |
| Apple 建议侧栏层级简短，允许按需收起。首次提示应短、可跳过，并可稍后重看。[HIG · Sidebars](https://developer.apple.com/design/human-interface-guidelines/sidebars) · [HIG · Onboarding](https://developer.apple.com/design/human-interface-guidelines/onboarding) | 设置保持一级分类。人物右侧的聊天由同一输入入口展开、收起。引导贴近操作位置，跳过也能立即聊天。右置是为了避开人物与桌面图标。 |
| Seelen UI 将应用 Dock、工具栏和窗口管理分成不同入口，提供自动隐藏及窗口预览。[官方产品页](https://seelen.io/apps/seelen-ui) | Dock 只放 Amadeus 高频操作。保留 Windows 任务栏和原生图标，快捷方式交给 Orbit，页面不模拟另一套启动器。 |
| Rainmeter 单独设置点击穿透、保存位置和目标显示器，也支持按锚点定位。[Manage](https://docs.rainmeter.net/manual/user-interface/manage/) · [Skin sections](https://docs.rainmeter.net/manual/settings/skin-sections/) | 恢复时重新检查所选屏幕、可用区域和保留区。失去安全位置时收起对应控件，保留宿主已有的托盘或快捷键入口。 |
| Windows 将窗后 Acrylic 和应用内 Acrylic 分开，指出模糊效果的 GPU 成本并说明高对比度、关闭透明效果及节电场景的降级行为。[Microsoft · Acrylic material](https://learn.microsoft.com/en-us/windows/apps/design/style/acrylic) | 仅模糊可见控件下方的内容。降级时提供更实的底色、清晰边界和高对比文字。网页自定义样式需要自行适配这些状态，不能假设 Windows 会代为修改 CSS。 |

## WebView2 集成边界

- **玻璃底图**　WebView2 控制器的默认背景只接受完全透明或完全不透明。CSS 滤镜依据元素所在文档的绘制层次读取背景。由此推断，同页有本程序壁纸时可模糊真实的页面内容，拆成独立透明窗口后则不能指望 CSS 自动采样 Explorer 或其他窗口。可按同一坐标重绘自有纹理，明确为近似效果。系统级模糊需宿主另外实现和验证。无需抓取用户桌面。[WebView2 · DefaultBackgroundColor](https://learn.microsoft.com/en-us/microsoft-edge/webview2/reference/win32/icorewebview2controller2) · [CSSWG · Filter Effects 2 编辑草案](https://drafts.csswg.org/filter-effects-2/#BackdropRoot)
- **缩放与命中**　WebView2 的栅格缩放涉及显示器 DPI 和文本缩放。切屏或缩放变化后重新测量，不重复乘缩放系数。现有宿主采用目标屏幕内的物理像素，局部页面应按实际视口与宿主区域换算，并计入局部窗口偏移。页面的 `pointer-events` 只负责网页内部命中，窗口范围和 Explorer 穿透仍需宿主校验。[WebView2 · RasterizationScale](https://learn.microsoft.com/en-us/microsoft-edge/webview2/reference/win32/icorewebview2controller3) · [现有布局换算](../desktop/NativeLayout.js) · [已有桌面入口与验收边界](../integration/NATIVE-EXPERIENCE.md)
- **消息与凭据**　宿主应校验页面来源、操作名称、参数类型和范围，限制导航。凭据只交给宿主自己的安全界面处理，网页仅发起管理请求并接收状态。未接入时明确说明不可用，禁止把密钥写入消息、日志、截图或页面存储。[Microsoft · Develop secure WebView2 apps](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security)

## 许可与素材范围

| 对象 | 核对记录及范围 |
| --- | --- |
| Seelen UI | 根 [package.json](https://github.com/eythaann/Seelen-UI/blob/master/package.json) 声明 `AGPL-3.0-or-later`，仓库附 [GNU AGPL v3](https://github.com/eythaann/Seelen-UI/blob/master/LICENSE)。仅参考公开产品交互，不引入源码、主题、图标或二进制。 |
| Rainmeter | [项目说明](https://github.com/rainmeter/rainmeter/blob/master/README.md) 与 [许可证](https://github.com/rainmeter/rainmeter/blob/master/LICENSE) 标明 GNU GPL v2。仅参考位置与交互设定，不引入程序或皮肤。第三方皮肤的授权需分别核实。 |
| Apple 与 Microsoft 设计资料 | 仅概括公开行为，未把指南当作字体、图标、插图、示例代码或截图的再分发授权。[Apple 网站使用条款](https://www.apple.com/legal/internet-services/terms/site.html) · [Microsoft Learn 使用条款](https://learn.microsoft.com/en-us/legal/termsofuse) |
| WebView2 | 现有宿主使用 [SDK 1.0.3537.50](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.3537.50)。已核对构建产物中的微软三条款 BSD 式 [LICENSE](../desktop/bin/WebView2-LICENSE.txt)。宿主分发时按[依赖文档](../desktop/DEPENDENCIES.md)保留许可与第三方声明。[运行时](https://developer.microsoft.com/en-us/microsoft-edge/webview2/)另有条款。此设计目录不打包 SDK 或运行时。 |
| 项目内角色 | [现有素材记录](../avatar/kurisu2d/DEPENDENCIES.md)将角色包及含该形象的截图和录屏限定于本机私人测试，尚未核实商业使用或再分发授权。外发或开源前需移除这些内容，或另行取得授权。 |
