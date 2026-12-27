param(
    [Parameter(Mandatory)][string]$Baseline,
    [Parameter(Mandatory)][string]$Candidate,
    [ValidateRange(4,48)][int]$Passes=12,
    [switch]$RequireRepeat
)
$ErrorActionPreference='Stop'
$work=Join-Path $PSScriptRoot ('probe-'+[Guid]::NewGuid().ToString('N'))
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
New-Item -Path $work -ItemType Directory | Out-Null
$extras=@()
try {
    foreach($variant in 'Prior','Proposed'){
        $src=if($variant -eq 'Prior'){$Baseline}else{$Candidate}
        $src=(Resolve-Path -LiteralPath (Join-Path $src 'source')).Path
        foreach ($file in 'Audio','Mixer'){
            $content=[IO.File]::ReadAllText((Join-Path $src "$file.cs"))
            if(!$content.Contains('namespace QuickMenu {')){throw 'Unexpected audio source'}
            $content=$content.Replace('namespace QuickMenu {', "namespace $variant {")
            $target=Join-Path $work "$variant$file.cs"
            $extras+=$target
            [IO.File]::WriteAllText($target,$content)
        }
    }
    $metrics=[IO.File]::ReadAllText((Join-Path $src 'Metrics.cs'))
    $a=$metrics.IndexOf('internal static string AppName(string name)')
    $b=$metrics.IndexOf('internal static double Share(')
    if($a -lt 0 -or $b -lt $a){throw 'Unexpected metric formatter'}
    $format=Join-Path $work 'Metrics.cs'
    $extras+=$format
    [IO.File]::WriteAllText($format,'using System; internal static class Metrics {'+$metrics.Substring($a,$b-$a)+'}')
    $exe=Join-Path $work 'Probe.exe'
    & "$fx\csc.exe" /nologo /platform:x64 /optimize+ /codepage:65001 /target:exe /main:MixerParity "/out:$exe" @extras "$PSScriptRoot\MixerParity.cs"
    if($LASTEXITCODE){throw 'Mixer parity probe failed to build'}
    & $exe $Passes ([int]$RequireRepeat.IsPresent)
    if($LASTEXITCODE){throw "Mixer parity gate failed with code $LASTEXITCODE"}
}finally{
    foreach($path in $extras){if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
    if($exe -and (Test-Path -LiteralPath $exe)){Remove-Item -LiteralPath $exe}
    [IO.Directory]::Delete($work,$false)
}
