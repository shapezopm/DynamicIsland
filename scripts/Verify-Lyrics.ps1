param([ValidateSet("Debug", "Release")][string]$Configuration = "Release")
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$results = Join-Path $root 'TestResults'
New-Item -ItemType Directory -Force -Path $results | Out-Null
dotnet run --project (Join-Path $root 'tests/IslandSmoke.csproj') --configuration $Configuration |
    Tee-Object -FilePath (Join-Path $results 'island-smoke.txt')
if ($LASTEXITCODE -ne 0) { throw "IslandSmoke failed with exit code $LASTEXITCODE" }
Copy-Item -Path (Join-Path $env:TEMP 'IslandSmoke135/*.png') -Destination $results -Force
