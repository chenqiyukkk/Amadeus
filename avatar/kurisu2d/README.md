# Amadeus · 二维人物

[动作与换装](acting.html) 支持白大褂和经典常服。独立页默认原地待机。桌面宿主根据位置、工作区和聊天窗决定能走多远。走动时转身并换脚，停稳后重新朝向用户，聊天或触碰时延后返程。仅限本机个人预览。

[直立叉腰与待机对照](preview/Hip-study-full.png) · [两套服装叉腰录像](preview/Hips-motion.mp4) · [走动和停步逐帧回放](../../integration/movement-review.html)

[正常速度摇头](preview/Turn-normal.mp4) · [转脸慢放](preview/Turn-slow.mp4) · [双手叉腰](preview/Acting-hips.png) · [常服图层与动作](preview/Wardrobe-contact.png) · [两套衣服的往返步态](preview/Stroll.mp4)

[打开动作与表情](acting.html) · [动作无声演示](preview/Acting.mp4) · [新动作](preview/Acting-gestures.png) · [十种语气](preview/Acting-expressions.png) · [逐帧手势](preview/Acting-trajectory.png)

打开 `acting.html` 后可以看自动演示，或单独点选动作与语气。按 Esc 回到待机。在人物身上轻点头发、脸颊或肩膀，分别观察脸红、单眼眨眼和低头看向触碰处的反应。再次点同一区域，反应会有变化。这个离线演示只在自己的窗口显示按钮，不读取聊天记录，不需要模型、麦克风或网络。

[打开互动演示](interaction.html) · [27 秒互动录像](preview/Interaction.mp4) · [分阶段画面](preview/Interaction-frames.png) · [宿主接入](INTEGRATION.md)

旧互动页上，先把鼠标停在两侧的图标上，然后靠近人物并点击肩膀。下方可分别体验倾听、思考、关心、得意、拒绝、傲娇、抬手和挥手。先点“待机”可重新测试悬停。正式壁纸由宿主转发人物命中和坐标。

[自动对话演示](dialogue.html) · [对话离屏实录](preview/Dialogue.mp4) · [六种表情近景](preview/Dialogue-sheet.png)

倾听时轻轻点头，思考时眼神先转开，回复时结合台词和停顿调整眼睑、眉毛、嘴角、脸颊与头部姿态。中日文台词按本地短语推测平静、关心、得意、拒绝、害羞、开心、好奇、惊讶、困倦、怀疑十种语气，个别句子可能判断不准。待机时偶尔微笑、偏头观察或放松闭眼，脚部保持固定。语音开合值优先，无音频时口型按字幕播放一遍。

抬手、挥手和托物首次随机选一侧。12 秒内连续重复同一类手势会换手，不同手势独立选择。手腕转动和手指过渡沿用美术包的逐帧图。另一侧只对手臂局部做镜像，发型、衣襟和图标保持原方向。收手前不会换边。悬停时向图标所在侧轻微示意。

讲解时掌心向外，思索时指尖靠近下巴。耸肩和欢呼由两侧独立的肩、肘、腕和手指配合。两只手开始和结束的时刻略有错开。眨眼时一只眼睛保持睁开，摇头时视线会回到听者身上，致意时头部和肩膀一起下沉。提交新的动作可以打断当前动作。

上版手势参考 · [左右手离屏录像](preview/Both-close.mp4) · [4K 全身](preview/Both-4K.mp4) · [抬手与挥手对照](preview/Both-sheet.png) · [腕部细节分解](preview/Kurisu-wrist-sheet.png) · [六组逐帧稿](../../art-review/Kurisu-2D-Hands/manifest.json)

## 直接查看

用 Edge 或 Chrome 打开下列本地页面即可，无需 Web 服务。每个页面只使用本地文件，关闭标签页即可退出。

| 入口 | 画面 |
| --- | --- |
| [acting.html](acting.html) | 十一种原地动作、走动、两套服装、十组台词语气、三个点击区域和自动轮播 |
| [index.html](index.html) | 纯色背景、全身居中，默认不走动 |
| [front.html](front.html) · [close.html](close.html) · [folded.html](folded.html) | 正面半身、对话近景、抱臂 |
| [demo.html](demo.html) | 静音循环，挥手、倾听、思考、指天、说话、点头、抱臂 |
| [dialogue.html](dialogue.html) | 约 22 秒的半身对话循环，含不同语气和挥手后回到待机，等价于 index.html?demo=dialogue&view=front |
| [interaction.html](interaction.html) | 本地互动页，手动试用靠近、点击、环绕图标、表情和换手 |
| [hands.html](hands.html) | 固定机位，依次演示抬手、原地托物、挥手、放回 |
| [roam.html](roam.html) · [walk.html](walk.html) | 分别进入全身待机和走动演示 |

