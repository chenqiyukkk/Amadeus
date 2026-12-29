#requires -Version 7.4
[CmdletBinding()]
param([switch]$Compile)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if (-not $IsWindows -or -not [Environment]::Is64BitOperatingSystem) {
    throw 'This test suite compiles Windows UI fixtures and requires Windows x64.'
}

$project = Split-Path -Parent $PSScriptRoot
$python = Join-Path $project '.venv\Scripts\python.exe'
if (-not (Test-Path -LiteralPath $python -PathType Leaf)) {
    $python = (Get-Command -Name python -CommandType Application | Select-Object -First 1).Source
}
$cases = @(
    'conversation.test_action_library', 'conversation.test_gestures',
    'conversation.test_bilingual', 'conversation.test_gsv_worker',
    'conversation.test_gsv_cache', 'conversation.test_companion_cache',
    'conversation.test_lipsync', 'conversation.test_reply_speech',
    'memory.test_memory', 'memory.test_consent', 'memory.test_bridge',
    'integration.test_ensemble_controller'
)
Push-Location -LiteralPath $project
try {
    & $python -X utf8 -B -m unittest @cases
    node --test .\design-system-v1\geometry.test.cjs
    pwsh -NoProfile -File .\integration\drop-acceptance\Verify.ps1
    if ($Compile) {
        pwsh -NoProfile -File .\desktop\build.ps1 -CompileOnly
        pwsh -NoProfile -File .\launcher-v1\art\Build-Icon.ps1
        pwsh -NoProfile -File .\integration\build-product.ps1
    }
    Write-Output 'PASS Amadeus source verification'
} finally {
    Pop-Location
}
