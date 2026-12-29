[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Frames,
    [Parameter(Mandatory = $true)][string]$Output,
    [ValidateSet(720,1600)][int]$Width = 720
)

$ErrorActionPreference = 'Stop'
$ffmpeg = (Get-Command ffmpeg.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
$ffprobe = (Get-Command ffprobe.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
$parent = [IO.Path]::GetDirectoryName($destination)
if ([IO.Path]::GetExtension($destination) -ne '.mp4' -or ![IO.Directory]::Exists($parent)) {
    throw 'Select an MP4 filename in an existing output directory.'
}
if (Test-Path -LiteralPath $destination) { throw 'Output already exists. Select a new filename.' }
if (!(Test-Path -LiteralPath $Frames -PathType Container)) { throw 'Missing frame directory.' }

$files = @(Get-ChildItem -LiteralPath $Frames -File |
    Where-Object { $_.Name -cmatch '^frame-[0-9]{6}\.jpg$' } | Sort-Object Name)
if ($files.Count -lt 80) { throw 'Fewer than 80 recorded frames.' }
$times = @()
$previous = -1
foreach ($file in $files) {
    $stamp = [int]$file.Name.Substring(6, 6)
    if ($stamp -ge 10000) { break }
    if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or !$file.Length -or
        $stamp -le $previous -or ($previous -ge 0 -and $stamp - $previous -gt 450)) {
        throw "Invalid frame or excessive gap at $stamp ms."
    }
    $times += $stamp
    $previous = $stamp
}
if ($times[0] -ne 0 -or $previous -lt 9550 -or $times.Count -lt 80) {
    throw 'Timestamped frames must cover ten seconds starting at zero.'
}

# Use the closest real JPEG per 30 Hz tick, repeating samples across short gaps.
# A binary pipe preserves Windows paths and leaves no duplicate frames on disk.
$temp = [IO.Path]::Combine($parent, ('amadeus-' + [Guid]::NewGuid().ToString('N') + '.mp4'))
$encoder = New-Object System.Diagnostics.Process
$encoder.StartInfo.FileName = $ffmpeg
$encoder.StartInfo.UseShellExecute = $false
$encoder.StartInfo.CreateNoWindow = $true
$encoder.StartInfo.RedirectStandardInput = $true
$encoder.StartInfo.Arguments = '-hide_banner -loglevel error -nostdin -xerror -n ' +
    '-f image2pipe -framerate 30 -c:v mjpeg -i pipe:0 -map 0:v:0 -an -sn -dn -map_metadata -1 ' +
    '-vf scale=' + $Width + ':-2:flags=lanczos:in_range=full:out_range=tv,setsar=1 -c:v libx264 -preset medium -crf 17 ' +
    '-pix_fmt yuv420p -color_range tv -movflags +faststart -f mp4 "' + $temp + '"'
$started = $false
try {
    $started = $encoder.Start()
    if (!$started) { throw 'Could not start FFmpeg.' }
    $stream = $encoder.StandardInput.BaseStream
    try {
        $index = -1
        $used = 0
        for ($tick = 0; $tick -lt 300; $tick++) {
            $last = $index
            # Compare against the midpoint in integer units to avoid rounding away 33/67 ms samples.
            while ($index + 1 -lt $times.Count -and ($index -lt 0 -or
                ($times[$index] + $times[$index + 1]) * 30 -lt $tick * 2000)) {
                $index++
            }
            if ($last -ne $index) {
                $bytes = [IO.File]::ReadAllBytes($files[$index].FullName)
                if ($bytes.Length -lt 4 -or $bytes[0] -ne 255 -or $bytes[1] -ne 216) {
                    throw 'A recorded frame is not JPEG data.'
                }
                $used++
            }
            $stream.Write($bytes, 0, $bytes.Length)
        }
    } finally {
        $stream.Dispose()
    }
    if (!$encoder.WaitForExit(60000) -or $encoder.ExitCode -ne 0) { throw 'FFmpeg encoding failed.' }
    $probe = & $ffprobe -v error -count_frames -show_entries 'stream=codec_type,codec_name,pix_fmt,width,height,nb_read_frames:format=duration,size' -of json $temp
    if ($LASTEXITCODE -ne 0) { throw 'FFprobe could not inspect the video.' }
    $info = $probe -join [Environment]::NewLine | ConvertFrom-Json
    if (@($info.streams).Count -ne 1 -or [long]$info.format.size -le 0) { throw 'Expected a single nonempty video stream.' }
    $video = $info.streams[0]
    $duration = [double]::Parse($info.format.duration, [Globalization.CultureInfo]::InvariantCulture)
    if ($video.codec_type -ne 'video' -or $video.codec_name -ne 'h264' -or $video.pix_fmt -ne 'yuv420p' -or
        $video.width -ne $Width -or $video.height -le 0 -or $video.height % 2 -ne 0 -or
        [int]$video.nb_read_frames -ne 300 -or [Math]::Abs($duration - 10) -gt 0.01) {
        throw ("Expected 300 silent H.264 yuv420p frames over ten seconds. ffprobe returned " + ($probe -join ' '))
    }
    [IO.File]::Move($temp, $destination)
    Write-Output "Verified $destination ($($video.width)x$($video.height), 10 s, 300 frames, $used distinct samples, silent H.264 yuv420p)."
} finally {
    if ($started -and !$encoder.HasExited) {
        $encoder.Kill()
        $encoder.WaitForExit()
    }
    $encoder.Dispose()
    if ([IO.File]::Exists($temp)) { Remove-Item -LiteralPath $temp -Force }
}
