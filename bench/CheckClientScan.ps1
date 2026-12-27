param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
$src=(Resolve-Path (Join-Path $Root 'source')).Path
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$temp=Join-Path $PSScriptRoot ('scan-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp|Out-Null
try {
    # Compile the unmodified client mask and validation logic against a synthetic process table.
    $desktop=[IO.File]::ReadAllText((Join-Path $src 'Desktop.cs'))
    $catalog=[IO.File]::ReadAllText((Join-Path $src 'Catalog.cs'))
    $end=$desktop.IndexOf('internal static List<Process> Targets(')
    $limit=$catalog.IndexOf('static bool missing;')
    if($end -lt 0 -or $limit -lt 0){throw 'Discovery extraction needs review.'}
    [IO.File]::WriteAllText("$temp\Desktop.cs",$desktop.Substring(0,$end)+'}}')
    [IO.File]::WriteAllText("$temp\Catalog.cs",$catalog.Substring(0,$limit)+'internal static string[] Snapshot(){return files.ToArray();}}}')
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /codepage:65001 /target:exe "/out:$temp\Scan.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "/r:$fx\WPF\PresentationFramework.dll" "$temp\Desktop.cs" "$temp\Catalog.cs" "$PSScriptRoot\ClientScan.cs"
    if($LASTEXITCODE){throw 'Compilation failed'}
    & "$temp\Scan.exe"
    if($LASTEXITCODE){throw 'Scan check failed'}
} finally {
    foreach($name in 'Desktop.cs','Catalog.cs','Scan.exe'){
        $path=Join-Path $temp $name
        if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}
    }
    Remove-Item -LiteralPath $temp
}
