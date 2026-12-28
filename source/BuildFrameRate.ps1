$ErrorActionPreference = 'Stop'
$programs = [Environment]::GetFolderPath('ProgramFiles')
$tools = [Environment]::GetFolderPath('ProgramFilesX86')
$sdk = Join-Path $programs 'NVIDIA Corporation\FrameViewSDK\SDK\Public_Release'
$library = Join-Path $sdk 'FvSDK_x64.lib'
$vcRoot = Join-Path $tools 'Microsoft Visual Studio\18\BuildTools\VC\Tools\MSVC'
$kits = Join-Path $tools 'Windows Kits\10'
$vc = Get-ChildItem -LiteralPath $vcRoot -Directory |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'bin\Hostx64\x64\cl.exe') } |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1 -ExpandProperty FullName
$version = Get-ChildItem -LiteralPath (Join-Path $kits 'Include') -Directory -Filter '10.*' |
    Where-Object { Test-Path -LiteralPath (Join-Path $kits "Lib\$($_.Name)\um\x64\kernel32.lib") } |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1 -ExpandProperty Name
if (!$vc -or !$version) { throw 'Visual Studio 18 x64 Build Tools and the Windows SDK are required.' }
if (!(Test-Path -LiteralPath $library) -or !(Test-Path -LiteralPath (Join-Path $sdk 'FvSDK.h'))) {
    throw 'The NVIDIA FrameView public SDK is required to build the optional FPS helper.'
}
$compiler = Join-Path $vc 'bin\Hostx64\x64\cl.exe'
$source = Join-Path $PSScriptRoot 'FrameRate.cpp'
$output = Join-Path $PSScriptRoot 'QuickMenu-FPS.exe'
$obj = Join-Path $PSScriptRoot ('FrameRate-' + [Guid]::NewGuid().ToString('N') + '.obj')
$include = Join-Path $kits "Include\$version"
$lib = Join-Path $kits "Lib\$version"
try {
    $arguments = @(
        '/nologo','/std:c++17','/utf-8','/O2','/MT','/W4','/EHsc','/guard:cf','/X',
        "/I$vc\include", "/I$include\ucrt", "/I$include\shared", "/I$include\um", "/I$sdk",
        "/Fo$obj", "/Fe$output", $source, '/link','/INCREMENTAL:NO','/DYNAMICBASE','/NXCOMPAT','/GUARD:CF',
        "/LIBPATH:$vc\lib\x64", "/LIBPATH:$lib\ucrt\x64", "/LIBPATH:$lib\um\x64",
        $library, 'kernel32.lib', 'shell32.lib', 'ole32.lib', 'uuid.lib'
    )
    & $compiler @arguments
    if ($LASTEXITCODE -ne 0) { throw 'QuickMenu FPS helper compilation failed.' }
} finally {
    if (Test-Path -LiteralPath $obj) { Remove-Item -LiteralPath $obj }
}
