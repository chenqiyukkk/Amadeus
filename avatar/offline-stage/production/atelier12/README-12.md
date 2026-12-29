# Amadeus 20261229.12 制作记录

[15 秒桌面动画包对照](../../review/20261229-Desktop12/Amadeus-Desktop12.mp4)按各自原速播放。画面从发布图包解码。日语轨和嘴型使用桌面语音读出的 PCM 与口型时钟。该视频用于看动作，不是桌面拖放实测。

## 由样片进入实装

- 保留第十一版服装、身体和合并后的双侧鬓发。桌面使用常服、白大褂两套。每套每档 69 段、4,270 帧，含 49 个原地动作、4 个待机、12 段行走和 4 段接取。两档分辨率合计 17,080 帧。
- armscye12.js 在摆臂后沿两边的袖窿轮廓把外套重新接合。skirt12.js 按膝部活动范围调整白大褂。gait12.cjs 计算步长、重心、转头和落地。performances.cjs 复用样片 108 个转身姿势，补齐两头过渡后为 121 帧，首尾相隔 4 秒。
- retake11.cjs 和 edge11.js 生成两段接取与 12 段行走的过渡拍次。atlas.cjs 按片段选择，atlas-core.cjs 无损编码并读回。bind11.cjs 会核对两个拍次的来源、相机、姿势和时序。角色保留独立的口型、眼睛和拾取物区域。
- 先用本机授权的语音库执行 integration/voice-acceptance/listen_index.py --write 并运行 integration/sync-gestures.py，核对主机与桌面动作定义。不要从聊天记录或个人目录制作录音。

## 复现桌面包

在此目录运行，使用 PowerShell 7.2 以上、Node、Python、Chrome 和 Windows .NET Framework。依赖列在 package.json。将 AMADEUS_ROOT 设为完整原工程，将 BODY_MODULES、NODE_PATH 和 SHARP_PATH 指向可用的依赖目录及 sharp 模块，FFMPEG 指向 ffmpeg.exe。$Work 为一个全新的空目录。$Root 为完整、独立、可编译的应用副本，保留桌面源码、原有播放器、图鉴网页、integration、语音清单和图形源文件。不要指向使用中的桌面或其安装目录。

~~~powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
& ./qa/line-clock.ps1 -Project $env:AMADEUS_ROOT -OutputFolder "$Work/clock" -MeasureOnly
foreach ($r in @('high','low')) {
  $meter = if ($r -eq 'high') {1088} else {768}
  $page = if ($r -eq 'high') {'pages'} else {'pages-low'}
  $limit = if ($r -eq 'high') {3600000} else {1900000}
  node performance/shoot.cjs "--out=$Work/$r" --wear=both "--meter=$meter" --sample=2 --patches=1
  node performance/retake11.cjs "--out=$Work/$r-transitions" --wear=both "--meter=$meter" --sample=2 --patches=1
  node qa/plant.cjs "$Work/$r-transitions" "$Work/$r-foot.json"
  node qa/soles.cjs "$Work/$r-transitions" "$Work/soles-$r.json"
  node qa/hem.cjs "$Work/$r" "$Work/$r-hem.json"
  node qa/hem.cjs "$Work/$r-transitions" "$Work/$r-hem-transfer.json"
  foreach ($wear in @("classic","lab")) {node qa/edges.cjs "$Work/$r" $wear release}
  node performance/atlas.cjs "--source=$Work/$r" "--out=$Work/$page" --jobs=2 "--pixels=$limit"
}
node performance/sweep.cjs "$Work/views"
& ./Build-Actor.ps1 -Root $Root -Work $Work -AudioRoot $env:AMADEUS_ROOT
~~~

上述流程只在独立副本中编译与验证。它会联动生成桌面播放脚本、帧包、图鉴、校验常量、桌面程序与启动器。校验时保留所有依赖和语音的原始内容。qa/joins.cjs 检查两套服装、两档分辨率的全部起止帧。qa/verify_release.py 可在安装目录额外使用 --all-pages --voices 检查每页和双语固定台词缓存。制作检查不涉及用户文件拖放、提升权限或删除。
