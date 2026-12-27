param([Parameter(Mandatory)][string]$Root,[string]$Metrics='')
$ErrorActionPreference='Stop'
if (!$Metrics) { $Metrics=Join-Path $Root 'source\Metrics.cs' }
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$src=Get-Content -LiteralPath $Metrics -Raw -Encoding UTF8
# Compile a temporary copy with synthetic bindings. Retain the production
# FromWindows control flow, bounds checks, decoding, Add and Assign in full.
$src=$src.Replace('sealed class GpuSample:', 'sealed partial class GpuSample:')
$src=$src -replace '(?m)^\s*\[DllImport\("pdh\.dll".*?extern uint Pdh.*?;',''
$src=$src.Replace('Marshal.AllocHGlobal((int)size)','Borrow((int)size)').Replace('Marshal.FreeHGlobal(buf)','Release(buf)')
if ($src -match 'pdh\.dll' -or $src -notmatch 'Borrow\(\(int\)size\)' -or $src -notmatch 'Release\(buf\)'){throw 'Check the synthetic bindings'}
$out=Join-Path $PSScriptRoot 'out'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$stub=Join-Path $out ('gpu-buffer-'+[Guid]::NewGuid().ToString('N'))
try {
    Set-Content -LiteralPath "$stub.cs" -Value $src -Encoding UTF8
    & "$fx\csc.exe" /nologo /platform:x64 /target:exe /optimize+ /codepage:65001 /main:QuickMenu.GpuSample "/out:$stub.exe" "$stub.cs" "$PSScriptRoot\GpuBuffer.cs"
    if ($LASTEXITCODE){throw 'GpuBuffer failed to compile'}
    & "$stub.exe"
    if ($LASTEXITCODE){throw 'GpuBuffer measurement failed'}
} finally {
    foreach ($file in "$stub.cs","$stub.exe"){if (Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file}}
}
