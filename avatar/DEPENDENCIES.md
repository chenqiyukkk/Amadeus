# 素材、依赖与许可

## 私人素材

早期桌宠项目中的原始图片由本机用户提供。浏览器分层裁切这些图片。原作参考截图和图像序列不随源码提供。

| 本地文件 | 旧目录相对路径 | 用途 | SHA-256 |
| --- | --- | --- | --- |
| `assets/canonical-base.png` | `references/canonical-base.png` | 1205 × 1306，人物和静止手臂 | `F8324B0E2E36CC7A77D9D8E30D8EF089DBFE78BDBCD3113E2E25FB48B3FF6DBA` |
| `assets/waving.png` | `decoded/waving.png` | 2172 × 724，第二帧的手掌和动作参考 | `5798F3A4FD7FF6B3735C0408C086644B1AF257A39BA5570EFB3D97336556C688` |

角色形象及衍生素材仅用于本地私人原型，未核实对外发行或商业授权。原作角色权利归相应权利方。没有对图片、截图或视频授予开源再分发许可。项目内 `.gitignore` 排除了私人图片与 `preview/`，手工复制、压缩或打包时仍须自行排除。对外分发前应替换为获授权素材，复查截图、视频与宿主测试输出。未使用原动画音轨、第三方角色模型、第三方字体文件或新生成的其他角色图。

## 运行与测试

| 项目 | 用途与许可 |
| --- | --- |
| 页面、动画脚本和界面 | 本项目编写，未引入第三方代码包。项目级代码许可由项目所有者确定 |
| 浏览器 | 使用本机 Edge、Chrome 或宿主自带 WebView2 环境，沿用各自许可。浏览器、系统字体均未随模块分发 |
| Node.js 24.12.0 | 仅用于自动测试。Node.js 主体采用 MIT，具体第三方组件见 [随附许可](https://github.com/nodejs/node/blob/v24.12.0/LICENSE) |
| Playwright Core 1.56.1 | 仅用于离线无头测试，Apache-2.0，见 [许可](https://github.com/microsoft/playwright/blob/v1.56.1/LICENSE)。复用本机安装，无运行时依赖 |
| FFmpeg 8.1 与 ffprobe | 仅用于编码、检查无声预览。本机含 libx264 的构建通过 `ffmpeg -L` 报告 GPL-3.0-or-later。未捆绑可执行文件或库。不同构建许可有差异，见 [FFmpeg 许可说明](https://ffmpeg.org/legal.html) |

[上游项目调研](../research/avatar.md) 列出 three-vrm、Cubism、Open-LLM-VTuber、AIRI 的具体版本和许可。它们仅供设计参考，均未作为本模块依赖引入。
