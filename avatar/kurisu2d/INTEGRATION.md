# 二维宿主对接

默认入口为 `avatar/kurisu2d/index.html`，首次打开纯色 #3c5569、全身居中站立。另有 `?view=front` 正面半身、`?view=close` 近景和 `?view=folded` 抱臂。与原 `avatar/index.html` 相互独立。构建用 node build.cjs，读取共享二维包，核对 SHA-256 后把本地 PNG 和脚本打包，不依赖网络。不要公开发布 bundle.js、截图或视频。

当前 desktop/Stage.cs 在 Animated2D 模式下，壁纸映射至 `https://amadeus.invalid/wallpaper.html?view=full`，普通预览追加 `&preview=1`，本地调试窗口映射至 `https://amadeus.invalid/portrait.html?view=front&captions=0`。两个 HTML 路径都读取本目录 index.html，资源只需映射 /style.css 和 /bundle.js。沿用 desktop/bridge.js，预览按宿主设置注入悬停和图标脚本。历史入口仍保留供集成方回退。本模块不修改宿主。

- `amadeus:state` 严格接收 `{state:'idle'|'listening'|'thinking'|'speaking',action:string,text:string}`。动作取下表名称，或使用 `none`。只有 speaking 且有文字时显示字幕，可加 `?captions=0`。
- `amadeus:motion` 直接传字符串。front、folded、close、full 切构图。旧命令 on / off 忽略。collect 依次触发原地 reach、store、home，miss 触发原地 reach、miss、home。reset 清除演示。amadeus:moving 发送布尔值，仅供动作调帧。
- `amadeus:pickup` 仅作动画，`{phase:'clear'|'preview'|'reach'|'store'|'stored'|'restore'|'return',shortcut:boolean}`。无文件名、无文件操作能力、无输入监听。
- `amadeus:viewport` 的 `{w,h}` 是物理像素。bridge 的 `amadeus:fps` 接收 `{fps,paused}`，暂停时取消手势与托物演示，恢复不继续旧演示。仅在 `?preview=1`、顶层 amadeus.invalid 且可信左击命中角色时向 WebView 发送 summon。
- 首帧后 `document.body.dataset.ready === 'true'`。错误时为 false 并置 `window.__amadeusStageFault`。其余可检查 art、state、action、frames、viewport、centerX、motion、walk、pickup、grasp、settled、itemVisible。使用 #field、#actor、#tile、#caption 和 #error。

## 新动作

| action | 时长 | 姿态 |
| --- | --- | --- |
| `explain` | 2.90 秒 | 朝一侧摊掌讲解，手腕轻轻起伏 |
| `ponder` | 3.00 秒 | 指尖靠近下巴，视线移向侧上方 |
| `shrug` | 2.70 秒 | 先后抬起两只手，耸肩和挑眉 |
| `cheer` | 2.80 秒 | 两只手分别摆动，带笑闭眼 |
| `wink` | 1.65 秒 | 歪头眨一只眼，另一只眼保持睁开 |
| `shake_head` | 1.70 秒 | 颈根保持稳定，鼻尖、下巴、眼部与发束分别转向再回中 |
| `hands_on_hips` | 3.60 秒 | 双手落在腰带两侧，定住再收回。半身视角略微拉远 |
| `bow` | 2.10 秒 | 闭眼致意，双肩和下颌下沉后回正 |
| `wave` | 2.30 秒 | 单手挥手 |
| `raise_hand` | 2.46 秒 | 单手抬起并伸食指 |
| `nod` | 0.98 秒 | 轻点头 |

通过已有三字段消息触发。没有台词时发送 `{state:'idle',action:'ponder',text:''}`。需要台词时发送 `{state:'speaking',action:'shrug',text:'这不太对吧。'}`。动作结束后页面自动把 `data-action` 置为 `none`，台词仍由宿主按原有时序结束。选择讲解或耸肩不触发拾取或其他系统操作。

## 宿主对话与表情

