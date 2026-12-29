# Private Windows PowerShell 5.1 bridge. UTF-8 text in, voice name + LF + WAV out.
# WinRT synthesizes into an in-memory stream. There is no playback device.
param([ValidateSet('ja-JP', 'zh-CN')] [string] $Language = 'ja-JP')

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
try {
    Add-Type -AssemblyName System.Runtime.WindowsRuntime
    $type = [Windows.Media.SpeechSynthesis.SpeechSynthesizer,Windows.Media.SpeechSynthesis,ContentType=WindowsRuntime]
    $voice = $type::AllVoices | Where-Object {
        $_.Language -eq $Language -and $_.Gender -eq 'Female'
    } | Select-Object -First 1
    if ($null -eq $voice) { exit 3 }

    $synth = $type::new()
    $synth.Voice = $voice
    if ($synth.Voice.Language -ne $Language -or $synth.Voice.Id -ne $voice.Id) { exit 3 }
    $stdin = [IO.StreamReader]::new([Console]::OpenStandardInput(), [Text.UTF8Encoding]::new($false, $true))
    $line = $stdin.ReadToEnd()
    $kana = $line -match '[\u3041-\u3096\u30A1-\u30FA\uFF66-\uFF9D]'
    if ($line.Length -gt 480 -or $line -match '[<>]') { exit 2 }
    if ($Language -eq 'ja-JP' -and -not $kana) { exit 2 }
    if ($Language -eq 'zh-CN' -and ($kana -or $line -notmatch '[\u4E00-\u9FFF]')) { exit 2 }

    # Windows PowerShell 5.1 cannot await WinRT operations directly.
    $asTask = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
        $_.Name -eq 'AsTask' -and $_.IsGenericMethod -and $_.GetParameters().Count -eq 1 -and
        $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
    } | Select-Object -First 1
    $streamType = [Windows.Media.SpeechSynthesis.SpeechSynthesisStream,Windows.Media.SpeechSynthesis,ContentType=WindowsRuntime]
    $op = $synth.SynthesizeTextToStreamAsync($line)
    $stream = $asTask.MakeGenericMethod($streamType).Invoke($null, @($op)).GetAwaiter().GetResult()
    if ($stream.Size -lt 44 -or $stream.Size -gt 3MB) { exit 3 }
    $reader = [Windows.Storage.Streams.DataReader,Windows.Storage.Streams,ContentType=WindowsRuntime]::new($stream.GetInputStreamAt(0))
    $size = $asTask.MakeGenericMethod([uint32]).Invoke($null, @($reader.LoadAsync($stream.Size))).GetAwaiter().GetResult()
    if ($size -ne $stream.Size) { exit 3 }
    $bytes = [byte[]]::new($size)
    $reader.ReadBytes($bytes)
    $name = [Text.Encoding]::UTF8.GetBytes($voice.DisplayName + "`n")
    $stdout = [Console]::OpenStandardOutput()
    $stdout.Write($name, 0, $name.Length)
    $stdout.Write($bytes, 0, $bytes.Length)
    $stdout.Flush()
}
catch {
    exit 3
}
finally {
    if ($null -ne $reader) { $reader.Dispose() }
    if ($null -ne $stream) { $stream.Dispose() }
    if ($null -ne $synth) { $synth.Dispose() }
}
