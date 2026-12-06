# Builds the plugin and assembles the mod folder in dist/DynamicTrackAcoustics (+ a zip).
#   ./build/package.ps1 -RailroaderDir "D:\SteamLibrary\steamapps\common\Railroader" [-Deploy]
# -Deploy also copies the folder to Documents\Railroader\Mods\DynamicTrackAcoustics.
# Needs a .NET SDK (6 or newer) and the game installed.
param(
    [string]$RailroaderDir = "C:\Program Files (x86)\Steam\steamapps\common\Railroader",
    [string]$Configuration = "Release",
    [switch]$Deploy
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$modName = 'DynamicTrackAcoustics'
$dist = Join-Path $root "dist/$modName"

dotnet build "$root/src/Plugin/DynamicTrackAcoustics.csproj" -c $Configuration "-p:RailroaderDir=$RailroaderDir"
if ($LASTEXITCODE -ne 0) { throw "build failed" }
$bin = Join-Path $root "src/Plugin/bin/$Configuration"

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Force $dist | Out-Null

# Static mod files (manifest, settings, Sounds/...), without the .gitkeep placeholders.
Copy-Item "$root/mod/*" $dist -Recurse
Get-ChildItem $dist -Recurse -Filter .gitkeep | Remove-Item -Force

Copy-Item "$bin/DynamicTrackAcoustics.dll" $dist
Copy-Item "$bin/0Harmony.dll" $dist
Copy-Item "$root/LICENSE" $dist
Copy-Item "$root/README.md" $dist
if (Test-Path "$root/CHANGELOG.md") { Copy-Item "$root/CHANGELOG.md" $dist }

$zip = Join-Path $root "dist/$modName.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $dist -DestinationPath $zip
Write-Host "Packaged: $dist"
Write-Host "Zip:      $zip"

if ($Deploy) {
    $mods = Join-Path ([Environment]::GetFolderPath('MyDocuments')) "Railroader/Mods"
    $target = Join-Path $mods $modName
    New-Item -ItemType Directory -Force $mods | Out-Null
    # Settings saved from the in-game window (Ctrl+Shift+A) are newer than the repo copy: keep them, and bring them
    # back into mod/ so they are not lost (the previous repo copy is kept in build/).
    $deployedSettings = Join-Path $target "TrackAcoustics.settings.json"
    $repoSettings = Join-Path $root "mod/TrackAcoustics.settings.json"
    if ((Test-Path $deployedSettings) -and ((Get-Item $deployedSettings).LastWriteTime -gt (Get-Item $repoSettings).LastWriteTime) -and
        ((Get-FileHash $deployedSettings).Hash -ne (Get-FileHash $repoSettings).Hash)) {
        Copy-Item $repoSettings (Join-Path $root "build/TrackAcoustics.settings.json.bak") -Force
        Copy-Item $deployedSettings $repoSettings -Force
        Copy-Item $deployedSettings (Join-Path $dist "TrackAcoustics.settings.json") -Force
        Write-Host "Kept the in-game settings: copied them to mod/TrackAcoustics.settings.json (old copy: build/TrackAcoustics.settings.json.bak)"
    }
    if (Test-Path $target) { Remove-Item $target -Recurse -Force }
    Copy-Item $dist $target -Recurse
    Write-Host "Deployed: $target (enable the mod and 'Allow Unsafe DLL Mods', then restart Railroader)"
}
