# With PR #8 checked out, supply 97b23c5 or fe99470 as the baseline.
param([Parameter(Mandatory)][string]$Baseline,[Parameter(Mandatory)][string]$Candidate)
$ErrorActionPreference='Stop'
$work=Join-Path $PSScriptRoot ('churn-'+[Guid]::NewGuid().ToString('N'))
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
New-Item -Path $work -ItemType Directory | Out-Null
$extras=@()
try {
    $fixture=[IO.File]::ReadAllText((Join-Path (Resolve-Path $Candidate).Path 'bench\MixerScale.cs'))
    $start=$fixture.IndexOf('sealed class Fixture')
    $end=$fixture.IndexOf('// The test uses managed mocks')
    if($start -lt 0 -or $end -lt $start){throw 'Review fixture dependencies'}
    $mock=$fixture.Substring($start,$end-$start).Replace('control=Items[index];','Sim.State=Sim.Sequence[index];control=Items[index];').Replace('value=Value;', 'if(Sim.State==5)throw new COMException();value=Value;')
    if(!$mock.Contains('Sim.State=Sim.Sequence') -or !$mock.Contains('throw new COMException();')){throw 'Review injected failure paths'}
    $helper=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MixerChurn.cs'))
    foreach($variant in 'Prior','Proposed'){
        $src=if($variant -eq 'Prior'){$Baseline}else{$Candidate}
        $src=(Resolve-Path -LiteralPath (Join-Path $src 'source')).Path
        foreach($file in 'Audio','Mixer'){
            $content=[IO.File]::ReadAllText((Join-Path $src "$file.cs"))
            if(!$content.Contains('namespace QuickMenu {')){throw 'Unexpected audio source'}
            $content=$content.Replace('namespace QuickMenu {', "namespace $variant {").Replace('Process.GetProcessById(', 'Sim.GetProcessById(')
            if($file -eq 'Mixer' -and (!$content.Contains('Sim.GetProcessById(') -or $content.Contains('Process.GetProcessById('))){throw 'Real process access must stay disabled'}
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
    $body=$helper.Substring($helper.IndexOf('// MIXERTEST'))
    $target=Join-Path $work 'Harness.cs'
    $extras+=$target
    [IO.File]::WriteAllText($target,$helper.Substring(0,$helper.IndexOf('// MIXERTEST'))+$body.Replace('VARIANT','Prior').Replace('/* TEST FIXTURE */',$mock)+$body.Replace('VARIANT','Proposed').Replace('/* TEST FIXTURE */',$mock))
    $exe=Join-Path $work 'Probe.exe'
    & "$fx\csc.exe" /nologo /platform:x64 /optimize+ /codepage:65001 /target:exe /main:MixerChurn "/out:$exe" @extras
    if($LASTEXITCODE){throw 'Mixer churn probe failed to build'}
    & $exe
    if($LASTEXITCODE){throw "Mixer churn gate failed with code $LASTEXITCODE"}
}finally{
    foreach($path in $extras){if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
    if($exe -and (Test-Path -LiteralPath $exe)){Remove-Item -LiteralPath $exe}
    [IO.Directory]::Delete($work,$false)
}
