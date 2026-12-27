param([string]$Executable=(Join-Path (Split-Path -Parent $PSScriptRoot) 'QuickMenu.exe'), [switch]$CompileOnly, [switch]$CheckPlacement)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler=Join-Path $framework 'csc.exe'
$folder=Join-Path ([IO.Path]::GetTempPath()) ('QuickMenu-tray-'+[Guid]::NewGuid().ToString('N'))
$hostPath=Join-Path $folder 'TrayHost.exe'
$references=@('System','System.Core','System.Windows.Forms','System.Drawing','System.Xaml','System.Xml') | ForEach-Object {"/reference:$framework\$_.dll"}
$references+=@('WindowsBase','PresentationCore','PresentationFramework') | ForEach-Object {"/reference:$framework\WPF\$_.dll"}
$icon=Join-Path $root 'QuickMenu.ico'
if (Test-Path -LiteralPath $icon) {$references+="/win32icon:$icon"}
New-Item -Path $folder -ItemType Directory -ErrorAction Stop | Out-Null
try {
    & $compiler /nologo /platform:x64 /target:exe /codepage:65001 "/win32manifest:$root\app.manifest" "/out:$hostPath" @references (Join-Path $PSScriptRoot 'TrayHost.cs')
    if ($LASTEXITCODE -ne 0) {throw 'Tray host compile failed.'}
    if ($CompileOnly) {Write-Output 'Tray host compiled.'; return}
    $binary=(Get-Item -LiteralPath $Executable).FullName
    Write-Output "QuickMenu.exe SHA-256 $((Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash)"
    $extra=if($CheckPlacement){' placement'}else{''}
    $p=Start-Process -FilePath $hostPath -WindowStyle Hidden -PassThru -ArgumentList ('"'+$binary+'" "'+$folder+'"'+$extra) -RedirectStandardOutput (Join-Path $folder 'out.log') -RedirectStandardError (Join-Path $folder 'err.log')
    if (-not $p.WaitForExit(45000)) {
        $p.Kill(); $p.WaitForExit()
        throw 'Isolated tray host timeout.'
    }
    $p.WaitForExit()
    Get-Content -LiteralPath (Join-Path $folder 'out.log'),(Join-Path $folder 'err.log')
    if ($p.ExitCode -ne 0) {throw 'Tray integration failed.'}
} finally {
    foreach ($file in 'TrayHost.exe','out.log','err.log','status.txt','opacity.txt','master.txt') {
        $target=Join-Path $folder $file
        if (Test-Path -LiteralPath $target -PathType Leaf) {Remove-Item -LiteralPath $target}
    }
    if (-not (Get-ChildItem -LiteralPath $folder -Force)) {Remove-Item -LiteralPath $folder}
}
