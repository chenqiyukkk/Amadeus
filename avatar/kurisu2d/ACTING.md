# 角色动作与互动验收

[离线互动页](acting.html) · [动作对照](preview/Acting-gestures.png) · [表情对照](preview/Acting-expressions.png) · [手臂过渡](preview/Acting-trajectory.png) · [静音短片](preview/Acting.mp4) · [走动短片](preview/Stroll.mp4)

![咖啡短剧中的待机、眨眼、思索、讲解、摇头、耸肩、叉腰、欢呼、致意和回到待机](preview/Acting-contact.png)

[咖啡短剧](preview/Acting.mp4)由离线页面的画布实时录制，使用原始时间戳，分辨率 1280 × 1024。对应的[逐帧记录](preview/Acting.json)包含构建摘要、动作时间和手臂进度。

## 本机体验

双击 `acting.html`，选白大褂或经典常服，切换半身、全身和抱臂。选“走动”会自动切到全身，走出一段、停留，再回到原位。走到一半点“叉腰”或其他动作，她会在当前位置收步，转身面向你，完成动作后再走回来。点“停步”或按 Esc 会立即回位。系统偏好减少动态效果时，预览页从待机开始，走动会显示相应提示。

点“回到待机”或按 Esc，再轻点头发、脸颊和肩膀。第一次点脸颊会眨一只眼，再次点击会略带疑问地偏头。两次点击需间隔至少 850 毫秒。

## 摇头

![摇头的向左、正面、向右近景](preview/Turn-close.png)

[正速](preview/Turn-normal.mp4)与 [0.4 倍慢放](preview/Turn-slow.mp4)使用同一组 156 帧。独立测试时钟驱动桌面渲染包，分别以 60 和 24 帧每秒编码，便于核对转向和回中时的细节。

动作持续 1.7 秒。固定颈根和肩线，以原画里的眼窝、颧骨、鼻梁、下巴和发束为参考，绘制不同高度的头部深度曲线。沿竖轴转动时，远眼略收窄、近耳从头发后露出，投影随下巴移动。侧发比头部晚约 67 毫秒转向，最后一次小幅回摆缓慢收住。表情和口型一同投影，能边说话边摇头。

在[逐帧像素检查](preview/Turn-check.json)中，以原画坐标衡量转动主体阶段的水平跨度。领带为 0，肩部与头顶均小于 1，鼻部阴影约 103，嘴约 84，下巴约 75。两侧方向的远眼虹膜可见宽度分别为 40 和 39，近眼为 51 和 53。范围仅对应这组确定性近景样本。

## 双手叉腰

![白大褂与经典常服的叉腰动作](preview/Hips-pose.png)

动作持续 3.6 秒。她先抬下巴、挑眉，两肘略有先后地展开，手腕落在腰侧，掌根下压。手背和指节沿原画的线条重新绘制，拇指向腰后收，指腹压出轻微衣褶。她瞥过来，收起笑容，最后依次放下双手。两套服装都使用这一套直立动作。

腰、腰带、衣摆、腿和双脚保持待机姿势。全身画面固定机位，半身镜头沿中线等比拉远至 86.5% 以拍全双手，收手后回到原构图。可查看[同一时刻的半身和全身回放](preview/Hips-motion.mp4)、[逐段对比](preview/Hips-motion.png)、[手腕与衣褶](preview/Hips-detail.png)和[手腕轨迹检查](preview/Hips-check.json)。

[两套衣装的同步检查](preview/Hips-motion.json)包含 268 帧，半身和全身共 536 幅。以每套衣装动作前最后一帧为基准，对动作期间的 216 帧比较未被手遮挡的腰部中线、衣摆中部及画面下方完整腿脚区域。三个区域的像素变化均为 0。录制使用 30 Hz 测试时钟，回放无声。

桌面图集包共有 8 张内嵌图，包括 5 张主体图和 3 张手部图集。62 张不同手型之间预留 24 像素透明间隔，减少手部缩小时相邻手型的颜色串入。备用包包含 67 张图。另可查看[两套衣装](preview/Wardrobe-contact.png)与[走动姿态](preview/Stroll-poses.png)。

## 验收范围

在 Windows 上用本地 Node.js 24、Playwright Core 和无头 Chromium 离线运行。浏览器只读取项目文件。桌面桥接测试用事件模拟 WebView2 传输，在隔离页面加载实际的 `desktop/actor-baked.js`、`bridge.js` 和 `NativeLayout.js`。这些测试没有挂载 Windows 壁纸、调用模型或读取用户桌面。

| 检查 | 观察 |
| --- | --- |
| 动作、语气和点击逻辑 | 22 项通过，覆盖 8 个新动作、5 种新语气、3 个点击区域、连续刷新、暂停、直立叉腰和减少动态效果 |
| [动作和表情实画](preview/Acting-render.json) | 核对单眼眨眼、惊讶睁眼、闭眼、低头幅度、双手高度、5 组完整动作和 5 组中断 |
| [桌面图集](preview/Acting-wrists-baked.json)与[备用包](preview/Acting-wrists.json) | 1920 × 1080 下各运行 8 组动作，检查手腕连通、袖口、手型过渡和画布边界。单手动作覆盖左右两侧，叉腰固定由画面左手先起 |
| [脚部稳定性](preview/Acting-feet.json) | 默认画布和 CPU 读回提示两组均逐帧比较画面最下方 16% 的像素。预热后鞋底位移、变化像素均为 0 |
| 桌面互动 | 模拟 1366 × 768、1365 × 767（125%）及 1920 × 1080（200%）的 9 组组合，覆盖左、中、右布局与 58%、72%、80% 人物高度，核对点击区域、去重、暂停、恢复和下方居中字幕 |
| [独立互动页](preview/Acting-lab.png) | 11 个动作和 10 种台词语气均可点选，检查自动演示、Esc、点击反馈、两套衣装、三种视角、[走动](preview/Acting-stroll.png)、[叉腰](preview/Acting-hips.png)和 4 个窗口尺寸 |

表情识别只看已有台词中的部分中日文短语，可能误判。白大褂抱臂采用专用立绘，常服抱臂组合正面头部和交叠衣袖。说话和其他动作使用正面视角。原画是二维素材，大幅放大时可能看到发束或衣袖边界。演示使用离线页面和无声口型，画面不会反映真实桌面合成器帧率。

## 复测

在本目录运行。使用现有 Playwright Core 和 Chromium，如本机不在默认路径，可用 `PLAYWRIGHT_CORE` 和 `CHROME_PATH` 指定。导出视频需要 ffmpeg，录制短剧另需 ffprobe。

```powershell
node --test tests/acting.cjs
node tests/acting-pack.cjs --host
node tests/presence.cjs
node tests/acting-render.cjs --baked
node tests/acting-render.cjs --check
node tests/acting-trajectory.cjs
node tests/turn.cjs --baked --video
node tests/turn.cjs --check
node tests/hips.cjs --baked
node tests/hips.cjs --check
node tests/hips-film.cjs --baked --video
node tests/hip-studies.cjs
node tests/acting-entry.cjs
node tests/acting-host.cjs
node tests/wrist.cjs --acting --baked
node tests/wrist.cjs --acting
node tests/feet.cjs --acting
node tests/hand-choice.cjs --check
node tests/interrupt.cjs
node tests/interaction.cjs
node tests/verify.cjs
node tests/acting-clip.cjs
```

构建方法见 [README](README.md)。带 `--baked` 的画面对照会更新桌面图集截图。备用包使用 `--check` 只做检查，保留前面的桌面截图。动作和语气的调用方式见 [宿主接口](INTEGRATION.md)。
