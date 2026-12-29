$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$work = Join-Path $root '.work'
$proof = Join-Path $root 'proof'
$report = Join-Path $proof 'reading.txt'
foreach ($dir in $work,$proof) {
    if (-not (Test-Path -LiteralPath $dir)) { $null = New-Item -ItemType Directory -Path $dir }
    if ((Get-Item -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Redirected test directory.' }
}
if ((Test-Path -LiteralPath $report) -and ((Get-Item -LiteralPath $report).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'Redirected report.'
}
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $work ('ReadingTests-' + [Guid]::NewGuid().ToString('N') + '.exe')
$tempBefore = $env:TEMP
$tmpBefore = $env:TMP
try {
    $env:TEMP = $env:TMP = $work
    & $compiler /nologo /langversion:5 /platform:x64 /optimize+ /target:exe /codepage:65001 /r:System.Drawing.dll /r:System.Windows.Forms.dll "/out:$exe" "$root\native\GlassSurface.cs" "$root\native\ReadingField.cs" "$PSScriptRoot\ReadingTests.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Reading field test compilation failed.' }
    $lines = & $exe
    $status = $LASTEXITCODE
    $lines | Write-Output
    if ($status -ne 0) { throw 'Reading field checks failed. No new acceptance report published.' }
    [IO.File]::WriteAllLines($report,[string[]]$lines,[Text.UTF8Encoding]::new($false))
} finally {
    $env:TEMP = $tempBefore
    $env:TMP = $tmpBefore
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force }
}
