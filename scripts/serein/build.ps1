param([Parameter(Mandatory)] [string]$SereinRoot)
$ErrorActionPreference='Stop'
$dir=Join-Path ([IO.Path]::GetTempPath()) "island-wasm-build"
New-Item -ItemType Directory -Path $dir -Force | Out-Null
Copy-Item -Recurse -Force "$SereinRoot/extensions/sdk" -Destination $dir
Copy-Item -Recurse -Force $PSScriptRoot -Destination $dir
(Get-Content "$dir/sdk/Cargo.toml" -Raw).Replace('serde.workspace = true','serde = {version="1",features=["derive"]}').Replace('serde_json.workspace = true','serde_json = "1"') | Set-Content "$dir/sdk/Cargo.toml"
cargo build --manifest-path "$dir/serein/Cargo.toml" --target wasm32-unknown-unknown --release
if ($LASTEXITCODE) {throw 'Build failed'}
$package=@{manifest=(Get-Content "$PSScriptRoot/manifest.json" -Raw | ConvertFrom-Json);wasm=[IO.File]::ReadAllBytes("$dir/serein/target/wasm32-unknown-unknown/release/island_bridge.wasm")}
$package | ConvertTo-Json -Depth 10 -Compress | Set-Content "$PSScriptRoot/../../out/DynamicIsland.serein-extension" -Encoding utf8NoBOM
