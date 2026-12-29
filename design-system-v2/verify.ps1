param([switch]$ReuseScenes)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
foreach ($dir in '.work','proof') {
    if (!(Test-Path -LiteralPath $dir)) { $null = New-Item -ItemType Directory -Path $dir }
    if ((Get-Item -LiteralPath $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected redirected output.' }
}
$env:TEMP = $env:TMP = (Get-Item -LiteralPath '.work' -Force).FullName
function Invoke-IsolatedCheck([string]$File, [string[]]$Options = @()) {
    Write-Output "Testing $File $Options"
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $File @Options
    if ($LASTEXITCODE -ne 0) { throw "$File failed." }
}
if (!$ReuseScenes) {
    Invoke-IsolatedCheck '.\backdrop\render.ps1'
    Invoke-IsolatedCheck '.\backdrop\render.ps1' '-SamplesOnly'
}
Invoke-IsolatedCheck '.\host\verify.ps1' '-Samples'
Invoke-IsolatedCheck '.\checks\surface.ps1' '-Legacy'
Invoke-IsolatedCheck '.\checks\reading.ps1'
Invoke-IsolatedCheck '.\check.ps1'
& .\preview\Preview.cmd --check
if ($LASTEXITCODE -ne 0) { throw 'Preview entry failed.' }
Copy-Item -LiteralPath '.work\preview-check.txt' -Destination 'proof\preview.txt' -Force
Write-Output 'PASS. Local WebView2, adapter, material, reading, native controls and Preview.cmd.'
