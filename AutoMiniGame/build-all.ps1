<#
  build-all.ps1 - thin wrapper: build AutoMiniGame through the COMMON pipeline.

    1. Mods\Common\build-payload.ps1 -Mod AutoMiniGame
         common src + this mod's src\Payload -> payload\Payload.dll
    2. Mods\Common\build-entry.ps1
         shared native entry (Shim.dll + Mod.dll) + install; the entry loads every
         mod listed in Mods\mods.txt, so installing it once serves all mods.

  The game is NEVER launched or killed here: restart it through Steam yourself
  after building, then read Mods\Common\logs\native.txt (chain status 8 = ok)
  and Mods\AutoMiniGame\logs\native.txt (this mod's status 8 = ok).

  Usage:
    pwsh -NoProfile -File Mods\AutoMiniGame\build-all.ps1
    pwsh -NoProfile -File Mods\AutoMiniGame\build-all.ps1 -NoInstall
    pwsh -NoProfile -File Mods\AutoMiniGame\build-all.ps1 -Uninstall
    pwsh -NoProfile -File Mods\AutoMiniGame\build-all.ps1 -Verify
#>
param(
  [switch]$NoInstall,
  [switch]$Uninstall,
  [switch]$Verify,
  [string]$GameRoot = 'H:\SteamLibrary\steamapps\common\Tale of Wuxia'
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force

$common = Join-Path $GameRoot 'Mods\Common'

if ($Uninstall) { & (Join-Path $common 'build-entry.ps1') -Uninstall -GameRoot $GameRoot; return }
if ($Verify)    { & (Join-Path $common 'build-entry.ps1') -Verify    -GameRoot $GameRoot; return }

& (Join-Path $common 'build-payload.ps1') -Mod AutoMiniGame -GameRoot $GameRoot
& (Join-Path $common 'build-entry.ps1') -NoInstall:$NoInstall -GameRoot $GameRoot
