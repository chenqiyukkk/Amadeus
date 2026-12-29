# Amadeus 20261228.1 · 制作和重渲染

[研究室](../index.html) · [验收记录与影片](../review/20261228/README.md) · [全身工程说明](full-rig/README.md) · [源文件 SHA-256](Sources.json)

## 从哪里改

| 目的 | 入口 | 需要知道的事 |
| --- | --- | --- |
| 看全身、切服装、选动作 | [Atelier-Full-Rig.blend](full-rig/Atelier-Full-Rig.blend)、[分镜索引](full-rig/Actions.html) | 走路、拨发、眼口、服装和手指可以在 Blender 内预演。全身工程为独立的编辑副本，具体控制见同目录说明。 |
| 调整脸型和发束 | [Atelier-Head.blend](performance/Atelier-Head.blend) | 第 25 帧正面。第 1–49 帧用于转头检查，贴图已内嵌。编辑基础顶点保留拓扑、物件名、网格顺序和父级。 |
| 改头模生成规则 | [mesh.py](performance/mesh.py)、[InkHead.blend](performance/InkHead.blend) | Blender 生成几何的源头。后者用于查看轮廓和基础材质。直接重跑脚本会重新生成基础网格。 |
| 修改发行版动作 | [动作定义](character/acting.js)、[节拍与物理](performance/performances.cjs)、[镜头](performance/lens.js) | 动作计时、关节求解和接物关键点从这些文件进入离线渲染。仅更改 Blender 时间轴不会自动回写 JS。 |
| 改造型和线色 | [发束与碰撞](performance/vertex.glsl)、[五官和发色](performance/paint.glsl)、[投影](performance/shade.js)、[衣物](performance/fabric.js) | 眼睛采用项目设定稿中各自的颜色，头发有独立发束及其投影。角度、表情、身体转动和衣领接触都参与着色。 |
| 检查成品播放 | [图页读取](player/sheets.js)、[动作衔接](player/sequence.js)、[实际绘制](player/performer.js) | 桌面端按页取透明 WebP，使用同一帧的表情差分。首屏与资源校验由 `desktop` 下的桌面宿主控制。 |

### 制作链

1. 使用项目原有 `art-review/Kurisu-2D` 的正脸、设定图和 `avatar/kurisu3d` 的骨架及身体数据。头部的 81 个曲面由 Blender 导出，`volume.bin` 每顶点存放 3 个位置和 2 个参数坐标。厚度、网格次序和两侧朝向在 `volume.json` 中。
2. 在离线 WebGL 场景组合身体、头、衣物和手指。移动过程中由同一套几何连续转身。头身有不同的转向时机，支撑脚按地面目标求解。发根、肩部和发尾分别跟随，采用每秒 240 次的阻尼积分。拨刘海的驱动和右手落点共用节拍。额发的深度图参与脸上的影子。
3. 分两种采样密度，按正交相机在透明底上渲染。动作和行走以每秒 30 帧为目标，静置循环以每秒 12 帧为目标，包含可衔接的末帧。口型、眼皮和视线的候选画面在相同姿势下使用完整的深度测试，人物手掌可以遮住嘴和眼睛。
4. 打包器裁出每帧内容和局部表情差异，按短段存为无损 WebP，逐页回读像素。宿主验证文件总长、索引和图页摘要。按显示尺寸选 768 或 1,088 像素/米，前后动作使用相同锚点。独立网页研究室使用高清档的原始图页，每张图页逐字节核对。闲时台词的动作由桌面调度表直接导出，配音另由试听索引提供。
5. 日常启动发行版无需安装制作依赖。Blender 内嵌的静态 UV 贴图用于编辑预演。实际发行帧使用逐视角线稿、阴影、材质和动态碰撞。两者的细碎发线、眼睫、衣褶与重叠部分有可见差异。

## 重渲前准备

先在**项目副本**里制作，保留上层原有的 `desktop`、`integration`、`conversation`、`avatar` 和 `art-review` 相对结构。制作无需带入个人设置、模型密钥或会话记录。下列 PowerShell 命令从本文件所在的 `production` 目录开始，使用独立的新输出目录。建议先做 5 帧抽样。整套双清晰度会写入大量临时 PNG 和图页，需要按可用磁盘空间分批处理。

本次环境为 Blender 4.5.9 LTS、Node.js 24.12.0、Chrome、Python 3、FFmpeg 和 Windows 原有字体。Node 依赖的直接版本列在 [package.json](package.json)。已有依赖可令 `BODY_MODULES` 指向含 `three`、`esbuild` 和 `playwright-core` 的目录，`SHARP_PATH` 指向 sharp 包，`CANVAS_MODULES` 指向含 `@napi-rs/canvas` 的目录。单独做 Blender 预演不需要安装这些包。

