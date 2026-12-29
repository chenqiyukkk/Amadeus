$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
foreach ($folder in 'out','proof') {
    $path = Join-Path $PSScriptRoot $folder
    if (([IO.Directory]::CreateDirectory($path).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw 'Output must stay in orbit-v2-next.'
    }
}
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$common = @('/nologo','/platform:x64','/optimize+','/langversion:5','/warnaserror+','/codepage:65001',
            '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:Accessibility.dll')
$previous = @('..\orbit-v2\OrbitLayout.cs','..\orbit-v2\ShellCatalog.cs')
$source = Get-ChildItem -LiteralPath . -File -Filter '*.cs' | ForEach-Object { $_.FullName }
$tests = Get-ChildItem -LiteralPath tests -File -Filter '*.cs' | ForEach-Object { $_.FullName }
& $csc @common /target:library /out:out\OrbitNext.Check.dll @previous @source
if ($LASTEXITCODE -ne 0) { throw 'Prototype compilation failed.' }
& $csc @common /target:exe /win32manifest:..\..\desktop\app.manifest /out:out\IsolatedChecks.exe @previous @source @tests
if ($LASTEXITCODE -ne 0) { throw 'Isolated test compilation failed.' }
$lines = & .\out\IsolatedChecks.exe --verify
$code = $LASTEXITCODE
$lines
if ($code -ne 0) { exit $code }
$summary = @('Orbit Next / x64 C# 5 / offscreen only', (Get-Date -Format 'yyyy-MM-dd HH:mm:ss K')) +
    $lines + @('No live Explorer, monitor enumeration, target launch or desktop input test.')
[IO.File]::WriteAllLines((Join-Path $PSScriptRoot 'proof\verification.txt'),[string[]]$summary)
exit 0
