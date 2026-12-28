$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'The .NET Framework 4.x compiler was not found.' }
$references = @('System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp') | ForEach-Object { "/reference:$framework\$_.dll" }
$references += @('WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes','UIAutomationProvider') | ForEach-Object { "/reference:$framework\WPF\$_.dll" }
$sources = @(Get-ChildItem -LiteralPath $root -Filter '*.cs' -File | Select-Object -ExpandProperty FullName)
$harness = Join-Path $PSScriptRoot 'AccessibilityTests.cs'
$output = Join-Path ([IO.Path]::GetTempPath()) ('QuickMenuAccessibilityTests-' + [Guid]::NewGuid().ToString('N') + '.exe')
try {
    & $compiler /nologo /platform:x64 /target:exe /codepage:65001 /main:AccessibilityTests "/out:$output" @references @sources $harness
    if ($LASTEXITCODE -ne 0) { throw 'Accessibility test compilation failed.' }
    & $output
    if ($LASTEXITCODE -ne 0) { throw 'Accessibility integration tests failed.' }
} finally {
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}


