# Build just the two FramePicker classes and a hidden-window fixture.
param([Parameter(Mandatory)][string]$Baseline,[Parameter(Mandatory)][string]$Candidate,[switch]$Time)
$ErrorActionPreference='Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$src=Join-Path (Resolve-Path -LiteralPath $Candidate).Path 'source'
$root=Join-Path $PSScriptRoot ('picker-test-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root|Out-Null
function Read-PickerClass([string]$folder,[string]$name){
    $source=[IO.File]::ReadAllText((Join-Path (Resolve-Path -LiteralPath $folder).Path 'source\Capture.cs'))
    $start=$source.IndexOf('internal sealed class FramePicker:')
    $end=$source.IndexOf('internal partial class Palette')
    if($start -lt 0 -or $end -le $start){throw 'Review extraction'}
    $body=$source.Substring($start,$end-$start).Replace('FramePicker',$name)
    $class='using System;using System.Runtime.InteropServices;using D=System.Drawing;using F=System.Windows.Forms; namespace QuickMenu {'+$body+'}'
    [IO.File]::WriteAllText("$root\$name.cs",$class)
}
try {
    Read-PickerClass $Baseline 'OriginalPicker'
    Read-PickerClass $Candidate 'FramePicker'
    & "$fx\csc.exe" /nologo /platform:x64 /target:exe /optimize+ /codepage:65001 "/win32manifest:$src\app.manifest" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "/out:$root\OverlayCheck.exe" "$root\FramePicker.cs" "$root\OriginalPicker.cs" "$PSScriptRoot\OverlayCheck.cs"
    if($LASTEXITCODE){throw "Overlay check compile failed"}
    if($Time){& "$root\OverlayCheck.exe" --time}else{& "$root\OverlayCheck.exe"}
    if($LASTEXITCODE){throw "Overlay check failed"}
} finally {
    foreach($file in 'FramePicker.cs','OriginalPicker.cs','OverlayCheck.exe'){
        $p=Join-Path $root $file
        if(Test-Path -LiteralPath $p){Remove-Item -LiteralPath $p}
    }
    Remove-Item -LiteralPath $root
}

