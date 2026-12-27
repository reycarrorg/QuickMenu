# Isolated second-instance check pinned to the approved 97b23c5 snapshot.
# Missing/changed inputs must fail before compilation or execution.
param(
    [Parameter(Mandatory)][string]$Baseline,
    [Parameter(Mandatory)][string]$CandidateProgram,
    [ValidateRange(18,100)][int]$Pairs=24
)
$ErrorActionPreference='Stop'
$utf8=[Text.UTF8Encoding]::new($false,$true)
$src=(Resolve-Path -LiteralPath (Join-Path $Baseline 'source')).Path
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
function Read-LaunchSource([string]$Path) {
    [IO.File]::ReadAllText((Resolve-Path -LiteralPath $Path).Path,$utf8).Replace("`r`n","`n").TrimEnd("`n")
}
function Assert-LaunchSource([string]$Source,[string]$Expected) {
    $hash=[Security.Cryptography.SHA256]::Create()
    try { $actual=[BitConverter]::ToString($hash.ComputeHash($utf8.GetBytes($Source))).Replace('-','') }
    finally { $hash.Dispose() }
    if($actual -ne $Expected){throw 'Unexpected source snapshot. No launch allowed.'}
}
function Set-LaunchFragment([string]$Source,[string]$Old,[string]$New) {
    if($Source.IndexOf($Old,[StringComparison]::Ordinal) -lt 0 -or
       $Source.IndexOf($Old,[StringComparison]::Ordinal) -ne $Source.LastIndexOf($Old,[StringComparison]::Ordinal)){
        throw 'Expected exactly one matching launch block'
    }
    return $Source.Replace($Old,$New)
}
$sourceFiles=@(Get-ChildItem -LiteralPath $src -File -Filter '*.cs'| Where-Object Name -ne 'Program.cs'|Sort-Object Name)
$shared=[ordered]@{}
$combined=[Text.StringBuilder]::new()
foreach($file in $sourceFiles){
    $shared[$file.Name]=Read-LaunchSource $file.FullName
    [void]$combined.Append($file.Name).Append([char]10).Append($shared[$file.Name]).Append([char]10)
}
Assert-LaunchSource $combined.ToString() '0a387442a65356baf91b21e001821e9fde765a19243b4951c53dd5d85a70125a'
$manifest=Read-LaunchSource (Join-Path $src 'app.manifest')
Assert-LaunchSource $manifest 'b06016341432db68a2d2958349cea2243f6b15f276e6070e280f3c1c0105a301'
$programs=@{before=(Read-LaunchSource (Join-Path $src 'Program.cs'));after=(Read-LaunchSource $CandidateProgram)}
Assert-LaunchSource $programs.before '6a245ccb1a3ba6c0bf0bc50e6d5da6a329010dfe6840fdf446f819f7b6b09b9d'
Assert-LaunchSource $programs.after  '5d011014c928baf80e9dd3ce760acf70a46ed4c177ea0cd509a3bf1e8e24cbdd'
$legacy='internal static string Signal {get{return @"Local\ReyQuickMenu.Show.1"+(Isolated?".Test."+Path.GetFileName(testFolder):"");}}'
$isolated='internal static string Signal {get{return @"Local\ScaleLaunchProbe."+Environment.GetEnvironmentVariable("ScaleLaunchToken");}}'
$entry='public static int Main(string[] args) {'
$childGuard=@'
            Guid probeId;
            if(!Guid.TryParseExact(Environment.GetEnvironmentVariable("ScaleLaunchToken"),"N",out probeId))return 92;
            if(args.Length!=0 && (args.Length!=1 || args[0]!="--tray"))return 93;
