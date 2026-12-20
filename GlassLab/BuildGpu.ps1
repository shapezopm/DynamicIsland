param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference='Stop'
$finder=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $finder -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vs){throw 'Install the Visual Studio C++ x64 build tools'}
$vc=Get-ChildItem (Join-Path $vs 'VC\Tools\MSVC') -Directory | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1 -ExpandProperty FullName
$kit=(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots').KitsRoot10
$ver=Get-ChildItem (Join-Path $kit 'Include') -Directory -Filter '10.*' | Where-Object {Test-Path (Join-Path $_.FullName 'um\d3d11.h')} | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1 -ExpandProperty Name
$env:INCLUDE="$vc\include;$kit\Include\$ver\ucrt;$kit\Include\$ver\shared;$kit\Include\$ver\um;$kit\Include\$ver\winrt"
$env:LIB="$vc\lib\x64;$kit\Lib\$ver\ucrt\x64;$kit\Lib\$ver\um\x64"
$build=Join-Path $PSScriptRoot 'obj\gpu'
New-Item -ItemType Directory -Force $build | Out-Null
& "$vc\bin\Hostx64\x64\cl.exe" /nologo /EHsc /O2 /LD /MT "/Fo:$build\GlassGpu.obj" "/Fe:$Destination" "$PSScriptRoot\GlassGpu.cpp" d3d11.lib dxgi.lib d2d1.lib user32.lib ole32.lib dxguid.lib /link "/IMPLIB:$build\GlassGpu.lib"
if($LASTEXITCODE){exit $LASTEXITCODE}
