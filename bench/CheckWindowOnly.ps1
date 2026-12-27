param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
$src=(Resolve-Path -LiteralPath (Join-Path $Root source)).Path
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$input=[IO.File]::ReadAllText("$src\Catalog.cs")
$start=$input.IndexOf('static Dictionary<uint,IntPtr> VisibleProcesses()')
$end=$input.IndexOf('internal partial class Palette')
if($start -lt 0 -or $end -le $start){throw 'Review source extraction'}
$part=$input.Substring($start,$end-$start)
$part=$part.Substring(0,$part.LastIndexOf('}'))
$native=Get-Content -LiteralPath "$src\Master.cs" | Where-Object {$_ -match 'internal (delegate bool EnumWindowsProc\(|static extern \w+ (EnumWindows|GetWindowThreadProcessId|GetWindow|IsWindowVisible|IsIconic)\()'}
if($native.Count -ne 6){throw 'Review native methods'}
$code=[IO.File]::ReadAllText("$PSScriptRoot\WindowOnly.cs").Replace('// WINDOW_METHODS',$part)
$code+='namespace QuickMenu { using System.Runtime.InteropServices; static class Native {'+($native -join [Environment]::NewLine)+'} }'
$stem=Join-Path $PSScriptRoot ('win-only-'+[Guid]::NewGuid().ToString('N'))
try {
    [IO.File]::WriteAllText("$stem.cs",$code)
    & "$fx\csc.exe" /nologo /target:exe /optimize+ /platform:x64 "/out:$stem.exe" "$stem.cs"
    if($LASTEXITCODE){throw 'Compilation failed'}
    & "$stem.exe"
    if($LASTEXITCODE){throw 'Window check failed'}
} finally {
    foreach($path in "$stem.cs","$stem.exe"){if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
}
