param([ValidateSet('Sync','Async')][string]$Mode='Sync',[switch]$Reentry)
$ErrorActionPreference='Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$temp=Join-Path $PSScriptRoot ('replay-'+[Guid]::NewGuid().ToString('N')+'.exe')
try {
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /codepage:65001 /target:exe "/out:$temp" "$PSScriptRoot\WaitReplay.cs" "$PSScriptRoot\$Mode.cs"
    if($LASTEXITCODE){throw 'Compile failed'}
    if($Reentry){& $temp --reentry}else{& $temp}
    if($LASTEXITCODE){throw 'Replay failed'}
} finally {
    if(Test-Path -LiteralPath $temp){Remove-Item -LiteralPath $temp}
}