继续发送已有三字段事件即可。下面是独立页可用的调用示例，每次只发送当前一条，时序演示在 [dialogue.html](dialogue.html)。桌面继续用现有 bridge.js 转发 `{type:'state',detail:{state,action,text}}`。不增加 emotion、hand 等字段，不依赖云服务。宿主若已提供实际口型，仍优先使用该口型。

```js
function show(state, action = 'none', text = '') {
  window.dispatchEvent(new CustomEvent('amadeus:state', {detail:{state,action,text}}));
}
show('speaking', 'none', '累了就休息一下，别硬撑。');
```

| state | action 示例 | text 示例 | 页面反应 |
| --- | --- | --- | --- |
| idle | none | 空字符串 | 视线回正，呼吸与重心轻微变化，不定时眨眼 |
| listening | none | 空字符串 | 偏头、眉峰抬起，接话前轻点头 |
| thinking | none | 空字符串 | 视线先向侧上方，头部稍后跟随，眉形不对称 |
| speaking | raise_hand | 嗯，先把条件列出来吧。 | 平常讲解，标点处停顿 |
| speaking | none | 累了就休息一下，别硬撑。 | 关心，轻微偏头和柔和眉眼 |
| speaking | none | 果然被我猜中了。 | 得意，微抬下巴、挑一侧眉毛、带笑 |
| speaking | none | 不行，我不同意。 | 拒绝，轻摇一次头、目光回正 |
| speaking | none | 才不是特意在等你呢。 | 稍带傲娇，短暂避开目光，脸颊微红 |
| speaking | wave | 那就明天见。 | 收手后笑意和头部运动逐步消退 |

用实际台词即可，无需在字幕里塞控制词。只有 speaking 会根据本地中日文短语规则推断语气，关心优先，其余默认 neutral。规则见 motion.js 中 delivery 函数，可能漏判或误判。没有读取对话服务的内部情绪值。相同状态和相同文字持续刷新不会让口型从头播放。重复同一句时可先发送 idle。独立页的无音频口型读到句尾后合嘴。真实声音播放完仍请发送 idle 或下一个状态。

只读观测值 `document.body.dataset.mood` 为 `neutral`、`caring`、`proud`、`refusal`、`tsundere`、`joyful`、`curious`、`surprised`、`sleepy` 或 `skeptical`，表示由台词推断的目标语气。视觉权重逐渐变化。双眼一起眨眼时，闭合量为 `Number(document.body.dataset.blink)`，范围 0 到 1。单眼眨眼另由动作或点击触发。已有 getAnchors 仍返回头部运动后的双眼中点以及固定脚部锚点。常规待机没有新增定时器、网络请求或提帧事件。左右手选择不依赖表情随机序列。白大褂抱臂保留独立图，常服抱臂有专用手臂层，主要表情适用于正面全身、半身和近景。

## 01 与环绕图标接入人物反馈

在角色 WebView 页面里，等 `document.body.dataset.ready === 'true'` 后发送。由宿主负责用户主动点击的命中、遮挡和坐标转换。人物模块只改变本地姿态，悬停和点按不发送 WebView 出站消息。已有预览页的可信左击仍按原约定单独发送一次 summon。正式壁纸发送 `actor-tap`，桥接按双眼锚点和显示比例还原点击坐标。仅用 `shelf-hover` 无法判断用户是否点击。

| 意图 | 在角色页面派发的事件 | detail |
| --- | --- | --- |
| 进入图标、更新方向、离开 | amadeus:orbit | {phase:'enter' 或 'move' 或 'leave', targetId, normalizedX, normalizedY}，离开只需 phase 和 targetId |
| 人物附近 | amadeus:hover | {targetId:'actor', normalizedX, normalizedY} |
| 移出人物 | amadeus:leave | {targetId:'actor'} |
| 已命中人物的主动点击 | amadeus:tap | {normalizedX,normalizedY}，也可不传 detail，此时从眼睛中点回应 |

下面是同一页面内可直接调用的等价方法。宿主如果只知道一次已确认的点击，可直接用 `window.amadeusAvatar?.tap()`，不需要增加新的桥接消息。不要把指针经过、键盘打开输入框或收到聊天消息当作点击。

