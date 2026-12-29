#requires -Version 5.1
[CmdletBinding()]
param([switch]$BuildOnly, [switch]$FixtureOnly)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$module = [IO.Directory]::GetParent($PSScriptRoot).FullName
$root = [IO.Directory]::GetParent($module).FullName
$fixture = [IO.Path]::Combine($PSScriptRoot, ('双击 A & B [x] ' + [Guid]::NewGuid().ToString('N').Substring(0,8)))
$other = [Environment]::SystemDirectory
$entry = [IO.Path]::Combine($fixture,'Amadeus.exe')
$report = [Collections.Generic.List[string]]::new()
function Write-Pass([string]$Message) {
    $report.Add("PASS $Message")
    Write-Output "PASS $Message"
}
function Assert-Check([bool]$Condition,[string]$Reason) {
    if (-not $Condition) { throw $Reason }
}
function Get-FixtureFile([string]$Name) { [IO.Path]::Combine($fixture,$Name) }
function Copy-Input([string]$Name,[string]$Destination=$Name) {
    $dest = Get-FixtureFile $Destination
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest)) | Out-Null
    [IO.File]::Copy([IO.Path]::Combine($root,$Name),$dest)
}
function Invoke-QuietEntry([string]$Options,[int]$Expected) {
    $info = [Diagnostics.ProcessStartInfo]::new($entry,$Options)
    $info.WorkingDirectory = $other
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardError = $true
    $child = [Diagnostics.Process]::Start($info)
    try {
        $errors = $child.StandardError.ReadToEndAsync()
        Assert-Check ($child.WaitForExit(60000)) "Timeout $Options"
        Assert-Check ($child.ExitCode -eq $Expected) "Unexpected $Options exit $($child.ExitCode), expected $Expected. $($errors.Result)"
    } finally { $child.Dispose() }
}
function Invoke-GuiEntry([string]$Options,[int]$Expected,[string]$Text) {
    $seen = [PrivateDesktop]::Run($entry,$Options,$other)
    Assert-Check ($seen.StartsWith("exit=$Expected;") -and $seen.Contains($Text)) "Expected $Expected, $Text. Received $seen"
    Write-Output $seen
}
function Set-FixtureMode([string]$Mode) {
    foreach ($file in 'release.txt','observed.txt','exited.txt') { [IO.File]::Delete((Get-FixtureFile $file)) }
    [IO.File]::WriteAllText((Get-FixtureFile 'fixture.txt'),$Mode)
}
function Complete-Stub {
    [IO.File]::WriteAllText((Get-FixtureFile 'release.txt'),'done')
    $watch = [Diagnostics.Stopwatch]::StartNew()
    do {
        Start-Sleep -Milliseconds 70
        if ($watch.ElapsedMilliseconds -gt 5500) { throw 'Stub did not exit' }
    } until ([IO.File]::Exists((Get-FixtureFile 'exited.txt')))
    $seen = [IO.File]::ReadAllLines((Get-FixtureFile 'observed.txt'))
    Assert-Check ([IO.File]::ReadAllText((Get-FixtureFile 'exited.txt')) -eq $seen[3]) 'Unexpected child identity'
    try { $stubProcess = [Diagnostics.Process]::GetProcessById([int]$seen[3]) } catch { return }
    try { Assert-Check ($stubProcess.WaitForExit(3000)) 'Stub still alive' } finally { $stubProcess.Dispose() }
}
function Test-Observed {
    $seen = [IO.File]::ReadAllLines((Get-FixtureFile 'observed.txt'))
    Assert-Check ($seen.Length -eq 4 -and $seen[0] -ceq '--local --desktop' -and
        $seen[1] -eq $fixture -and $seen[2] -ceq 'quiet') "Wrong handoff $seen"
}
function Get-BinSnapshot {
    $files = [IO.Directory]::GetFiles((Get-FixtureFile 'desktop\bin')) | Sort-Object
    ($files | ForEach-Object { (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash }) -join ','
}
function Clear-Fixture([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    if (($full -ne $fixture -and -not $full.StartsWith($fixture + '\',[StringComparison]::OrdinalIgnoreCase)) -or
        [IO.Path]::GetDirectoryName($fixture) -ne $PSScriptRoot -or
        ([IO.File]::GetAttributes($full) -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected cleanup path.' }
    if ([IO.Directory]::Exists($full)) {
        foreach ($item in [IO.Directory]::GetFileSystemEntries($full)) { Clear-Fixture $item }
        [IO.Directory]::Delete($full)
    } else { [IO.File]::Delete($full) }
}
if (-not $BuildOnly -and $PSVersionTable.PSEdition -ne 'Desktop') {
    $options = @('-NoProfile','-NonInteractive','-File',$PSCommandPath)
    if ($FixtureOnly) { $options += '-FixtureOnly' }
    & ([IO.Path]::Combine([Environment]::SystemDirectory,'WindowsPowerShell\v1.0\powershell.exe')) @options
    if ($LASTEXITCODE -ne 0) { throw 'Launcher checks failed.' }
    return
}
Assert-Check (-not [IO.Directory]::Exists($fixture)) 'Fixture already exists'
$created = [IO.Directory]::CreateDirectory($fixture)
try {
    $files = & ([IO.Path]::Combine($module,'Pack-Portable.ps1')) -CheckOnly -ListInputs
    foreach ($name in $files) { Copy-Input $name }
    Copy-Input 'launcher-v1\Amadeus.exe' 'Amadeus.exe'
    $launcherHash = (Get-FileHash -LiteralPath $entry).Hash
    $bytes = [IO.File]::ReadAllBytes($entry)
    $header = [BitConverter]::ToInt32($bytes,0x3c)
    Assert-Check ([BitConverter]::ToUInt16($bytes,$header+4) -eq 0x8664 -and
        [BitConverter]::ToUInt16($bytes,$header+92) -eq 2) 'Not a Windows GUI x64 binary'
    Write-Pass "GUI x64 launcher $launcherHash"
    Invoke-QuietEntry '--check' 0
    $bridge = Get-FixtureFile 'desktop\bridge.js'
    [IO.File]::Move($bridge,$bridge+'.bak')
    Invoke-QuietEntry '--check' 4
    [IO.File]::Move($bridge+'.bak',$bridge)
    $service = Get-FixtureFile 'integration\service.py'
    [IO.File]::Move($service,$service+'.bak')
    Invoke-QuietEntry '--check' 11
    [IO.File]::Move($service+'.bak',$service)
    $desktop = Get-FixtureFile 'desktop\bin\Amadeus.Desktop.exe'
    [IO.File]::AppendAllText($desktop,'changed')
    Invoke-QuietEntry '--check' 5
    [IO.File]::Delete($desktop)
    Invoke-QuietEntry '--check' 4
    # Even if an option is added in another release, no production host or
    # compiler inputs are available to it at this stage.
    Assert-Check (-not [IO.File]::Exists($desktop) -and -not [IO.File]::Exists((Get-FixtureFile 'desktop\build.ps1'))) 'Unexpected launch inputs'
    Invoke-QuietEntry '--check extra' 2
    Invoke-QuietEntry '--desktop' 2
    Invoke-QuietEntry '--verify-native' 2
    Invoke-QuietEntry '"..\other.exe"' 2
    Write-Pass 'Package preflight from System32, spaces, Chinese, ampersand and brackets. Arbitrary arguments refused.'
    Write-Pass 'Missing core resource, service, missing host and changed host all classified.'
    foreach ($name in 'desktop\app.manifest','desktop\build.ps1','desktop\.cache\WebView2.1.0.3537.50.nupkg') { Copy-Input $name }
    foreach ($dir in 'desktop','desktop-orbit\native','system-actions') {
        foreach ($file in [IO.Directory]::GetFiles([IO.Path]::Combine($root,$dir),'*.cs')) {
            Copy-Input ([IO.Path]::Combine($dir,[IO.Path]::GetFileName($file)))
        }
    }
    if (-not $FixtureOnly) {
        Invoke-QuietEntry '--check-build' 0
        Assert-Check (-not [IO.File]::Exists($desktop)) 'Build check published its output'
        Write-Pass 'Isolated compilation of actual desktop and Actions sources, SDK and runtime check. No desktop started.'
    }
    if ($BuildOnly) { return }
    # There is no real host binary in this test tree from this point onwards.
    Add-Type -TypeDefinition ([IO.File]::ReadAllText([IO.Path]::Combine($PSScriptRoot,'PrivateDesktop.cs')))
    Set-FixtureMode 'ok'
    # Keep every real host executable out of the test process tree. Disable
    # cold build as well before exercising the unchanged GUI.
    $recipe = Get-FixtureFile 'desktop\build.ps1'
    [IO.File]::Move($recipe,$recipe+'.bak')
    Assert-Check (-not [IO.File]::Exists($desktop) -and -not [IO.File]::Exists($recipe)) 'Busy probe could launch a desktop'
    if ([Diagnostics.Process]::GetProcessesByName('Amadeus.Desktop').Length) {
        Invoke-GuiEntry '' 3 '已在运行'
        Write-Pass 'Original EXE detected existing host and returned 3 without stopping it.'
    } else {
        $first = $false
        $gate = [Threading.Mutex]::new($false,'Local\Amadeus.Launcher',[ref]$first)
        try { Invoke-GuiEntry '' 3 '已在运行' } finally { $gate.Dispose() }
        Write-Pass 'Original EXE reported existing launcher without starting a host.'
    }
    [IO.File]::Move($recipe+'.bak',$recipe)

    # The user's live wallpaper must keep its lock. Make a separate test build
    # with unique kernel object names and no legacy process-name collision.
    $ns = 'AmadeusTest' + [Guid]::NewGuid().ToString('N')
    foreach ($file in 'Build.ps1','art\Amadeus.ico','src\app.manifest','src\Checks.cs','src\Dialogs.cs','src\Update.cs','src\Launcher.cs') {
        Copy-Input ('launcher-v1\' + $file)
    }
    $main = Get-FixtureFile 'launcher-v1\src\Launcher.cs'
    $code = [IO.File]::ReadAllText($main).Replace('Local\Amadeus.',"Local\$ns.").Replace('GetProcessesByName("Amadeus.Desktop")',('GetProcessesByName("' + $ns + '")'))
    # Shorten only the isolated launch deadline. Preserve the actual stability
    # interval and fail closed if the production timing contract has changed.
    $deadline = [regex]'\b30000(?:\s*\+\s*15000)?\b'
    Assert-Check ($deadline.Matches($code).Count -eq 1 -and $code -match '\b550\b') 'Review launcher timing constants before testing'
    $code = $deadline.Replace($code,'2200')
    Assert-Check ($code.Contains("Local\$ns.Desktop.Preview") -and $code.Contains('GetProcessesByName("' + $ns + '")') -and
        -not $code.Contains('Local\Amadeus.')) 'Failed to isolate launcher mutexes or legacy process check'
    [IO.File]::WriteAllText($main,$code)
    $program = Get-FixtureFile 'desktop\Program.cs'
    $stub = [IO.File]::ReadAllText([IO.Path]::Combine($PSScriptRoot,'StubHost.cs')).Replace('Local\Amadeus.',"Local\$ns.")
    foreach ($file in [IO.Directory]::GetFiles((Get-FixtureFile 'desktop'),'*.cs')) {
        if ([IO.Path]::GetFileName($file) -notin 'SystemRequests.cs','ShellItems.cs','Organization.cs') {
            [IO.File]::WriteAllText($file,'// isolated fixture')
        }
    }
    [IO.File]::WriteAllText($program,$stub)
    Assert-Check (([IO.File]::ReadAllText($program) -ceq $stub) -and $stub.Contains("Local\$ns.Desktop.Preview") -and
        -not [IO.File]::Exists($desktop)) 'Expected only the private stub before GUI verification'
    & (Get-FixtureFile 'launcher-v1\Build.ps1') | Out-Null
    [IO.File]::Copy((Get-FixtureFile 'launcher-v1\Amadeus.exe'),$entry,$true)
    $marker = Get-FixtureFile 'desktop\.cache\native-rebuild'
    [IO.File]::WriteAllText($marker,'ignored marker text')
    Invoke-QuietEntry '--check' 10
    Invoke-GuiEntry '' 0 '正在更新'
    Test-Observed
    Assert-Check (-not [IO.File]::Exists($marker)) 'Marker not cleared on publish'
    $good = Get-BinSnapshot
    Write-Pass 'Isolated mutex build, progress, cold update, verified host, Actions, injected scripts, served bundle and stable reveal.'
    Invoke-GuiEntry '' 3 '已在运行'
    Assert-Check (-not [IO.File]::Exists((Get-FixtureFile 'exited.txt'))) 'Second launch stopped the host'
    Complete-Stub
    Write-Pass 'Second launch refused and previous child exited on its own signal.'
    Set-FixtureMode 'ok'
    $info = [Diagnostics.ProcessStartInfo]::new($entry)
    $info.UseShellExecute = $true
    $info.WorkingDirectory = $other
    $info.Verb = 'open'
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $app = [Diagnostics.Process]::Start($info)
    try {
        Assert-Check ($app.WaitForExit(15000) -and $app.ExitCode -eq 0) 'Shell open failed'
        $elapsed = $clock.ElapsedMilliseconds
    } finally { $app.Dispose() }
    Test-Observed
    Complete-Stub
    Write-Pass "ShellExecute open, no arguments, --local --desktop, CWD=fixture, no child console. Handoff $elapsed ms."
    Invoke-GuiEntry '--settings' 0 '启动检查与设置'
    foreach ($name in "Local\$ns.Launcher","Local\$ns.Desktop.Check","Local\$ns.Desktop.Preview") {
        $first = $false
        $gate = [Threading.Mutex]::new($false,$name,[ref]$first)
        try {
            Assert-Check $first 'External app became active'
            Invoke-GuiEntry '' 3 '已在运行'
        } finally { $gate.Dispose() }
    }
    Write-Pass 'Settings entry, launcher, Check and Preview mutexes.'
    Set-FixtureMode 'late'
    $late = Invoke-GuiEntry '' 0 ''
    Test-Observed
    Assert-Check ($late -match ';ms=(\d+);' -and [int]$Matches[1] -ge 1250) "Accepted tray or unstabilized reveal too early. $late"
    Complete-Stub
    Write-Pass "Delayed attachment after tray creation and stable reveal. $late"
    foreach ($mode in 'quick0','quick1','busy','no-tray','tray-only','no-attach','detached','reveal-detached',
                       'reveal-exit','wrong-pid','wrong-host','wrong-actions','wrong-bridge','wrong-art','history') {
        Set-FixtureMode $mode
        if ($mode -eq 'busy') { Invoke-GuiEntry '' 3 '已在运行' }
        elseif ($mode -like 'quick*' -or $mode -eq 'reveal-exit') { Invoke-GuiEntry '' 7 '桌面程序在确认' }
        else { Invoke-GuiEntry '' 8 '无法确认桌面'; Complete-Stub }
        Test-Observed
        Write-Pass "Handoff case $mode"
    }
    foreach ($mode in 'quick1','reveal-exit') {
        Set-FixtureMode $mode
        [IO.File]::WriteAllText($marker,'preserve')
        Invoke-GuiEntry '' 7 '桌面程序在确认'
        Test-Observed
        Assert-Check ((Get-BinSnapshot) -ceq $good -and [IO.File]::ReadAllText($marker) -ceq 'preserve') 'Failed startup did not restore previous bin + marker'
        Write-Pass "Updated stub $mode restored the entire previous release and pending marker."
    }
    $lock = [IO.File]::Open($marker,'Open','Read','Read')
    try { Invoke-GuiEntry '' 1 '无法读写' } finally { $lock.Dispose() }
    Assert-Check ((Get-BinSnapshot) -ceq $good -and [IO.File]::ReadAllText($marker) -ceq 'preserve') 'Failed publish did not restore original bin'
    Write-Pass 'Locked marker after directory swap forced full rollback.'
    [IO.File]::AppendAllText($program, ' invalid-source')
    Invoke-GuiEntry '' 6 '本机构建未完成'
    Assert-Check ((Get-BinSnapshot) -ceq $good -and [IO.File]::Exists($marker)) 'Bad source corrupted installation'
    $sdk = Get-FixtureFile 'desktop\.cache\WebView2.1.0.3537.50.nupkg'
    [IO.File]::WriteAllText($sdk,'broken')
    Invoke-GuiEntry '' 6 '未联网下载'
    Assert-Check ((Get-BinSnapshot) -ceq $good -and [IO.File]::Exists($marker)) 'Bad SDK corrupted installation'
    Write-Pass 'Invalid compiler input and invalid SDK blocked without touching current build.'
    Assert-Check (-not [IO.Directory]::GetDirectories((Get-FixtureFile 'desktop'),'.amadeus-*').Length) 'Unremoved staging directory'
    Write-Pass 'No staging tree left behind on rollback or success.'
    [IO.File]::Delete($sdk)
    Copy-Input 'desktop\.cache\WebView2.1.0.3537.50.nupkg'
    [IO.File]::WriteAllText($program,$stub)
    Set-FixtureMode 'reveal-detached'
    Invoke-GuiEntry '' 8 '旧版保留在'
    Complete-Stub
    $dirs = [IO.Directory]::GetDirectories((Get-FixtureFile 'desktop'),'.amadeus-*')
    Assert-Check ($dirs.Length -eq 1 -and [IO.File]::ReadAllText($marker) -ceq 'preserve') 'Unconfirmed live update lost its retry marker'
    $prior = [IO.Path]::Combine($dirs[0],'previous')
    $saved = ([IO.Directory]::GetFiles($prior) | Sort-Object | ForEach-Object { (Get-FileHash -LiteralPath $_).Hash }) -join ','
    Assert-Check ($saved -ceq $good) 'Unconfirmed live update changed backup'
    Write-Pass 'Unconfirmed live update preserved complete backup, host and retry marker.'
    Invoke-QuietEntry '--check' 6
    Assert-Check ([IO.Directory]::Exists($prior)) 'Read-only preflight consumed unfinished transaction'
    Set-FixtureMode 'ok'
    Invoke-GuiEntry '' 6 '已恢复上次升级前的文件'
    Assert-Check ((Get-BinSnapshot) -ceq $good -and [IO.File]::ReadAllText($marker) -ceq 'preserve' -and
        -not [IO.File]::Exists((Get-FixtureFile 'observed.txt')) -and
        -not [IO.Directory]::Exists($dirs[0])) 'Recovery moved the wrong version or started a host'
    Invoke-QuietEntry '--check' 10
    Write-Pass 'Preflight refused uncommitted update. Next ordinary launch restored prior release without running a host.'
    Invoke-GuiEntry '' 0 '正在更新'
    Test-Observed
    Complete-Stub
    Assert-Check (-not [IO.File]::Exists($marker) -and
        -not [IO.Directory]::GetDirectories((Get-FixtureFile 'desktop'),'.amadeus-*').Length) 'Confirmed retry retained stale transaction'
    Write-Pass 'Following ordinary launch retried the update, confirmed stable reveal and cleaned the prior backup.'
    [IO.File]::WriteAllLines([IO.Path]::Combine($PSScriptRoot,'verified.txt'),$report)
} finally {
    if ([IO.File]::Exists((Get-FixtureFile 'fixture.txt'))) { [IO.File]::WriteAllText((Get-FixtureFile 'release.txt'),'done') }
    Start-Sleep -Milliseconds 200
    Clear-Fixture $fixture
}
