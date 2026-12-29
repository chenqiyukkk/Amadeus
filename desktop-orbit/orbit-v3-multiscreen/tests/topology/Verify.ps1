$ErrorActionPreference = 'Stop'
$output = Join-Path $PSScriptRoot 'out'
foreach ($path in @($PSScriptRoot, $output)) {
    if (([IO.Directory]::CreateDirectory($path).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw 'Topology test output must be local.'
    }
}
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $output 'TopologyChecks.exe'
# Explicit list. Do not include the original app, diagnostic utilities,
# old test entry point, crash drill, shell reader or native host.
$sources = @(
    'orbit-v2\OrbitLayout.cs', 'orbit-v2\ShellCatalog.cs',
    'orbit-v2-next\MonitorPlan.cs', 'orbit-v2-next\DisplayReader.cs', 'orbit-v2-next\ItemReader.cs',
    'orbit-v2-next\tests\DisplayChecks.cs', 'orbit-v2-next\tests\ItemChecks.cs',
    'orbit-v3\DriftLayout.cs', 'orbit-v3-multiscreen\MonitorPlan.cs', 'orbit-v3-multiscreen\Evidence.cs'
) | ForEach-Object { Join-Path $root $_ }
$sources += Join-Path $PSScriptRoot 'TopologyChecks.cs'
$beforeTemp = $env:TEMP
$beforeTmp = $env:TMP
try {
    $env:TEMP = $output
    $env:TMP = $output
    $flags = @('/nologo','/platform:x64','/langversion:5','/target:exe','/optimize+','/warnaserror+',
        '/codepage:65001','/r:System.Drawing.dll','/r:Accessibility.dll','/main:Amadeus.OrbitNext.TopologyChecks')
    & $compiler @flags "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'Synthetic topology compilation failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Synthetic topology checks failed.' }
}
finally {
    $env:TEMP = $beforeTemp
    $env:TMP = $beforeTmp
}
