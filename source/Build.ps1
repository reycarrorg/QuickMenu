param([switch]$Test,[switch]$WithFrameRate)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
$compiler = Join-Path $framework csc.exe
if (-not (Test-Path $compiler)) { throw "The .NET Framework 4.x compiler was not found." }
Add-Type -AssemblyName System.Drawing
# Render each frame at its intended size. Keep gaps and slider dots visible in
# the small tray glyph as well as Explorer's large, high-DPI icon.
function New-QuickMenuIconFrame([int]$Size) {
    $bitmap=[Drawing.Bitmap]::new($Size,$Size,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics=[Drawing.Graphics]::FromImage($bitmap)
    $memory=[IO.MemoryStream]::new()
    try {
        $graphics.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::Half
        $margin=[Math]::Max(1,[int]($Size/16))
        $gap=2*[Math]::Max(1,[int]($Size/32))
        $side=[int](($Size-2*$margin-$gap)/2)
        $corner=[single]($side*.46)
        $stops=@(
            @('#4EBFFF','#0869DE'),@('#7CE8FF','#1295EF'),
            @('#6BE1FF','#128EE7'),@('#228FF5','#2744CF')
        )
        for ($i=0;$i -lt 4;$i++) {
            $x=$margin+($i%2)*($side+$gap)
            $y=$margin+($i -shr 1)*($side+$gap)
            $panel=[Drawing.Drawing2D.GraphicsPath]::new()
            $rect=[Drawing.Rectangle]::new($x,$y,$side,$side)
            $top=[Drawing.ColorTranslator]::FromHtml($stops[$i][0])
            $bottom=[Drawing.ColorTranslator]::FromHtml($stops[$i][1])
            $paint=[Drawing.Drawing2D.LinearGradientBrush]::new($rect,$top,$bottom,[single]65)
            try {
                $panel.AddArc($x,$y,$corner,$corner,180,90)
                $panel.AddArc(($x+$side-$corner),$y,$corner,$corner,270,90)
                $panel.AddArc(($x+$side-$corner),($y+$side-$corner),$corner,$corner,0,90)
                $panel.AddArc($x,($y+$side-$corner),$corner,$corner,90,90)
                $panel.CloseFigure()
                $graphics.FillPath($paint,$panel)
                if ($i -eq 0 -or $i -eq 3) {
                    $track=[Drawing.Pen]::new([Drawing.Color]::FromArgb(145,2,44,122),[single][Math]::Max(1,$side*.15))
                    try {
                        $track.StartCap=$track.EndCap=[Drawing.Drawing2D.LineCap]::Round
                        $cy=[single]($y+$side*.50)
                        $graphics.DrawLine($track,[single]($x+$side*.22),$cy,[single]($x+$side*.78),$cy)
                        $cx=if($i -eq 0){$x+$side*.36}else{$x+$side*.64}
                        $d=[single][Math]::Max(3,$side*.34)
                        $graphics.FillEllipse([Drawing.Brushes]::White,[single]($cx-$d/2),[single]($cy-$d/2),$d,$d)
                    } finally {$track.Dispose()}
                }
            } finally {$paint.Dispose();$panel.Dispose()}
        }
        $bitmap.Save($memory,[Drawing.Imaging.ImageFormat]::Png)
        return ,$memory.ToArray()
    } finally {$graphics.Dispose();$bitmap.Dispose();$memory.Dispose()}
}

$sizes=@(16,20,24,32,40,48,64,96,128,256)
$frames=foreach($size in $sizes){New-QuickMenuIconFrame $size}
$writer=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'QuickMenu.ico')))
try {
    $writer.Write([byte[]](0,0,1,0,$sizes.Count,0))
    $offset=6+16*$sizes.Count
    for($i=0;$i -lt $sizes.Count;$i++) {
        $n=$sizes[$i] -band 255 # A zero dimension encodes 256 pixels.
        $writer.Write([byte[]]($n,$n,0,0,1,0,32,0))
        $writer.Write([int]$frames[$i].Length)
        $writer.Write([int]$offset)
        $offset+=$frames[$i].Length
    }
    foreach($frame in $frames){$writer.Write([byte[]]$frame)}
} finally {$writer.Dispose()}
$references = @('System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp') | ForEach-Object {"/reference:$framework\$_.dll"}
$references += @('WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes') | ForEach-Object {"/reference:$framework\WPF\$_.dll"}
& $compiler /nologo /platform:x64 /target:winexe /optimize+ /codepage:65001 /utf8output /win32manifest:app.manifest /win32icon:QuickMenu.ico /out:QuickMenu.exe @references NativeBackdrop.cs Audio.cs Mixer.cs Metrics.cs FrameMonitor.cs Interaction.cs Capture.cs Catalog.cs Shares.cs Toolbox.cs Apps.cs Power.cs ConsoleView.cs Faders.cs Appearance.cs Displays.cs Layout.cs Desktop.cs Master.cs Controls.cs Style.cs Palette.cs ActionPanels.cs MoreActions.cs ActionOrder.cs ActionManager.cs ActionStore.cs AppPriority.cs PinApp.cs Microphone.cs PickerBridge.cs HomeGroups.cs ActionDrag.cs SectionMoves.cs LayoutStore.cs ViewLayouts.cs PanelMotion.cs Pickers.cs TrayStyle.cs DesktopAppearance.cs Legacy.cs MacSkin.cs Program.cs
if ($LASTEXITCODE -ne 0) { throw "Build failed." }
$actual=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $PSScriptRoot 'QuickMenu.exe')).Version.ToString()
$manifest=[xml](Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'app.manifest'))
if ($actual -ne $manifest.assembly.assemblyIdentity.version) { throw 'Manifest and assembly versions differ.' }
if ($WithFrameRate) { & (Join-Path $PSScriptRoot "BuildFrameRate.ps1") }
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
