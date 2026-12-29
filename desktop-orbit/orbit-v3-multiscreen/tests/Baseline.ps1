$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    $sources = [ordered]@{
        '..\..\quality-v1\recovery\Next.cs'='2F82FC14313AC39C912E7BF32FEA259573C5C4C64BC9635ECBB191D37E6EE8B4'
        '..\orbit-v2-next\DualSession.cs'='D917E3E260C60F979A818E7DD976B71893776F70E344617ABA14AD2B32E6A6E0'
        '..\orbit-v2-next\MonitorPlan.cs'='6AEEEC237E4489E032A6FFED97D6A3877E8AB41C28E7FD438E1161E9742732F6'
        '..\orbit-v2\OrbitLayout.cs'='6C6ECB3D44D04506F37AA5D8E4D0F4DE94C6038B64979B72B206822C7256E841'
    }
    foreach($source in $sources.Keys) {
        if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $sources[$source]) {
            throw "Re-review the legacy simulation before compiling $source."
        }
    }
    $csc=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $files=@($sources.Keys)
    & $csc /nologo /platform:x64 /langversion:5 /warnaserror+ /codepage:65001 /r:System.Drawing.dll /out:out\Legacy.exe tests\LegacyStub.cs @files
    if($LASTEXITCODE -ne 0) { throw 'Legacy replay build failed.' }
    $log=& .\out\Legacy.exe
    if($LASTEXITCODE -ne 1 -or @($log | Where-Object { $_ -like 'ISSUE prototype:*' }).Count -ne 2 -or
        !($log -match 'cleanup fault') -or !($log -match 'reveal crosses 12s')) { throw 'Legacy replay deviated.' }
    'BASELINE ONLY - two QA failures reproduced, no production calls'
    $log | Where-Object { $_ -like 'ISSUE prototype:*' }
} finally { Pop-Location }
