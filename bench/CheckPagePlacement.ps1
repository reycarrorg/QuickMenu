param(
    [Parameter(Mandatory)][string]$Root,
    [switch]$Baseline
)
$ErrorActionPreference='Stop'
$src=(Resolve-Path (Join-Path $Root 'source')).Path
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$temp=Join-Path ([IO.Path]::GetTempPath()) ('QuickMenuPlacement-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp|Out-Null
try {
    $options=@('/nologo','/platform:x64','/target:exe','/optimize+','/codepage:65001',"/win32manifest:$src\app.manifest",'/main:PagePlacement')
    foreach ($ref in 'System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp'){$options+="/reference:$fx\$ref.dll"}
    foreach ($ref in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes'){$options+="/reference:$fx\WPF\$ref.dll"}
    $files=@(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File|Where-Object Name -ne 'Palette.cs'|Select-Object -ExpandProperty FullName)
    $palette=Join-Path $src 'Palette.cs'
    if($Baseline){
        # Expose the pre-change block as a callable method in an isolated copy.
        # Leave old cache invalidation and placement calculations unchanged.
        $code=[IO.File]::ReadAllText($palette)
        $pattern='(?m)^            var a=monitor\.WorkingArea;\r?\n            var scale=source\.CompositionTarget\.TransformToDevice;\r?\n(?=            Width=Math\.Min\(PreferredWidth,)'
        if([regex]::Matches($code,$pattern).Count -ne 1){throw 'Unexpected baseline placement code'}
        $replacement='            var scale=source.CompositionTarget.TransformToDevice;'+[Environment]::NewLine+
            '            var fit=MeasurePlacement(monitor.WorkingArea,scale);'+[Environment]::NewLine+
            '            Left=fit.X/scale.M11;Top=fit.Y/scale.M22;'+[Environment]::NewLine+
            '        }'+[Environment]::NewLine+'        Point MeasurePlacement(System.Drawing.Rectangle a,Matrix scale) {'+[Environment]::NewLine
        $code=[regex]::Replace($code,$pattern,$replacement)
        $end='var fit=PaletteBounds\.Clamp\(a,wanted,w,h\);\s+Left=fit.X/scale.M11;\s+Top=fit.Y/scale.M22;'
        if([regex]::Matches($code,$end).Count -ne 1){throw 'Unexpected placement result'}
        $palette=Join-Path $temp 'Palette.cs'
        [IO.File]::WriteAllText($palette,[regex]::Replace($code,$end,'return PaletteBounds.Clamp(a,wanted,w,h);'))
    }
    & "$fx\csc.exe" @options "/out:$temp\Placement.exe" @files $palette "$PSScriptRoot\PagePlacement.cs"
    if($LASTEXITCODE){throw 'Compilation failed'}
    & "$temp\Placement.exe" $temp ([int]$Baseline.IsPresent)
    if($LASTEXITCODE){throw 'Page placement checks failed'}
} finally {
    foreach($name in 'Palette.cs','Placement.exe'){
        $p=Join-Path $temp $name
        if(Test-Path -LiteralPath $p){Remove-Item -LiteralPath $p}
    }
    Remove-Item -LiteralPath $temp
}
