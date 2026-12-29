$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0
Add-Type -AssemblyName System.Drawing

# Recompose only the three synthetic Studio movies. No captures or audio inputs.
function Test-OrbitMovie([string]$Path, [int]$Width, [int]$Height) {
    $info = & ffprobe.exe -v error -show_entries stream=codec_type,codec_name,width,height,pix_fmt,start_time,duration,r_frame_rate,avg_frame_rate,nb_frames -of json $Path
    if ($LASTEXITCODE -ne 0) { throw "Cannot probe $Path." }
    $streams = @(($info -join "`n" | ConvertFrom-Json).streams)
    if ($streams.Count -ne 1) { throw "Expected one silent video in $Path." }
    $v = $streams[0]
    if ($v.codec_type -ne 'video' -or $v.codec_name -ne 'h264' -or $v.pix_fmt -ne 'yuv420p' -or
        $v.width -ne $Width -or $v.height -ne $Height -or $v.start_time -ne '0.000000' -or
        $v.r_frame_rate -ne '30/1' -or $v.avg_frame_rate -ne '30/1' -or
        $v.duration -ne '34.000000' -or $v.nb_frames -ne '1020') {
        throw "Unexpected Studio movie or timing in $Path."
    }
}

function Write-OrbitHeading([Drawing.Graphics]$Canvas, [string]$Text, [float]$X, [float]$Y,
        [float]$Size, [string]$Color, [bool]$Bold = $false, [bool]$Right = $false) {
    $weight = if ($Bold) { [Drawing.FontStyle]::Bold } else { [Drawing.FontStyle]::Regular }
    $font = [Drawing.Font]::new('Microsoft YaHei UI', $Size, $weight, [Drawing.GraphicsUnit]::Pixel)
    $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($Color))
    $format = [Drawing.StringFormat]::new()
    try {
        $format.LineAlignment = [Drawing.StringAlignment]::Center
        if ($Right) { $format.Alignment = [Drawing.StringAlignment]::Far }
        $Canvas.DrawString($Text, $font, $brush, [Drawing.PointF]::new($X,$Y), $format)
    } finally {
        $format.Dispose()
        $brush.Dispose()
        $font.Dispose()
    }
}

