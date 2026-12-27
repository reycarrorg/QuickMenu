param([switch]$Test,[switch]$WithFrameRate)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try { & (Join-Path $PSScriptRoot 'source\Build.ps1') @PSBoundParameters }
finally { Pop-Location }
