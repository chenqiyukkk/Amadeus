# 近透明聊天的材质选择

**给 01 的建议**　人物右侧只用一层近透明材质，继续显示程序自有壁纸。标题和正文使用实色字，调整笔画周围的明度，输入、回看、取消共享同一底图。输入框保留一块贴近底色的平面填充，保证系统编辑器、选区和输入光标清晰。

## Apple 的适用边界

| 材质 | 背景与前景 |
| --- | --- |
| **Regular** | 通过模糊和调整背景明度保护文字，适合侧栏、弹层及密集文字。小控件和符号可随背景切换明暗，大侧栏避免整面忽明忽暗。 |
| **Clear** | 适合照片、视频等丰富媒体之上的少量控件。背景要能接受压暗，前景要粗而亮。它本身缺少 Regular 的自适应调节，两种变体避免混用。 |

亮背景下，Apple 建议可试用 **35% 不透明度的深色遮罩**，小控件可只压暗局部。背景已足够暗时可省略。这个数值仅适用于 Clear 背后的遮罩，聊天面板没有统一的透明度指标。[HIG · Materials](https://developer.apple.com/design/human-interface-guidelines/materials#Liquid-Glass) · [WWDC25 #219 · Principles](https://developer.apple.com/videos/play/wwdc2025/219/?time=631)

## 在 WinForms 中落实

- **阅读**　浅蓝灰背景使用深色实字。白衣、红发或高频纹理进入文字区时，先避让，再按需柔化文字下方的背景。只给主要操作加色。用多行回复、输入光标、思考与取消状态检查可读性。[WWDC25 #219 · Adaptivity](https://developer.apple.com/videos/play/wwdc2025/219/?time=360)
- **辅助功能**　Windows 高对比模式采用系统文字与背景色。鼠标、键盘、按下各有明确反馈，不播放持续动效。Frost 和 Contrast 是本实现的两个备选档。WebView2 仅用于隔离底图，聊天由 C# 绘制。[WWDC25 #219 · 讲稿与辅助功能说明](https://developer.apple.com/videos/play/wwdc2025/219/)

这个实现借鉴 Clear 的通透外观，额外加入聊天需要的局部对比保护。Apple 的原生材质、图标和系统字体未包含在项目里。染色比例、模糊半径和折射量均为本项目的设计值。
