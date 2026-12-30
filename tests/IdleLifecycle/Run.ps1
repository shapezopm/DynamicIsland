# Regression check for the Island media worker and compact metadata cache. No UI, OS audio or user registry.
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$owner=Join-Path ([IO.Path]::GetTempPath()) 'IslandIdleLifecycleQA'
$id=[guid]::NewGuid().ToString('N')
$tmp=Join-Path $owner $id
New-Item -ItemType Directory $tmp -Force | Out-Null
try {
    $utf8=[Text.UTF8Encoding]::new($false)
    Copy-Item -LiteralPath (Join-Path $root 'src/Media/Audio/SpectrumService.cs'), (Join-Path $root 'src/Lyrics/CompactTrackCaption.cs') -Destination $tmp
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Probe.cs.txt') -Destination (Join-Path $tmp 'Probe.cs')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CaptionProbe.cs.txt') -Destination (Join-Path $tmp 'CaptionProbe.cs')
    $analyzer=[IO.File]::ReadAllText((Join-Path $root 'src/Media/Audio/SpectrumAnalyzer.cs'))
    $marker='        Fft(_re, _im);'
    if (($analyzer.Split([string[]]@($marker),[StringSplitOptions]::None)).Length -ne 2) { throw 'FFT test counter anchor changed' }
    [IO.File]::WriteAllText((Join-Path $tmp 'SpectrumAnalyzer.cs'),$analyzer.Replace($marker,'        System.Threading.Interlocked.Increment(ref Stats.FFT); Fft(_re, _im);'),$utf8)
    $proj=Join-Path $tmp 'IslandIdleLifecycleQA.csproj'
    [IO.File]::WriteAllText($proj,'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup></Project>',$utf8)
    [IO.File]::WriteAllText((Join-Path $tmp 'NuGet.Config'),'<configuration><packageSources><clear /></packageSources></configuration>',$utf8)
    & dotnet build $proj -c Release -p:NuGetAudit=false --nologo -v:q
    if($LASTEXITCODE -ne 0){throw 'Test host did not build'}
    $dll=Join-Path $tmp 'bin/Release/net8.0/IslandIdleLifecycleQA.dll'
    foreach($case in 'float','pcm','caption'){
        & dotnet $dll after $case 
        if($LASTEXITCODE -ne 0){throw "Failure: $case"}
    }
}
finally {
    $resolved=(Resolve-Path -LiteralPath $tmp).Path
    $expected=[IO.Path]::GetFullPath((Join-Path $owner $id))
    if ($resolved -eq $expected -and (Split-Path $resolved -Leaf) -eq $id) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
