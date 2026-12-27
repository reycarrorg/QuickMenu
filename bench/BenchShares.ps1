param([Parameter(Mandatory)][string]$Root,[string]$Shares='')
$ErrorActionPreference='Stop'
$src=(Resolve-Path (Join-Path $Root 'source')).Path
if (!$Shares) { $Shares=Join-Path $src 'Shares.cs' }
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$options=@('/nologo','/platform:x64','/target:exe','/optimize+','/codepage:65001',"/win32manifest:$src\app.manifest")
foreach ($ref in 'System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp'){$options+="/reference:$fx\$ref.dll"}
foreach ($ref in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes'){$options+="/reference:$fx\WPF\$ref.dll"}
$files=@(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File|Where-Object Name -ne 'Shares.cs'|Select-Object -ExpandProperty FullName)
$out=Join-Path $PSScriptRoot 'out'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$bin=Join-Path $out ('share-test-'+[Guid]::NewGuid().ToString('N')+'.exe')
try {
    & "$fx\csc.exe" @options /main:SharePaint "/out:$bin" @files $Shares "$Root\bench\RenderBench.cs" "$PSScriptRoot\SharePaint.cs"
    if ($LASTEXITCODE){throw 'SharePaint failed to compile'}
    & $bin
    if ($LASTEXITCODE){throw 'SharePaint measurement failed'}
} finally {
    if (Test-Path -LiteralPath $bin){Remove-Item -LiteralPath $bin}
}