function New-OrbitBoard([int[]]$Columns, [string[]]$Accents) {
    # Render the type only once. Each panel has a 608 x 342 scene and a
    # 608 x 380 inspection area. All coordinates are even for 4:2:0 video.
    $board = [Drawing.Bitmap]::new(1920,1080,[Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $g = [Drawing.Graphics]::FromImage($board)
    $line = [Drawing.Pen]::new([Drawing.Color]::FromArgb(51,64,89),2)
    $lens = [Drawing.Pen]::new([Drawing.Color]::FromArgb(167,206,255),3)
    try {
        $g.Clear([Drawing.Color]::FromArgb(11,17,33))
        $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        Write-OrbitHeading $g '漂浮桌面' 28 50 41 '#F4F7FF' $true
        Write-OrbitHeading $g '三种图标动效对比' 232 54 25 '#B7C6E2'
        Write-OrbitHeading $g '14 枚合成图标     ·     同步原速播放' 1890 54 23 '#CBD9F1' $false $true
        $g.DrawLine($line,32,98,1888,98)
        $names = '微澜','缓潮','涌流'
        $summaries = '14 枚全部环绕，起伏最轻','10 枚环绕，4 枚在外围回旋','8 枚环绕，6 枚在外围回旋'
        for ($i=0; $i -lt 3; ++$i) {
            $x = $Columns[$i]
            Write-OrbitHeading $g ([string][char](65+$i)) ($x-2) 140 32 $Accents[$i] $true
            Write-OrbitHeading $g $names[$i] ($x+44) 140 33 '#F7F8FF' $true
            Write-OrbitHeading $g $summaries[$i] ($x+610) 143 23 '#CBD9F1' $false $true
            $g.DrawRectangle($line,$x-1,183,610,344)
            $g.DrawRectangle($line,$x-1,611,610,382)
        }
        $lens.EndCap = [Drawing.Drawing2D.LineCap]::Round
        $g.DrawEllipse($lens,35,555,21,21)
        $g.DrawLine($lens,53,573,62,582)
        Write-OrbitHeading $g '左上区域放大 2.5 倍' 79 568 25 '#DBE9FF' $true
        $g.DrawLine($line,341,569,1622,569)
        Write-OrbitHeading $g '与上方画面逐帧同步' 1890 568 22 '#ACBEDF' $false $true
        Write-OrbitHeading $g '00:00' 29 1036 22 '#C1CDEA'
        Write-OrbitHeading $g '00:34' 1890 1036 22 '#C1CDEA' $false $true
        $board.Save((Join-Path (Get-Location).ProviderPath 'out/compare-board.png'),[Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $lens.Dispose()
        $line.Dispose()
        $g.Dispose()
        $board.Dispose()
    }
}

Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    $files = 'proof/a-quiet.mp4','proof/b-tide.mp4','proof/c-swell.mp4'
    $columns = 32,656,1280
    $accents = '#A7D8FF','#8BE7CF','#FFCE91'
    $arguments = @('-hide_banner','-loglevel','error','-nostdin','-y','-filter_complex_threads','1')
    foreach ($source in $files) {
        Test-OrbitMovie $source 1600 1000
        $arguments += @('-threads','1','-i',$source)
    }
    New-OrbitBoard $columns $accents
    $arguments += @('-framerate','30','-threads','1','-i','out/compare-board.png')
    $graph = @('[3:v]format=yuv420p,tpad=stop_mode=clone:stop=1019[panel0]')
    for ($i=0; $i -lt 3; ++$i) {
        # Split a single decoded frame into both views. No retiming, interpolation,
        # tracking or second seek. Only the embedded title and lower margin are trimmed.
        $graph += "[${i}:v]split=2[wide$i][detail$i]"
        $tint = '0x' + $accents[$i].Substring(1) + '@0.85'
        $marks = @()
        foreach ($p in @('10:10:18:2','10:10:2:18','236:10:18:2','252:10:2:18',
                        '10:160:18:2','10:144:2:18','236:160:18:2','252:144:2:18')) {
            $marks += "drawbox=${p}:${tint}:fill"
        }
        $graph += "[wide$i]crop=1600:900:0:64,scale=608:342:flags=lanczos," + ($marks -join ',') + "[top$i]"
        $graph += "[detail$i]crop=640:400:26:90,scale=608:380:flags=lanczos[bottom$i]"
        $slot = 2*$i
        $graph += "[panel$slot][top$i]overlay=$($columns[$i]):184:shortest=1[panel$($slot+1)]"
        $graph += "[panel$($slot+1)][bottom$i]overlay=$($columns[$i]):612:shortest=1[panel$($slot+2)]"
    }
    $graph += 'color=c=0x334059:s=1680x4:r=30:d=34[track]'
    $graph += 'color=c=0x9ACBFD:s=1680x4:r=30:d=34[ink]'
    $graph += '[track][ink]overlay=x=-w+w*(n-1)/1019:y=0:shortest=1[elapsed]'
    $graph += '[panel6][elapsed]overlay=120:1034:shortest=1,setsar=1[comparison]'
    $arguments += @('-filter_complex',($graph -join ';'),'-map','[comparison]','-an','-sn','-dn',
        '-c:v','libx264','-threads','3','-preset','veryfast','-crf','17','-pix_fmt','yuv420p',
        '-frames:v','1020','-movflags','+faststart','out/compare-render.mp4')
    & ffmpeg.exe @arguments
    if ($LASTEXITCODE -ne 0) { throw 'Comparison encode failed.' }
    Test-OrbitMovie 'out/compare-render.mp4' 1920 1080
    Copy-Item -LiteralPath 'out/compare-render.mp4' -Destination 'proof/compare.mp4' -Force
    Write-Output 'PASS  synchronized overview and 2.5x crops, 1920x1080, 30 fps, 1020 frames, 34 s, no audio'
} finally { Pop-Location }
