$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$base = (New-Item -Path '.work' -ItemType Directory -Force).FullName
$env:TEMP = $env:TMP = $base
if ((@('host','light','busy') | Where-Object { -not (Test-Path -LiteralPath ".work\scene-$_.png") })) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\backdrop\render.ps1
    if ($LASTEXITCODE -ne 0) {throw "Backdrop build failed."}
}
& $compiler /nologo /langversion:5 /platform:x64 /target:exe /optimize+ /codepage:65001 /out:.work\Render.exe /r:System.Drawing.dll /r:System.Windows.Forms.dll native\*.cs preview\Samples.cs checks\Render.cs
if ($LASTEXITCODE -ne 0) {throw "Build failed."}
& .\.work\Render.exe
if ($LASTEXITCODE -ne 0) {throw "Native rendering checks failed."}
