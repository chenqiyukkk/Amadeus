param([switch]$HostOnly)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $compiler)) { throw 'Windows x64 with .NET Framework 4.8 required.' }
    foreach ($folder in @('native','native\out','out','proof')) {
        $entry=New-Item -ItemType Directory -Force -Path $folder
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Refusing redirected output.' }
    }
    $common=@('/nologo','/platform:x64','/codepage:65001','/langversion:5','/optimize+',
        '/r:System.Drawing.dll','/r:System.Web.Extensions.dll','/r:System.Windows.Forms.dll',
        'native\OrbitCatalog.cs','native\OrbitHost.cs','native\OrbitPicker.cs')
    & $compiler /target:library /out:out\Amadeus.Orbit.dll @common
    if ($LASTEXITCODE) { throw 'Orbit assembly failed.' }
    if ($HostOnly) {
        node .\build.cjs --host-only
        if ($LASTEXITCODE) { throw 'Host bundle failed.' }
        Write-Output 'Ready: out\Amadeus.Orbit.dll + out\orbit.inject.js'
        return
    }
    foreach ($case in @('NativeChecks','BridgeChecks')) {
        & $compiler /target:exe "/out:native\out\$case.exe" @common "tests\$case.cs"
        if ($LASTEXITCODE) { throw "Compilation failed: $case" }
        & ".\native\out\$case.exe"
        if ($LASTEXITCODE) { throw "Synthetic checks failed: $case" }
    }
    node --test .\tests\layout.test.js .\tests\pointers.test.js
    if ($LASTEXITCODE) { throw 'Layout or cursor checks failed.' }
    node .\build.cjs
    if ($LASTEXITCODE) { throw 'Preview build failed.' }
    $local = Join-Path $PSScriptRoot '..\node_modules\playwright-core'
    if (-not $env:PLAYWRIGHT_CORE -and (Test-Path -LiteralPath $local)) { $env:PLAYWRIGHT_CORE=$local }
    node .\tests\browser.cjs
    if ($LASTEXITCODE) { throw 'Offline preview or integration checks failed.' }
    Write-Output 'PASS desktop-orbit. Open demo.html for the synthetic preview. No desktop apps launched.'
} finally { Pop-Location }
