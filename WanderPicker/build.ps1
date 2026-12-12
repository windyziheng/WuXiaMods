<#
  build.ps1 - thin wrapper: compile the WanderPicker payload via the COMMON build
  pipeline (Mods\Common\src + this mod's src\Payload -> payload\WanderPicker.dll).

  Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File Mods\WanderPicker\build.ps1
#>
param(
  [string]$GameRoot = 'H:\SteamLibrary\steamapps\common\Tale of Wuxia'
)
$ErrorActionPreference = 'Stop'
& (Join-Path $GameRoot 'Mods\Common\build-payload.ps1') -Mod WanderPicker -GameRoot $GameRoot
