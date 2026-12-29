# Standalone, off-screen WebView2. No desktop host, local server or screen recording.
# .\wrist-preview.ps1 -CompileOnly   # compiler check only
# .\wrist-preview.ps1                # record the current kurisu2d/bundle.js
[CmdletBinding()]
param([switch]$CompileOnly)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function New-WristDirectory([string]$ParentPath, [string]$ChildName) {
    $path = Join-Path $ParentPath $ChildName
    if (-not (Test-Path -LiteralPath $path)) {
        [void](New-Item -ItemType Directory -Path $path)
    }
    $item = Get-Item -LiteralPath $path -Force
    if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unsafe output directory $path"
    }
    return $item.FullName
}

function Read-WristVideo([string]$Path, [int]$Width, [int]$Height) {
    $data = & $ffprobe -v error -show_entries 'stream=codec_type,codec_name,width,height:frame=best_effort_timestamp_time' -of json $Path
    if ($LASTEXITCODE -ne 0) { throw "Cannot probe $Path" }
    $probe = ($data -join [Environment]::NewLine) | ConvertFrom-Json
    $stream = $probe.streams[0]
    if ($probe.streams.Count -ne 1 -or $stream.codec_type -ne 'video' -or
        $stream.width -ne $Width -or $stream.height -ne $Height) { throw "Unexpected streams in $Path" }
    $pts = @(foreach ($frame in $probe.frames) {
        [Math]::Round(1000 * [double]::Parse($frame.best_effort_timestamp_time, [Globalization.CultureInfo]::InvariantCulture), 3)
    })
    if ($pts.Count -lt 80) { throw "Incomplete recording in $Path" }
    for ($i = 1; $i -lt $pts.Count; $i++) {
        if ($pts[$i] -le $pts[$i-1]) { throw "Non-increasing frame timestamps in $Path at $i" }
    }
    return [ordered]@{
        name = [IO.Path]::GetFileName($Path)
        codec = $stream.codec_name
        pixels = @($Width,$Height)
        frames = $pts.Count
        ptsMs = $pts
    }
}

$modulePath = Split-Path -Parent $PSScriptRoot
$desktop = [IO.Path]::GetFullPath((Join-Path $modulePath '..\..\desktop'))
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$preview = New-WristDirectory $modulePath 'preview'
$parent = New-WristDirectory $preview '_wrist-host'
$run = New-WristDirectory $parent ([Guid]::NewGuid().ToString('N'))
Write-Output "Wrist preview output $run"
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
try {
    $env:TEMP = $env:TMP = New-WristDirectory $run 'tmp'
    foreach ($name in 'Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll',
        'WebView2Loader.dll','WebView2-LICENSE.txt','WebView2-NOTICE.txt') {
        [IO.File]::Copy((Join-Path $desktop "bin\$name"), (Join-Path $run $name), $false)
    }
    $exe = Join-Path $run 'WristPreview.exe'
    $flags = @('/nologo','/platform:x64','/optimize+','/codepage:65001','/langversion:5','/target:winexe',
        "/out:$exe","/win32manifest:$desktop\app.manifest",'/r:System.Windows.Forms.dll',
        '/r:System.Drawing.dll','/r:System.Web.Extensions.dll',
        "/r:$run\Microsoft.Web.WebView2.Core.dll","/r:$run\Microsoft.Web.WebView2.WinForms.dll")
    & $compiler @flags (Join-Path $PSScriptRoot 'WristPreview.cs')
    if ($LASTEXITCODE -ne 0) { throw 'WristPreview compilation failed' }
    if ($CompileOnly) { Write-Output 'Compiled only. No WebView opened.'; return }

    $ffmpeg = (Get-Command -Name ffmpeg.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
    $ffprobe = (Get-Command -Name ffprobe.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
    $process = Start-Process -FilePath $exe -WindowStyle Hidden -WorkingDirectory $run -PassThru
    try {
        if (-not $process.WaitForExit(105000)) {
            if (-not $process.HasExited) { $process.Kill(); [void]$process.WaitForExit(5000) }
            throw 'Timed out waiting for the isolated preview'
        }
        if ($process.ExitCode -ne 0) { throw "Preview failed ($($process.ExitCode)). See $run\error.txt" }
    } finally { $process.Dispose() }

    $trace = Get-Content -LiteralPath (Join-Path $run 'trace.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $source = Get-Content -LiteralPath (Join-Path $run 'source.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($source.bundleSha256 -ne (Get-FileHash -LiteralPath (Join-Path $modulePath 'bundle.js')).Hash) {
        throw 'bundle.js changed during recording'
    }
    $webm = Join-Path $run 'capture.webm'
    $raw = Read-WristVideo $webm 3840 2160
    # Keep all frames following encoder warmup, including the true idle gaps.
    $cut = 0
    while ($cut -lt $raw.frames -and ($raw.ptsMs[$cut] - $raw.ptsMs[0]) -lt $trace.result.leadInMs) { $cut++ }
    if ($cut -ge $raw.frames -or ($raw.ptsMs[-1] - $raw.ptsMs[$cut]) -lt 9500) { throw 'Short 4K capture' }
    $videos = foreach ($clip in '4K','close') {
        $movie = Join-Path $run "Wrist-$clip.mp4"
        $filter = "trim=start_frame=$cut,setpts=PTS-STARTPTS"
        $w = 3840; $h = 2160
        if ($clip -eq 'close') {
            $w = $h = 1280
            $filter += ',crop=1280:1280:1216:0'
        }
        $encode = @('-v','error','-nostdin','-xerror','-n','-copyts','-start_at_zero','-i',$webm,
            '-map','0:v:0','-an','-vf',$filter,'-c:v','libx264','-crf','16','-threads','3',
            '-preset','veryfast','-pix_fmt','yuv420p','-fps_mode','passthrough','-enc_time_base','demux',
            '-video_track_timescale','90000','-movflags','+faststart',$movie)
        & $ffmpeg @encode
        if ($LASTEXITCODE -ne 0) { throw "Encoding failed for $movie" }
        $encoded = Read-WristVideo $movie $w $h
        if ($encoded.codec -ne 'h264' -or $encoded.frames -ne ($raw.frames - $cut)) {
            throw "Changed frame count or codec for $movie"
        }
        $drift = 0.0
        for ($i = 0; $i -lt $encoded.frames; $i++) {
            $expected = $raw.ptsMs[$i+$cut] - $raw.ptsMs[$cut]
            $drift = [Math]::Max($drift, [Math]::Abs($encoded.ptsMs[$i] - $expected))
        }
        if ($drift -gt 1) { throw "Video timestamps changed by $drift ms in $movie" }
        $encoded['maxPtsChangeMs'] = [Math]::Round($drift, 3)
        $encoded
    }
    $report = [ordered]@{ source=$source; capture=$raw; warmupFrames=$cut; videos=$videos; metrics=$trace.result.metrics }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'timing.json') -Encoding UTF8
    Write-Output "Verified silent, variable-frame-rate 4K and close-up MP4 files in $run"
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
}