```js
const actor = window.amadeusAvatar;
actor.hover('actor', .36, .58);
// 仅在宿主确认点击时调用
actor.tap(.36, .58);
// 指针离开时调用
actor.leave();
```

- 坐标为人物原始视口内的归一化位置，左上角为 (0,0)，两轴均为有限数且位于 [0,1]。原生桌面如果移动或缩放了画布，先扣除目标显示器原点及宿主偏移，按渲染时的缩放逆变换。既有 bridge.js 会对 shelf-hover 做眼睛锚点校正，收到校正后的坐标时不再二次修正。点击命中不使用眼睛位置估算，无法可靠换算坐标时优先使用无参数 tap。
- 兼容旧 hover/leave 以及桥接传来的 native-orbit。后者在人物轮廓附近按近身回应，其余按图标响应。有独立人物命中时优先使用 actor。同一图标同时派发 orbit 和 hover 时按 targetId 去重。旧目标的 leave 不会清除新目标。进入后约 130 毫秒注视，轻微手势间隔 2.5 秒，持续停留保留视线。
- 处于待机或倾听、无托物和手势时接受点击。850 毫秒内的连击只回应一次，约 1.14 秒后回到之前的悬停或待机。新的正式动作、说话、思考、取物或暂停会取消回应。没有后续排队。暂停请沿用 rate=0，页面隐藏也会取消逐帧调度。恢复后如仍在目标上，由宿主重新发送悬停。
- 查看 `document.body.dataset.reaction` 的 none/icon/near/tap 和 `dataset.taps` 的累计已接收次数。点击期间 `dataset.contact` 为 `crown`（双眼上方超过 120 原画单位）、`face`（含无坐标点击）或 `shoulder`（双眼下方超过 285 原画单位）。计时结束或被正式状态打断时恢复 `none`。坐标 API 返回是否接受。测试时使用 [动作演示页](acting.html) 或 [桥接检查](tests/acting-host.cjs)。

## 图标悬停约定

入口同一窗口调用 `window.amadeusAvatar.hover(targetId, normalizedX, normalizedY)` 或 `window.amadeusAvatar.leave()`。等价事件 `amadeus:hover` 传 `{targetId, normalizedX, normalizedY}`，`amadeus:leave` 无参数。位置为整张壁纸客户区的归一化坐标，左上 (0,0)、右下 (1,1)。targetId 只需本地不透明短标识，不要文件名、路径或标题。人物页确认悬停 130 毫秒后才回应，手势间隔至少 2.5 秒。相同目标持续更新位置不会重复触发。原 state、pickup、motion 优先。离开、暂停或场景切换时清理。

`window.amadeusAvatar.getAnchors()` 返回 `{version:1, art, width, height, eyes:{x,y}, feet:{x,y}|null, leftFoot:{x,y}|null, rightFoot:{x,y}|null}`。宽高是物理像素，点在同一个归一化空间，左右按画面方向，半身及近景脚部返回 null。眼睛是眼眶中点估计，feet 为站立基准点，leftFoot 和 rightFoot 跟随各自鞋底。首帧前无锚点。宿主按需读取即可，无需发出全局鼠标事件。仅在本地预览中用匿名示例。

## 服装、走动与原地手势

