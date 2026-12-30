param([Parameter(Mandatory)] [string]$Source)
$ErrorActionPreference='Stop'
$p=Join-Path $Source 'crates/rustify/src/main.rs'
$s=[IO.File]::ReadAllText($p)
if(!$s.Contains('mod changes;') -or !$s.Contains('d.tick(ctx);')){throw 'Review Rustify entry points'}
if(!$s.Contains('mod island;')){
$s=$s.Replace('mod changes;', "mod changes;`n#[cfg(windows)] mod island;").Replace('d.tick(ctx);',"d.tick(ctx);`n            #[cfg(windows)] island::tick(d,ctx);")
[IO.File]::WriteAllText($p,$s)
}
Copy-Item "$PSScriptRoot/island.rs" "$Source/crates/rustify/src/island.rs"
cargo build --manifest-path "$Source/Cargo.toml" --locked --release -p rustify -j 6
exit $LASTEXITCODE
