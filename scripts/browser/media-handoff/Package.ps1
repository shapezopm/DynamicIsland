$ErrorActionPreference = 'Stop'
$out = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../out/media-handoff'))
$firefox = Join-Path $out 'firefox'
$chromium = Join-Path $out 'chromium'
New-Item -ItemType Directory -Force $firefox, $chromium | Out-Null

$source = Join-Path $PSScriptRoot '../../../Assets/BrowserExtensions/Chromium'
$manifestPath = Join-Path $source 'manifest.json'
$manifest = Get-Content -Raw $manifestPath | ConvertFrom-Json -AsHashtable
Copy-Item $manifestPath $chromium
$manifest.Remove('incognito')
$manifest.background = @{ scripts = @('background.js') }
$manifest.browser_specific_settings = @{
    gecko = @{
        id = 'media-handoff@dynamic-island.local'
        strict_min_version = '140.0'
        data_collection_permissions = @{ required = @('none') }
    }
}
$manifest | ConvertTo-Json -Depth 10 | Set-Content -Encoding utf8NoBOM (Join-Path $firefox 'manifest.json')
foreach ($file in 'icon16.png','icon32.png','icon48.png','icon64.png','icon96.png','icon128.png','background.js', 'extension.js', 'player.js', 'likes.js', 'music.html', 'music.css', 'music.js') {
    Copy-Item (Join-Path $source $file) $firefox
    Copy-Item (Join-Path $source $file) $chromium
}
Compress-Archive -Path (Join-Path $firefox '*') -DestinationPath (Join-Path $out 'firefox-unsigned.zip') -Force
Compress-Archive -Path (Join-Path $chromium '*') -DestinationPath (Join-Path $out 'chromium.zip') -Force

$handoffMatches = ($manifest.content_scripts | Where-Object { $_.js -contains 'extension.js' }).matches
$matchLines = ($handoffMatches | ForEach-Object { "// @match        $_" }) -join "`n"
$header = @"
// ==UserScript==
// @name         DynamicIsland Media Handoff
// @namespace    dynamic-island.local
// @version      1.1.0
// @description  Pause other supported tabs when playback starts.
$matchLines
// @noframes
// @run-at       document-start
// @grant        GM_setValue
// @grant        GM_addValueChangeListener
// ==/UserScript==
"@
$bridge = @'
const pauseOther = startIslandMediaHandoff(at => GM_setValue('handoff', { at }));
GM_addValueChangeListener('handoff', (_key, _previous, next, remote) => {
    if (remote && next) pauseOther(next.at);
});
'@
$player = Get-Content -Raw (Join-Path $source 'player.js')
"$header`n`n(() => {`n$player`n$bridge`n})();" |
    Set-Content -Encoding utf8NoBOM (Join-Path $out 'media-handoff.user.js')
Write-Output $out