'@
$open='using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,AppData.Signal,out first)) {'
$denyOwner='if(first)return 91;'
foreach($arm in 'before','after'){
    $text=Set-LaunchFragment $programs[$arm] $legacy $isolated
    $text=Set-LaunchFragment $text $entry ($entry+[char]10+$childGuard)
    $text=Set-LaunchFragment $text $open ($open+[char]10+'                '+$denyOwner)
    if($text.Contains('ReyQuickMenu.Show') -or !$text.Contains($isolated) -or
        !$text.Contains($entry+[char]10+$childGuard) -or !$text.Contains($open+[char]10+'                '+$denyOwner)){
        throw 'Unsafe probe injection. No launch allowed.'
    }
    $programs[$arm]=$text
}
function Measure-ProductionProbe([string]$Arm,[string]$Mode,[int]$Index) {
    $token=[Guid]::NewGuid().ToString('N')
    $signal=$null
    if($Mode -ne 'unowned'){
        $created=$false
        $signal=[Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::AutoReset,"Local\ScaleLaunchProbe.$token",[ref]$created)
        if(!$created){$signal.Dispose();throw 'Event collision'}
    }
    $parameters=switch($Mode){
        'show'{''}
        'pending'{''}
        'tray'{'--tray'}
        'unowned'{''}
        'missing-token'{''}
        'blocked-args'{'--invalid'}
        default{throw 'Unexpected probe mode'}
    }
    $expected=switch($Mode){'unowned'{91};'missing-token'{92};'blocked-args'{93};default{0}}
    $psi=[Diagnostics.ProcessStartInfo]::new((Join-Path $work "probe-$Arm.exe"),$parameters)
    $psi.UseShellExecute=$false
    $psi.CreateNoWindow=$true
    $psi.WorkingDirectory=$work
    $psi.EnvironmentVariables['ScaleLaunchToken']=if($Mode -eq 'missing-token'){''}else{$token}
    $child=$null
    try {
        $clock=[Diagnostics.Stopwatch]::StartNew()
        $child=[Diagnostics.Process]::Start($psi)
        $signalMs=$null
        if($Mode -eq 'show'){
            if(!$signal.WaitOne(10000)){throw 'Probe did not signal'}
            $signalMs=$clock.Elapsed.TotalMilliseconds
        }
        if(!$child.WaitForExit(10000)){throw 'Probe did not exit'}
        $exitMs=$clock.Elapsed.TotalMilliseconds
        if($child.ExitCode -ne $expected){throw "Probe failed $Mode ($($child.ExitCode))"}
        if($Mode -eq 'pending' -and !$signal.WaitOne(0)){throw 'Early signal lost'}
        if($null -ne $signal -and $signal.WaitOne(0)){throw "Unexpected signal from $Mode"}
        if($Index -ge 0){[pscustomobject]@{arm=$Arm;mode=$Mode;round=$Index;signal_ms=$signalMs;exit_ms=$exitMs}}
    }finally{
        if($child){$child.Dispose()}
        if($null -ne $signal){$signal.Dispose()}
    }
}
$work=Join-Path $PSScriptRoot ('launch-probe-'+[Guid]::NewGuid().ToString('N'))
New-Item -Path $work -ItemType Directory -ErrorAction Stop|Out-Null
$generated=[Collections.Generic.List[string]]::new()
try{
    $inputs=@()
    foreach($file in $sourceFiles){
        $target=Join-Path $work $file.Name
        $generated.Add($target)
        [IO.File]::WriteAllText($target,$shared[$file.Name],$utf8)
        $inputs+=$target
    }
    $appManifest=Join-Path $work 'app.manifest'
    $generated.Add($appManifest)
    [IO.File]::WriteAllText($appManifest,$manifest,$utf8)
    $options=@('/nologo','/platform:x64','/target:winexe','/optimize+','/codepage:65001','/main:QuickMenu.Program',"/win32manifest:$appManifest")
    foreach($ref in 'System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp'){$options+="/reference:$fx\$ref.dll"}
    foreach($ref in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes'){$options+="/reference:$fx\WPF\$ref.dll"}
    foreach($arm in 'before','after'){
        $program=Join-Path $work "Program-$arm.cs"
        $exe=Join-Path $work "probe-$arm.exe"
        $generated.Add($program)
        $generated.Add($exe)
        [IO.File]::WriteAllText($program,$programs[$arm],$utf8)
        $messages=& "$fx\csc.exe" @options "/out:$exe" @inputs $program
        if($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $exe -PathType Leaf)){throw "Probe build failed $messages"}
        # CLR user strings are UTF-16 and may start at an odd byte offset.
        $bytes=[IO.File]::ReadAllBytes($exe)
        $binary=[Text.Encoding]::Unicode.GetString($bytes)+[Text.Encoding]::Unicode.GetString($bytes,1,$bytes.Length-1)
        if($binary.Contains('ReyQuickMenu.Show') -or !$binary.Contains('Local\ScaleLaunchProbe.')){
            throw 'Unexpected event literal in binary'
        }
    }
    foreach($arm in 'before','after'){
        foreach($mode in 'missing-token','blocked-args','unowned','pending','tray','show','show'){
            Measure-ProductionProbe $arm $mode -1
        }
    }
    foreach($mode in 'show','tray','pending'){
        for($i=0;$i -lt $Pairs;$i++){
            $order=if($i%2 -eq 0){@('before','after')}else{@('after','before')}
            foreach($arm in $order){Measure-ProductionProbe $arm $mode $i}
        }
    }
}finally{
    foreach($path in $generated){
        if((Test-Path -LiteralPath $path -PathType Leaf) -and ([IO.Path]::GetDirectoryName($path) -eq $work)){
            Remove-Item -LiteralPath $path -Force
        }
    }
    [IO.Directory]::Delete($work,$false)
}
