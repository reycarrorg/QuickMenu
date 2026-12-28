[CmdletBinding()]
param([switch]$Test, [switch]$WithFrameRate)
$ErrorActionPreference = 'Stop'

Push-Location -LiteralPath $PSScriptRoot
try {
    & (Join-Path $PSScriptRoot 'source\Build.ps1') -Test:$Test -WithFrameRate:$WithFrameRate
    Write-Output (Join-Path $PSScriptRoot 'source\QuickMenu.exe')
    if ($WithFrameRate) { Write-Output (Join-Path $PSScriptRoot 'source\QuickMenu-FPS.exe') }
} finally {
    Pop-Location
}
