param([Parameter(Mandatory)][string]$Root,[switch]$Baseline,[int]$Count=32)
$ErrorActionPreference='Stop'
$rootPath=(Resolve-Path -LiteralPath $Root).Path
$src=Join-Path $rootPath 'source'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$options=@('/nologo','/platform:x64','/target:exe','/optimize+','/codepage:65001',"/win32manifest:$src\app.manifest",'/main:UsageLatency')
foreach ($ref in 'System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp'){$options+="/reference:$fx\$ref.dll"}
foreach ($ref in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes'){$options+="/reference:$fx\WPF\$ref.dll"}
if ($Baseline) {$options+='/define:BASELINE'}
$files=@(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File|Where-Object Name -ne 'LayoutStore.cs'|Select-Object -ExpandProperty FullName)
$stem=Join-Path ([IO.Path]::GetTempPath()) ('qm-usage-'+[Guid]::NewGuid().ToString('N'))
try {
    # Inject a controlled stall in the actual save path. File and conflict logic remain intact.
    $layout=[IO.File]::ReadAllText("$src\LayoutStore.cs")
    $marker='internal static bool SaveTotal(bool preview,bool total){'
    if(-not $layout.Contains($marker)){throw 'Unexpected usage save code'}
    [IO.File]::WriteAllText("$stem.cs",$layout.Replace($marker,$marker+'UsageLatency.Write();'))
    & "$fx\csc.exe" @options "/out:$stem.exe" @files "$stem.cs" "$rootPath\bench\RenderBench.cs" "$PSScriptRoot\UsageLatency.cs"
    if ($LASTEXITCODE){throw 'UsageLatency failed to compile'}
    & "$stem.exe" $Count
    if ($LASTEXITCODE){throw 'UsageLatency failed'}
} finally {
    foreach ($file in "$stem.cs","$stem.exe"){if (Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file}}
}
