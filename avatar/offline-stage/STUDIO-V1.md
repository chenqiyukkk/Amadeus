# Amadeus 离线动画试用

[在浏览器里打开动作研究室](index.html)　·　[观看 22 秒样片](review/Amadeus-motion.mp4)　·　[查看桌面接取效果](review/07-drop.png)　·　[打开 Blender 工程](maker/Portrait-study.blend)

## 怎么比较

1. 在“面部与语音”里点“对照原画”，按同一视角比较眼睛、刘海、领口。用鼠标拖动转头，或点“连续转头”。六组试听各有日语和普通话录音。预览使用自己的浏览器偏好，不会改动桌面端语言。
2. 切到“全身动作”，点“连续演示”。也可以用左右键移动，按空格暂停。在右侧拖动实验笔记到人物身上，等她伸手再选操作。这个网页不会读取、移动、打开或回收文件。
3. 桌面端更新后，右键托盘可以直接打开“离线动画预览…”。要在壁纸中试用，勾选“试用预渲染全身动画（重启后生效）”，保存草稿，退出后再启动 Amadeus。选择白大褂和全身视图。取消勾选并重新启动即可切回。试用默认关闭，半身、近景和经典服装沿用原有桌面画法。
4. 桌面中的文件菜单可以提交真实系统请求，和预览页的演示互相独立。使用本机普通权限，桌面人物可见且静止时，拖一个本地普通文件或快捷方式到人物身体上。松开只显示菜单。打开、定位和管理员运行取决于文件类型、权限和系统确认。符合回收条件时，选“移入回收站”后还有一次默认取消的确认。回收快捷方式只处理链接本身。详见[菜单边界](../../integration/drop-acceptance/README.md)。

## 素材与运行方式

近景使用项目内的 Kurisu-Lab.blend 和 front.png。在 Blender 4.5.9 中调整眼睛、睫毛、口型、颈部、头发和材质。新工程的第 25 帧为正面，第 1–49 帧每帧相差 3°，左右各 72°。Blink、Vowel 分别控制闭眼和开口。原始工程保留。七张无损 WebP 保存 49 张 800×1000 近景和对应的表情区域。口型按录音能量控制开合，暂未做音素级唇形。

全身动作由项目 kurisu3d 的绑定模型、步态和着色器离线生成。15 段共 478 帧，单帧 480×800，素材采样率 24 帧/秒。四段转身与行走分别朝向左右，单周期前进 300.8 像素，切换点在双脚支撑的姿势。其余 11 段含 388 对闭眼和开口覆盖块。转身和行走时使用已绘制的面部。桌面试用只在有完整一步的安全空间时出发。运行时使用二维画布与按需解码的图集，无需启动 Blender 或实时绘制三维网格。

近景与全身来自两套渲染设置。全身的眼睛、外套和发丝高光与近景仍有区别。近景只在研究室中可交互对照。大尺寸屏幕中全身源帧放大时会偏软。试用版的叉腰暂用思考动作，眨单眼暂用点头反馈。

## 验收

- 已解码核对全部全身帧和 49 个近景角度。全身脚底下沿在 783，左右转身末帧分别和对应行走的首帧逐像素一致。表情覆盖检查见 [expression-check.json](body/expression-check.json)。
- 试听用项目自带的 12 条录音。样片用同一网页按固定时钟导出，开头有一段日语录音，其余动作没有配乐。视频与音轨各 22 秒，画面 1440×880，24 帧/秒。
- [桌面试用截图](review/02-hand.png)来自隔离 Chromium。测试使用桌面端 bridge.js、NativeLayout.js 和同一个 trial.js，将页面请求限定在本机文件并模拟 WebView 消息。已测全身动作、口型、左右移动、重返原位、道具、换装、半身切换、暂停和 3840×2160 画布。
- [短时对照数据](review/profile.json)来自分别新建的 Chrome 进程，CSS 视口 1600×900，画布 3840×2160。各运行一次，私有内存统计整棵测试浏览器进程树。旧版与试用版待机 6 秒后分别为 804、619 MiB，往返后分别为 919、916 MiB。缓存和采样时刻会影响数据。尚未验证真实桌面长时间使用、显存、扬声器听感、Explorer 拖放、管理员启动、回收及还原。
- 语音和文件操作验收分别见[语音报告](../../integration/voice-acceptance/README.md)和[拖放报告](../../integration/drop-acceptance/README.md)。

## 本机复核

在本目录运行下列命令。浏览器测试依赖本机 Chrome 或 Edge、Node 与 playwright-core。可用 PLAYWRIGHT_CORE 和 CHROME_PATH 指向本地安装。Python 检查需要 Pillow 和 NumPy。choice.py 在 Windows 临时副本中测试开关、更新后校验与失败回退，不更改用户设置。

```powershell
python -B maker/verify.py
python -B maker/choice.py
node maker/check.cjs
node maker/native-check.cjs
node maker/compare.cjs
```

重建近景时使用 Blender 后台加载原工程，运行 maker/build_head.py 并传入 `--out <临时输出目录> --height 1000 --samples 14 --frames all --alt --save`。随后运行 `python maker/pack.py <临时输出目录>` 更新图集。全身模型的重建方式见 [body/README.md](body/README.md)。body/work 为生成缓存，播放时无需读取。

maker/native-pack.py 在已校验的旧版桌面脚本基础上生成可选的 trial.js。重建后需要重新验收图集、动作和内存，并同步 desktop/OfflineMotion.cs 和 integration/ProductEntry.cs 的长度及 SHA-256。启动器和宿主都核对原始、旧版和试用三份资源的身份。默认不会加载试用包，校验失败会保留原版。
