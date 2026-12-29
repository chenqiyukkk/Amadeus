param([switch]$Legacy)
$ErrorActionPreference = 'Stop'
$base = Split-Path -Parent $PSScriptRoot
$proof = Join-Path $base 'proof'
if (-not (Test-Path -LiteralPath $proof)) { $null = New-Item -Path $proof -ItemType Directory }
$report = Join-Path $proof 'surface.txt'
foreach ($path in $PSScriptRoot,$proof,$report) {
    if ((Test-Path -LiteralPath $path) -and ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Refusing redirected test output.'
    }
}
$exe = Join-Path $PSScriptRoot ('surface-' + [guid]::NewGuid().ToString('N') + '.exe')
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @((Join-Path $base 'native\GlassSurface.cs'),(Join-Path $PSScriptRoot 'SurfaceTests.cs'))
if ($Legacy) { $sources += '/define:LEGACY',(Join-Path $base '..\desktop\DesktopGlass.cs') }
$tempBefore = $env:TEMP
$tmpBefore = $env:TMP
try {
    $env:TEMP = $env:TMP = $PSScriptRoot
    & $compiler /nologo /langversion:5 /platform:x64 /optimize+ /target:exe /codepage:65001 /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'Surface test compilation failed.' }
    $lines = & $exe
    $exitCode = $LASTEXITCODE
    $lines | Write-Output
    if ($exitCode -ne 0) { throw 'Surface assertions failed. No new acceptance report was published.' }
    [IO.File]::WriteAllLines($report,[string[]]$lines,[Text.UTF8Encoding]::new($false))
} finally {
    $env:TEMP = $tempBefore
    $env:TMP = $tmpBefore
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force }
}
