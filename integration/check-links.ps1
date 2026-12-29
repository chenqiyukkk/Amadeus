# The only link made here is a local junction between two newly created empty test folders.
# The classifier must refuse to follow it. No user-provided path, target or command.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
if ($root -notmatch '^D:\\[^\\]') { throw 'D-drive project required.' }
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $root 'desktop\bin\Amadeus.Desktop.exe'))
$preview = $assembly.GetType('Amadeus.Organization').GetMethod('Preview', [Reflection.BindingFlags]'NonPublic,Static')
if (!$preview) { throw 'Missing organization preview.' }
$directory = Join-Path $root ('Amadeus-demo-' + [guid]::NewGuid().ToString('N'))
$target = Join-Path $directory 'synthetic'
$link = Join-Path $directory 'junction'
$child = Join-Path $target 'empty'
$workspace = New-Item -ItemType Directory -Path $directory
$createdTarget = $createdChild = $createdLink = $false
try {
    $null = New-Item -ItemType Directory -Path $target
    $createdTarget = $true
    $null = New-Item -ItemType Directory -Path $child
    $createdChild = $true
    $null = New-Item -ItemType Junction -Path $link -Target $target
    $createdLink = $true
    if (!([IO.File]::GetAttributes($link) -band [IO.FileAttributes]::ReparsePoint)) { throw 'Expected a junction.' }
    # Check that the same physical directory can actually be previewed through its normal path.
    $null = $preview.Invoke($null, [object[]]@($child.ToString()))
    foreach ($path in @($link, (Join-Path $link 'empty'))) {
        $refused = $false
        try { $null = $preview.Invoke($null, [object[]]@($path.ToString())) }
        catch {
            if ($_.Exception.GetBaseException() -isnot [InvalidOperationException]) { throw }
            $refused = $true
        }
        if (!$refused) { throw 'Preview followed a reparse point.' }
    }
    Write-Output 'PASS real junction rejected as leaf and intermediate component, ordinary synthetic directory accepted'
} finally {
    # Delete only the specific test junction and known empty test directories, never recurse.
    if ($createdLink -and ([IO.File]::GetAttributes($link) -band [IO.FileAttributes]::ReparsePoint)) {
        [IO.Directory]::Delete($link, $false)
    }
    if ($createdChild) { [IO.Directory]::Delete($child, $false) }
    if ($createdTarget) { [IO.Directory]::Delete($target, $false) }
    [IO.Directory]::Delete($workspace.FullName, $false)
}
