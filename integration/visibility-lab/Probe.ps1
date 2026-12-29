param([switch]$Original,[switch]$CompileOnly,[switch]$MinimizeOnly)
$ErrorActionPreference='Stop'
$project=[IO.Directory]::GetParent($PSScriptRoot).Parent.FullName
$homeDir=Join-Path $project 'desktop'
$bin=Join-Path $homeDir 'bin'
$compiler=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$stage=Join-Path $homeDir ('build-'+[guid]::NewGuid().ToString('N'))
$inputs=@('Amadeus.Actions.dll','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll')
foreach($item in @($PSScriptRoot,$homeDir,$bin,$project)){
    if((Get-Item -LiteralPath $item).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected test path.'}
}
$receipt=Get-Content -LiteralPath "$bin/Amadeus.build"
if($receipt.Count -ne 2 -or $receipt[0] -ne (Get-FileHash -LiteralPath "$bin/Amadeus.Desktop.exe").Hash){throw 'Host receipt not valid'}
$expected=@($receipt[1],'E6C517412C245C0F0D65FC494D4F7BF883EBA3CFD7023C3F66CC1FE774EC0A22','362EDE7ADC427FF631CD313418D6D331C01EB1F7874A5CA54911130739792145','2F965E10AED3B356A408978A0E6D74EB86E3E722DD008FA9AD39F68884479E85')
$null=New-Item -ItemType Directory -Path $stage
try {
    foreach($item in $inputs){Copy-Item -LiteralPath "$bin/$item" -Destination $stage}
    for($k=0;$k -lt $inputs.Length;$k++){
        if((Get-FileHash -LiteralPath (Join-Path $stage $inputs[$k])).Hash -ne $expected[$k]){throw 'Mismatched test library'}
    }
    $sources=Get-ChildItem -LiteralPath $homeDir -File -Filter '*.cs'|ForEach-Object {$_.FullName}
    $symbol='CURRENT_RENDER;VISIBILITY_LAB'
    if($Original){
        $symbol='PRIOR_RENDER;VISIBILITY_LAB'
        $old=Join-Path $project 'integration/nativechat-0025.source'
        if((Get-FileHash -LiteralPath $old).Hash -ne 'A88FD51173EA55F37DAB1438D5C6C89133DA57D8418875E7438473EF13B7165D'){throw 'Unknown former render source'}
        Copy-Item -LiteralPath $old -Destination "$stage/ChatOld.cs"
        $sources=@($sources|Where-Object {[IO.Path]::GetFileName($_) -ne 'NativeChat.cs'})+@("$stage/ChatOld.cs")
        $settings=Join-Path $PSScriptRoot 'settings-0025.source'
        if((Get-FileHash -LiteralPath $settings).Hash -ne '817744F49B50882BFD37D9D65AE7D282E41ECC22F8FFE69AEB6F81AF77CDC91F'){throw 'Unknown former settings source'}
        Copy-Item -LiteralPath $settings -Destination "$stage/SettingsOld.cs"
        $sources=@($sources|Where-Object {[IO.Path]::GetFileName($_) -ne 'DesktopSettings.cs'})+@("$stage/SettingsOld.cs")
    }
    foreach($name in 'OrbitCatalog','OrbitHost','OrbitPicker'){$sources+=Join-Path $project "desktop-orbit/native/$name.cs"}
    if($MinimizeOnly){$symbol+=';MINIMIZE_ONLY'}
    $sources+=@("$PSScriptRoot\OwnPixels.cs","$PSScriptRoot\GlassCheck.cs","$PSScriptRoot\ControllerProof.cs")
    $sources=@($sources|ForEach-Object{(Get-Item -LiteralPath $_).FullName})
    & $compiler /nologo /target:winexe /platform:x64 /codepage:65001 /langversion:5 /optimize+ /main:Amadeus.GlassCheck "/define:$symbol" "/win32manifest:$homeDir\app.manifest" "/out:$stage\Amadeus.GlassProbe.exe" /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:Accessibility.dll /r:System.Windows.Forms.dll /r:System.Net.Http.dll "/r:LocalActions=$stage\Amadeus.Actions.dll" "/r:$stage\Microsoft.Web.WebView2.Core.dll" "/r:$stage\Microsoft.Web.WebView2.WinForms.dll" $sources
    if($LASTEXITCODE){throw 'Probe failed to compile.'}
    if(!$CompileOnly){
        Add-Type -Path "$PSScriptRoot/PrivateLaunch.cs"
        $exit=[Amadeus.PrivateLaunch]::Run($stage,$PSScriptRoot)
        $report=if($Original){'prior.log'}else{'current.log'}
        if($MinimizeOnly){$report=$report.Replace('.log','-minimize.log')}
        if(Test-Path -LiteralPath "$PSScriptRoot/$report"){Get-Content -LiteralPath "$PSScriptRoot/$report" -Tail 15 -Encoding utf8}
        if($exit -ne 0){throw "Private window test exit $exit"}
    }
} finally {
    if([IO.Directory]::GetParent($stage).FullName -ne $homeDir -or
       (Get-Item -LiteralPath $stage).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Invalid staging folder'}
    foreach($name in ($inputs+@('Amadeus.GlassProbe.exe','ChatOld.cs','SettingsOld.cs'))){
        $file=Join-Path $stage $name
        if([IO.File]::Exists($file)){[IO.File]::Delete($file)}
    }
    [IO.Directory]::Delete($stage)
}
