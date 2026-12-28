param([string]$AssemblyPath=(Join-Path (Split-Path -Parent $PSScriptRoot) 'QuickMenu.exe'))
$ErrorActionPreference='Stop'
# Load a copy of the managed assembly without starting the app or locking the build.
# This check reads endpoint metadata, mute and gain only. No capture stream is opened.
$path=(Resolve-Path -LiteralPath $AssemblyPath).ProviderPath
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($path))
$audio=$assembly.GetType('QuickMenu.Audio',$true)
$bank=$assembly.GetType('QuickMenu.Audio+Bank',$true)
$shared=[Reflection.BindingFlags]'NonPublic,Static'
$instance=[Reflection.BindingFlags]'NonPublic,Instance'
$current=$audio.GetMethod('CurrentInput',$shared)
$name=$audio.GetMethod('InputName',$shared)
if(!$current -or !$name){throw 'Build QuickMenu with microphone support first.'}
if($name.Invoke($null,@('opaque')) -ne 'Default microphone'){throw 'Missing fallback input name.'}
Write-Output 'PASS Unrecognized device IDs retain a microphone label.'
$id=$current.Invoke($null,$null)
if([string]::IsNullOrWhiteSpace($id)){
    Write-Output 'SKIP No default microphone available for a read-only volume check.'
    return
}
if([string]::IsNullOrWhiteSpace($name.Invoke($null,@($id)))){throw 'Missing input device label.'}
$endpoint=[Activator]::CreateInstance($bank,$instance,$null,[object[]]@($id,$false),$null)
try {
    $rows=$bank.GetField('Rows',$instance).GetValue($endpoint)
    if($rows.Count -ne 1 -or !$rows.ContainsKey('@')){throw 'Expected a single input level without session enumeration.'}
    $level=$rows['@']
    $type=$level.GetType()
    $type.GetMethod('ReadEndpoint',$instance).Invoke($level,$null)
    $volume=$type.GetField('Percent',$instance).GetValue($level)
    $muted=$type.GetField('Muted',$instance).GetValue($level)
    if($volume -lt 0 -or $volume -gt 100 -or $muted -isnot [bool]){throw 'Invalid input level or mute state.'}
    Write-Output 'PASS Default input, device name, gain and mute are readable.'
} finally {
    $endpoint.Dispose()
}
