#requires -Version 5.1
# No recursive copy or packaging by default. Each reviewer confirms the exact
# candidate separately. These parameters check version identity, not signers.
[CmdletBinding()]
param(
    [switch]$CheckOnly,
    [switch]$ListInputs,
    [ValidatePattern('^[A-F0-9]{64}$')][string]$Freeze01,
    [ValidatePattern('^[A-F0-9]{64}$')][string]$FreezeQA
)
$ErrorActionPreference = 'Stop'
$gate = [IO.Path]::Combine($PSScriptRoot, 'gate', 'release.py')
$python = (Get-Command -Name python.exe -CommandType Application | Select-Object -First 1).Source
$options = @('-I','-B','-X','utf8',$gate)
if ($Freeze01 -or $FreezeQA) {
    if ($CheckOnly -or $ListInputs) { throw 'Cannot authorize a read-only operation.' }
    if (-not $Freeze01 -or -not $FreezeQA -or $Freeze01 -cne $FreezeQA) {
        throw 'Both 01 and independent QA must confirm the same full stamp. No package created.'
    }
    $options += @('--freeze-01', $Freeze01, '--freeze-qa', $FreezeQA)
} elseif ($ListInputs) {
    $options += '--list-inputs'
}
& $python @options
if ($LASTEXITCODE -eq 10) {
    Write-Output 'Preflight passed. No package created. Waiting for 01 and independent QA to confirm this candidate.'
} elseif ($LASTEXITCODE -ne 0) {
    throw 'Release blocked. No final archive was created. See launcher-v1/reports/release-gate.json.'
}
