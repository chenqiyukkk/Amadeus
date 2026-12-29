param([switch]$Record, [switch]$Actions, [switch]$Wallpaper, [switch]$Motion, [switch]$PauseCheck, [switch]$Baseline)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'desktop\bin\Amadeus.Desktop.exe'
$output = Join-Path $PSScriptRoot 'test-output'
$run = [guid]::NewGuid().ToString('N')
$temporary = Join-Path $root "desktop\.cache\acceptance\$run"
$results = @()
$phases = @('first-start','restart')
$movie = 'demo'
$report = 'processes.txt'
if ($Actions) {
    $phases = @('actions')
    $movie = 'pickup'
    $report = 'action-processes.txt'
}
if ($Wallpaper) {
    $phases = @('wallpaper')
    $movie = 'integrated-2d'
    $report = 'wallpaper-processes.txt'
}
if ($PauseCheck) {
    $phases = if ($Baseline) { @('pause-before') } else { @('pause-after') }
    $report = "$phases-processes.txt"
}
if ($Motion) {
    $phases = @('motion-4k')
    $report = 'motion-4k-processes.txt'
}
foreach ($phase in $phases) {
    $arguments = @('--local','--verify',"--run=$run")
    if ($PauseCheck) {
        $arguments += @('--scene','--wallpaper-test','--pause-test')
        if ($Baseline) { $arguments += '--baseline' }
    }
    if ($Motion) { $arguments += @('--scene','--wallpaper-test','--motion-test') }
    if ($Wallpaper) {
        $arguments += @('--scene','--wallpaper-test')
        if ($Record) { $arguments += '--record' }
    }
    if ($Actions) {
        $arguments += '--actions'
        if ($Record) { $arguments += '--record' }
    }
    if ($phase -eq 'first-start') {
        $arguments += '--seed'
        if ($Record) { $arguments += '--record' }
    }
    $p = Start-Process -FilePath $exe -WindowStyle Hidden -WorkingDirectory $root -ArgumentList $arguments -PassThru
    $maxWait = if ($Wallpaper -and $Record) { 185000 } else { 105000 }
    if (!$p.WaitForExit($maxWait)) {
        [void]$p.CloseMainWindow()
        if (!$p.WaitForExit(5000)) { $p.Kill(); [void]$p.WaitForExit(3000) }
        throw 'Stopped timed-out verification host'
    }
    $lines = Get-Content -LiteralPath (Join-Path $output "$phase.txt") -Encoding UTF8
    $lines | Write-Output
    if ($p.ExitCode -ne 0 -or $lines -notcontains 'PASS all' -or $lines[-1] -ne 'PASS Child exit clean' -or
        ($lines -match '^FAIL')) { throw "Failed $phase (exit $($p.ExitCode))" }
    $results += "PASS $phase process $($p.Id) exited 0 and owned backend shut down"
}
if ($Record) {
    $video = Join-Path $output "$movie.mp4"
    if (Test-Path -LiteralPath $video) { $video = Join-Path $output ("$movie-" + $run + '.mp4') }
    $width = if ($Wallpaper) { 1600 } else { 720 }
    & (Join-Path $PSScriptRoot 'encode-demo.ps1') -Frames (Join-Path $temporary 'frames') -Output $video -Width $width
    $results += "Video $([IO.Path]::GetFileName($video))"
    $menu = Join-Path $temporary 'menu'
    if ($Wallpaper -and (Test-Path -LiteralPath $menu)) {
        $menuMovie=Join-Path $output "mac-preview-$run.mp4"
        & (Join-Path $PSScriptRoot 'encode-demo.ps1') -Frames $menu -Output $menuMovie -Width $width
        $results += "Video $([IO.Path]::GetFileName($menuMovie))"
    }
    $steps = Join-Path $temporary 'steps'
    if ($Wallpaper -and (Test-Path -LiteralPath $steps)) {
        $walk = Join-Path $output ("centered-prop-" + $run + '.mp4')
        & (Join-Path $PSScriptRoot 'encode-demo.ps1') -Frames $steps -Output $walk -Width $width
        & python.exe -I -S -B (Join-Path $PSScriptRoot 'check-walk.py') $walk
        if ($LASTEXITCODE) { throw 'Centered clip failed silhouette checks.' }
        $results += "Video $([IO.Path]::GetFileName($walk))"
        $voiceFrames = Join-Path $temporary 'voice'
        $timing = (Get-Content -Raw -LiteralPath (Join-Path $temporary 'voice-offset.txt')).Split(' ')
        $rate = [int]$timing[0]
        $delay = [int]$timing[1]
        if ($rate -lt 16000 -or $rate -gt 48000 -or $delay -lt 0 -or $delay -gt 10000) { throw 'Voice timing' }
        $silent = Join-Path $temporary 'video.mp4'
        $voice = Join-Path $output 'voice-2d.mp4'
        if (Test-Path -LiteralPath $voice) { $voice = Join-Path $output ("voice-2d-" + $run + '.mp4') }
        & (Join-Path $PSScriptRoot 'encode-demo.ps1') -Frames $voiceFrames -Output $silent -Width $width
        & ffmpeg.exe -v error -nostdin -n -i $silent -f s16le -ar $rate -ac 1 -i (Join-Path $temporary 'voice.pcm') -af "adelay=$delay,apad" -map '0:v:0' -map '1:a:0' -c:v copy -c:a aac -b:a 96k -t 10 -movflags '+faststart' $voice
        if ($LASTEXITCODE) { throw 'Cannot embed verified Japanese speech.' }
        & ffmpeg.exe -nostdin -v error -xerror -i $voice -f null -
        if ($LASTEXITCODE) { throw 'Japanese demo failed to decode.' }
        $results += "Video $([IO.Path]::GetFileName($voice))"
        foreach ($generated in 'voice-offset.txt','video.mp4','voice.pcm') {
            Remove-Item -LiteralPath (Join-Path $temporary $generated)
        }
    }
}
if ($Motion) {
    $capture=Join-Path $temporary 'motion.webm'
    $movie=Join-Path $output "Centered-4K-$run.mp4"
    & ffmpeg.exe -nostdin -v error -xerror -n -i $capture -ss 3 -an -map 0:v:0 -fps_mode vfr -c:v libx264 -crf 16 -threads 4 -preset veryfast -pix_fmt yuv420p -movflags +faststart $movie
    if ($LASTEXITCODE) { throw 'Motion encode failed' }
    $stream=& ffprobe.exe -v error -select_streams v:0 -show_entries stream=width,height,nb_frames,duration,avg_frame_rate -of json $movie | ConvertFrom-Json
    $v=$stream.streams[0]
    if ($v.width -ne 3840 -or $v.height -ne 2160 -or [int]$v.nb_frames -lt 80 -or [double]$v.duration -lt 9.5) { throw 'Incomplete UHD video' }
    & python.exe -I -S -B -X utf8 (Join-Path $PSScriptRoot 'check-walk.py') $movie --centered
    if ($LASTEXITCODE) { throw 'UHD frame continuity or silhouette failed' }
    $results += "Video $([IO.Path]::GetFileName($movie)) $($v.width)x$($v.height) frames=$($v.nb_frames) duration=$($v.duration) VFR"
    Remove-Item -LiteralPath $capture
}
$results | Set-Content -LiteralPath (Join-Path $output $report) -Encoding UTF8
$results | Write-Output
# Remove only files produced by this synthetic run. No recursive filesystem operations.
if (Test-Path -LiteralPath $temporary) {
    foreach($folder in 'frames','steps','voice','menu') {
        $frames = Join-Path $temporary $folder
        if (!(Test-Path -LiteralPath $frames)) { continue }
        Get-ChildItem -LiteralPath $frames -File | Where-Object { $_.Name -cmatch '^frame-[0-9]{6}\.jpg$' } |
            ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }
        [IO.Directory]::Delete($frames, $false)
    }
    $profile = Join-Path $temporary 'profile.sqlite3'
    if (Test-Path -LiteralPath $profile) { Remove-Item -LiteralPath $profile -Force }
    [IO.Directory]::Delete($temporary, $false)
}
