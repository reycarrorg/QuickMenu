#requires -Version 5.1
# Offline checks only. Compile the test sources together, but never invoke the
# application, the tray host or a live device test as the entry point.
$ErrorActionPreference = 'Stop'
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT -or
    -not [Environment]::Is64BitOperatingSystem) {
    throw 'These checks require 64-bit Windows and .NET Framework 4.8.'
}

$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$assemblies = @('System.Windows.Forms','System.Xaml','System.Drawing','System.Core',
    'System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp',
    'WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework','WPF\UIAutomationTypes')
$references = foreach ($assembly in $assemblies) {
    $path = Join-Path $framework "$assembly.dll"
    if (-not [IO.File]::Exists($path)) { throw "Missing framework assembly $path" }
    "/reference:$path"
}
if (-not [IO.File]::Exists($compiler)) { throw "Missing framework compiler $compiler" }

$source = Split-Path -Parent $PSScriptRoot
$files = @(Get-ChildItem -LiteralPath $source -File -Filter '*.cs' |
    Sort-Object FullName | Select-Object -ExpandProperty FullName)
# Keep hardware and tray suites out of this executable.
foreach ($name in 'Isolated','CatalogStaleTests','LayoutMigrationTests','PinReadingTests','InlineMixerTests','FrameMonitorTests','ShotTests','PreferencesAtomicTests','PreferencesPlacementTests') {
    $files += Join-Path $PSScriptRoot "$name.cs"
}

function Invoke-RegressionStage([string]$Name, [string]$Program, [string[]]$Arguments) {
    Write-Host "QuickMenu regression - $Name"
    $stage = Join-Path $work $Name
    [void][IO.Directory]::CreateDirectory($stage)
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $Program
    $info.UseShellExecute = $false
    # All arguments are fixed switches, suite names or full Windows file paths.
    $info.Arguments = '"' + ($Arguments -join '" "') + '"'
    $info.WorkingDirectory = $stage
    foreach ($key in 'TEMP','TMP','APPDATA','LOCALAPPDATA','USERPROFILE') {
        $info.EnvironmentVariables[$key] = $stage
    }
    $child = [Diagnostics.Process]::Start($info)
    try {
        if (-not $child.WaitForExit(90000)) {
            $child.Kill()
            [void]$child.WaitForExit(5000)
            throw "QuickMenu $Name timed out after 90 seconds."
        }
        if ($child.ExitCode -ne 0) {
            throw "QuickMenu $Name failed with exit code $($child.ExitCode)."
        }
    } finally {
        $child.Dispose()
    }
}

# The suite fixtures and atomic staging files add their own names under this path.
$work = Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName())
$output = Join-Path $work 'QuickMenuRegression.exe'
$options = @('/nologo','/platform:x64','/target:exe','/codepage:65001','/utf8output',
    '/main:QuickMenuRegression',"/out:$output") + $references + $files
[void](New-Item -ItemType Directory -Path $work)
try {
    Invoke-RegressionStage 'compile' $compiler $options
    if (-not [IO.File]::Exists($output)) { throw 'The compiler produced no test executable.' }
    foreach ($suite in 'logic','shots','catalog','preferences','placement') {
        Invoke-RegressionStage $suite $output $suite
    }
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force
}
Write-Host 'Passed QuickMenu logic, screenshot, catalog, preference and placement checks.'
