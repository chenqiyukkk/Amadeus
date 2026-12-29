# Optional, explicitly requested read-only smoke test. No shortcut names, paths or positions in output.
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Requires Windows PowerShell -STA.' }
$exe = Join-Path (Split-Path -Parent $PSScriptRoot) 'desktop\bin\Amadeus.Desktop.exe'
$assembly = [Reflection.Assembly]::LoadFrom($exe)
$reader = $assembly.GetType('Amadeus.ShellItems').GetMethod('Enumerate', [Reflection.BindingFlags]'Static,NonPublic')
$parameters = [object[]]@('', '')
$items = $reader.Invoke($null, $parameters)
$names = 0
$positions = 0
$icons = 0
try {
    foreach ($item in $items) {
        $fields = [Reflection.BindingFlags]'Instance,NonPublic'
        $kind = $item.GetType()
        if ($kind.GetField('Name', $fields).GetValue($item)) { $names++ }
        if ($kind.GetField('Icon', $fields).GetValue($item)) { $icons++ }
        if ($null -ne $kind.GetField('Position', $fields).GetValue($item)) { $positions++ }
    }
    if ($items.Count -eq 0) {
        if ($parameters[1]) { Write-Output 'Desktop unavailable or filtered. No results.' }
        else { Write-Output 'No eligible links. No position test.' }
    } else {
        Write-Output ("Read-only Shell metadata: names={0} genericIcons={1} positions={2} eligible={3}" -f $names,$icons,$positions,$items.Count)
    }
} finally {
    foreach ($item in $items) { $item.Dispose() }
}
