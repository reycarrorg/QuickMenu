param([Parameter(Mandatory)][string]$Root,[switch]$Fallback)
$ErrorActionPreference='Stop'
$src=(Resolve-Path (Join-Path $Root 'source')).Path
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$options=@('/nologo','/platform:x64','/target:exe','/optimize+','/codepage:65001',"/win32manifest:$src\app.manifest")
foreach ($ref in 'System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp'){$options+="/reference:$fx\$ref.dll"}
foreach ($ref in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes'){$options+="/reference:$fx\WPF\$ref.dll"}
$files=@(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File|Where-Object Name -ne 'TileBench.cs'|Select-Object -ExpandProperty FullName)
$bin=Join-Path ([IO.Path]::GetTempPath()) ('quickmenu-tiles-'+[guid]::NewGuid().ToString('N')+'.exe')
try {
    if($Fallback){$options+="/define:FALLBACK"}
    & "$fx\csc.exe" @options /main:TileBench "/out:$bin" @files "$PSScriptRoot\TileBench.cs"
    if($LASTEXITCODE){throw 'TileBench failed to compile'}
    & $bin
    if($LASTEXITCODE){throw 'TileBench failed'}
} finally {
    if(Test-Path -LiteralPath $bin){Remove-Item -LiteralPath $bin}
}
