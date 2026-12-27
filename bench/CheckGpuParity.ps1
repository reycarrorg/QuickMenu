param([Parameter(Mandatory)][string]$Baseline,[Parameter(Mandatory)][string]$Candidate,[switch]$RequirePdh)
$ErrorActionPreference='Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$root=Join-Path ([IO.Path]::GetTempPath()) ('QmGpu-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root|Out-Null
try {
    foreach($label in 'Before','After'){
        $dir=if($label -eq 'Before'){$Baseline}else{$Candidate}
        $source=[IO.File]::ReadAllText((Resolve-Path (Join-Path $dir 'source\Metrics.cs')).Path)
        # Keep the original Fill method for driver smoke tests. Duplicate just its
        # array decoder, supplying one immutable buffer with the same bounds.
        $a=$source.IndexOf('var engines=new Dictionary<string,Engine>')
        $b=$source.IndexOf('if(PdhGetFormattedCounterArray(counter,0x8200,ref size,out count,buf)!=0')
        $c=$source.IndexOf('return false;',$b)+'return false;'.Length
        $d=$source.IndexOf('} finally {Marshal.FreeHGlobal(buf);}')
        $e=$source.IndexOf('internal void Fill(Sample')
        if($a -lt 0 -or $a -ge $b -or $c -le $b -or $d -le $c -or $e -le $d -or $source.IndexOf('namespace QuickMenu {') -lt 0){throw 'Unexpected GPU decoder layout'}
        $method='internal static bool Decode(Sample sample,Dictionary<int,string> apps,IntPtr buf,uint count){'+
            $source.Substring($a,$b-$a)+$source.Substring($c,$d-$c)+'}finally{}'+
            $source.Substring($d+'} finally {Marshal.FreeHGlobal(buf);}'.Length,$e-$d-'} finally {Marshal.FreeHGlobal(buf);}'.Length)
        $merged=$source.Insert($e,$method).Replace('namespace QuickMenu {',"namespace $label {")
        [IO.File]::WriteAllText("$root\$label.cs",$merged)
    }
    & "$fx\csc.exe" /nologo /platform:x64 /optimize+ /target:exe /codepage:65001 "/out:$root\Probe.exe" "$root\Before.cs" "$root\After.cs" "$PSScriptRoot\GpuParity.cs"
    if($LASTEXITCODE){throw 'GPU parity probe compilation failed'}
    & "$root\Probe.exe"
    if($LASTEXITCODE -eq 3 -and !$RequirePdh){Write-Warning 'Live Windows engine-counter parity remains unverified.'}
    elseif($LASTEXITCODE){throw "GPU parity probe returned $LASTEXITCODE"}
} finally {
    foreach($item in 'Before.cs','After.cs','Probe.exe'){
        $file=Join-Path $root $item
        if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file}
    }
    [IO.Directory]::Delete($root,$false)
}
