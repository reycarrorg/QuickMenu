param([Parameter(Mandatory)][string]$Root,[switch]$Optimized)
$ErrorActionPreference='Stop'
$src=(Resolve-Path (Join-Path $Root 'source')).Path
$target=if ($Optimized) {'candidate'} else {'baseline'}
$out=Join-Path $PSScriptRoot "out\$target"
New-Item -ItemType Directory -Force -Path $out | Out-Null
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$options=@('/nologo','/platform:x64','/target:exe','/optimize+','/codepage:65001',"/win32manifest:$src\app.manifest")
foreach ($ref in 'System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp'){$options+="/reference:$fx\$ref.dll"}
foreach ($ref in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes'){$options+="/reference:$fx\WPF\$ref.dll"}

$files=@(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File|Select-Object -ExpandProperty FullName)
$name="GroupBench"
& "$fx\csc.exe" @options "/main:$name" "/out:$out\$name.exe" @files "$PSScriptRoot\$name.cs"
if($LASTEXITCODE){throw "Compilation failed for $name"}
& "$out\$name.exe"
if($LASTEXITCODE){throw "Benchmark failed"}
