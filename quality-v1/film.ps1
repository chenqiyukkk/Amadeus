# Fixed, previously reviewed ProductFilm fixtures only. No window or screen API.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$root=Split-Path -Parent $PSScriptRoot
$cases=@(
    @('0018','9af850f86ea745e7a3b7848c0cf3b514','BB52FA2ED4AF1D2CDD02A8ABDF92B05F91BDD46843FAC700B66187059624991E',
      @('000601','93DA3A9E55905460AB3D304D55C9FCE0D2E64C456312CEEF2307B727DC48D53A'),
      @('002725','9A43350F173B1CDCC36307AD129D6F9DA530AEDEB0D811DC3157B0A7BA622759'),
      @('007495','BF36C4862C8FA5F6A781416BB844600606D8AC76B4C747CCA4164EF0F374EF25')),
    @('0021','9b1ecba567124c349073cc1dd500e507','0E7DD67ECCE6CFCAAF5F7A86373E8F5050ED959F9D80C4404A2E8CC3A682B581',
      @('000590','AD050CD3D9516C66F57D466C33073ACB924FDDC0D8C91E57B987DDC0E03E0F87'),
      @('002602','A5DF6C63E483E5296030EDBC69BF49786FDB584493228F3FB7D1D5327D44E2FE'),
      @('007344','C7A76BC330C88878CAD3FCE2081B3EB3CE3D87A22BC33D9D78003B768C7986D8')),
    @('0024','286feb53dff34958981df2e9b21d7f04','256D43C4C2AD3CF458D54AEEF6CDD3B85B78A25FF33C239DE566CAD0878DB210',
      @('000146','A51EC0EE3C7A7890F7B042CEA3E57B84C85CB0A3C42F8865B4FBB1AE498027AB'),
      @('002581','870E3924812F4BA81D05DDEF28EF886875BB167DB50DF5C0783BF66A02908419'),
      @('007281','93FC8CEE3E65070C3B19EF7AB8FF910AEBB0A2E41096A8D0871559BE7BE7F370'))
)
function Read-ReviewedBytes([string]$folder,[string]$name,[string]$pin) {
    $p=$root
    foreach ($part in @('integration','test-output',$folder,$name)) {
        $p=Join-Path $p $part
        $meta=Get-Item -LiteralPath $p
        if (($meta.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or $meta.LinkType) {throw 'redirect'}
    }
    if ($meta.Length -gt 1048576) {throw 'file size'}
    $buf=[IO.File]::ReadAllBytes($p)
    if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($buf)) -ne $pin){throw 'changed fixture'}
    return ,$buf
}
function Measure-FilmPatch($bmp,[int]$x,[int]$y) {
    # 5x5 known flat areas. These are film coordinates, independent of the real display.
    $rgb=@(0,0,0)
    for ($i=$x-2;$i -le $x+2;$i++) {
        for ($j=$y-2;$j -le $y+2;$j++) {
            $p=$bmp.GetPixel($i,$j)
            $rgb[0]+=$p.R
            $rgb[1]+=$p.G
            $rgb[2]+=$p.B
        }
    }
    $mean=@($rgb | ForEach-Object {[int][Math]::Round($_/25)})
    $errorClear=0
    $errorFlat=0
    for ($i=0;$i -lt 3;$i++) {
        $expected=[Math]::Floor((@(60,85,105)[$i]*244+@(253,253,251)[$i]*12)/256)
        $errorClear=[Math]::Max($errorClear,[Math]::Abs($mean[$i]-$expected))
        $errorFlat=[Math]::Max($errorFlat,[Math]::Abs($mean[$i]-@(237,242,246)[$i]))
    }
    return [ordered]@{rgb=$mean;distanceClear=$errorClear;distanceFallback=$errorFlat}
}
try {
    $all=[ordered]@{}
    $issues=0
    foreach ($case in $cases) {
        $folder='product-film-'+$case[1]
        $csv=Read-ReviewedBytes $folder 'timing.csv' $case[2]
        $times=[Text.Encoding]::UTF8.GetString($csv) | ConvertFrom-Csv
        $gaps=@()
        for ($i=1;$i -lt $times.Count;$i++) {
            $gap=[int]$times[$i].start_ms-[int]$times[$i-1].start_ms
            if($gap -le 0){throw 'invalid capture sequence'}
            $gaps+=$gap
        }
        $ordered=$gaps | Sort-Object
        $samples=[ordered]@{}
        for ($n=0;$n -lt 3;$n++) {
            $frame=$case[$n+3]
            $name='frame-'+$frame[0]+'.jpg'
            $record=@($times | Where-Object {$_.file -eq $name})
            if($record.Count -ne 1 -or [int]$record[0].phase -ne @(0,4,8)[$n]) {throw 'phase'}
            $stream=[IO.MemoryStream]::new((Read-ReviewedBytes $folder $name $frame[1]))
            try {
                $b=[Drawing.Bitmap]::new($stream)
                try {
                    if($b.Width -ne 1600 -or $b.Height -ne 1000){throw 'frame size'}
                    if($n -eq 0) {
                        $samples['background']=Measure-FilmPatch $b 114 507
                        $samples['folded']=Measure-FilmPatch $b 1314 440
                        $samples['dock']=Measure-FilmPatch $b 695 910
                        $samples['menu']=Measure-FilmPatch $b 112 15
                    }
                    if($n -eq 1) {$samples['chat']=Measure-FilmPatch $b 1360 497}
                    if($n -eq 2) {$samples['settings']=Measure-FilmPatch $b 1073 577}
                } finally {$b.Dispose()}
            } finally {$stream.Dispose()}
        }
        $all[$case[0]]=[ordered]@{folder=$folder;captureCount=$times.Count;lastMs=[int]$times[-1].start_ms
            intervalP95=$ordered[[Math]::Ceiling(0.95*$gaps.Count)-1];intervalMax=$ordered[-1]
            glass=$samples}
        foreach($key in @('folded','chat','settings','dock','menu')) {
            if($case[0] -ne '0018' -and $samples[$key].distanceClear -gt 6){$issues++}
        }
    }
    $all | ConvertTo-Json -Depth 6
    if($issues -gt 0){exit 1}
} catch {
    Write-Output 'REVIEW pinned film source, phase, or decoder'
    exit 2
}