- 服装由 `amadeus:outfit` 事件控制，`detail` 仅接受 `lab` 与 `classic`。独立页可用 `?outfit=classic`。桌面端发送 `{type:"outfit",name:"classic"}`。复用同一动作时钟、手势和口型。
- 全身就绪后调用 `window.amadeusStroll.start(direction,ambient)`。方向为 -1、0、1，分别表示向左、自动选空位、向右。返回 started、moving、blocked、reduced 或 unavailable。移动阶段记录于 `data-stroll`，依次为 out、rest、return、home。步态由 `stroll.js` 负责，调度和中途收步由 `walk-controller.js` 负责。`stop()` 立即回位。减少动态效果时不启动，暂停、视口变更和拾取清除行程。
- 正式桌面通过 `amadeusLayout.floor()` 获取可行范围，`shift(distance)` 只改人物位移。移动时向宿主发送 `stride` 收起点击区，停下时发送 `rest:<dx>` 更新物理像素偏移，回位时发送 `home`。这些状态仅在阶段变化时同步，宿主仍检查工作区、图标和遮挡。字幕保持在屏幕底部中央。独立文件页用画布的 CSS 位移，无需 WebView。
- `data-walk` 仅在迈步和转身阶段为 true，动作方向和朝向查看 `data-direction` 与 `data-facing`。站姿仍保持固定，奇数宽度在画布内部补偿半像素。抱臂时的手势、说话与接取暂用正面半身。
- `front`、`quarter`、`profile` 是朝向标签。实际绘制使用连续角度。转身起步不计上一个待机帧的等待时间，偶发长帧最多推进 50 毫秒。交谈打断走动时，字幕与口型立即响应，手势等收步并转正后再开始。若在叉腰时要求走动，会先放下双手。强制暂停、显式复位和空间失效仍即时退出。
- 旧版 `getAnchors()` 仍为版本 1，其中 `facing='front'`、`direction=0`。不再使用侧身脚部扩展字段。保留隐藏的 #tile 作为兼容节点，托物图标直接绘制到 #actor，按真实尺寸与位置录制该层即可。实际文件动作仍只由宿主处理。
- 演示由 `amadeus:motion` 事件传入 `collect` 或 `miss` 启动，要求 idle、home 且没有外部拾取任务。约 940 毫秒完成接取，约 1490 毫秒完成收纳或放回。实际集成按 `data-motion`、`data-grasp`、`data-settled` 观察进度。直接调用 `amadeus:pickup` 时用 `data-pickup` 查看宿主控制的阶段，`data-motion` 保持 home。
- `amadeus:moving` 只在手势或操作动画期间临时申请提高帧率，结束后还原。由 [bridge.js](../../desktop/bridge.js) 统一调度。行走中的帧率由 data-walk 提升至 30 帧目标。支持 `?demo=hands&view=full` 查看全套原地示例。

## 手腕与手指过渡

左右按屏幕方向。手势第一次随机选侧，若两次连续动作同类且起始间隔小于 12 秒，则第二次换手，仍在执行的同一动作刷新不换手。托物从进入第一个非 clear 阶段起到清除为止共用同一侧，含预览、托起、收纳、放回或失败。演示与宿主使用相同逻辑。视线和图标位置随托物侧改变，图标内容始终正向。每次绘制后可读取 `document.body.dataset.hand`（`left` 或 `right`），被打断的手收回后才显示下一侧。待机值只供定位，不能据此判断是否正在做手势。没有新增状态字段。

外部接口没有变化。指示手势发送 `amadeus:state`，detail 使用 `{state:'idle', action:'raise_hand', text:''}`。同一条状态连续刷新不会重启动作。抬手约占 0.025 至 0.930 秒，放手约占 1.520 至 2.445 秒。挥手使用 wave，两段分别为 0.025 至 0.820 秒、1.470 至 2.285 秒。接物通过原有 motion 或 pickup 接口。为让放手时各幅图都能显示，收纳后放下已延至 store 阶段第 1.46 秒，仍在原定阶段内。动画若被打断，旧姿势先沿收手路线归位，再切换手型。

素材在构建时嵌入同一 bundle.js，宿主无需额外映射图片。以 [手部清单](../../art-review/Kurisu-2D-Hands/manifest.json) 的局部腕点 (256,420) 配准至袖口，图层按真实帧时长的比例播放。先核对更新的图稿，再用 `node hand-pack.cjs --accept` 记录新的本地校验值。日常只需 `node build.cjs`，不自动接受改动。旧桌面图标实验页自制的五图包保留原有手板兼容路径，当前正式入口与宿主均以本目录的成品为准。

## 宿主播放口型

桌面 bridge.js 另支持消息 `{type:'mouth', active:boolean, open:number}`。open 限 0 至 1，播放期间按实际时间传送，结束发 `{type:'mouth',active:false,open:0}`。桥接写入 window.amadeusMouth，人物只在 speaking 采用这一幅度，元音形状仍由文本决定。data-audio-opening 为正在使用的数值，停用后移除，data-audio-clock 由桥接设置。独立页默认无需这条消息。
