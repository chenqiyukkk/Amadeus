# Run an isolated UI probe. The main executable and active desktop are untouched.
$ErrorActionPreference = 'Stop'
$root = [IO.Directory]::GetParent($PSScriptRoot).FullName
$homeDir = Join-Path $root 'desktop'
$bin = Join-Path $homeDir 'bin'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path $PSScriptRoot 'test-output\chat-window'
$stage = Join-Path $homeDir ('build-'+[guid]::NewGuid().ToString('N'))
$inputs = @('Amadeus.Actions.dll','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll')
foreach($item in @($PSScriptRoot,$homeDir,$bin,$root,(Join-Path $PSScriptRoot 'test-output'),$output)) {
    if((Test-Path -LiteralPath $item) -and
       ((Get-Item -LiteralPath $item).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Redirected test path.'}
}
$receipt = Get-Content -LiteralPath "$bin/Amadeus.build"
if($receipt.Count -ne 2 -or $receipt[0] -ne (Get-FileHash -LiteralPath "$bin/Amadeus.Desktop.exe").Hash){throw 'Host receipt not valid'}
$expected = @($receipt[1],'E6C517412C245C0F0D65FC494D4F7BF883EBA3CFD7023C3F66CC1FE774EC0A22','362EDE7ADC427FF631CD313418D6D331C01EB1F7874A5CA54911130739792145','2F965E10AED3B356A408978A0E6D74EB86E3E722DD008FA9AD39F68884479E85')
$null = New-Item -ItemType Directory -Path $output -Force
$null = New-Item -ItemType Directory -Path $stage
try {
    for($i=0;$i -lt $inputs.Length;$i++) {
        Copy-Item -LiteralPath (Join-Path $bin $inputs[$i]) -Destination $stage
        if((Get-FileHash -LiteralPath (Join-Path $stage $inputs[$i])).Hash -ne $expected[$i]){throw 'Mismatched test library'}
    }
    $sources = @(Get-ChildItem -LiteralPath $homeDir -File -Filter '*.cs' | ForEach-Object FullName)
    foreach($name in 'OrbitCatalog','OrbitHost','OrbitPicker'){$sources+=Join-Path $root "desktop-orbit/native/$name.cs"}
    $sources += Join-Path $PSScriptRoot 'ChatWindowChecks.cs'
    $exe = Join-Path $stage 'ChatWindowChecks.exe'
    & $compiler /nologo /target:winexe /platform:x64 /codepage:65001 /langversion:5 /optimize+ /main:Amadeus.ChatWindowChecks "/win32manifest:$homeDir\app.manifest" "/out:$exe" /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:Accessibility.dll /r:System.Windows.Forms.dll /r:System.Net.Http.dll "/r:LocalActions=$stage\Amadeus.Actions.dll" "/r:$stage\Microsoft.Web.WebView2.Core.dll" "/r:$stage\Microsoft.Web.WebView2.WinForms.dll" $sources
    if($LASTEXITCODE){throw 'Chat window test failed to compile.'}
    $p = Start-Process -FilePath $exe -WorkingDirectory $output -WindowStyle Hidden -Wait -PassThru
    Get-Content -LiteralPath "$output\check.log" -Encoding utf8
    if($p.ExitCode -ne 0){throw "Chat window test failed ($($p.ExitCode))."}
} finally {
    if([IO.Directory]::GetParent($stage).FullName -ne $homeDir -or
        (Get-Item -LiteralPath $stage).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Invalid test folder.'}
    foreach($name in ($inputs+@('ChatWindowChecks.exe'))) {
        $file=Join-Path $stage $name
        if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file}
    }
    [IO.Directory]::Delete($stage)
}
