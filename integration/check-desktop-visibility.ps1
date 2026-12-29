# Windows PowerShell x64. Loads the built assembly without launching the host.
# No desktop activation, input, image capture, file output or per-item diagnostics.
param([switch]$FromSource)
$ErrorActionPreference = 'Stop'
$bits = 0
try {
    if ($PSVersionTable.PSEdition -eq 'Desktop' -and [Environment]::Is64BitProcess) {
        $path = Join-Path $PSScriptRoot '..\desktop\bin\Amadeus.Desktop.exe'
        if ($FromSource) {
            $files = @((Join-Path $PSScriptRoot '..\desktop\DesktopVisibility.cs'),
                       (Join-Path $PSScriptRoot '..\desktop\PanelIdentity.cs'))
            $types = Add-Type -Path $files -ReferencedAssemblies @('System.dll','System.Core.dll','System.Drawing.dll',
                'System.Windows.Forms.dll','Accessibility.dll') -PassThru -WarningAction SilentlyContinue
            $assembly = @($types)[0].Assembly
        } else {
            $assembly = [Reflection.Assembly]::LoadFrom([IO.Path]::GetFullPath($path))
        }
        $check = $assembly.GetType('Amadeus.DesktopVisibility').GetMethod(
            'CheckForTest', [Reflection.BindingFlags]'Static,NonPublic')
        $bits = [int]$check.Invoke($null, $null)
        if ($FromSource -and ($bits -band 10) -ne 10) {
            $stage = $check.DeclaringType.GetField('CheckStage', [Reflection.BindingFlags]'Static,NonPublic').GetValue($null)
            Write-Output "FAIL stage-$stage"
        }
    }
}
catch { Write-Output ("Probe failed " + $_.Exception.GetType().Name); $bits = 0 }
foreach ($item in @('covered-internal-panel', 'stable-msaa-bounds', 'no-transparent-blocker-candidate', 'msaa-icon-hit')) {
    $state = if (($bits -band 1) -eq 1) { 'PASS' } else { 'FAIL' }
    Write-Output "$state $item"
    $bits = $bits -shr 1
}
