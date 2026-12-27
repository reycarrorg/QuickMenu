param([Parameter(Mandatory)][string]$Root,[switch]$Reuse)
$ErrorActionPreference='Stop'
$src=(Resolve-Path (Join-Path $Root 'source')).Path
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$options=@('/nologo','/platform:x64','/target:exe','/optimize+','/codepage:65001',"/win32manifest:$src\app.manifest")
foreach ($ref in 'System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp'){$options+="/reference:$fx\$ref.dll"}
foreach ($ref in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes'){$options+="/reference:$fx\WPF\$ref.dll"}
$out=Join-Path $PSScriptRoot 'out'
New-Item -ItemType Directory -Path $out -Force|Out-Null
$variant=if($Reuse){'reuse'}else{'original'}
if ($Reuse) {$options+='/define:PARTIAL'}
$files=@(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File|Select-Object -ExpandProperty FullName)
& "$fx\csc.exe" @options /main:PickerScale "/out:$out\picker-$variant.exe" @files "$PSScriptRoot\PickerScale.cs"
if($LASTEXITCODE){throw 'Capture benchmark compilation failed.'}
