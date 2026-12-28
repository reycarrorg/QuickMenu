$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'The .NET Framework 4.x compiler was not found.' }
$references = @('System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp') | ForEach-Object { "/reference:$framework\$_.dll" }
$references += @('WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes') | ForEach-Object { "/reference:$framework\WPF\$_.dll" }
$sources = @(Get-ChildItem -LiteralPath $root -Filter '*.cs' -File | Select-Object -ExpandProperty FullName)
$harness = Join-Path $PSScriptRoot 'PreferencesAtomicTests.cs'
$output = Join-Path ([IO.Path]::GetTempPath()) ('QuickMenuPrefTests-' + [Guid]::NewGuid().ToString('N') + '.exe')
try {
    & $compiler /nologo /platform:x64 /target:exe /codepage:65001 /main:PreferencesAtomicTests "/out:$output" @references @sources $harness
    if ($LASTEXITCODE -ne 0) { throw 'Preference test compilation failed.' }
    & $output
    if ($LASTEXITCODE -ne 0) { throw 'Preference regression tests failed.' }
} finally {
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}
