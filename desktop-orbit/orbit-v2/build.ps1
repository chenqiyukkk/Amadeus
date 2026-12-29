param([ValidateSet('host','preview','verify','record')][string]$Mode='host')
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
foreach ($folder in 'out','proof') {
    if (([IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot $folder)).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw 'Output directories cannot be links.'
    }
}
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$common = @('/nologo','/platform:x64','/optimize+','/langversion:5','/warnaserror+','/codepage:65001',
            '/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
$production = Get-ChildItem -LiteralPath . -File -Filter '*.cs' | ForEach-Object { $_.FullName }
& $csc @common /target:library /out:out\Amadeus.OrbitV2.dll @production
if ($LASTEXITCODE -ne 0) { throw 'Orbit v2 compilation failed.' }
if ($Mode -eq 'host') { exit 0 }
$checks = Get-ChildItem -LiteralPath tests -File -Filter '*.cs' | ForEach-Object { $_.FullName }
& $csc @common /target:exe /win32manifest:..\..\desktop\app.manifest /out:out\OrbitPreview.exe @production @checks
if ($LASTEXITCODE -ne 0) { throw 'Fixture compilation failed.' }
if ($Mode -eq 'preview') { & .\out\OrbitPreview.exe }
elseif ($Mode -eq 'verify') { & .\out\OrbitPreview.exe --verify }
else {
    $clip = Join-Path $PSScriptRoot 'out\witness.mjpeg'
    if (Test-Path -LiteralPath $clip) { throw 'A previous recording is still present.' }
    try {
        & .\out\OrbitPreview.exe --record
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        & ffmpeg.exe -nostdin -loglevel error -y -f mjpeg -framerate 24 -i $clip -an -pix_fmt yuv420p -c:v libx264 -crf 17 -movflags +faststart proof\orbit-v2.mp4
    } finally {
        if (Test-Path -LiteralPath $clip -PathType Leaf) { Remove-Item -LiteralPath $clip }
    }
}
exit $LASTEXITCODE
