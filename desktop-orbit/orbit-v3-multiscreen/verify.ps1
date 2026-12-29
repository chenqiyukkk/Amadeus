$ErrorActionPreference='Stop'
Set-StrictMode -Version 2
Push-Location -LiteralPath $PSScriptRoot
$beforeTemp=$env:TEMP
$beforeTmp=$env:TMP
try {
    foreach ($sub in 'out','proof','tests','tests\crash','tests\proof','tests\topology') {
        if (([IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot $sub))).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Redirected paths are not supported.'
        }
    }
    $env:TEMP=$env:TMP=(Join-Path $PSScriptRoot 'out')
    $compiler=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $flags=@('/nologo','/noconfig','/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll',
        '/optimize+','/langversion:5','/platform:x64','/warnaserror+','/codepage:65001')
    $core=@('DualSession.cs','Evidence.cs','Gestures.cs','MonitorPlan.cs','Recovery.cs',
        '..\orbit-v3\DriftLayout.cs','..\orbit-v3\DriftMotion.cs')
    & $compiler @flags /target:library /out:out\OrbitMulti.dll @core
    if($LASTEXITCODE -ne 0){ throw 'Core build failed.' }
    & $compiler @flags /target:exe /out:out\SessionChecks.exe @core tests\Scenario.cs tests\SessionChecks.cs
    if($LASTEXITCODE -ne 0){ throw 'Session build failed.' }
    $results = & {
        & .\tests\Baseline.ps1
        'CURRENT EXPERIMENT - synthetic inputs, no desktop access'
        & .\out\SessionChecks.exe
        if($LASTEXITCODE -ne 0){ throw 'Session checks failed.' }
        & .\tests\topology\Verify.ps1
        & .\tests\crash\Verify.ps1
        & .\tests\proof\Verify.ps1
    }
    $results | Set-Content -LiteralPath 'proof\verification.txt' -Encoding utf8
    $results
} finally {
    $env:TEMP=$beforeTemp
    $env:TMP=$beforeTmp
    Pop-Location
}
