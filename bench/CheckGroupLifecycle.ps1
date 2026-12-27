param([Parameter(Mandatory)][string]$Root,[switch]$Baseline)
$ErrorActionPreference='Stop'
$src=(Resolve-Path (Join-Path $Root 'source')).Path
$work=Join-Path $PSScriptRoot ('group-check-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$options=@('/nologo','/platform:x64','/target:exe','/optimize+','/codepage:65001',"/win32manifest:$src\app.manifest")
foreach ($ref in 'System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp'){$options+="/reference:$fx\$ref.dll"}
foreach ($ref in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes'){$options+="/reference:$fx\WPF\$ref.dll"}
if ($Baseline){$options+='/define:BASELINE'}
$files=@(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File|Where-Object Name -notin 'HomeGroups.cs','SectionMoves.cs','Palette.cs'|Select-Object -ExpandProperty FullName)
try {
    foreach($name in 'Palette.cs','HomeGroups.cs','SectionMoves.cs'){
        $code=[IO.File]::ReadAllText((Join-Path $src $name))
        if($name -eq 'Palette.cs'){$code=$code.Replace('F.Cursor.Position','new System.Drawing.Point(0,0)')}
        if($name -ne 'SectionMoves.cs' -and (!$Baseline -or $name -eq 'Palette.cs')){
            if(!$code.Contains('if(!testing)SaveLayout();')){throw "Review save hook in $name"}
            # Exercise the shipping layout publisher in the redirected test profile.
            $code=$code.Replace('if(!testing)SaveLayout();','if(AppData.Isolated)SaveLayout();')
        }
        if($name -ne 'Palette.cs'){
            if(!$code.Contains('Keyboard.Modifiers!=ModifierKeys.Control')){throw "Review keyboard hook in $name"}
            # Only the modifier is simulated. The preview key event is local to the hidden visual.
            $code=$code.Replace('Keyboard.Modifiers!=ModifierKeys.Control','!AppData.Isolated')
        }
        $path=Join-Path $work $name
        [IO.File]::WriteAllText($path,$code)
        $files+=$path
    }
    & "$fx\csc.exe" @options /main:GroupLifecycle "/out:$work\GroupLifecycle.exe" @files "$PSScriptRoot\GroupLifecycle.cs"
    if($LASTEXITCODE){throw 'GroupLifecycle failed to compile'}
    foreach($mode in 'write','read'){
        & "$work\GroupLifecycle.exe" $mode $work
        if($LASTEXITCODE){throw "GroupLifecycle failed in $mode"}
    }
} finally {
    foreach($file in 'Palette.cs','HomeGroups.cs','SectionMoves.cs','GroupLifecycle.exe','layout.txt'){
        $p=Join-Path $work $file
        if(Test-Path -LiteralPath $p){Remove-Item -LiteralPath $p}
    }
    [IO.Directory]::Delete($work,$false)
}