```powershell
$here = (Get-Location).Path
$project = (Resolve-Path ..\..\..).Path
$env:AMADEUS_ROOT = $project
$cache = Join-Path $here ("output-" + (Get-Date -Format yyyyMMdd-HHmmss))
New-Item -ItemType Directory -Path $cache | Out-Null
# 下面的安装只在尚未准备 node_modules 的制作副本内需要
npm install
node performance/shoot.cjs "--out=$cache/sample" --wear=lab --meter=1088 --sample=2 --patches=1 --clips=stride_l2,idle,fix_hair,reach --slices=4
```

抽样时 `--slices=4` 输出首尾和三个中间姿势。原始 PNG 下部为临时表情工作区，可见主体的宽高在对应 `take.json` 的 `cam` 字段。换动作代码、取景、分辨率或模型后应另选目录。只有输入摘要和相机设置一致时才能续渲。浏览器版本、图形后端和驱动变化可能带来细小抗锯齿差异。

### 修改头部

在环境中使 `blender` 指向本机 Blender 4.5 系列的可执行文件。只验证现有基础网格时用第一条。编辑过基础网格的副本可用第二条导出到新目录。核对后用导出的 `volume.bin` 和 `volume.json` 更新**制作副本**的 `performance` 再制作成片。导出器读取基础网格，形态键、灯光和材质编辑需要另行同步着色或动作规则。

```powershell
blender -b performance/Atelier-Head.blend --disable-autoexec --python-exit-code 1 --python performance/export_head.py
blender -b performance/Atelier-Head.blend --disable-autoexec --python-exit-code 1 --python performance/export_head.py -- --out "$cache/edited"
```

从生成规则重制头模时再执行下列三条。它们会重写制作副本的 `InkHead.blend`、几何流和 `Atelier-Head.blend`，不要对手调后的唯一副本执行。

```powershell
blender -b --factory-startup --disable-autoexec --python-exit-code 1 --python performance/mesh.py
node performance/render.cjs material silk
blender -b --factory-startup --disable-autoexec --python-exit-code 1 --python performance/publish.py
```

### 两档烘焙与打包

以下命令应分步执行。每一步退出码为 0 后，再继续下一步。显存紧张时请逐档处理，不要同时启动两次 shoot。图页压缩任务数可调低。最后的 bind 和 posters 会更新制作副本中的转场时间、桌面索引和图鉴校验值，请把这些文件和帧包一起使用。

```powershell
node performance/shoot.cjs "--out=$cache/high" --wear=both --meter=1088 --sample=2 --patches=1
node performance/atlas.cjs "--source=$cache/high" "--out=$cache/pages" --jobs=4 --pixels=3600000
node performance/shoot.cjs "--out=$cache/low" --wear=both --meter=768 --sample=2 --patches=1
node performance/atlas.cjs "--source=$cache/low" "--out=$cache/pages-low" --jobs=3 --pixels=1900000
node performance/bind.cjs "--source=$cache/pages" "--compact=$cache/pages-low" "--root=$project"
node performance/posters.cjs "--root=$project" "--proof=$cache/board"
node performance/sweep.cjs "$cache/views"
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File qa/line-clock.ps1 -Project "$project" -OutputFolder "$cache/clock"
node performance/study.cjs "--root=$project" "--views=$cache/views" --original=1 "--timing=$cache/clock/timing.json" --jobs=3
```

如果本次还改了研究室的界面，将 `studio-src/index.html` 放到上一级，将同目录的 `paper.js`、`room.js`、`asides.js`、`room.css` 放到上一级的 `studio`。如要测试原生程序，请在**制作副本根目录**分别运行 `desktop/build.ps1` 与 `integration/build-product.ps1 -Install`。后者会替换该副本里的启动程序。大批量重做时要先检查磁盘余量。保留原版和个人文件直至全部验证完成。

### 独立检查

仍在 `production` 下运行。先检查制作数据，再在桌面程序编译后检查发行动画和声音。图页全检与同帧重拍用时较长。输出文件请分开存放。