[抬手动作分解](preview/Kurisu-arm-sheet.png) · [全身 4K](preview/Kurisu-full-4K.png) · [抬手 4K](preview/Kurisu-raise-4K.png) · [托物 4K](preview/Kurisu-offer-4K.png) · [近景](preview/Kurisu-close-4K.png) · [图标联调](preview/Kurisu-orbit-4K.png)

主入口支持 `?view=front|folded|full|close`、`bg=transparent`、`captions=0`、`fps=8…60`、`demo=1|hands|dialogue|walk`、`outfit=lab|classic`。独立页默认待机约 15 帧，眨眼和动作时目标 30 帧，`fps` 是上限。宿主还可通过 bridge 控制帧率、物理分辨率和暂停。页面隐藏时停止绘制。相机只分配人物附近的动态画布，纯色由 CSS 提供。

## 范围与限制

- 正面上身来自 1024 × 1536 的原始平面图。按头部、两侧长发、前发卷、躯干、眼睛、嘴和手臂分层。以领口和腰线为支点控制呼吸和偏头，发束从头部跟随到肩部固定。虹膜、手部序列和五个元音取自共享图稿，眼睑和袖口使用局部路径。独立页按字符节奏和标点估计口型。宿主可按本地播放进度传入张口幅度。人物页不录音，未使用声优音轨或声学音素识别。
- 白大褂正面下半身使用共享包 T02，衣摆、小腿和双脚预先合成静态底层。活动手臂沿原正面图肩线接合，分别控制上臂、肘部、前臂、袖口与手腕。抬手时手肘先外展，掌心经过腰侧向上翻转，挥手和指示的腕部幅度独立。抬手示意、挥手和托物各有 12 张抬起图和 12 张放下图。各段按实际时间采样，前臂、手腕与手指的变化错开。收手采用独立绘制的动作，手肘贴近身体，拇指先松开。托物时手掌摊开，图标收入胸前，不做逐指抓握。
- 两套服装共用一套步态与转身骨架。头部、胸廓、骨盆和脚尖各自有转动时序，衣领、纽扣、鞋面随角度投影。双手叉腰时沿用原来的站姿，手臂分先后抬起，手指接触腰侧，腰带、膝盖和双脚留在原位。
- 白大褂抱臂用独立立绘，常服抱臂用单独的交叉手臂层。需要口型或手部动作时临时切到正面半身，动作结束后恢复抱臂。眼神与偏头继续响应悬停，只轻微带动衣袖。
- 3840 × 2160 指实际画布和截图尺寸。近景会放大原图，腰线、发际或手臂接合处可能看到局部色差及线条差异。这里是分层 Canvas 2D 动画，无 Cubism 模型、三维驱动或音频资源。
- 图标排列由项目的 desktop-orbit 提供。独立入口没有常驻图标、聊天栏和全局鼠标监听。演示中的目标仅供动画验证，不能读写文件或启动应用。普通输入窗口、实际桌面挂载、程序启动和语音归对应宿主负责。

## 接入与复测

[宿主事件与锚点](INTEGRATION.md) · [依赖和许可](DEPENDENCIES.md) · [复测方法和证据](VERIFICATION.md)

在本目录执行 `node build.cjs` 可重新生成私用 bundle.js。需要原目录层级和完整的共享包。脚本对照原包清单校验五张基础图，并对照 hand-frames.json 核验手部的 72 个帧文件与时长，再将它们和源码一起写入 bundle.js。校验失败时保留上一份可用脚本。`node build.cjs --stage` 单独输出到 preview/_stage，供宿主验收期间隔离预览。

桌面版先运行 `node build.cjs`，再运行 `node perf-lab/variants.cjs --desktop` 生成 `desktop/actor-baked.js`。检查两份渲染结果，核对 `desktop/Stage.cs` 中两份长度、SHA-256 与构建输出，再运行 `node tests/acting-pack.cjs --host`。原始包改变后，旧图集不会遮住新改动。这个命令只更新桌面图集，保留性能实验目录里的旧对照样本。

[新动作复测记录与步骤](ACTING.md)

普通入口只需要 index.html、style.css、bundle.js 同目录。独立动作预览另用 acting.html、acting-preview.css 和 acting-preview.js。人物包及预览仅供本机使用。
