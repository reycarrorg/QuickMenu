# First Sound page vs explicit Mixer page. Does not launch WPF, write settings, change audio, or play sound.
param([Parameter(Mandatory)][string]$Root,[switch]$Synthetic,[switch]$Deferred,[ValidateRange(8,60)][int]$Iterations=16)
$ErrorActionPreference='Stop'
$work=Join-Path $PSScriptRoot ('sound-'+[Guid]::NewGuid().ToString('N'))
$src=(Resolve-Path (Join-Path $Root 'source')).Path
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$source=[IO.File]::ReadAllText((Join-Path $src 'Faders.cs'))
$start=$source.IndexOf('void BindAudio(string id,bool sessions)')
$stop=$source.IndexOf('void TickAudio()')
if($start -lt 0 -or $stop -lt $start){throw 'Check binding extraction.'}
$body=$source.Substring($start,$stop-$start)
$code=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'SoundBind.cs')).Replace('/* BIND */',$body)
if($body.Contains('hasProbed')){$code=$code.Replace('/* PROBE */','bool hasProbed;')}
$files=@()
$flags=@('/nologo','/optimize+','/platform:x64','/target:exe','/codepage:65001','/main:QuickMenu.SoundBind')
if($Synthetic){$flags+='/define:SYNTHETIC'}else{
    $files+=@("$src\Audio.cs","$src\Mixer.cs")
    $metrics=[IO.File]::ReadAllText((Join-Path $src 'Metrics.cs'))
    $a=$metrics.IndexOf('internal static string AppName(string name)')
    $b=$metrics.IndexOf('internal static double Share(')
    if($a -lt 0 -or $b -lt $a){throw 'Unexpected metric formatter'}
    $code+='internal static class Metrics {'+$metrics.Substring($a,$b-$a)+'}'
}
New-Item -Path $work -ItemType Directory | Out-Null
$exe=Join-Path $work 'Probe.exe'
$cs=Join-Path $work 'Source.cs'
try {
    [IO.File]::WriteAllText($cs,$code)
    & "$fx\csc.exe" @flags "/out:$exe" @files $cs
    if($LASTEXITCODE){throw 'Sound bind probe failed to compile'}
    & $exe $Iterations ([int]$Deferred.IsPresent)
    if($LASTEXITCODE){throw 'Sound bind probe failed'}
}finally{
    foreach($path in $exe,$cs){if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
    [IO.Directory]::Delete($work,$false)
}
