param([ValidateSet('host','preview','verify','record','compare','posters')][string]$Mode='host')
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
$production = @(Get-ChildItem -LiteralPath . -File -Filter '*.cs' | ForEach-Object { $_.FullName })
$production += (Get-Item -LiteralPath '..\..\desktop\OrbitV2.g.cs').FullName
& $csc @common /target:library /out:out\Amadeus.OrbitV3.dll @production
if ($LASTEXITCODE -ne 0) { throw 'Drift v3 compilation failed.' }
if ($Mode -eq 'host') { exit 0 }
$checks = Get-ChildItem -LiteralPath tests -File -Filter '*.cs' | ForEach-Object { $_.FullName }
& $csc @common /target:exe /win32manifest:..\..\desktop\app.manifest /out:out\DriftPreview.exe @production @checks
if ($LASTEXITCODE -ne 0) { throw 'Drift preview compilation failed.' }
if ($Mode -eq 'preview') { & .\out\DriftPreview.exe }
else { & .\out\DriftPreview.exe "--$Mode" }
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
if ($Mode -eq 'compare') { & .\tests\Compare.ps1 }
exit 0
