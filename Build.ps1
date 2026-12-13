param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
$compiler = Join-Path $framework csc.exe
if (-not (Test-Path $compiler)) { throw "The .NET Framework 4.x compiler was not found." }
Add-Type -AssemblyName System.Drawing
$bitmap = New-Object System.Drawing.Bitmap 64,64
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(128,242,198)),6
$pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
$fill = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(18,30,35))
foreach ($x in 6,36) {
    foreach ($y in 6,36) {
        $graphics.FillRectangle($fill,$x,$y,21,21)
        $graphics.DrawRectangle($pen,$x,$y,21,21)
    }
}
$memory = New-Object System.IO.MemoryStream
$bitmap.Save($memory,[System.Drawing.Imaging.ImageFormat]::Png)
$png=$memory.ToArray()
$writer=[System.IO.BinaryWriter]::new([System.IO.File]::Create((Join-Path $PSScriptRoot 'QuickMenu.ico')))
try {
    $writer.Write([byte[]](0,0,1,0,1,0,64,64,0,0,1,0,32,0))
    $writer.Write([int]$png.Length)
    $writer.Write([int]22)
    $writer.Write([byte[]]$png)
} finally {
    $writer.Dispose()
    $memory.Dispose()
    $pen.Dispose()
    $fill.Dispose()
    $graphics.Dispose()
    $bitmap.Dispose()
}
$references = @('System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp') | ForEach-Object {"/reference:$framework\$_.dll"}
$references += @('WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes') | ForEach-Object {"/reference:$framework\WPF\$_.dll"}
& $compiler /nologo /platform:x64 /target:winexe /optimize+ /codepage:65001 /win32icon:QuickMenu.ico /out:QuickMenu.exe @references Audio.cs Mixer.cs Metrics.cs Interaction.cs Capture.cs Catalog.cs Shares.cs Toolbox.cs Apps.cs Power.cs ConsoleView.cs Faders.cs Appearance.cs Displays.cs Layout.cs Desktop.cs Master.cs Controls.cs Style.cs Palette.cs Program.cs
if ($LASTEXITCODE -ne 0) { throw "Build failed." }
if ($Test) {
    $out=Join-Path $PSScriptRoot 'TestResults'
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    foreach ($report in 'passed.txt','failed.txt') {
        $reportFile=Join-Path $out $report
        if (Test-Path -LiteralPath $reportFile) {Remove-Item -LiteralPath $reportFile}
    }
    $testProcess=Start-Process -FilePath (Join-Path $PSScriptRoot 'QuickMenu.exe') -ArgumentList ('--test "' + $out + '"') -WindowStyle Hidden -Wait -PassThru
    if ($testProcess.ExitCode -ne 0) {
        if (Test-Path "$out\failed.txt") {Get-Content "$out\failed.txt"}
        throw "Tests failed."
    }
    Get-Content "$out\passed.txt"
}