```powershell
python -I -S -B -X utf8 qa/reference.py "$cache/sample" "$cache/high"
node qa/view-scan.cjs "$cache/views" "$cache/angles.json"
foreach ($size in @('high', 'low')) {
    foreach ($test in @('plant', 'soles', 'contour', 'fall')) {
        node "qa/$test.cjs" "$cache/$size" "$cache/$test-$size.json"
    }
    foreach ($coat in @('lab', 'classic')) {
        node qa/patch.cjs "--raw=$cache/$size" "--out=$cache/check-$size-$coat" "--wear=$coat" "--stage=$project" --press
    }
}
node qa/joins.cjs "--stage=$project" --all "--out=$cache/seams.json"
node qa/folio.cjs "$project"
node qa/channels.cjs
node qa/held.cjs "--stage=$project"
node qa/clock-messages.cjs "--stage=$project" "--out=$cache" --wear=classic
node qa/clock-messages.cjs "--stage=$project" "--out=$cache" --wear=lab
node qa/study-check.cjs "$project" "$cache/studio" full
node qa/study-transitions.cjs "$project"
node qa/study-idle.cjs "$project" "$cache/ambient" all
node qa/study-speed.cjs "$project" "$cache/speed" long
node qa/study-frame.cjs "$project"
python -I -S -B -X utf8 qa/verify_release.py "$project" --expect-version 20261228.1 --all-pages --voices
```

- reference 检查同一设备上抽帧和整批渲染的相机、姿态数据、源摘要与 PNG 内容。换过浏览器或显卡驱动请重做样本。
- plant 检查脚部骨骼的支撑目标。soles 从实际画面下缘检查鞋底。contour、fall 及 view-scan 检查相邻轮廓、长发运动和转头。被袖子挡住的头发可能暂时无法从轮廓识别。
- patch 用全画幅重新渲染口型、闭眼和视线变化，与图页内同帧的替换结果比较。joins 检查同锚点拼接与图页范围。二者只覆盖列出的样本或规则，不能代替观看。
- folio 会核验两套服装的动态缩略图和封面。缩略图以每秒约 15 帧取样，使用与原动作相同的时长，每次悬停只解码一项。channels 检查接物、变更尺寸与资源缺失时的衔接。held 验证抱臂和接物时只在画面变化时重绘，clock-messages 核对待机、点击、对话、行走时的口型和打断。
- study-check 和 study-transitions 在离线页面检查两套服装、搜索、音频控制、拖动、行走和接物。study-idle 核对 104 组闲时台词与动作，study-speed 在静音浏览器中逐帧计时。verify_release 同时核对宿主、清单、逐页摘要和台词。若另起版本，需要把编号和相应检查条件一起更新。
- `qa/native.ps1` 和 `qa/PlayerCheck.cs` 是隔离测试用的 WebView2 探针，需另建不含用户数据的 `production/qa-product` 测试副本，脚本会在其中编译测试程序。不要对正在使用的项目运行探针。`-Mode responses` 在接物回应中截取 PNG，截图会阻塞下一批图页。用 `-Mode receipts` 复测同样的接物消息，跳过截图。`-Mode speed` 检查走动和动作，`-Mode bench-old` 与 `-Mode bench` 记录两版同场景运行开销。

### 从播放器图页出原速对照

保留 `avatar/offline-stage/atelier/reference` 下原有的二维参考帧。FFmpeg 需要可由终端直接调用。以下命令各自输出到新目录，没有中间帧生成或速度调整。

```powershell
node qa/walk.cjs "--out=$cache/screen"
node qa/walk.cjs "--out=$cache/head" --crop=face
node qa/actions.cjs "--out=$cache/gestures"
node qa/plate.cjs "--out=$cache/sheet" "--views=$cache/views"
node qa/dialogue.cjs "--out=$cache/live" "--stage=$project" "--clock=$cache/clock"
node qa/voice-film.cjs "--out=$cache/speech" "--stage=$project" "--live=$cache/live" "--clock=$cache/clock"
```

两段对照片将原二维的 24 帧/秒和本次的 30 帧/秒放在统一的 60 帧/秒时间轴上。动作总览以 30 帧/秒分三列播放，同组的短动作稍后起步，结束后停在结束姿势。互动配音片从本机的 `JapaneseSource.cs` 取出实际配音缓冲，以 48 kHz 单声道、每帧 1,600 个采样点对齐合成时钟。`dialogue.cjs` 在隔离的离线浏览器中通过消息驱动应用内的播放器，读取人物画布。右侧文字、波形以及字幕为样片添加。文件操作只发送接物与回应消息。未调用 Windows 外壳或声卡。通过[中日台词试听](../../../integration/voice-acceptance/listen.html)或[动作研究室](../index.html)单独查看。
