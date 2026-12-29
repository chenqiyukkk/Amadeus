# Windows PowerShell 5.1, x64. Test only release files in an isolated copy.
# No desktop, tray, app host, Python process, user profile or audio is opened.
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=[IO.Directory]::GetParent($PSScriptRoot).FullName
$base=Join-Path $PSScriptRoot 'test-output'
$test=Join-Path $base ('cold-'+[Guid]::NewGuid().ToString('N'))
$inputList=Join-Path $base 'glass-2320\source.sha256'
function Assert-ColdPath([string]$path){
    $path=[IO.Path]::GetFullPath($path)
    if(!$path.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Outside project.'}
    while ($path){
        if([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected path.'}
        $path=[IO.Path]::GetDirectoryName($path)
    }
}
function Test-ColdInputs {
    foreach($line in [IO.File]::ReadAllLines($inputList)){
        $digest,$relative=$line -split '  ',2
        $path=Join-Path $root $relative
        Assert-ColdPath $path
        if((Get-FileHash -LiteralPath $path).Hash -cne $digest){throw "Different build input: $relative"}
    }
}
function Copy-ColdFile([string]$name){
    if ($name -notmatch '^[\w.\\-]+$' -or $name.Contains('..') -or [IO.Path]::IsPathRooted($name)){throw 'Bad fixture file.'}
    $source=Join-Path $root $name
    $dest=Join-Path $test $name
    Assert-ColdPath $source
    if(![IO.File]::Exists($source)){throw "Missing fixture file $name"}
    if([IO.File]::Exists($dest)){return}
    $dir=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest)).FullName
    Assert-ColdPath $dir
    [IO.File]::Copy($source,$dest,$false)
}
function Clear-ColdFixture([string]$folder){
    Assert-ColdPath $folder
    if([IO.Path]::GetDirectoryName($test) -cne $base -or
        [IO.Path]::GetFileName($test) -cnotmatch '^cold-[a-f0-9]{32}$' -or
        ($folder -cne $test -and !$folder.StartsWith($test+'\',[StringComparison]::Ordinal))){
        throw 'Unexpected fixture location.'
    }
    foreach($f in [IO.Directory]::GetFiles($folder)){
        Assert-ColdPath $f
        [IO.File]::Delete($f)
    }
    foreach($child in [IO.Directory]::GetDirectories($folder)){Clear-ColdFixture $child}
    [IO.Directory]::Delete($folder)
}
Assert-ColdPath $base
Assert-ColdPath $inputList
Test-ColdInputs
if(Test-Path -LiteralPath $test){throw 'Existing fixture.'}
[IO.Directory]::CreateDirectory($test)|Out-Null
try {
    Assert-ColdPath $test
    [IO.File]::WriteAllText((Join-Path $test 'fixture-only.txt'),'isolated update')
    Copy-ColdFile 'Amadeus.exe'
    $assembly=[Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes((Join-Path $test 'Amadeus.exe')))
    $stream=$assembly.GetManifestResourceStream('Release.txt')
    $file=Join-Path $test 'Release.txt'
    $out=[IO.File]::Open($file,[IO.FileMode]::CreateNew)
    try {$stream.CopyTo($out)}finally{$out.Dispose();$stream.Dispose()}
    $release=[IO.File]::ReadAllLines($file)
    if($release.Length -ne 72){throw 'Expected frozen 70 source launcher.'}
    foreach($name in $release[2..71]){Copy-ColdFile ('desktop\'+$name)}
    foreach($name in 'desktop\app.manifest','desktop\build.ps1','desktop\.cache\WebView2.1.0.3537.50.nupkg',
        'launcher-v1\src\app.manifest','integration\ColdUpdateCheck.cs','desktop\.cache\native-rebuild'){
        Copy-ColdFile $name
    }
    $current=Join-Path $root 'desktop\bin'
    Assert-ColdPath $current
    $allowed='Amadeus.Desktop.exe','Amadeus.Actions.dll','Microsoft.Web.WebView2.Core.dll',
        'Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll','WebView2-LICENSE.txt','WebView2-NOTICE.txt'
    if([IO.Directory]::GetFileSystemEntries($current).Length -ne $allowed.Count){throw 'Unexpected bin.'}
    foreach($name in $allowed){Copy-ColdFile ('desktop\bin\'+$name)}
    foreach($i in 0,1){
        $path=Join-Path $test ('desktop\bin\'+$allowed[$i])
        if((Get-FileHash -LiteralPath $path).Hash -cne $release[$i]){throw 'Installed pair changed.'}
    }
    $launcher=@()
    foreach($name in 'Checks.cs','Launcher.cs','Dialogs.cs','Update.cs'){
        Copy-ColdFile ('launcher-v1\src\'+$name)
        $launcher+=Join-Path $test ('launcher-v1\src\'+$name)
    }
    # Only the resource and service source names pinned by this launcher.
    $checks=[IO.File]::ReadAllText($launcher[0])
    foreach($set in 'Resources','Service'){
        $selection=[regex]::Match($checks,('(?s)string\[\] '+$set+' = \{(.+?)\};'))
        if(!$selection.Success){throw 'Resource manifest not found.'}
        foreach($m in [regex]::Matches($selection.Groups[1].Value,'@"([^"]+)"')){
            $name=$m.Groups[1].Value
            if($name -notmatch '\.(css|html|js|py)$'){throw 'Not a public source file.'}
            Copy-ColdFile $name
        }
    }
    foreach($name in 'Engine','Protocol','NativeText','Catalog','Agenda','Devices','Files','Motion','Windows'){
        Copy-ColdFile ('system-actions\'+$name+'.cs')
    }
    foreach($name in 'OrbitCatalog','OrbitHost','OrbitPicker'){Copy-ColdFile ('desktop-orbit\native\'+$name+'.cs')}
    $manifest=Join-Path $test 'launcher-v1\src\app.manifest'
    $harness=Join-Path $test 'integration\ColdUpdateCheck.cs'
    $exe=Join-Path $test 'ColdFixture.exe'
    $compiler=Join-Path ([Environment]::GetFolderPath('Windows')) 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /platform:x64 /target:exe /main:Amadeus.Entry.ColdFixture /langversion:5 /codepage:65001 /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/win32manifest:$manifest" "/resource:$file,Release.txt" "/out:$exe" $launcher $harness
    if($LASTEXITCODE -ne 0){throw 'Test harness compilation failed.'}
    "Time="+[DateTimeOffset]::Now.ToString('o')
    "Isolated copy of GUI="+(Get-FileHash -LiteralPath (Join-Path $test 'Amadeus.exe')).Hash
    "Previous copy host="+$release[0]
    & $exe
    if($LASTEXITCODE -ne 0){throw 'Fixture checks failed.'}
    Test-ColdInputs
    'PASS project source manifest unchanged. No production swap, normal startup or Explorer test.'
}finally{
    Clear-ColdFixture $test
}
'PASS removed private disposable fixture.'
