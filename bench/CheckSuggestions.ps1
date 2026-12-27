param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
$src=(Resolve-Path (Join-Path $Root 'source')).Path
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$temp=Join-Path $PSScriptRoot ('suggest-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp|Out-Null
try {
    # Retain Allowed, Display, AppName and Suggestions. Replace OS and file accesses with test fixtures.
    $catalog=[IO.File]::ReadAllText((Join-Path $src 'Catalog.cs'))
    $metrics=[IO.File]::ReadAllText((Join-Path $src 'Metrics.cs'))
    $cut=$catalog.IndexOf('static bool missing;')
    $start=$catalog.IndexOf('internal static string[] Snapshot()')
    $end=$catalog.IndexOf('internal partial class Palette')
    $a=$metrics.IndexOf('internal static string AppName(string name)')
    $b=$metrics.IndexOf('internal static double Share(')
    if($cut -lt 0 -or $start -lt $cut -or $end -lt $start -or $a -lt 0 -or $b -lt $a){throw 'Review extraction.'}
    $code=$catalog.Substring(0,$cut)+'internal static void Saved(string path){files.Clear();files.Add(path);}'+$catalog.Substring($start,$end-$start)+'internal static class Metrics{'+$metrics.Substring($a,$b-$a)+'}}'
    [IO.File]::WriteAllText("$temp\Catalog.cs",$code)
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /codepage:65001 /target:exe "/out:$temp\Replay.exe" /r:System.Windows.Forms.dll "/r:$fx\WPF\PresentationFramework.dll" "$temp\Catalog.cs" "$PSScriptRoot\SuggestionReplay.cs"
    if($LASTEXITCODE){throw 'Compilation failed'}
    & "$temp\Replay.exe"
    if($LASTEXITCODE){throw 'Replay failed'}
} finally {
    foreach($name in 'Catalog.cs','Replay.exe'){
        $path=Join-Path $temp $name
        if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}
    }
    Remove-Item -LiteralPath $temp
}
