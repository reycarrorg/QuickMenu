param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
$src=(Resolve-Path (Join-Path $Root 'source')).Path
$work=Join-Path $PSScriptRoot ('profile-check-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work|Out-Null
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$options=@('/nologo','/platform:x64','/target:exe','/optimize+','/codepage:65001',"/win32manifest:$src\app.manifest",'/main:ProfileReplay')
foreach($ref in 'System.Windows.Forms','System.Xaml','System.Drawing','System.Core','System','System.Xml','System.Runtime.Serialization','Microsoft.CSharp'){$options+="/reference:$fx\$ref.dll"}
foreach($ref in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes'){$options+="/reference:$fx\WPF\$ref.dll"}
try {
    $files=@(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File|Where-Object Name -notin 'Palette.cs','MoreActions.cs','Catalog.cs'|Select-Object -ExpandProperty FullName)
    # Redirect the hidden test palette to the production save branch, keep local apps absent,
    # and disable discovery so Manage never inspects running processes.
    foreach($name in 'Palette.cs','MoreActions.cs','Catalog.cs'){
        $source=[IO.File]::ReadAllText((Join-Path $src $name))
        switch($name){
            'Palette.cs' {$old='if(!testing)SaveLayout();'; $new='if(AppData.Isolated)SaveLayout();'}
            'MoreActions.cs' {$old='!File.Exists(ShortcutPath(item.Target))'; $new='AppData.Isolated'}
            'Catalog.cs' {$old='var suggestions=Catalog.Suggestions().ToList();'; $new='var suggestions=new List<string>();'}
        }
        if(!$source.Contains($old)){throw "Review profile hook in $name"}
        $path=Join-Path $work $name
        [IO.File]::WriteAllText($path,$source.Replace($old,$new))
        $files+=$path
    }
    & "$fx\csc.exe" @options "/out:$work\ProfileReplay.exe" @files "$PSScriptRoot\ProfileReplay.cs"
    if($LASTEXITCODE){throw 'Profile replay compilation failed'}
    foreach($mode in 'create','restore','reopen','last'){
        & "$work\ProfileReplay.exe" $mode $work
        if($LASTEXITCODE){throw "Profile replay failed in $mode"}
    }
}finally{
    foreach($file in 'Palette.cs','MoreActions.cs','Catalog.cs','ProfileReplay.exe','apps.txt','app-priority.txt','layout.txt','actions.txt','preview-section-bar.txt'){
        $path=Join-Path $work $file
        if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}
    }
    if(!(Get-ChildItem -LiteralPath $work -Force)){Remove-Item -LiteralPath $work}
}
