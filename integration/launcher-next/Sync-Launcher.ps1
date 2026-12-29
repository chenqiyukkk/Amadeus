# Dot-source from the integration build. The returned path replaces ONLY the
# first compilation input (Launcher.cs). The upstream project stays untouched.
function Write-AmadeusLauncherSource {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory=$true)][string]$Source,
        [Parameter(Mandatory=$true)][string]$StagingDirectory
    )
    $ErrorActionPreference = 'Stop'
    foreach ($target in @($Source,$StagingDirectory)) {
        $part = [IO.Path]::GetFullPath($target)
        while ($part) {
            if ([IO.File]::GetAttributes($part) -band [IO.FileAttributes]::ReparsePoint) {
                throw 'Redirected launcher build path.'
            }
            $part = [IO.Path]::GetDirectoryName($part)
        }
    }
    $body = [IO.File]::ReadAllText($Source).Replace([string][char]13,'')
    $rules = @(
        @('" ui=desktop-glass orbit=v2") return null;', '" ui=companion") return null;'),
        @('using (var art = File.OpenRead(At(Scene))) {',
          ('using (var art = File.OpenRead(At(Scene)))' + [char]10 + '                using (var baked = LockBaked(art)) {')),
        @('string bundle = "served avatar/kurisu2d/bundle.js bytes=" + art.Length + " sha256=" + Digest(At(Scene));',
          'string bundle = ExpectedBundle(baked ?? art);')
    )
    foreach ($pair in $rules) {
        if ([Regex]::Matches($body,[Regex]::Escape($pair[0])).Count -ne 1) {
            throw 'The upstream launcher changed. Recheck the release handshake before compiling.'
        }
        $body = $body.Replace($pair[0],$pair[1])
    }
    $output = [IO.Path]::Combine($StagingDirectory,'Launcher.g.cs')
    $stream = [IO.File]::Open($output,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try {
        $bytes = [Text.UTF8Encoding]::new($false).GetBytes($body)
        $stream.Write($bytes,0,$bytes.Length)
    } finally { $stream.Dispose() }
    return $output
}
