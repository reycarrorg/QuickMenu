param([Parameter(Mandatory)][string]$Root,[string]$Variant,[int]$Count=24,[switch]$Reverse,[switch]$Picker)
$ErrorActionPreference='Stop'
$rootPath=(Resolve-Path $Root).Path
$src=Join-Path $rootPath 'source'
$variantSrc=if($Variant){Join-Path (Resolve-Path $Variant).Path 'source'}else{$src}
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$temp=Join-Path $PSScriptRoot ('return-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp|Out-Null
try {
    $palette=[IO.File]::ReadAllText((Join-Path $variantSrc 'Palette.cs'))
    $capture=[IO.File]::ReadAllText((Join-Path $variantSrc 'Capture.cs'))
    $open=[regex]::Match($palette,'if\(prefs && compact==Compact\.Full\) Settings\(\); else Home\(([^)]*)\);').Value
    $shot=[regex]::Match($capture,'if\(!closing && \(restore \|\| note!=""\)\)\{\s*(Open\([^\r\n]+)').Groups[1].Value
    $base='if(prefs && compact==Compact.Full) Settings(); else Home();'
    if($Variant){
        if($open -ne $base.Replace('Home();','Home(notice);') -or $shot -ne 'Open(notice:note);'){throw 'Review changed routing.'}
    } else {
        if($open -ne $base -or $shot -ne 'Open();if(note!="")Home(note);'){throw 'Review baseline routing.'}
        $open=$base.Replace('Home();','Home(notice);')
        $shot='Open(notice:note);'
    }
    # Never call Open, TakeShot or Show. Replay only page selection and notice routing.
    $routes='namespace QuickMenu {internal partial class Palette {
       void ReturnPage(bool prefs=false,string notice=""){'+$open+'ShotLayout();RestartTimeout();}
       void ReplayNotice(string note){'+$shot.Replace('Open(','ReturnPage(')+'}
    }}'
    [IO.File]::WriteAllText("$temp\Routes.cs",$routes)
    # The timer normally samples the desktop cursor. Supply a stationary fixture.
    [IO.File]::WriteAllText("$temp\Palette.cs",$palette.Replace('F.Cursor.Position','new System.Drawing.Point(0,0)'))
    $options=@('/nologo','/platform:x64','/target:exe','/optimize+','/codepage:65001',"/win32manifest:$src\app.manifest",'/main:ShotReturn')
    foreach($ref in 'System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp'){$options+="/reference:$fx\$ref.dll"}
    foreach($ref in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes'){$options+="/reference:$fx\WPF\$ref.dll"}
    $files=@(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File|Where-Object Name -notin 'Palette.cs','Capture.cs'|Select-Object -ExpandProperty FullName)
    & "$fx\csc.exe" @options "/out:$temp\Probe.exe" @files "$temp\Palette.cs" "$variantSrc\Capture.cs" "$temp\Routes.cs" "$rootPath\bench\RenderBench.cs" "$PSScriptRoot\ShotReturn.cs"
    if($LASTEXITCODE){throw 'Compile failed'}
    & "$temp\Probe.exe" $temp $Count ([int]$Reverse.IsPresent) ([int]$Picker.IsPresent)
    if($LASTEXITCODE){throw 'Shot return check failed'}
} finally {
    foreach($name in 'Routes.cs','Palette.cs','Probe.exe'){
        $path=Join-Path $temp $name
        if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}
    }
    Remove-Item -LiteralPath $temp
}
