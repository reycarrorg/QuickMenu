$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output=Join-Path ([IO.Path]::GetTempPath()) ('QuickMenuAudioTests-'+[Guid]::NewGuid().ToString('N')+'.exe')
try {
    & $compiler /nologo /platform:x64 /target:exe /codepage:65001 "/out:$output" (Join-Path $root 'Audio.cs') (Join-Path $PSScriptRoot 'AudioTests.cs')
    if ($LASTEXITCODE -ne 0) {throw 'Audio test compilation failed.'}
    & $output
    if ($LASTEXITCODE -ne 0) {throw 'Audio regression tests failed.'}
} finally {
    if(Test-Path -LiteralPath $output){ Remove-Item -LiteralPath $output }
}
