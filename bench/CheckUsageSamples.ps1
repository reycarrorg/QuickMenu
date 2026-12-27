param([Parameter(Mandatory)][string]$Root,[string]$Frames='')
$ErrorActionPreference='Stop'
$src=(Resolve-Path -LiteralPath (Join-Path $Root 'source')).Path
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$options=@('/nologo','/platform:x64','/target:exe','/optimize+','/codepage:65001',"/win32manifest:$src\app.manifest",'/main:UsageSamples')
foreach($ref in 'System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp'){$options+="/reference:$fx\$ref.dll"}
foreach($ref in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes'){$options+="/reference:$fx\WPF\$ref.dll"}
$files=@(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File|Where-Object Name -ne 'Shares.cs'|Select-Object -ExpandProperty FullName)
$folder=Join-Path $PSScriptRoot ('samples-'+[Guid]::NewGuid().ToString('N'))
if($Frames){
    if(Test-Path -LiteralPath $Frames){throw 'Use a fresh frame directory.'}
    $Frames=(New-Item -ItemType Directory -Path $Frames).FullName
}
New-Item -ItemType Directory -Path $folder | Out-Null
try {
    $code=[IO.File]::ReadAllText("$src\Shares.cs")
    $guard='MotionEnabled && IsVisible && PresentationSource.FromVisual(this)!=null'
    $play='BeginAnimation(ProgressProperty,slide,HandoffBehavior.SnapshotAndReplace);'
    if(!$code.Contains($guard) -or !$code.Contains($play)){throw 'Review usage animation test hooks.'}
    # First compile unmodified production sources. A second, temporary test build
    # drives the actual easing, draw and reversal via a controllable animation clock.
    # No Windows animation setting is touched and no menu is made visible.
    $instrumented=$code.Replace($guard,'sampleMotion').Replace($play,'SampleClock(this,ProgressProperty,slide);')
    [IO.File]::WriteAllText("$folder\Shares.cs",$instrumented)
    & "$fx\csc.exe" @options "/out:$folder\Plain.exe" @files "$src\Shares.cs" "$Root\bench\RenderBench.cs" "$PSScriptRoot\UsageSamples.cs"
    if($LASTEXITCODE){throw 'Unmodified sample probe failed to compile'}
    & "$folder\Plain.exe" $folder
    if($LASTEXITCODE){throw 'Sample regression'}
    & "$fx\csc.exe" @options '/define:CONTROLLED' "/out:$folder\Controlled.exe" @files "$folder\Shares.cs" "$Root\bench\RenderBench.cs" "$PSScriptRoot\UsageSamples.cs"
    if($LASTEXITCODE){throw 'Clock probe failed to compile'}
    & "$folder\Controlled.exe" $folder $Frames
    if($LASTEXITCODE){throw 'Transition regression'}
} finally {
    foreach($name in 'Shares.cs','Plain.exe','Controlled.exe'){
        $p=Join-Path $folder $name
        if(Test-Path -LiteralPath $p){Remove-Item -LiteralPath $p}
    }
    Remove-Item -LiteralPath $folder
}
