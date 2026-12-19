<#
  build.ps1 - compile the HotkeyManager payload via Mods\Common\build-payload.ps1
  Usage:
    powershell -NoProfile -ExecutionPolicy Bypass -File Mods\HotkeyManager\build.ps1
#>
param(
  [string]$GameRoot = 'H:\SteamLibrary\steamapps\common\Tale of Wuxia'
)
$ErrorActionPreference = 'Stop'
& (Join-Path $GameRoot 'Mods\Common\build-payload.ps1') -Mod HotkeyManager -GameRoot $GameRoot
