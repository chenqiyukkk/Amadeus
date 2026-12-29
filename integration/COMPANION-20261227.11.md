# Amadeus 20261227.11 桌面验收

[使用说明](../README.md) · [动作回放和逐帧查看](movement-review.html) · [试动作与换装](../avatar/kurisu2d/acting.html) · [设置页](test-output/settings-20261227.11/index.html) · [连续对话](test-output/companion-conversation.png) · [会话管理](test-output/chat-window/history-150.png)

## 入口与可用范围

保留整个项目目录。旧版还在运行时，先保存需要的草稿，从托盘退出，再双击根目录的 [Amadeus.exe](../Amadeus.exe)。程序会在启动时完成待更新的桌面宿主构建。在「设置 → 关于及退出」核对构建号。旧进程在退出前继续使用原来加载的页面。

- 点击人物、左键点击托盘图标或按 **Alt+Shift+A** 打开聊天。角色旁边的「对话」按钮已移除。Ctrl+H 打开会话列表，Ctrl+N 新建普通会话。切走时保留草稿，主动按 Esc 收起会清除当前草稿。
- 在「人物与语音」中选白大褂或经典常服。在「交互与性能」中可以调整闲时互动和关闭走动。可直接输入「双手叉腰」「摇摇头」「向左走」「走两步」「换套衣服」。这些动作走本机处理。全身视角有足够空间且系统允许动画时才会迈步。
- 已授权的模型可在重新启动时继续使用。旧版只有保存记录、尚未授权的配置需先点一次「启用并记住」。主动切回离线会保留离线选择。恢复授权时不发送测试消息。
- 普通会话按 Windows 用户加密。每个问题仅携带本会话中服务商、地址、模型、密钥都相同的合格问答，最多最近 8 轮、合计 2400 字。临时聊天只驻留内存，启用在线模型时仍会向它提交本次对话所需内容。可选的长期记忆使用单独的未加密本机库。详见[保存、清理与上下文边界](../conversation/CHAT_HISTORY.md)。

## 动作与画面

[桌面输入框触发的常服叉腰](test-output/companion-classic.png) · [双服装叉腰录像](../avatar/kurisu2d/preview/Hips-motion.mp4) · [正常走动与叉腰](test-output/movement-review/Walk-and-stance.mp4) · [走到一半收到指令](test-output/movement-review/Midstep.mp4)

[待机与叉腰并排对比](../avatar/kurisu2d/preview/Hip-study-full.png)使用相同机位。单独检查绘制手臂前的腰线至脚底，[两套服装的 216 帧](../avatar/kurisu2d/preview/Hip-study-check.json)与各自的待机画面一致。换装时掌根贴合各自衣服的侧缝，详见[手腕与衣袖检查](../avatar/kurisu2d/preview/Wardrobe-review.md)。

| 验收项 | 实际检查 |
| --- | --- |
| 直立叉腰 | 手肘错时打开，掌根压住腰侧，先后收手。站姿使用同一帧的腰线和下半身。两套衣服各有全身和半身视角，合计 536 幅画面。独立比对的 216 帧中，腰部中心、衣摆和下肢检查区域的变化像素均为 0。[记录](../avatar/kurisu2d/preview/Hips-motion.json) |
| 走动和转身 | 按连续角度分别控制头、肩、胯、膝和脚尖。原先正面、斜侧、侧面之间的整张姿势切换已移出桌面与备用包。两套衣服均检查往返、转身、停步、触碰、行进中换装和归位。[分解图](../avatar/kurisu2d/preview/Stroll-turn-steps.png) · [舞台数据](../avatar/kurisu2d/preview/Stroll-stage.json) |
| 途中接动作 | 说话时立即显示字幕与口型，动作等转正后开始。正常与打断两段回放直接取自同一个桌面包的角色画布，左右机位复用同一帧。分别为 724 和 588 帧，均为 1920 × 1080、30 帧每秒，无音轨。[正常时序](test-output/movement-review/Walk-and-stance.json) · [打断时序](test-output/movement-review/Midstep.json) |
| 摇头 | 骨架绕竖轴转动。桌面包显式摇头样本中，鼻部相对头部左右跨度约 102，头顶横移 0，衣领横移约 0.9，单位按设计图坐标折算。重复输入同一个摇头指令可重新开始动作。[分解图](test-output/head-turn/desktop-command.png) |
| 字幕与触碰 | 布局测试覆盖 108 种位置、缩放、工作区和尺寸组合，324 个字幕样本以屏幕下方中线为基准。另检查 12 组半身与抱臂触碰。使用真实页面和桥接脚本另测左、中、右构图与两套衣服下的行走、脚底、腰部和字幕。[桌面图集](test-output/stroll/desktop.json) · [备用包](test-output/stroll/fallback.json) |

