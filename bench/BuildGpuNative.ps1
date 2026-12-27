param([string]$OutDir = (Join-Path $PSScriptRoot 'out\native'))
$ErrorActionPreference = 'Stop'
$tools = [Environment]::GetFolderPath('ProgramFilesX86')
$vcRoot = Join-Path $tools 'Microsoft Visual Studio\18\BuildTools\VC\Tools\MSVC'
$kits = Join-Path $tools 'Windows Kits\10'
$vc = Get-ChildItem -LiteralPath $vcRoot -Directory |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'bin\Hostx64\x64\cl.exe') } |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1 -ExpandProperty FullName
$version = Get-ChildItem -LiteralPath (Join-Path $kits 'Include') -Directory -Filter '10.*' |
    Where-Object { Test-Path -LiteralPath (Join-Path $kits "Lib\$($_.Name)\um\x64\kernel32.lib") } |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1 -ExpandProperty Name
if (!$vc -or !$version) { throw 'Visual Studio 18 x64 Build Tools and the Windows SDK are required.' }
$compiler = Join-Path $vc 'bin\Hostx64\x64\cl.exe'
$include = Join-Path $kits "Include\$version"
$lib = Join-Path $kits "Lib\$version"
$dir = (New-Item -ItemType Directory -Force -Path $OutDir).FullName
$arguments = @(
    '/nologo','/std:c++17','/utf-8','/O2','/MT','/W4','/WX','/EHsc','/guard:cf','/X',
    "/I$vc\include", "/I$include\ucrt", "/I$include\shared", "/I$include\um",
    "/Fo$dir\GpuNative.obj", "/Fe$dir\GpuNative.exe", "$PSScriptRoot\GpuNative.cpp",
    '/link','/INCREMENTAL:NO','/DYNAMICBASE','/NXCOMPAT','/GUARD:CF',
    "/LIBPATH:$vc\lib\x64", "/LIBPATH:$lib\ucrt\x64", "/LIBPATH:$lib\um\x64", 'kernel32.lib'
)
& $compiler @arguments
if ($LASTEXITCODE) { throw 'Native replay compilation failed.' }
