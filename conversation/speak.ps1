# Manual bilingual system voice check. Only a selected voice field may be spoken.
[CmdletBinding(DefaultParameterSetName = 'Check')]
param(
    [Parameter(ValueFromPipeline = $true, Position = 0)]
    [object] $InputObject,

    [ValidateSet('ja-JP', 'zh-CN')]
    [string] $Language,

    [Parameter(ParameterSetName = 'Check')]
    [switch] $Check,

    [Parameter(ParameterSetName = 'Play', Mandatory = $true)]
    [switch] $Play
)
begin {
    $ErrorActionPreference = 'Stop'
    $count = 0
    $reply = $InputObject
}
process {
    if (++$count -gt 1) { throw 'Provide one final reply.' }
    $reply = $InputObject
}
end {
    $line = $null
    if (-not $Language -and $reply -is [PSCustomObject]) {
        $Language = $reply.speech_language
    }
    if (-not $Language) { $Language = 'ja-JP' }
    $key = if ($Language -eq 'zh-CN') { 'speech_zh' } else { 'speech_ja' }
    if ($null -eq $reply -and -not $Play) {
        if ($Language -eq 'zh-CN') {
            $line = -join ([char[]](0x65E9,0x4E0A,0x597D,0x3002))
        } else {
            $line = -join ([char[]](0x671D, 0x306E, 0x7A7A, 0x306F, 0x9752, 0x3044, 0x3067, 0x3059, 0x306D, 0x3002))
        }
    } elseif ($reply -is [PSCustomObject]) {
        if (($reply.speech_language -and $Language -cne $reply.speech_language) -or
            $reply.proposal -or $reply.preview -or $reply.source -eq 'clip' -or
            ($reply.PSObject.Properties['playback_allowed'] -and
             -not [object]::Equals($reply.playback_allowed, $true))) { throw 'Playback not permitted.' }
        $field = $reply.PSObject.Properties[$key]
        if ($field.MemberType -eq 'NoteProperty' -and $field.Value -is [string]) {
            $line = $field.Value
        }
    }
    if ([string]::IsNullOrWhiteSpace($line)) { throw 'Expected a /v1/turn reply with selected speech field.' }
    $config = [Diagnostics.ProcessStartInfo]::new()
    $config.FileName = (Get-Command python.exe -CommandType Application | Select-Object -First 1).Source
    $config.WorkingDirectory = $PSScriptRoot
    $config.Arguments = '-B -X utf8 japanese_tts.py --pipe'
    $config.CreateNoWindow = $true
    $config.UseShellExecute = $false
    $config.EnvironmentVariables.Remove('OPENAI_API_KEY')
    $config.RedirectStandardInput = $true
    $config.RedirectStandardOutput = $true
    $config.RedirectStandardError = $true
    $buffer = [IO.MemoryStream]::new()
    $child = [Diagnostics.Process]::Start($config)
    $player = $null
    try {
        $read = $child.StandardOutput.BaseStream.CopyToAsync($buffer)
        $message = @{$key=$line} | ConvertTo-Json -Compress
        $bytes = [Text.Encoding]::UTF8.GetBytes($message)
        $child.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
        $child.StandardInput.Close()
        if (-not $child.WaitForExit(10000) -or $child.ExitCode -ne 0 -or
            -not $read.Wait(1000) -or $buffer.Length -le 44) {
            throw 'Japanese synthesis unavailable or invalid input.'
        }
        if ($Play) {
            $buffer.Position = 0
            $player = [Media.SoundPlayer]::new($buffer)
            $player.PlaySync()
        } else {
            [PSCustomObject]@{
                Culture = $Language
                SampleRate = [BitConverter]::ToUInt32($buffer.GetBuffer(), 24)
                PcmBytes = $buffer.Length - 44
            }
        }
    } finally {
        if ($null -ne $player) { $player.Dispose() }
        if (-not $child.HasExited) { $child.Kill() }
        $child.Dispose()
        $buffer.Dispose()
    }
}
