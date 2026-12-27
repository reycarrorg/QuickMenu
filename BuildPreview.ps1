param([switch]$Test)
$ErrorActionPreference = 'Stop'

$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The x64 .NET Framework compiler is missing.'
}
$preview = Join-Path $PSScriptRoot 'preview'
$manifest = Join-Path $PSScriptRoot 'source\app.manifest'
$icon = Join-Path $preview 'QuickMenu.ico'
$hostSource = Join-Path $preview 'LiveWindow.cs'
$compilerSource = Join-Path $preview 'Compiler.cs'
$backdropSource = Join-Path $PSScriptRoot 'source\NativeBackdrop.cs'
$binary = Join-Path $PSScriptRoot 'QuickMenu-Tabs.exe'
$options = @('/nologo','/platform:x64','/optimize+','/codepage:65001','/utf8output',
    "/win32manifest:$manifest","/win32icon:$icon")
foreach ($name in 'System','System.Core','System.Drawing','System.Runtime.Serialization',
    'System.Windows.Forms','System.Xaml','System.Xml','Microsoft.CSharp') {
    $options += "/reference:$framework\$name.dll"
}
foreach ($name in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes','UIAutomationProvider') {
    $options += "/reference:$framework\WPF\$name.dll"
}

# Compile the preview host only. The live compiler reads the app sources in memory.
& $compiler @options /target:winexe /main:LiveWindow "/out:$binary" $hostSource $compilerSource $backdropSource
if ($LASTEXITCODE -ne 0) { throw 'Quick Menu preview build failed.' }
Write-Output "Built $binary"

if ($Test) {
    $testSources = @(Get-ChildItem -LiteralPath (Join-Path $preview 'tests') -File -Filter '*.cs' |
        Sort-Object Name | Select-Object -ExpandProperty FullName)
    if (-not $testSources.Count) { throw 'No preview tests found.' }
    $scratch = Join-Path ([IO.Path]::GetTempPath()) ('QuickMenu-preview-' + [Guid]::NewGuid().ToString('N'))
    $entry = Join-Path $scratch 'PreviewChecks.cs'
    $testBinary = Join-Path $scratch 'PreviewChecks.exe'
    New-Item -ItemType Directory -Path $scratch | Out-Null
    try {
        @'
using System;
using System.Windows;

internal static class PreviewChecks {
    [STAThread]
    public static int Main(string[] args) {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        try {
            string root = args[0];
            InteractionChecks.Run(root);
            SavedChecks.Run(root);
            VisualChecks.Run(root);
            return 0;
        } catch (Exception ex) {
            Console.Error.WriteLine(ex);
            return 1;
        } finally {
            app.Shutdown();
        }
    }
}
'@ | Set-Content -LiteralPath $entry -Encoding UTF8
        & $compiler @options /target:exe /main:PreviewChecks "/out:$testBinary" $compilerSource $entry @testSources
        if ($LASTEXITCODE -ne 0) { throw 'Preview test compilation failed.' }
        & $testBinary $PSScriptRoot
        if ($LASTEXITCODE -ne 0) { throw 'Preview checks failed.' }
        Write-Output 'All preview checks passed.'
    } finally {
        foreach ($file in $entry,$testBinary) {
            if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file }
        }
        if (-not (Get-ChildItem -LiteralPath $scratch -Force)) { Remove-Item -LiteralPath $scratch }
    }
}
