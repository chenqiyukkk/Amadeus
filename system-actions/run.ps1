param([ValidateSet('Console','Build','Verify','Read','Demo')][string]$Mode = 'Console')
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$metadata = Join-Path $env:windir 'System32\WinMetadata'
$desktop = Join-Path (Split-Path $PSScriptRoot -Parent) 'desktop'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Windows x64 and .NET Framework 4.8 required.' }
Push-Location -LiteralPath $PSScriptRoot
try {
    $bin = New-Item -ItemType Directory -Path 'bin' -Force
    if ($bin.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Refusing redirected build directory.' }
    $source = [IO.File]::ReadAllText((Join-Path $desktop 'Organization.cs'))
    $match = 'internal sealed class Organization : IDisposable'
    if ([regex]::Matches($source, [regex]::Escape($match)).Count -ne 1) { throw 'Organization host contract changed. Review before rebuilding.' }
    $source = $source.Replace($match, 'internal sealed partial class Organization : IDisposable')
    [IO.File]::WriteAllText((Join-Path $bin.FullName 'Organization.g.cs'), $source)
    $common = @('/nologo','/platform:x64','/optimize+','/codepage:65001','/langversion:5',
        '/r:System.Drawing.dll','/r:System.Web.Extensions.dll','/r:System.Management.dll',
        '/r:System.Runtime.dll','/r:System.Security.dll',
        "/r:$metadata\Windows.Foundation.winmd","/r:$metadata\Windows.Media.winmd")
    $src = @('bin\Organization.g.cs',"$desktop\SystemRequests.cs","$desktop\ShellItems.cs",
        'Engine.cs','Protocol.cs','NativeText.cs','Catalog.cs','Agenda.cs','Devices.cs','Files.cs','Motion.cs','Windows.cs')
    & $compiler @common /target:library /out:bin\Amadeus.Actions.dll @src
    if ($LASTEXITCODE) { throw 'Action library compilation failed.' }
    & $compiler @common /target:exe /win32manifest:Console\app.manifest /out:bin\Actions.exe /r:bin\Amadeus.Actions.dll Console\Launcher.cs
    if ($LASTEXITCODE) { throw 'Action console compilation failed.' }
    if ($Mode -eq 'Build') { Write-Output 'Built bin\Amadeus.Actions.dll and bin\Actions.exe'; return }
    if ($Mode -eq 'Verify') {
        $tests = Get-ChildItem -LiteralPath 'tests' -File -Filter '*.cs' | ForEach-Object FullName
        & $compiler @common /target:exe /out:bin\Checks.exe @src @tests
        if ($LASTEXITCODE) { throw 'Test compilation failed.' }
        & '.\bin\Checks.exe'
        if ($LASTEXITCODE) { throw 'Checks failed.' }
        & '.\bin\Actions.exe' Demo
    } else { & '.\bin\Actions.exe' $Mode }
    if ($LASTEXITCODE) { throw 'Action console reported failure.' }
} finally { Pop-Location }