### 转身如何对比

使用固定 30 帧时钟，1560 × 1200 的离屏视口。统计原地起转、转正时前后两帧人物轮廓中变化的像素占两帧轮廓并集的比例。透明度阈值为 160。只比较水平中心移动小于 0.2 像素的相邻帧，排除向前迈步的自然位移。以下是四个转身段中的最大值，数值会受到动作速度与边缘抗锯齿影响，不能代替实际观感。

| 衣服 | 本次修正前 | 当前桌面包 | 当前备用包 |
| --- | ---: | ---: | ---: |
| 白大褂 | 23.63% | 7.22% | 7.22% |
| 经典常服 | 41.78% | 9.15% | 9.15% |

[原样本](test-output/turn-review/previous.json) · [正式包](test-output/turn-review/desktop.json) · [备用包](test-output/turn-review/source.json) · [常服旧图](test-output/turn-review/previous-classic-start.png) · [常服新图](test-output/turn-review/desktop-classic-start.png) · [白大褂回正](test-output/turn-review/desktop-lab-home.png)

保留二维分层造型。放大观察待机和起步交界仍能看出眼线、衣褶与阴影细微差别。侧面对齐时远脚会被近脚遮住。半身叉腰镜头会等比拉远以容纳双手。

## 发布检查和边界

- [启动器复核](launcher-next/verified-integrated-root.txt)覆盖根目录入口与独立重建的一致性、配套图集选择、缺包回退和 22 种隔离更新恢复场景。
- [原生窗口验收](test-output/native-experience.txt)使用屏幕外 WinForms、WebView2 和隔离的本机服务。共 204 条通过记录，包含真实编辑框触发换装、叉腰、走动、连续两次摇头、会话切换、未发送草稿和加密记录删除。独立[聊天窗口检查](test-output/chat-window/check.log)覆盖 100%、150%、200% 与 250% 缩放。
- 服务端和对话测试包含 260 项单元与服务测试、10 项私有接口测试、2 项宿主测试及独立进程的首次启用、锁冲突、重启恢复和主动离线场景。测试使用合成记录和本机替身，没有读取个人对话、调用实际付费模型或切换当前运行中的桌面。网络、额度、密钥有效性与真实桌面挂载仍取决于本机环境。

### 复测入口

从项目根目录执行。动作测试需要项目所用的 Playwright Core 和本机 Chromium。可用 `PLAYWRIGHT_CORE`、`CHROME_PATH` 指向本机安装位置。录制和检查视频还需 FFmpeg、ffprobe。浏览器测试使用项目文件或内存路由。

```powershell
node avatar/kurisu2d/tests/acting-pack.cjs --host
node avatar/kurisu2d/tests/verify.cjs
node avatar/kurisu2d/tests/acting-host.cjs
node avatar/kurisu2d/tests/interrupt.cjs
node avatar/kurisu2d/tests/interaction.cjs
node avatar/kurisu2d/tests/hip-studies.cjs
node avatar/kurisu2d/tests/wardrobe.cjs --check
node avatar/kurisu2d/tests/wardrobe-stage.cjs
node --test avatar/kurisu2d/tests/acting.cjs avatar/kurisu2d/tests/walk-controller.cjs
node avatar/kurisu2d/tests/stroll.cjs
node integration/review-turn.cjs
node integration/review-turn.cjs --source
node integration/check-stroll.cjs
node integration/check-stroll.cjs --fallback
node integration/check-head-turn.cjs
node integration/check-head-turn.cjs --fallback
node integration/check-native-layout.cjs
node integration/check-movement-review.cjs
.\integration\verify-ambient.ps1
.\integration\Check-ChatWindow.ps1
python -B -X utf8 integration/test-companion-startup.py
python -IBS integration/launcher-next/verify.py --integrated root
```

`node integration/companion-reel.cjs` 和同一命令加 `--interrupt` 可重新生成两段静音录像。根目录入口的 `--check-build` 与 `--verify-experience` 可分别执行隔离构建和原生窗口验收。待更新时 `--check` 返回 10，完成冷启动后再按实际安装状态判断。
